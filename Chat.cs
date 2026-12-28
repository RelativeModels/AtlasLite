using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using J = System.Collections.Generic.Dictionary<string,object>;

partial class Atlas
{
    class Turn
    {
        public bool User, Failed;
        public string Text="", Note="", Timing="";
        public List<Attachment> Files=new List<Attachment>();
    }
    readonly List<Turn> turns=new List<Turn>();
    readonly List<Attachment> files=new List<Attachment>();
    int edit=-1;
    readonly Stopwatch clock=new Stopwatch();
    TimeSpan last, first, thinkingAt;
    bool thinking;
    TextBlock pending;
    TextBox streamBox;
    void Reset()
    {
        reply?.Cancel();
        turns.Clear(); ClearDraft(); Render(); Bottom();
    }
    void ClearDraft()
    {
        edit=-1; draft.Clear(); files.Clear(); Chips(); draft.Focus();
    }
    void Edit(Turn turn)
    {
        if(reply!=null) return;
        edit=turns.IndexOf(turn); draft.Text=turn.Text;
        files.Clear(); files.AddRange(turn.Files); Chips();
        draft.Focus(); draft.CaretIndex=draft.Text.Length;
    }
    async Task Submit()
    {
        if(!Ready || reply!=null || (draft.Text.Trim()=="" && files.Count==0)) return;
        if(edit>=0) turns.RemoveRange(edit,turns.Count-edit);
        turns.Add(new Turn { User=true, Text=draft.Text.Trim()==""?"Describe the attached files.":draft.Text.Trim(), Files=files.ToList() });
        ClearDraft(); await Generate();
    }
    async Task Retry()
    {
        if(reply!=null || turns.Count<2 || !Ready) return;
        if(edit>=0) ClearDraft();
        turns.RemoveAt(turns.Count-1);
        await Generate();
    }
    J Request()
    {
        var list=new List<J>();
        var prompt=string.Join("\n",new[]{opt.Instructions,opt.Styles[opt.Style].Prompt}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        if(prompt!="") list.Add(new J { ["role"]="system", ["content"]=prompt });
        int budget=Math.Max(128,Math.Min(14000,(opt.Context==0?8192:opt.Context)*2/Math.Max(1,turns.Sum(x=>x.Files.Count))));
        string query=turns.Last(t=>t.User).Text;
        foreach(var turn in turns.Where(t=>t.Text!=""))
        {
            string content=turn.Text;
            foreach(var f in turn.Files.Where(a=>a.Text!=null)) content+="\n\n[File: "+f.Name+"]\n"+Excerpt(f.Text,query,budget);
            var item=new J { ["role"]=turn.User?"user":"assistant", ["content"]=content };
            var images=turn.Files.Where(x=>x.Image!=null).Select(x=>x.Image).ToArray();
            if(images.Length>0)
            {
                if(!vision) throw new Exception("This chat has images. Select a vision model and retry.");
                item["images"]=images;
            }
            list.Add(item);
        }
        var options=new J { ["num_predict"]=opt.Limit };
        if(opt.Context>0) options["num_ctx"]=opt.Context;
        if(opt.Temp>=0) options["temperature"]=opt.Temp;
        var body=new J { ["model"]=opt.Model, ["stream"]=true, ["options"]=options, ["messages"]=list };
        if(opt.Quick) body["think"]=opt.Model.ToLowerInvariant().Contains("gpt-oss")?(object)"low":false;
        Keep(body);
        return body;
    }
    void Waiting()
    {
        if(reply==null || turns.Count==0 || turns.Last().Text!="") return;
        if(thinking && (clock.Elapsed-thinkingAt).TotalSeconds>=(opt.Quick?45:90))
        { turns.Last().Note="Thinking time limit reached."; reply.Cancel(); }
        if(pending!=null) pending.Text=clock.Elapsed.ToString(@"m\:ss")+"    "+(warming!=null?"Waking model…":thinking?"Thinking…":"Waiting for first token…");
    }
    async Task Generate()
    {
        var answer=new Turn();
        turns.Add(answer);
        var token=reply=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        first=last=TimeSpan.Zero; thinking=false; clock.Restart();
        Render(); Bottom(); Waiting();
        string key=opt.Host+"/"+opt.Model;
        try
        {
            var ready=Task.WhenAll(wakeTask,capabilities);
            await Task.WhenAny(ready,Task.Delay(Timeout.Infinite,token.Token));
            token.Token.ThrowIfCancellationRequested();
            var result=await Api("chat",Request(),120,token.Token,row=>{
                if(!row.TryGetValue("message",out var obj)) return;
                var msg=obj as J;
                if(!thinking && Get(msg,"thinking")!="") { thinking=true; thinkingAt=clock.Elapsed; Waiting(); }
                var text=Get(msg,"content");
                if(text.Length==0) return;
                if(answer.Text=="") first=clock.Elapsed;
                answer.Text+=text;
                if((clock.Elapsed-last).TotalMilliseconds<60 && last!=TimeSpan.Zero) return;
                last=clock.Elapsed;
                pending.Visibility=Visibility.Collapsed;
                streamBox.Visibility=Visibility.Visible;
                streamBox.Text=answer.Text;
                if(follow) scroll.ScrollToEnd(); else Show("Jump",true);
            });
            if(answer.Text.Length==0) throw new Exception("No response. Try a different model.");
            double elapsed=Num(result,"eval_duration")/1e9;
            answer.Timing=$"Load {Num(result,"load_duration")/1e9:F1}s   ·   First token {first.TotalSeconds:F1}s   ·   Total {clock.Elapsed.TotalSeconds:F1}s";
            if(elapsed>0) answer.Timing+=$"   ·   {Num(result,"eval_count")/elapsed:F1} tokens/s";
            if(Get(result,"done_reason")=="length") answer.Note="Response limit reached.";
            opt.Evidence[key]="Replied successfully";
        }
        catch(Exception ex)
        {
            if(token.IsCancellationRequested)
            {
                if(answer.Note=="") answer.Note=clock.Elapsed.TotalMinutes>=5?"Reply timed out.":"Stopped";
            }
            else
            {
                answer.Note=ex is OperationCanceledException?"Ollama timed out. Try again.":ex.Message;
                answer.Failed=true;
                opt.Evidence[key]="Last reply failed";
            }
        }
        finally
        {
            clock.Stop(); reply=null; token.Dispose(); Save();
            if(!closed) { Render(); if(follow) Bottom(); else if(turns.Count>0) Show("Jump",true); draft.Focus(); }
        }
    }

    static void Copy(string text)
    {
        try { Clipboard.SetText(text); } catch { MessageBox.Show("Clipboard busy. Try again.","Atlas"); }
    }
    Button Icon(string glyph,string help,Action run)
    {
        var b=Btn(glyph,run);
        b.FontFamily=new FontFamily("Segoe MDL2 Assets");
        b.FontSize=14; b.ToolTip=help; b.Background=Brushes.Transparent;
        b.Foreground=ColorOf("Muted"); b.Padding=new Thickness(5);
        System.Windows.Automation.AutomationProperties.SetName(b,help);
        return b;
    }
    TextBox Plain(string text) => new TextBox { Text=text, Background=Brushes.Transparent, Foreground=ColorOf("Ink"),
        FontSize=opt.Size, IsReadOnly=true, BorderThickness=new Thickness(0), Padding=new Thickness(0), TextWrapping=TextWrapping.Wrap };
    void Render()
    {
        messages.Children.Clear(); Update();
        foreach(var t in turns)
        {
            var block=new StackPanel { Margin=new Thickness(0,0,0,23) };
            messages.Children.Add(block);
            if(t.User)
            {
                block.HorizontalAlignment=HorizontalAlignment.Right;
                block.Children.Add(new Border { Background=ColorOf("Bubble"), CornerRadius=new CornerRadius(18),
                    Padding=new Thickness(13), Child=Plain(t.Text) });
                foreach(var file in t.Files) block.Children.Add(Label(file.Name,true,12,HorizontalAlignment.Right));
                var editButton=Icon("\uE70F","Edit and replace subsequent replies",()=>Edit(t));
                editButton.HorizontalAlignment=HorizontalAlignment.Right; editButton.IsEnabled=reply==null;
                editButton.Margin=new Thickness(0,6,0,0);
                block.Children.Add(editButton); continue;
            }
            if(t==turns.Last() && reply!=null)
            {
                block.Children.Add(pending=Label("",true));
                block.Children.Add(streamBox=Plain(t.Text));
                if(t.Text=="") { streamBox.Visibility=Visibility.Collapsed; Waiting(); }
                else pending.Visibility=Visibility.Collapsed;
                continue;
            }
            if(t.Text.Length>0) Markdown(block,t.Text);
            if(t.Note!="") block.Children.Add(Label(t.Note,true));
            var row=Row(); row.Margin=new Thickness(0,6,0,0);
            block.Children.Add(row);
            if(t.Text!="") row.Children.Add(Icon("\uE8C8","Copy reply",()=>Copy(t.Text)));
            if(t==turns.Last())
            {
                if(t.Failed)
                {
                    row.Children.Add(Btn("Retry",async()=>await Retry()));
                    row.Children.Add(Btn("Refresh models",async()=>await Scan()));
                    row.Children.Add(Btn("Retry with…",()=>Picker(true)));
                }
                else row.Children.Add(Icon("\uE72C","Regenerate",async()=>await Retry()));
            }
            if(t.Timing!="")
            {
                var info=Label(t.Timing,true,12);
                if(opt.Stats) row.Children.Add(info);
                else block.Children.Add(new Expander { Header="Reply timing", Foreground=ColorOf("Muted"), FontSize=12, Content=info });
            }
        }
    }
}
