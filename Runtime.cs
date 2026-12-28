using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

partial class Atlas
{
    const string RuntimeVersion="v0.40.26";
    static readonly bool Arm=string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),"ARM64",StringComparison.OrdinalIgnoreCase)
        || string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432"),"ARM64",StringComparison.OrdinalIgnoreCase);
    string RuntimeFolder => Path.Combine(Path.GetDirectoryName(config),"Ollama",RuntimeVersion+(Arm?"-arm64":"-amd64"));
    string RuntimePath => Path.Combine(RuntimeFolder,"ollama.exe");
    bool Local => opt.Host=="http://127.0.0.1:11434" || opt.Host=="http://localhost:11434";
    string Installed()
    {
        string[] paths={
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Ollama","ollama.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Ollama","ollama.exe"),
            RuntimePath
        };
        return paths.FirstOrDefault(File.Exists);
    }
    Process owned;
    CancellationTokenSource installing;
    string setupStatus="", serverError="";
    void StopServer()
    {
        var process=owned;
        owned=null; privateHost=null;
        if(process==null) return;
        try { if(!process.HasExited) process.Kill(); }
        catch(InvalidOperationException) { }
        catch(System.ComponentModel.Win32Exception) { }
        finally { process.Dispose(); }
    }
    async Task StartServer()
    {
        if(!Local || closed) return;
        string path=Installed();
        if(path==null) return;
        if(owned==null || owned.HasExited)
        {
            owned?.Dispose();
            var start=new ProcessStartInfo(path,"serve") {
                WorkingDirectory=Path.GetDirectoryName(path), UseShellExecute=false, CreateNoWindow=true
            };
            if(!Managed || !Available) return;
            string address="127.0.0.1:"+Port();
            privateHost="http://"+address;
            start.EnvironmentVariables["OLLAMA_HOST"]=address;
            start.EnvironmentVariables["OLLAMA_MODELS"]=opt.Folder;
            owned=Process.Start(start);
        }
        for(int i=0;i<60 && !closed;i++)
        {
            await Task.Delay(300);
            try { await Api("tags",null,2); return; }
            catch { if(owned==null || owned.HasExited) break; }
        }
    }

    async Task Install()
    {
        if(installing!=null) { installing.Cancel(); return; }
        if(online || !Managed || !Available || scanning || closed) return;
        if(Installed()!=null) { await Scan(true); return; }
        using(var source=new CancellationTokenSource())
        {
            installing=source;
            var token=source.Token;
            string temp=RuntimeFolder+"-"+Guid.NewGuid().ToString("N");
            var progress=new Progress<string>(s=>{ if(installing==source) { setupStatus=s; Update(); } });
            setupStatus="Downloading Ollama…"; Update();
            try
            {
                await DownloadRuntime(temp,progress,token);
                token.ThrowIfCancellationRequested();
                if(!Directory.Exists(RuntimeFolder)) Directory.Move(temp,RuntimeFolder);
                if(!File.Exists(RuntimePath)) throw new IOException("The runtime folder is incomplete.");
                setupStatus="Starting Ollama…"; Update();
                await Scan(true);
                setupStatus=online?"":"Could not start Ollama. Open Settings to reconnect.";
            }
            catch(Exception ex) { setupStatus=source.IsCancellationRequested?"Setup canceled.":"Setup failed. "+ex.Message; }
            finally
            {
                installing=null;
                try { if(Directory.Exists(temp)) Directory.Delete(temp,true); } catch(IOException) { } catch(UnauthorizedAccessException) { }
                Update();
            }
        }
    }

    static async Task DownloadRuntime(string folder,IProgress<string> progress,CancellationToken token)
    {
        string arch=Arm?"arm64":"amd64";
        string digest=Arm?"FE1FD4D173883F2F4CC2DEE2B33DF05412AFDC7CA4635690A3048AAA67687984":"29AF00634C3E9122D0C48BC4973B96B5A1FD62CE359B0A25043C36C522BFC891";
        string url=$"https://github.com/ollama/ollama/releases/download/{RuntimeVersion}/ollama-windows-{arch}.zip";
        Directory.CreateDirectory(folder);
        string zip=Path.Combine(folder,"runtime.zip");
        using(var client=new HttpClient { Timeout=TimeSpan.FromMinutes(30) })
        using(var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using(var cancel=token.Register(input.Dispose))
            using(var output=new FileStream(zip,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
            {
                var buf=new byte[131072];
                long size=response.Content.Headers.ContentLength??(Arm?467698014:1812044673);
                long count=0;
                int n,percent=-1;
                while((n=await input.ReadAsync(buf,0,buf.Length,token).ConfigureAwait(false))>0)
                {
                    await output.WriteAsync(buf,0,n,token).ConfigureAwait(false);
                    count+=n;
                    if(count>2100000000) throw new IOException("Unexpected runtime size.");
                    int next=(int)(count*100/size);
                    if(next!=percent) { percent=next; progress.Report($"Downloading Ollama… {percent}%"); }
                }
            }
        }
        progress.Report("Verifying Ollama…");
        using(var sha=SHA256.Create())
        using(var input=File.OpenRead(zip))
            if(BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=digest) throw new IOException("Ollama download did not pass verification.");
        token.ThrowIfCancellationRequested();
        progress.Report("Preparing Ollama…");
        using(var archive=new ZipArchive(File.OpenRead(zip),ZipArchiveMode.Read))
        {
            foreach(var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                string path=Path.GetFullPath(Path.Combine(folder,entry.FullName));
                if(!path.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new IOException("Invalid runtime path.");
                if(entry.Name=="") continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var data=entry.Open())
                using(var file=File.Open(path,FileMode.CreateNew,FileAccess.Write))
                    await data.CopyToAsync(file,131072,token).ConfigureAwait(false);
            }
        }
        File.Delete(zip);
        if(!File.Exists(Path.Combine(folder,"ollama.exe"))) throw new IOException("Ollama executable missing.");
    }
}
