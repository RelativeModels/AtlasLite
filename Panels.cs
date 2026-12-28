using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Atlas
{
    TextBlock Label(string text,bool muted=false,double size=14,HorizontalAlignment align=HorizontalAlignment.Left) =>
        new TextBlock { Text=text, FontSize=size, Foreground=ColorOf(muted?"Muted":"Ink"), TextWrapping=TextWrapping.Wrap,
            VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=align };
    StackPanel Row(params UIElement[] children)
    {
        var row=new StackPanel { Orientation=Orientation.Horizontal };
        foreach(var c in children) row.Children.Add(c);
        return row;
    }
    Button Btn(string text,Action run)
    {
        var b=new Button { Content=text, Style=(Style)window.Resources[typeof(Button)], Background=ColorOf("Bubble"),
            Padding=new Thickness(11,6,11,6), Margin=new Thickness(0,0,5,0), VerticalAlignment=VerticalAlignment.Center };
        b.Click+=(_,e)=>run();
        return b;
    }
    TextBox Field(string value,bool multi=false) => new TextBox { Text=value, Background=ColorOf("Base"),
        Foreground=ColorOf("Ink"), CaretBrush=ColorOf("Ink"), Padding=new Thickness(7,5,7,5),
        BorderBrush=ColorOf("Line"), AcceptsReturn=multi, TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
        MinHeight=multi?82:28, MaxHeight=multi?160:32, VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden };
    DockPanel Line(UIElement left,UIElement right)
    {
        var p=new DockPanel { Margin=new Thickness(0,4,0,4) };
        DockPanel.SetDock(right,Dock.Right); p.Children.Add(right); p.Children.Add(left); return p;
    }
    Button Choice(string[] names,int index,Action<int> select,string prefix="")
    {
        Button b=null;
        b=Btn(prefix+names[Math.Max(0,index)]+"  ⌄",()=>{
            var menu=new ContextMenu { PlacementTarget=b, Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom };
            for(int i=0;i<names.Length;i++)
            {
                int n=i;
                var item=new MenuItem { Header=names[i], IsChecked=index==i };
                item.Click+=(_,e)=>{ index=n; b.Content=prefix+names[n]+"  ⌄"; select(n); };
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        });
        return b;
    }
    Button Sleep()
    {
        var values=new[]{"auto","0s","1m","5m","15m","30m","1h","-1"};
        var b=Choice(new[]{"Default","Immediately","1 minute","5 minutes","15 minutes","30 minutes","1 hour","Never"},
            Array.IndexOf(values,opt.Sleep),async i=>{
                opt.Sleep=values[i]; Save();
                if(loaded.Contains(opt.Model)) await SleepModel(opt.Model,i==1);
            },"☾  Sleep  ");
        b.IsEnabled=reply==null && warming==null;
        return b;
    }
    Window Sheet(string title,int w,int h)
    {
        var dialog=new Window { Title=title, Owner=window, WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=w, Height=Math.Min(h,SystemParameters.WorkArea.Height-20), Background=ColorOf("Sheet"), Foreground=ColorOf("Ink"),
            ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false, FontFamily=window.FontFamily, FontSize=14 };
        dialog.PreviewKeyDown+=(_,e)=>{ if(e.Key==Key.Escape) dialog.Close(); };
        return dialog;
    }
    void Picker(bool retry=false)
    {
        var sheet=Sheet("Choose a model",700,525);
        var content=new DockPanel { Margin=new Thickness(14,10,14,12) };
        sheet.Content=content;
        var search=Field("");
        var hint=Label("Search models or quantization",true,13);
        search.ToolTip="Search models or quantization";
        var list=new StackPanel();
        var heading=new StackPanel();
        heading.Children.Add(Label("Choose a model",false,17));
        heading.Children.Add(Label(StorageLabel,true,12));
        heading.Children.Add(Label($"Estimated fit for your {Ram:F0} GB PC",true,12));
        void Top(UIElement item) { DockPanel.SetDock(item,Dock.Top); content.Children.Add(item); }
        Top(Line(heading,Row(Btn("Download",()=>{sheet.Close(); Downloads();}),Sleep(),Icon("\uE72C","Refresh models",async()=>{ await Scan(); Draw(); }))));
        var searchGrid=new Grid { Margin=new Thickness(0,8,0,10) };
        searchGrid.Children.Add(search);
        hint.Margin=new Thickness(9,0,0,0); hint.IsHitTestVisible=false; searchGrid.Children.Add(hint);
        Top(searchGrid);
        Grid Columns(params UIElement[] cells)
        {
            var g=new Grid { Margin=new Thickness(9,4,9,4) };
            int i=0;
            foreach(int width in new[]{0,92,86,70,72,68,30})
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width=width==0?new GridLength(1,GridUnitType.Star):new GridLength(width) });
                Grid.SetColumn(cells[i],i); g.Children.Add(cells[i++]);
            }
            return g;
        }
        Top(Columns(new[]{"MODEL","PARAMETERS","QUANT","SIZE","FIT","STATE",""}.Select(x=>(UIElement)Label(x,true,10)).ToArray()));
        var foot=Label("Fit estimates include runtime memory. Longer context and other open apps can increase memory use.",true,11);
        foot.Margin=new Thickness(0,10,0,0); DockPanel.SetDock(foot,Dock.Bottom); content.Children.Add(foot);
        content.Children.Add(new ScrollViewer { Content=list, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        void Draw()
        {
            hint.Visibility=search.Text==""?Visibility.Visible:Visibility.Collapsed;
            list.Children.Clear();
            foreach(var m in models.Where(x=>(x.name+" "+x.Display+" "+x.Quant+" "+x.Params).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0))
            {
                bool up=loaded.Contains(m.name);
                var name=new StackPanel();
                name.Children.Add(Label(m.Display,false,14));
                if(opt.Evidence.TryGetValue(opt.Host+"/"+m.name,out var status)) name.Children.Add(Label(status,true,11));
                name.Children.Add(Label(m.name,true,10));
                var state=Label(m.name==opt.Model && warming!=null?"Waking…":up?"Loaded":"Asleep",true,11);
                if(up) state.Foreground=ColorOf("Accent");
                var fit=Label(m.GB==0?"—":new[]{"Easy","Fits","Tight","Too large"}[m.Fit],false,12);
                if(m.Fit>=2) fit.Foreground=Brushes.DarkOrange;
                else if(m.Fit==0) fit.Foreground=ColorOf("Accent");
                var unload=Icon("\uE708","Unload model",async()=>{ await SleepModel(m.name,true); Draw(); });
                unload.Visibility=up?Visibility.Visible:Visibility.Hidden;
                var g=Columns(name,Label(m.Params,false,12),Label(m.Quant,false,12),Label($"{m.GB*1.073741824:F1} GB",false,12),fit,state,unload);
                var border=new Border { Background=m.name==opt.Model?ColorOf("Selected"):Brushes.Transparent,
                    CornerRadius=new CornerRadius(7), Child=g, Cursor=Cursors.Hand, ToolTip=m.name, Focusable=true };
                async void Pick()
                {
                    if(reply!=null) return;
                    Choose(m.name,!retry); sheet.Close();
                    if(retry) await Retry();
                }
                border.MouseLeftButtonUp+=(_,e)=>{ if(!unload.IsMouseOver) Pick(); };
                border.KeyDown+=(_,e)=>{ if(e.Key==Key.Enter) Pick(); };
                border.MouseEnter+=(_,e)=>border.Background=ColorOf("Bubble");
                border.MouseLeave+=(_,e)=>border.Background=m.name==opt.Model?ColorOf("Selected"):Brushes.Transparent;
                list.Children.Add(border);
            }
            if(list.Children.Count==0)
            {
                list.Children.Add(Label(!online?"Ollama is offline.":models.Count==0?"No models installed.":"No matching models.",true));
                if(models.Count==0 || !online) list.Children.Add(Btn("Ollama setup",()=>{sheet.Close(); Settings();}));
            }
        }
        search.TextChanged+=(_,e)=>Draw();
        sheet.Loaded+=(_,e)=>search.Focus();
        var pulse=new DispatcherTimer { Interval=TimeSpan.FromSeconds(5) };
        pulse.Tick+=(_,e)=>Draw(); sheet.Closed+=(_,e)=>pulse.Stop(); pulse.Start();
        Draw(); sheet.ShowDialog(); draft.Focus();
    }
    void Settings()
    {
        var sheet=Sheet("Settings",710,610);
        var root=new DockPanel { Margin=new Thickness(20,12,20,16) };
        sheet.Content=root;
        var top=new StackPanel();
        top.Children.Add(Line(Label("Settings",false,21),Btn("Done",sheet.Close)));
        var tabs=Row(); tabs.Margin=new Thickness(0,10,0,14); top.Children.Add(tabs);
        DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
        var page=new StackPanel();
        var view=new ScrollViewer { Content=page, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        root.Children.Add(view);
        StackPanel Card(string title)
        {
            var body=new StackPanel(); var header=Label(title,false,15); header.FontWeight=FontWeights.SemiBold;
            header.Margin=new Thickness(0,0,0,9); body.Children.Add(header);
            page.Children.Add(new Border { CornerRadius=new CornerRadius(13), Background=ColorOf("Base"), Padding=new Thickness(15),
                Margin=new Thickness(0,0,6,14), Child=body });
            return body;
        }
        void Toggle(StackPanel p,string label,bool initial,Action<bool> set)
        {
            var cb=new CheckBox { Content=label, IsChecked=initial, Foreground=ColorOf("Ink"), Margin=new Thickness(0,7,0,7) };
            cb.Click+=(_,e)=>set(cb.IsChecked==true); p.Children.Add(cb);
        }
        void Server()
        {
            var storage=Card("Model storage");
            var change=Btn("Change folder…",async()=>{ await Configure(sheet); if(sheet.IsVisible) Tab(0); });
            change.IsEnabled=reply==null && pulling==null && installing==null && !scanning;
            storage.Children.Add(Line(Label(StorageLabel,true,13),change));
            var download=Btn("Download models…",()=>{ sheet.Close(); Downloads(); });
            download.IsEnabled=online;
            storage.Children.Add(download);
            var panel=Card("Server");
            var host=Field(Managed?"":opt.Host);
            host.ToolTip="Optional remote Ollama address. Leave empty for local storage.";
            var state=Label(online?"Connected  ·  "+models.Count+" models":"Ollama is offline",true,13);
            var connect=Btn("Connect",async()=>{
                string value=host.Text.Trim().TrimEnd('/');
                if(value=="") value="http://127.0.0.1:11434";
                if(!ValidHost(value)) { state.Text="Enter an HTTP or HTTPS server address."; return; }
                if(reply!=null || pulling!=null || scanning) { state.Text="Wait for the current request to finish."; return; }
                if(value!=opt.Host)
                {
                    if((turns.Count>0 || files.Count>0 || draft.Text!="") && MessageBox.Show(sheet,
                        "Changing servers clears this chat and draft. Continue?","Atlas",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
                    Reset(); StopServer(); warming?.Cancel(); revision++; opt.Host=value; opt.Model=""; models.Clear(); loaded.Clear(); online=false; Save();
                }
                if(Local && !Managed) await Configure(sheet);
                else { state.Text="Connecting…"; await Scan(true); }
                if(sheet.IsVisible) Tab(0);
            });
            panel.Children.Add(Label(Managed?"Atlas runs Ollama locally. Enter an address to switch to a remote server.":"Address",true,12));
            panel.Children.Add(Line(host,connect)); panel.Children.Add(state);
            panel.Children.Add(Label("A remote server receives your messages and attachments. Connect only to a server you trust.",true,12));
            if(Managed && !online && Available && Installed()==null) panel.Children.Add(Btn("Download Ollama",async()=>{
                sheet.Close(); await Install();
            }));
            var library=Card("Models");
            library.Children.Add(Label(StorageLabel,true,12));
            foreach(var m in models)
            {
                var info=Label(m.Display+"   "+m.Params+"   "+m.Quant+"    "+m.name,false,13);
                var control=Btn(loaded.Contains(m.name)?"Unload":"Load",async()=>{
                    if(loaded.Contains(m.name)) await SleepModel(m.name,true);
                    else { Choose(m.name,false); await (wakeTask=Wake(m.name,revision)); }
                    if(sheet.IsVisible) Tab(0);
                });
                control.IsEnabled=reply==null && warming==null && online;
                library.Children.Add(Line(info,control));
            }
            if(models.Count==0) library.Children.Add(Label(online?"No models installed.":"Connect to Ollama to load your models."));
        }
        int selected=opt.Style;
        void Generation()
        {
            var p=Card("Generation");
            var slider=new Slider { Minimum=0, Maximum=2, Value=opt.Temp<0?.7:opt.Temp, TickFrequency=.1, IsSnapToTickEnabled=true, Width=220 };
            var number=Label(slider.Value.ToString("F1"));
            var temp=Line(number,slider);
            slider.ValueChanged+=(_,e)=>{ opt.Temp=slider.Value; number.Text=opt.Temp.ToString("F1"); };
            void Visible(bool on) { temp.Visibility=on?Visibility.Visible:Visibility.Collapsed; }
            Toggle(p,"Custom temperature",opt.Temp>=0,on=>{ Visible(on); opt.Temp=on?slider.Value:-1; });
            Visible(opt.Temp>=0); p.Children.Add(temp);
            var ctx=new[]{0,2048,4096,8192,16384,32768};
            var limit=new[]{512,1024,2048,4096};
            p.Children.Add(Line(Label("Context window"),Choice(ctx.Select(n=>n==0?"Ollama default":$"{n:N0} tokens").ToArray(),Array.IndexOf(ctx,opt.Context),i=>opt.Context=ctx[i])));
            p.Children.Add(Line(Label("Response limit"),Choice(limit.Select(n=>$"{n:N0} tokens").ToArray(),Array.IndexOf(limit,opt.Limit),i=>opt.Limit=limit[i])));
            Toggle(p,"Quick replies",opt.Quick,on=>opt.Quick=on);
            p.Children.Add(Label("Thinking stops after 45 seconds with Quick replies, or 90 seconds otherwise. Replies stop after 5 minutes.",true,12));
            Toggle(p,"Show load time and token speed",opt.Stats,on=>opt.Stats=on);
            var mem=Card("Model memory");
            Toggle(mem,"Preload the selected model",opt.Preload,on=>opt.Preload=on);
            mem.Children.Add(Line(Label("Sleep after inactivity"),Sleep()));
            var styles=Card("Response styles");
            var preset=opt.Styles[selected];
            void RefreshStyles(int n)
            {
                selected=n; double offset=view.VerticalOffset; Tab(1); view.ScrollToVerticalOffset(offset);
            }
            styles.Children.Add(Line(Label("Edit style"),Choice(opt.Styles.Select(x=>x.Name).ToArray(),selected,RefreshStyles)));
            var name=Field(preset.Name);
            name.TextChanged+=(_,e)=>preset.Name=name.Text.Trim()==""?"Custom":name.Text.Trim();
            styles.Children.Add(name); styles.Children.Add(Label("System prompt",true,12));
            var prompt=Field(preset.Prompt,true); prompt.TextChanged+=(_,e)=>preset.Prompt=prompt.Text;
            styles.Children.Add(prompt);
            var remove=Btn("Remove style",()=>{
                var current=opt.Styles[opt.Style]; opt.Styles.RemoveAt(selected);
                opt.Style=Math.Max(0,opt.Styles.IndexOf(current)); RefreshStyles(0);
            });
            remove.IsEnabled=opt.Styles.Count>1;
            styles.Children.Add(Row(Btn("Add style",()=>{ opt.Styles.Add(new Preset()); RefreshStyles(opt.Styles.Count-1); }),remove));
            var instructions=Field(opt.Instructions,true); instructions.TextChanged+=(_,e)=>opt.Instructions=instructions.Text;
            Card("Instructions for all styles").Children.Add(instructions);
        }
        void Tab(int current)
        {
            tabs.Children.Clear(); page.Children.Clear(); view.ScrollToTop();
            var names=new[]{"Ollama","Generation","Workspace"};
            for(int i=0;i<names.Length;i++)
            {
                int index=i;
                var b=Btn(names[i],()=>Tab(index));
                b.Background=i==current?ColorOf("Selected"):Brushes.Transparent;
                b.Foreground=ColorOf(i==current?"Accent":"Muted"); tabs.Children.Add(b);
            }
            if(current==0) Server();
            else if(current==1) Generation();
            else
            {
                var names2=new[]{"Dark","Light","System"};
                Card("Appearance").Children.Add(Line(Label("Color scheme"),Choice(new[]{"Dark","Light","Follow Windows"},Array.IndexOf(names2,opt.Theme),
                    i=>{ opt.Theme=names2[i]; Theme(); sheet.Background=ColorOf("Sheet"); Tab(2); })));
            }
        }
        Tab(0); sheet.ShowDialog(); Save(); Theme(); Render(); Chips(); draft.Focus();
    }
}
