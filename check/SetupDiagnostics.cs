// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

internal static class SetupDiagnostics {
    // Keep the redirected stream independent of the Windows console code page.
    // The setup wizard decodes the UTF-8 bytes in memory.
    internal static string Encode(string value) {
        if(String.IsNullOrWhiteSpace(value) || Encoding.UTF8.GetByteCount(value)>65536) throw new InvalidDataException();
        return BitConverter.ToString(Encoding.UTF8.GetBytes(value)).Replace("-","");
    }
    internal static int Run(string code) {
        try {
            Language.Select(Language.Resolve(code));
            var task=Task.Run(()=>Probe.Run(false));
            if(!task.Wait(TimeSpan.FromSeconds(25))) return 19;
            var result=task.Result;
            var bytes=Encoding.ASCII.GetBytes(Encode(result.Report())+"\r\n");
            using(var output=Console.OpenStandardOutput()) {
                output.Write(bytes,0,bytes.Length);
                output.Flush();
            }
            return result.SetupExitCode;
        } catch {return 19;}
    }
    internal static void SelfTest(string dir) {
        var saved=Language.Current;
        try {
            foreach(var code in Language.Codes){
                Language.Select(code);
                Probe.SelfTest();
                foreach(bool compatible in new[]{true,false}) {
                    var sample=Probe.Example(compatible);
                    string text=sample.Report(),encoded=Encode(text);
                    if(compatible!=(sample.SetupExitCode==0) || encoded.Length!=2*Encoding.UTF8.GetByteCount(text) || text.Contains("DEMO_PRIVATE"))
                        throw new InvalidDataException("Setup diagnostics: "+code);
                    var bytes=new byte[encoded.Length/2];
                    for(int i=0;i<bytes.Length;i++) bytes[i]=Convert.ToByte(encoded.Substring(i*2,2),16);
                    if(Encoding.UTF8.GetString(bytes)!=text)
                        throw new InvalidDataException("Setup encoding: "+code);
                }
            }
            Language.Select("zh-CN");
            Check.SelfTest(dir);
            File.WriteAllText(Path.Combine(dir,"check-ok.txt"),"PASS embedded diagnostics and setup output for all 10 locales");
        }finally{Language.Select(saved);}
    }
}
