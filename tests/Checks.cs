using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Atlas
{
    static async Task Shot(Window target,string name)
    {
        await Task.Delay(300);
        target.UpdateLayout();
        var content=(FrameworkElement)VisualTreeHelper.GetChild(target,0);
        var bmp=new RenderTargetBitmap((int)content.ActualWidth,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(content);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using(var output=File.Create(name+".png")) png.Save(output);
    }
    async Task Check()
    {
        void Assert(bool ok,string why) { if(!ok) throw new Exception(why); }
        System.Collections.Generic.IEnumerable<Button> Buttons(DependencyObject root)
        {
            if(root is Button b) yield return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var child in Buttons(VisualTreeHelper.GetChild(root,i))) yield return child;
        }
        string live=Environment.GetEnvironmentVariable("ATLAS_TEST_MODEL");
        if(live=="smollm2:135m")
        {
            string second=Drives().First(d=>d.Name!=Path.GetPathRoot(config)).Name;
            Exception problem=null;
            _ = window.Dispatcher.BeginInvoke(new Action(async()=>{
                var dialog=window.OwnedWindows.Cast<Window>().First();
                try
                {
                    Buttons(dialog).First(b=>Equals(b.Tag,second)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Shot(dialog,"selected");
                    Buttons(dialog).First(b=>b.Name=="Continue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch(Exception ex) { problem=ex; }
                finally { if(dialog.IsVisible) dialog.Close(); }
            }),DispatcherPriority.ApplicationIdle);
            bool chosen=Storage(window);
            if(problem!=null) throw problem;
            Assert(chosen && Path.GetPathRoot(opt.Folder)==second,"Second drive selection failed");
            string path=opt.Folder;
            await Install();
            Assert(online && Managed,"Runtime setup: "+setupStatus+" "+serverError);
            _ = window.Dispatcher.BeginInvoke(new Action(async()=>{
                var dialog=window.OwnedWindows.Cast<Window>().First();
                await Shot(dialog,"library"); dialog.Close();
            }),DispatcherPriority.ApplicationIdle);
            Downloads();
            string progress="";
            await Pull(live,x=>progress=x);
            Assert(Ready && opt.Model==live,progress);
            draft.Text="In one sentence, what is a rainbow?";
            await Submit();
            Assert(turns.Count==2 && !turns[1].Failed && turns[1].Text.Length>0,turns.LastOrDefault()?.Note??"No reply");
            await Shot(window,"live");
            Assert(Directory.EnumerateFiles(Path.Combine(path,"blobs")).Any(),"Model saved outside selection");
            string saved=json.Serialize(opt);
            opt.DriveId="different-volume";
            DriveCheck();
            Assert(!online && !Available && owned==null,"Drive mismatch did not stop server");
            try { var endpoint=Endpoint; throw new Exception("Wrong volume allowed"); } catch(IOException) { }
            opt=json.Deserialize<Options>(saved);
            await Scan(true);
            Assert(Ready,"Restart did not reuse model folder: "+serverError);
            await wakeTask;
            StopServer();
            return;
        }
        await Scan();
        await Task.WhenAll(wakeTask,capabilities);
        Assert(Ready && vision && loaded.Contains(opt.Model),"Model scan or preload failed");
        Assert(json.Deserialize<Options>(json.Serialize(opt)).Styles.Count==4,"Settings");
        await Shot(window,"home");
        Exception failure=null;
        void Dialog(Action open,string name)
        {
            _ = window.Dispatcher.BeginInvoke(new Action(async()=>{
                var dialog=window.OwnedWindows.Cast<Window>().First();
                try
                {
                    await Shot(dialog,name);
                    if(name=="settings")
                    {
                        var tabs=(StackPanel)((StackPanel)((DockPanel)dialog.Content).Children[0]).Children[1];
                        for(int i=1;i<=2;i++)
                        {
                            ((Button)tabs.Children[i]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await Shot(dialog,"page"+i);
                        }
                    }
                }
                catch(Exception ex) { failure=ex; }
                finally { dialog.Close(); }
            }),DispatcherPriority.ApplicationIdle);
            open();
            if(failure!=null) throw failure;
        }
        Dialog(()=>Storage(window),"storage");
        Dialog(Downloads,"downloads");
        Dialog(()=>Picker(),"picker");
        Dialog(Settings,"settings");
        Assert(ReadFile("test.pdf").Text.Contains("Atlas"),"PDF");
        Assert(ReadFile("test.docx").Text=="Atlas","DOCX");
        Assert(ReadFile("test.xlsx").Text.Contains("Atlas"),"XLSX");
        files.Add(ReadFile("home.png")); files.Add(ReadFile("test.pdf")); Chips();
        opt.Style=2; draft.Text="Hello"; await Submit();
        Assert(turns.Count==2 && turns[1].Text.StartsWith("## Hello"),"Reply failed "+turns.LastOrDefault()?.Note);
        await Shot(window,"chat");
        await Retry();
        Assert(turns.Count==2 && !turns[1].Failed,"Retry");
        draft.Text="Next"; await Submit();
        Assert(turns.Count==4 && !turns[3].Failed,"History");
        Edit(turns[0]); draft.Text="Edited"; await Submit();
        Assert(turns.Count==2 && !turns[1].Failed && turns[0].Text=="Edited","Edit");
        opt.Theme="Light"; Resize(18);
        await Shot(window,"light");
        Reset();
        Assert(messages.Children.Count==0 && draft.Text=="" && files.Count==0 && turns.Count==0,"Reset");
    }
}
