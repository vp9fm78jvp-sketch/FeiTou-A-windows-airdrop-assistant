// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using Map = System.Collections.Generic.Dictionary<string,object>;

internal static class Wire {
#if COMPANION
    // Never use a service or engine placed next to the downloaded UI.
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"FeiTou");
    public static bool RuntimeAvailable(){
        if(!Path.IsPathRooted(Root)||!File.Exists(Path.Combine(Root,"nekodrop-service-rs.exe")))return false;
        try{
            using(var file=File.OpenRead(Path.Combine(Root,"nekodrop-airdrop.exe")))
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==
                    "DD69428B6575981DF677FA165030818A4304A28CAA95F695FD83CC570FB3740F";
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
#else
    public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
#endif
    public static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    public static string Get(this Map d,string k,string def="") => d!=null && d.TryGetValue(k,out object v) && v!=null ? v.ToString():def;
    public static bool Yes(this Map d,string k)=>d.Get(k)=="True";
    public static long Num(this Map d,string k)=>long.TryParse(d.Get(k),out long v)?v:0;
    public static object[] List(this Map d,string k)=>d.TryGetValue(k,out object v)? v as object[] ?? new object[0]:new object[0];
    public static Map Parse(string data)=>new JavaScriptSerializer{MaxJsonLength=24*1024*1024}.DeserializeObject(data) as Map;
    public static void Write(Stream stream,object cmd){
        var bytes=Utf8.GetBytes(new JavaScriptSerializer().Serialize(cmd)+"\n");
        lock(stream){stream.Write(bytes,0,bytes.Length);stream.Flush();}
    }
    public static string Arg(string s) {
        if(s.Contains("\"") || s.EndsWith("\\") || s.Contains("\n"))throw new ArgumentException(Language.L("badArg"));
        return "\""+s+"\"";
    }
}
internal sealed class Air: IDisposable {
    readonly Process p;
    readonly Stream input;
    int closing;
    public Air(string device,string folder,string keys,Action<Map> evt,Action<string> diag,Action exit,int port=0,int targetPort=0) {
        Directory.CreateDirectory(folder); Directory.CreateDirectory(keys);
        string idFile=Path.Combine(keys,"service-id");
        string identity=File.Exists(idFile)?File.ReadAllText(idFile).Trim():"";
        if(!System.Text.RegularExpressions.Regex.IsMatch(identity,"^[a-f0-9]{12}$")){
            identity=Guid.NewGuid().ToString("N").Substring(0,12);
            File.WriteAllText(idFile,identity,Wire.Utf8);
        }
        string args="--name "+Wire.Arg(device)+" --outdir "+Wire.Arg(folder)+" --keys "+Wire.Arg(keys);
        args+=port==0?" --iface awdl0":" --loopback --port "+port+(targetPort>0?" --peer [::1]:"+targetPort:"");
        var si=new ProcessStartInfo(Path.Combine(Wire.Root,"nekodrop-airdrop.exe"),args){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=keys,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Wire.Utf8,StandardErrorEncoding=Wire.Utf8};
        var env=si.EnvironmentVariables;
        env.Remove("NEKODROP_IDENTITY");env["NEKODROP_SERVICE_ID"]=identity;
        env["NEKODROP_MEDIA_MODE"]="original";env["NEKODROP_PRESERVE_TIMESTAMPS"]="1";
        // The panel requests active discovery as soon as the engine is ready.
        // Acquiring a second, passive beacon first can stall receiver startup.
        env["NEKODROP_BLE_STANDBY"]="0";
        env["RUST_LOG"]="info";
        p=new Process{StartInfo=si,EnableRaisingEvents=true};
        p.OutputDataReceived+=(s,e)=>{
            if(e.Data==null || closing!=0)return;
            try{var m=Wire.Parse(e.Data);if(m!=null)evt(m);}catch(Exception ex){diag("decode "+ex.GetType().Name);}
        };
        p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null && closing==0)diag(e.Data);};
        p.Exited+=(s,e)=>{if(closing==0)exit();};
        try{p.Start();input=p.StandardInput.BaseStream;p.BeginOutputReadLine();p.BeginErrorReadLine();}
        catch{Dispose();throw;}
    }
    public void Send(object cmd){Wire.Write(input,cmd);}
    public void Dispose(){Close(1700);}
    internal void Close(int waitMs){
        if(Interlocked.Exchange(ref closing,1)!=0)return;
        try{Send(new {@do="quit"});}catch{}
        try{if(!p.WaitForExit(waitMs)){p.Kill();p.WaitForExit(750);}}catch{}
        p.Dispose();
    }
}
internal sealed class Control:IDisposable{
    readonly NamedPipeClientStream pipe=new NamedPipeClientStream(".","FeiTou-AX203-v1",PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    volatile bool closed;
    void VerifyServer(){
        if(GetNamedPipeServerProcessId(pipe.SafePipeHandle,out uint pid)){
            using(var query=new ManagementObjectSearcher("SELECT ProcessId,PathName FROM Win32_Service WHERE Name='NekoDropService'"))
            using(var rows=query.Get())foreach(ManagementObject m in rows){
                string path=(m["PathName"] as string??"").Trim();
                string expected=Path.Combine(Wire.Root,"nekodrop-service-rs.exe");
                if(Convert.ToUInt32(m["ProcessId"])==pid &&
                    (path.Equals(expected,StringComparison.OrdinalIgnoreCase)||path.Equals(Wire.Arg(expected),StringComparison.OrdinalIgnoreCase)
                    ||path.StartsWith(Wire.Arg(expected)+" ",StringComparison.OrdinalIgnoreCase)))return;
            }
        }
        throw new InvalidOperationException(Language.L("wrongService"));
    }
    public void Connect(Action<Map> update,Action<Phrase> failed){
        new Thread(()=>{
            try{
                pipe.Connect(5000); VerifyServer();
                using(var lines=new StreamReader(pipe,Wire.Utf8,false,8192,true)){
                    Send(new {@do="status"});
                    while(!closed){
                        string line=lines.ReadLine();
                        if(line==null)break;
                        Map m=Wire.Parse(line);if(m!=null && m.Get("event")=="state")update(m);
                    }
                    if(!closed)failed(Language.T("serviceLost"));
                }
            }catch(InvalidOperationException){if(!closed)failed(Language.T("wrongService"));}
            catch(Exception){if(!closed)failed(Language.T("noService"));}
        }){IsBackground=true,Name="FeiTou-control"}.Start();
    }
    public void Send(object cmd){Wire.Write(pipe,cmd);}
    public void Dispose(){closed=true;pipe.Dispose();}
}
