using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

partial class Atlas
{
    [STAThread]
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(new AssemblyName(e.Name).Name + ".dll"))
            {
                if (s == null) return null;
                using (var b = new MemoryStream()) { s.CopyTo(b); return Assembly.Load(b.ToArray()); }
            }
        };
        var app = new Application();
        bool test = args.Contains("--self-test") && Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true";
        try
        {
            var atlas = new Atlas(test);
            atlas.window.Loaded += async (_, e) =>
            {
                if (test)
                {
                    try { await atlas.Check(); app.Shutdown(0); }
                    catch (Exception ex) { File.WriteAllText("test-error.txt", ex.ToString()); app.Shutdown(1); }
                }
                else await atlas.Start();
            };
            return app.Run(atlas.window);
        }
        catch (Exception ex)
        {
            if (test) File.WriteAllText("test-error.txt", ex.ToString());
            else MessageBox.Show(ex.Message, "Atlas");
            return 1;
        }
    }

    public class Preset
    {
        public string Name = "Custom", Prompt = "";
        public override string ToString() => Name;
    }

    public class Options
    {
        public string Folder="", DriveId="";
        public string Host = "http://127.0.0.1:11434", Model = "", Theme = "Dark", Sleep = "auto", Instructions = "";
        public int Size = 16, Context, Limit = 2048, Style;
        public bool Quick = true, Stats, Preload = true;
        public double Temp = -1;
        public List<Preset> Styles = new List<Preset> {
            new Preset { Name="Default" },
            new Preset { Name="Professional", Prompt="Use a professional tone. Organize the answer clearly and use precise language." },
            new Preset { Name="Direct", Prompt="Lead with the answer. Be concise and concrete, and omit filler." },
            new Preset { Name="Tutor", Prompt="Teach step by step. Explain the reasoning with a small example when helpful." }
        };
        public Dictionary<string,string> Evidence = new Dictionary<string,string>();
    }
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AtlasLite","settings.json");
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 64000000 };
    Options opt = new Options();
    readonly bool testing;
    readonly Window window;
    readonly Button send, jump;
    readonly TextBox draft;
    readonly StackPanel messages;
    readonly ScrollViewer scroll;
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    bool follow = true, closed;
    int ticks;
    T Find<T>(string name) where T : class => window.FindName(name) as T ?? throw new Exception(name);
    Button B(string name) => Find<Button>(name);
    TextBlock T(string name) => Find<TextBlock>(name);
    void Show(string name, bool value) => Find<UIElement>(name).Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    Brush ColorOf(string key) => (Brush)Application.Current.Resources[key];
    void Save()
    {
        if (testing) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            File.WriteAllText(config, json.Serialize(opt));
        }
        catch (Exception e) { T("Wake").Text = "Settings not saved"; T("Wake").ToolTip = e.Message; }
    }

    void Theme()
    {
        bool dark = opt.Theme == "Dark" || (opt.Theme == "System" &&
            Equals(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0));
        void Set(string key,string d,string l) => Application.Current.Resources[key] =
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? d : l));
        Set("Base","#282828","#F6F6F6");
        Set("Panel","#353535","#E9E9E9");
        Set("Bubble","#3B3B3B","#E2E2E2");
        Set("Ink","#F2F2F2","#202020");
        Set("Muted","#ABABAB","#646464");
        Set("Line","#484848","#D5D5D5");
        Set("Accent","#88DEC4","#166B56");
        Set("Sheet","#1C1C1C","#FAFAFA");
        Set("Selected","#203F39","#DAEEE8");
        draft.FontSize = T("Hint").FontSize = opt.Size;
        T("StyleName").Text = opt.Styles[opt.Style].Name;
    }

    Atlas(bool test)
    {
        testing = test;
        if (!testing && File.Exists(config))
        {
            try
            {
                var saved = json.Deserialize<Options>(File.ReadAllText(config));
                if (saved.Styles.Count > saved.Style && saved.Style >= 0 && saved.Size >= 12 && saved.Size <= 32 && ValidHost(saved.Host)) opt = saved;
            }
            catch { opt = new Options(); }
        }
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
            window = (Window)XamlReader.Load(stream);
        send = B("Send"); jump = B("Jump");
        draft = Find<TextBox>("Draft"); scroll = Find<ScrollViewer>("Scroll");
        messages = Find<StackPanel>("Messages");
        Theme();
        for (int i=0;i<7;i++)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width=9.4, Height=9.4 };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"Muted");
            double angle = i*Math.PI/3;
            Canvas.SetLeft(dot,11.3+(i==6?0:10.6*Math.Cos(angle)));
            Canvas.SetTop(dot,11.3+(i==6?0:10.6*Math.Sin(angle)));
            Find<Canvas>("Rosette").Children.Add(dot);
        }
        draft.TextChanged += (_,e) => Update();
        send.Click += async (_,e) => { if (reply != null) reply.Cancel(); else await Submit(); };
        B("NewChat").Click += (_,e) => Reset();
        B("CancelEdit").Click += (_,e) => ClearDraft();
        B("Setup").Click += async (_,e) =>
        {
            if(installing!=null) { installing.Cancel(); return; }
            if(online) { Downloads(); return; }
            if(!Local) { Settings(); return; }
            if(!Available || !Managed) await Configure(window);
            else if(Installed()==null) await Install();
            else await Scan(true);
            if(online && models.Count==0 && !closed) Downloads();
        };
        B("Prefs").Click += (_,e) => Settings();
        B("Models").Click += (_,e) => Picker();
        B("StyleChoice").Click += (_,e) =>
        {
            var menu = new ContextMenu { PlacementTarget=B("StyleChoice"), Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var p in opt.Styles)
            {
                var item = new MenuItem { Header=p.Name, IsChecked=p==opt.Styles[opt.Style] };
                item.Click += (s,a) => { opt.Style=opt.Styles.IndexOf(p); T("StyleName").Text=p.Name; Save(); };
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        };
        B("Attach").Click += (_,e) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect=true, Title="Attach files" };
            if (dialog.ShowDialog(window)==true) Attach(dialog.FileNames);
        };
        window.PreviewDragOver += (_,e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects=DragDropEffects.Copy; e.Handled=true; }
        };
        window.PreviewDrop += (_,e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { e.Handled=true; Attach(files); }
        };
        jump.Click += (_,e) => Bottom();
        scroll.PreviewMouseWheel += (_,e) => { if(e.Delta>0) follow=false; };
        scroll.ScrollChanged += (_,e) =>
        {
            if (e.OriginalSource!=scroll) return;
            if (scroll.ScrollableHeight-scroll.VerticalOffset<=3) { follow=true; Show("Jump",false); }
            else if (e.VerticalChange<0 && e.ExtentHeightChange==0) follow=false;
            if(e.ExtentHeightChange>0 && follow) scroll.ScrollToEnd();
        };
        window.PreviewKeyDown += async (_,e) =>
        {
            if (e.Key==Key.Escape) { if(reply!=null) reply.Cancel(); else if(edit>=0) ClearDraft(); }
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                switch (e.Key)
                {
                    case Key.N: Reset(); break;
                    case Key.OemComma: Settings(); break;
                    case Key.Add: case Key.OemPlus: Resize(opt.Size+2); break;
                    case Key.Subtract: case Key.OemMinus: Resize(opt.Size-2); break;
                    case Key.D0: case Key.NumPad0: Resize(16); break;
                    default: return;
                }
                e.Handled=true;
            }
            if (draft.IsKeyboardFocusWithin && e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None)
            { e.Handled=true; await Submit(); }
        };
        window.Closed += (_,e) => { closed=true; timer.Stop(); installing?.Cancel(); StopServer(); reply?.Cancel(); warming?.Cancel(); pulling?.Cancel(); Save(); };
        timer.Tick += async (_,e) =>
        {
            ticks++;
            DriveCheck(); Waiting();
            if (ticks%5==0) await Running();
            if (ticks%20==0 && reply==null && pulling==null && installing==null && Available) await Scan(Managed && !online && Installed()!=null);
        };
        Update();
    }
    async Task Start()
    {
        draft.Focus();
        if(Local && !Managed)
        {
            if(!Storage(window)) { window.Close(); return; }
            if(Installed()==null) await Install(); else await Scan(true);
        }
        else if(!Available) Update();
        else await Scan(true);
        if(!closed)
        {
            timer.Start();
            if(online && models.Count==0) Downloads();
        }
    }
    void Resize(int size)
    {
        opt.Size=Math.Min(32,Math.Max(12,size));
        Theme(); Save(); Render();
    }
    void Bottom() { follow=true; Show("Jump",false); scroll.ScrollToEnd(); }
    void Update()
    {
        bool busy=reply!=null;
        Show("Hint",draft.Text.Length==0);
        Show("Arrow",!busy); Show("Stop",busy);
        Show("Welcome",turns.Count==0);
        Show("EditBar",edit>=0);
        send.IsEnabled=busy || (Ready && (draft.Text.Trim().Length>0 || files.Count>0));
        send.ToolTip=busy?"Stop":"Send";
        System.Windows.Automation.AutomationProperties.SetName(send,(string)send.ToolTip);
        B("Models").IsEnabled=!busy;
        Show("Setup",!Ready && !scanning);
        B("Setup").Content=installing!=null?"Cancel download":online?"Download a model":!Local?"Ollama setup":
            !Available?"Check model storage":Installed()==null?"Download Ollama ("+(Arm?"468 MB":"1.8 GB")+")":"Reconnect";
        T("Status").Text=scanning&&!online?"Starting Ollama…":online?"":!Available?"Model drive disconnected · "+opt.Folder:
            setupStatus!=""?setupStatus:serverError;
        Show("Status",T("Status").Text!="");
        T("Wake").Text=warming!=null?"Waking…":pulling!=null?"Downloading…":!online && turns.Count>0?"Offline":"";
        T("Headline").Text=warming!=null?"Waking model…":"What’s on your mind?";
        if (warming!=null) Show("Status",false);
    }
}
