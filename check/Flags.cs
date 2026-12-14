// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

internal static class Flags
{
    // Only run the system Windows PowerShell. No script file or policy override.
    public static string Policy()
    {
        try
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (String.IsNullOrWhiteSpace(system)) return "";
            var start = new ProcessStartInfo {
                FileName = Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe"),
                WorkingDirectory = system,
                Arguments = "-NoProfile -NonInteractive -NoLogo -Command \"Microsoft.PowerShell.Security\\Get-ExecutionPolicy; $ExecutionContext.SessionState.LanguageMode\"",
                UseShellExecute = false, CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            // Avoid inheriting an incompatible PowerShell 7 module search path.
            // Only the read-only child process receives this environment.
            start.EnvironmentVariables["PSModulePath"] = Path.Combine(system, @"WindowsPowerShell\v1.0\Modules");
            using (Process p = Process.Start(start))
            {
                if (p == null) return "";
                if (!p.WaitForExit(6000))
                {
                    try { p.Kill(); } catch { }
                    return "";
                }
                if (p.ExitCode != 0) return "";
                var match = Regex.Match(p.StandardOutput.ReadToEnd().Trim(),
                    @"\A(Restricted|AllSigned|RemoteSigned|Unrestricted|Bypass|Undefined|Default)\s+(FullLanguage|ConstrainedLanguage|RestrictedLanguage|NoLanguage)\z");
                if (match.Success) return match.Groups[1].Value + " · " + match.Groups[2].Value;
            }
        }
        catch { }
        return "";
    }

    private static bool Present(string path, bool directory)
    {
        FileAttributes attrs;
        try { attrs = File.GetAttributes(path); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        if ((attrs & FileAttributes.ReparsePoint) != 0 ||
            ((attrs & FileAttributes.Directory) != 0) != directory) throw new IOException();
        return true;
    }

    private static bool Proxy(ref bool partial)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (String.IsNullOrWhiteSpace(windows)) throw new IOException();
        string inf = Path.Combine(windows, "INF");
        if (!Present(inf, true)) throw new IOException();
        var timer = Stopwatch.StartNew();
        int count = 0;
        long bytesLeft = 64L * 1024 * 1024;
        foreach (string path in Directory.EnumerateFiles(inf, "oem*.inf", SearchOption.TopDirectoryOnly))
        {
            if (++count > 2048 || timer.ElapsedMilliseconds > 3000) { partial = true; break; }
            if (!Regex.IsMatch(Path.GetFileName(path), @"\Aoem[0-9]+\.inf\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
            try
            {
                if (!Present(path, false)) { partial = true; continue; }
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    long size = stream.Length;
                    if (size > 8 * 1024 * 1024 || size > bytesLeft) { partial = true; continue; }
                    bytesLeft -= size;
                    using (var reader = new StreamReader(stream, true))
                    {
                        string text = reader.ReadToEnd();
                        if (text.IndexOf("winawdl_regproxy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            text.IndexOf("42c93386-3172-4834-9a73-d5dbe38443f8", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
                }
            }
            catch { partial = true; }
        }
        return false;
    }

    // Keep invariant keys until the report is rendered, so locale changes cannot change the verdict.
    internal static string[] Components()
    {
        var found = new List<string>();
        bool partial = false;
        try
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (String.IsNullOrWhiteSpace(root) || !Present(root, true)) throw new IOException();
            try
            {
                string dir = Path.Combine(root, "FeiTou");
                if (Present(dir, true))
                {
                    if (Present(Path.Combine(dir, "FeiTou.install.json"), false)) found.Add("receipt");
                    else using (var entries = Directory.EnumerateFileSystemEntries(dir).GetEnumerator())
                        if (entries.MoveNext()) found.Add("files");
                }
            }
            catch { partial = true; }
            string other = Path.Combine(root, "nekodrop");
            if (Present(other, true) && Present(Path.Combine(other, "nekodrop.exe"), false)) found.Add("other");
        }
        catch { partial = true; }
        try
        {
            using (var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\NekoDropService", false))
                if (service != null) found.Add("service");
        }
        catch { partial = true; }
        int self;
        using(var process=Process.GetCurrentProcess()) self=process.Id;
        foreach (string name in new[] { "FeiTou", "nekodrop", "nekodrop-service-rs", "nekodrop-airdrop", "nekodrop-radio", "nekodrop-radio-mt", "nekodrop-radio-mtk", "nekodrop-radio-rtl", "nekodrop-radio-rtw89", "awdld" })
        {
            try
            {
                Process[] matches = Process.GetProcessesByName(name);
                bool running=false;
                foreach (Process process in matches) using (process) { if(process.Id!=self) running=true; }
                if (running) { found.Add("process"); break; }
            }
            catch { partial = true; }
        }
        try {
            bool skipped = false;
            if (Proxy(ref skipped)) found.Add("proxy");
            else partial |= skipped;
        }
        catch { partial = true; }
        if (partial) found.Add("partial");
        return found.ToArray();
    }

    // This value is for an in-memory comparison only. It must never enter a diagnostic report.
    internal static string InstalledInstance(Regex adapter)
    {
        try {
            var root=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if(String.IsNullOrEmpty(root)||!Present(root,true))return null;
            var dir=Path.Combine(root,"FeiTou");
            var path=Path.Combine(dir,"FeiTou.install.json");
            if(!Present(dir,true)||!Present(path,false)||new FileInfo(path).Length>16384)return null;
            var serializer=new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength=16384, RecursionLimit=8 };
            var record=serializer.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
            if(record==null||!record.TryGetValue("format",out var format)||
               !Object.Equals(format,"FeiTou-Auto-v2")&&!Object.Equals(format,"FeiTou-83D2-v1"))return null;
            if(record.TryGetValue("instance",out var value)&&value is string instance&&adapter.IsMatch(instance))return instance;
        }catch{}
        return null;
    }
}
