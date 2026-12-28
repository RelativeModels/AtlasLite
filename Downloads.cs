using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Atlas
{
    string progressText="", downloadTag="";
    void Downloads()
    {
        var sheet=Sheet("Download models",670,602);
        var root=new DockPanel { Margin=new Thickness(22,14,22,16) };
        sheet.Content=root;
        var top=new StackPanel();
        var title=Label("Download models",false,22);
        title.FontWeight=FontWeights.SemiBold;
        top.Children.Add(Line(title,Btn("Done",sheet.Close)));
        var location=Label("",true,13);
        var change=Btn("Change folder…",async()=>{ await Configure(sheet); });
        top.Children.Add(Line(location,change));
        var list=new StackPanel();
        var footer=new StackPanel();
        var tag=Field(downloadTag);
        var status=Label("",true,13);
        var progress=new ProgressBar { Height=4, Foreground=ColorOf("Accent"), Background=ColorOf("Bubble"), BorderThickness=new Thickness(0), Margin=new Thickness(0,5,0,5) };
        Button action=null; action=Btn("Download",async()=>{
            if(pulling!=null) { pulling.Cancel(); return; }
            var name=tag.Text.Trim();
            if(name.Length==0) { progressText="Enter a model name such as llama3.2:1b."; Refresh(); return; }
            if(!online || !Available) { progressText="Reconnect your model drive and Ollama first."; Refresh(); return; }
            downloadTag=name;
            var task=Pull(name,x=>progressText=x);
            Refresh();
            await task;
            if(progressText=="Download complete")
            {
                var model=models.FirstOrDefault(x=>x.name==name || x.name==name+":latest");
                if(model!=null && reply==null && opt.Model!=model.name) Choose(model.name);
                progressText="Downloaded "+name+".";
                if(model!=null && opt.Model==model.name) progressText+=" Ready to chat.";
            }
            Refresh();
        });
        action.Background=ColorOf("Accent"); action.Foreground=ColorOf("Sheet");
        void Refresh()
        {
            bool active=pulling!=null;
            location.Text=StorageLabel;
            if(Managed && Available)
            {
                try { location.Text+="   ·   "+Free(new DriveInfo(Path.GetPathRoot(opt.Folder))); } catch(IOException) { }
            }
            tag.IsEnabled=list.IsEnabled=!active;
            change.IsEnabled=!active && !scanning && reply==null && installing==null;
            action.IsEnabled=active || (online && Available);
            action.Content=active?"Stop":"Download";
            status.Text=installing!=null?setupStatus:!Available?"Reconnect the model drive or choose a new folder.":
                !online?"Ollama is offline. Reconnect from Settings.":progressText;
            progress.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            var percent=System.Text.RegularExpressions.Regex.Match(progressText,@"(\d+)\s*%");
            progress.IsIndeterminate=!percent.Success;
            if(percent.Success) progress.Value=int.Parse(percent.Groups[1].Value);
        }
        void Option(string model,string note)
        {
            var b=Btn("Select",()=>{ tag.Text=model; progressText=""; tag.Focus(); tag.CaretIndex=tag.Text.Length; });
            var label=new StackPanel(); label.Children.Add(Label(model,false,15)); label.Children.Add(Label(note,true,12));
            list.Children.Add(new Border { Child=Line(label,b), Background=ColorOf("Base"), Padding=new Thickness(13,5,8,5),
                CornerRadius=new CornerRadius(11), Margin=new Thickness(0,0,6,7) });
        }
        Option("llama3.2:1b","Everyday chat   ·   about 1.3 GB");
        Option("smollm2:135m","Very small model for basic tasks   ·   about 270 MB");
        Option("llama3.2:3b","Writing and summarizing   ·   about 2 GB");
        Option("gemma3:4b","Chat and image questions   ·   about 3.3 GB");
        Option("qwen3:8b","Reasoning and detailed answers   ·   about 5.2 GB");
        if(tag.Text=="") tag.Text="llama3.2:1b";
        footer.Children.Add(Label("Select a suggestion or enter any Ollama model tag",true,13));
        footer.Children.Add(Line(tag,action)); footer.Children.Add(progress); footer.Children.Add(status);
        footer.Margin=new Thickness(0,12,0,0);
        status.MaxHeight=50;
        DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
        DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content=list, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(400) };
        timer.Tick+=(_,e)=>Refresh(); sheet.Closed+=(_,e)=>timer.Stop();
        Refresh(); timer.Start(); sheet.ShowDialog();
    }
}
