using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using J = System.Collections.Generic.Dictionary<string, object>;

partial class Atlas
{
    class ModelInfo
    {
        public string name, Params, Quant, Display;
        public double GB;
        public int Fit;
    }
    static readonly double Ram = new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / 1073741824d;
    readonly HttpClient http = new HttpClient(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false, UseCookies=false }) { Timeout=Timeout.InfiniteTimeSpan };
    readonly List<ModelInfo> models = new List<ModelInfo>();
    HashSet<string> loaded = new HashSet<string>();
    bool online, scanning, checkingPs, vision;
    int revision;
    CancellationTokenSource warming, pulling, reply;
    Task wakeTask=Task.CompletedTask;
    bool Ready => online && models.Any(m=>m.name==opt.Model);
    static bool ValidHost(string host) => Uri.TryCreate(host,UriKind.Absolute,out var u) &&
        (u.Scheme=="http" || u.Scheme=="https") && u.AbsolutePath=="/" && u.Query=="" && u.Fragment=="" && u.UserInfo=="";
    static string Get(J data,string key) => data!=null && data.TryGetValue(key,out var x) ? x?.ToString()??"" : "";
    static double Num(J data,string key) => data.TryGetValue(key,out var x)?Convert.ToDouble(x):0;
    static IEnumerable<J> Items(J data) => ((System.Collections.IEnumerable)data["models"]).Cast<J>();
    async Task<J> Api(string path,object body=null,int seconds=6,CancellationToken cancel=default,Action<J> receive=null)
    {
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        using(var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,opt.Host+"/api/"+path))
        {
            limit.CancelAfter(TimeSpan.FromSeconds(seconds));
            if(body!=null) request.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
            using(var result=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,limit.Token))
            using(var registration=limit.Token.Register(result.Dispose))
            using(var reader=new StreamReader(await result.Content.ReadAsStreamAsync()))
            {
                if(receive==null || !result.IsSuccessStatusCode)
                {
                    string raw=await reader.ReadToEndAsync();
                    if (!result.IsSuccessStatusCode) throw new IOException("Ollama "+(int)result.StatusCode+" · "+raw.Substring(0,Math.Min(raw.Length,600)));
                    var obj=json.Deserialize<J>(raw);
                    if(obj.ContainsKey("error")) throw new IOException(Get(obj,"error"));
                    return obj;
                }
                string line;
                while((line=await reader.ReadLineAsync())!=null)
                {
                    limit.Token.ThrowIfCancellationRequested();
                    if(line.Length==0) continue;
                    var item=json.Deserialize<J>(line);
                    if(item.ContainsKey("error")) throw new IOException(Get(item,"error"));
                    receive(item);
                    if(Get(item,"done")=="True" || Get(item,"status")=="success") return item;
                    if(path=="chat") limit.CancelAfter(TimeSpan.FromMinutes(1));
                }
                throw new IOException("Ollama ended the connection early.");
            }
        }
    }
    async Task Running()
    {
        if(checkingPs || !online) return;
        checkingPs=true;
        int id=revision;
        try
        {
            var list=Items(await Api("ps")).Select(m=>Get(m,"name")).ToList();
            if(id==revision) loaded=new HashSet<string>(list);
        }
        catch { }
        finally { checkingPs=false; }
    }
    static ModelInfo Parse(J row)
    {
        string name=Get(row,"name");
        var details=row.TryGetValue("details",out var d)?d as J:null;
        double gb=Num(row,"size")/1073741824d;
        double ratio=(gb*1.25+1.5)/(Ram*.7);
        string display=Regex.Replace(name.Split('/').Last().Split(':')[0],@"(?i)\b\d+(\.\d+)?b\b","").Replace('-',' ').Replace('_',' ');
        display=Regex.Replace(display,@"(?<=[a-z])(?=\d)|(?<=\d)(?=[a-z])"," ");
        display=Regex.Replace(display,@"\b\w+",m=>Regex.IsMatch(m.Value,"^(gpt|oss|lfm|glm|gguf)$")?m.Value.ToUpperInvariant():char.ToUpper(m.Value[0])+m.Value.Substring(1));
        return new ModelInfo { name=name, Display=display.Trim().Length>0?display.Trim():name, Params=Get(details,"parameter_size"),
            Quant=Get(details,"quantization_level"), GB=gb, Fit=ratio<=.65?0:ratio<=1?1:ratio<=1.2?2:3 };
    }
    async Task Scan(bool launch=false)
    {
        if(scanning) return;
        scanning=true; Update();
        var old=Ready?opt.Model:"";
        try
        {
            J data;
            try { data=await Api("tags"); }
            catch when(launch && !testing && opt.Host=="http://127.0.0.1:11434")
            {
                string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Ollama","ollama app.exe");
                if(!File.Exists(exe)) throw;
                Process.Start(new ProcessStartInfo(exe){UseShellExecute=false});
                await Task.Delay(2400);
                data=await Api("tags");
            }
            var found=Items(data).Where(r=>Get(r,"name")!="").Select(Parse).OrderBy(m=>m.Fit).ThenBy(m=>m.Display).ToList();
            online=true;
            models.Clear(); models.AddRange(found);
            if(!Ready && models.Count>0 && reply==null) opt.Model=models[0].name;
        }
        catch { online=false; }
        finally { scanning=false; Update(); }
        if(old!=opt.Model || launch || !Ready) Choose(opt.Model);
        await Running();
    }
    void Keep(J body)
    {
        if(opt.Sleep!="auto") body["keep_alive"]=opt.Sleep=="-1"?(object)(-1):opt.Sleep;
    }
    void Choose(string name,bool prepare=true)
    {
        warming?.Cancel(); warming=null; wakeTask=Task.CompletedTask;
        int id=++revision;
        opt.Model=name;
        var m=models.FirstOrDefault(x=>x.name==name);
        T("Model").Text=m?.Display??"Choose model"; B("Models").ToolTip=m?.name??"Choose a model";
        T("Params").Text=m?.Params??"";
        T("Vision").Text=""; vision=false;
        Update(); Save();
        if(!Ready || closed) return;
        capabilities=Inspect(name,id);
        if(prepare && opt.Preload && opt.Sleep!="0s" && !name.ToLowerInvariant().Contains("cloud") && !loaded.Contains(name))
            wakeTask=Wake(name,id);
    }
    Task capabilities=Task.CompletedTask;
    async Task Inspect(string name,int id)
    {
        try
        {
            var result=await Api("show",new {model=name});
            if(id!=revision) return;
            vision=result.TryGetValue("capabilities",out var a) && ((System.Collections.IEnumerable)a).Cast<object>().Contains("vision");
            T("Vision").Text=vision?"\uE7B3":"";
        }
        catch { }
    }
    async Task Wake(string name,int id)
    {
        using(var token=new CancellationTokenSource())
        {
            warming=token; Update();
            try
            {
                var body=new J { ["model"]=name, ["stream"]=false };
                Keep(body);
                if(opt.Context>0) body["options"]=new { num_ctx=opt.Context };
                await Api("generate",body,120,token.Token);
                if(id==revision) loaded.Add(name);
            }
            catch { if(id==revision) T("Model").ToolTip="Preload failed. Sending a message will retry."; }
            finally { if(id==revision) { warming=null; Update(); } }
        }
    }
    async Task SleepModel(string name,bool unload)
    {
        if(reply!=null) return;
        if(name==opt.Model) warming?.Cancel();
        var body=new J { ["model"]=name, ["stream"]=false };
        if(unload) body["keep_alive"]=0; else Keep(body);
        try { await Api("generate",body,60); await Running(); }
        catch(Exception ex) { MessageBox.Show(ex.Message,"Ollama"); }
    }
    async Task Pull(string name,Action<string> progress)
    {
        if(pulling!=null || string.IsNullOrWhiteSpace(name)) return;
        using(var token=new CancellationTokenSource())
        {
            pulling=token;
            progress("Starting download…");
            try
            {
                await Api("pull",new {model=name.Trim(),stream=true},7200,token.Token,row=>{
                    double total=Num(row,"total");
                    progress(Get(row,"status")+(total>0?"  "+(Num(row,"completed")/total).ToString("P0"):""));
                });
                progress("Download complete");
                await Scan();
            }
            catch(Exception ex) { progress(token.IsCancellationRequested?"Download stopped.":ex.Message); }
            finally { pulling=null; }
        }
    }
}
