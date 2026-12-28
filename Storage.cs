using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Atlas
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool GetVolumeNameForVolumeMountPoint(string root,StringBuilder name,int count);
    static string Volume(string path)
    {
        var id=new StringBuilder(100);
        return GetVolumeNameForVolumeMountPoint(Path.GetPathRoot(path),id,id.Capacity)?id.ToString():"";
    }
    static string Free(DriveInfo drive) => (drive.AvailableFreeSpace/1073741824d).ToString("N1")+" GB free";
    static List<DriveInfo> Drives() => DriveInfo.GetDrives()
        .Where(d=>(d.DriveType==DriveType.Fixed || d.DriveType==DriveType.Removable) && d.IsReady).ToList();
    bool Managed => Local && opt.Folder!="";
    bool Available => !Managed || (Directory.Exists(opt.Folder) && Volume(opt.Folder)==opt.DriveId && opt.DriveId!="");
    string StorageLabel => !Managed?"Ollama server manages model storage":!Available?"Model drive disconnected · "+opt.Folder:opt.Folder;
    string privateHost;
    string Endpoint
    {
        get
        {
            if(!Managed) return opt.Host;
            if(!Available) throw new IOException("Reconnect the selected model drive.");
            if(owned==null || owned.HasExited || privateHost==null) throw new IOException("Ollama is not running.");
            return privateHost;
        }
    }
    static int Port()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try { return ((IPEndPoint)listener.LocalEndpoint).Port; }
        finally { listener.Stop(); }
    }
    static string DefaultPath(DriveInfo drive)
    {
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string existing=Environment.GetEnvironmentVariable("OLLAMA_MODELS");
        bool Same(string path)=>!string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
            string.Equals(Path.GetPathRoot(path),drive.Name,StringComparison.OrdinalIgnoreCase);
        if(Same(existing) && Directory.Exists(existing)) return existing;
        if(Same(home)) return Path.Combine(home,".ollama","models");
        return Path.Combine(drive.Name,"Atlas Models");
    }
    static string ValidateFolder(string folder)
    {
        if(!Path.IsPathRooted(folder) || folder.StartsWith(@"\\") || folder.Length<3 || folder[2]!='\\')
            throw new IOException("Choose a folder on a local drive.");
        folder=Path.GetFullPath(folder);
        string id=Volume(folder);
        if(id=="" || !Drives().Any(d=>string.Equals(d.Name,Path.GetPathRoot(folder),StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Choose an available internal or removable drive.");
        if(folder==Path.GetPathRoot(folder)) throw new IOException("Select a folder inside the drive.");
        for(var dir=new DirectoryInfo(folder);dir!=null;dir=dir.Parent)
            if(dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Please choose a regular folder, outside of links or mounted folders.");
        Directory.CreateDirectory(folder);
        using(var probe=new FileStream(Path.Combine(folder,".atlas-"+Guid.NewGuid().ToString("N")),FileMode.CreateNew,
            FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose)) probe.WriteByte(1);
        return id;
    }
    void SelectFolder(string path)
    {
        string id=ValidateFolder(path);
        if(Managed && opt.Folder==path && opt.DriveId==id) return;
        if(!Local) Reset();
        warming?.Cancel(); revision++; StopServer();
        online=false; loaded.Clear(); models.Clear();
        opt.Folder=path; opt.DriveId=id; opt.Host="http://127.0.0.1:11434";
        setupStatus=""; serverError=""; Save();
    }
    bool Storage(Window owner)
    {
        var sheet=Sheet("Model storage",650,490); sheet.Owner=owner;
        var root=new StackPanel { Margin=new Thickness(25,18,25,12) };
        sheet.Content=root;
        var title=Label("Where should Atlas keep your models?",false,23);
        title.FontWeight=FontWeights.SemiBold; root.Children.Add(title);
        root.Children.Add(Label("Atlas and Ollama stay on this PC. Choose an internal or external drive for model files.",true,13));
        var options=new StackPanel();
        var path=Field(opt.Folder); path.IsReadOnly=true;
        var note=Label("",true,13);
        var selected=Label("Model folder",false,14);
        var list=new ScrollViewer { Content=options, Height=138, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        var folder=Btn("Choose folder…",()=>{
            using(var dialog=new System.Windows.Forms.FolderBrowserDialog { Description="Choose your Ollama models folder",SelectedPath=path.Text })
                if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK)
                {
                    path.Text=dialog.SelectedPath; Draw();
                }
        });
        var row=Line(path,folder);

        root.Children.Add(Line(Label("Available drives"),Btn("Refresh",()=>Draw())));
        root.Children.Add(list);
        selected.Margin=new Thickness(0,10,0,0); root.Children.Add(selected); root.Children.Add(row);
        root.Children.Add(Label("Choose an existing Ollama models folder to reuse it. Switching folders leaves previous files in place.",true,12));
        bool install=Installed()==null;
        string amount=Arm?"468 MB":"1.8 GB";
        note.Text=install?"Atlas will download and verify Ollama ("+amount+") on this PC.":"Atlas will start Ollama automatically.";
        if(!Available) note.Text="Reconnect the model drive or choose another folder.";
        note.Margin=new Thickness(0,12,0,8); root.Children.Add(note);
        var save=Btn(install?"Continue and download Ollama":"Continue",()=>{
            try
            {
                if(!Local && (turns.Count>0 || files.Count>0 || draft.Text!="") &&
                    MessageBox.Show(sheet,"Switching to local models clears this chat. Continue?","Atlas",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
                if(!Available && path.Text==opt.Folder && Volume(path.Text)!=opt.DriveId)
                    throw new IOException("The original drive is missing. Reconnect it or select another folder.");
                SelectFolder(path.Text);
                sheet.DialogResult=true;
            }
            catch(Exception ex) { note.Text=ex.Message; }
        });
        save.Name="Continue"; save.Background=ColorOf("Accent"); save.Foreground=ColorOf("Sheet"); save.FontWeight=FontWeights.SemiBold;
        root.Children.Add(Line(Label(""),Row(Btn("Cancel",sheet.Close),save)));
        void Draw()
        {
            double offset=list.VerticalOffset;
            options.Children.Clear();
            foreach(var drive in Drives())
            {
                try
                {
                    string target=DefaultPath(drive);
                    if(path.Text=="" && drive.Name==Path.GetPathRoot(config)) path.Text=target;
                    bool current=path.Text.StartsWith(drive.Name,StringComparison.OrdinalIgnoreCase) &&
                        (path.Text!=opt.Folder || Available);
                    string label=drive.VolumeLabel;
                    if(label=="") label=drive.DriveType==DriveType.Removable?"Removable drive":"Local disk";
                    var b=Btn("",()=>{path.Text=current?path.Text:target; Draw();});
                    var titleRow=Label((current?"✓    ":"      ")+label+"  ("+drive.Name.TrimEnd('\\')+")",false,14);
                    titleRow.TextWrapping=TextWrapping.NoWrap; titleRow.TextTrimming=TextTrimming.CharacterEllipsis;
                    var info=Line(titleRow,Label(Free(drive),true,13));
                    b.Content=info; b.Tag=drive.Name;
                    b.SizeChanged+=(_,e)=>info.Width=Math.Max(20,b.ActualWidth-30);
                    b.Background=ColorOf(current?"Selected":"Base");
                    b.Margin=new Thickness(0,2,6,2); b.Padding=new Thickness(10,6,10,6);
                    options.Children.Add(b);
                }
                catch(IOException) { } catch(UnauthorizedAccessException) { }
            }
            list.ScrollToVerticalOffset(offset);
        }
        Draw();
        return sheet.ShowDialog()==true;
    }
    async Task Configure(Window owner)
    {
        if(scanning || reply!=null || installing!=null || pulling!=null) return;
        if(!Storage(owner)) return;
        if(Installed()==null) await Install(); else await Scan(true);
    }
    void DriveCheck()
    {
        if(Managed && online && !Available)
        {
            reply?.Cancel(); pulling?.Cancel(); warming?.Cancel(); StopServer();
            models.Clear(); loaded.Clear(); online=false; Update();
        }
    }
}
