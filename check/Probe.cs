// SPDX-License-Identifier: GPL-2.0-only
using System;
using static ProbeStrings;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// The compiler embeds the PCI allowlist, subsystem rules and provider expressions from Setup.
internal sealed class Profiles {
    internal readonly Regex Adapter, Oem;
    internal readonly Dictionary<string,string[]> Items=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    internal Profiles() {
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("radios.txt"))) {
            Adapter=new Regex(reader.ReadLine(),RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            Oem=new Regex(reader.ReadLine(),RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            string line;
            while((line=reader.ReadLine())!=null){
                var fields=line.Split('\t');
                if(fields.Length!=3 || !fields[0].StartsWith(@"PCI\VEN_") || fields[2].Length==0)throw new InvalidDataException();
                Items.Add(fields[0],fields);
            }
        }
        if(Items.Count!=35)throw new InvalidDataException();
    }
}
internal sealed class Radio {
    internal string Name, Hardware, Provider, Version, ProviderPattern, PnpStatus;
    internal bool Candidate, Exact, Net, Oem, HasInf;
    internal int Status=-1;
    internal bool DriverKnown { get { return !String.IsNullOrWhiteSpace(PnpStatus)&&HasInf&&!String.IsNullOrWhiteSpace(Provider); } }
    internal bool Ready { get { return Exact && Net && DriverKnown && PnpStatus.Equals("OK",StringComparison.OrdinalIgnoreCase)
        && Oem && Regex.IsMatch(Provider,ProviderPattern,RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); } }
    internal string Display {
        get {
            string state=Status>0?P("code")+" "+Status:String.IsNullOrEmpty(PnpStatus)?P("unknown"):PnpStatus;
            string driver=String.IsNullOrEmpty(Provider+Version)?P("driverUnknown"):(Provider+" "+Version).Trim();
            return (String.IsNullOrEmpty(Name)?P("radio"):Name) + "  ·  " + state + "\n" + Hardware + "\n" + driver + (HasInf && !Oem?"  ·  "+P("notOem"):"");
        }
    }
}
internal sealed class Probe {
    internal string Vendor="", Model="", Arch="";
    internal int Build;
    internal bool DevicesRead;
    bool installed;
    bool? sameDevice;
    string policy="";
    string[] components={"partial"};
    internal string Policy {get{return String.IsNullOrEmpty(policy)?P("unknown"):policy;}}
    internal string Conflicts {get{return components.Length==0?P("none"):String.Join(" · ",components.Select(P));}}
    internal readonly List<Radio> Cards=new List<Radio>();
    internal int CandidateCount { get {return Cards.Count(x=>x.Candidate);} }
    internal bool AdapterReady { get {return DevicesRead && CandidateCount==1 && Cards.Any(x=>x.Ready) && (!installed||sameDevice==true);} }
    internal string AdapterResult {
        get {
            if(!DevicesRead)return P("readError");
            if(CandidateCount==0)return P("noCard");
            if(CandidateCount>1)return P("many");
            if(installed && sameDevice==false)return P("changed");
            var target=Cards.Single(x=>x.Candidate);
            if(!target.Exact)return P("subsystem");
            if(!target.Net||target.Status>0)return P("driver");
            if(!target.DriverKnown)return P("driverUnknown");
            return target.Ready?P("match"):P("driver");
        }
    }
    internal string Computer { get {return String.IsNullOrEmpty(Vendor+Model)?P("unknown"):(Vendor+" "+Model).Trim();} }
    internal string OS { get { return (Build==0 ? P("unknown") : "Windows "+(Build>=22000?"11":"")+"  ·  "+Build) + "  ·  "+(Arch.Length==0?P("unknown"):Arch); } }
    internal int SetupExitCode {get; private set;}
    string verdict="unknown",hint="incomplete";
    internal string Reason {get{return P(verdict);}}
    internal string Advice {get{return P(hint);}}
    internal bool Clear {get{return verdict=="pass";}}
    void Result(int code,string reason,string advice){
        SetupExitCode=code; verdict=reason; hint=advice;
    }
    internal void Evaluate() {
        if((Build>0&&Build<22000)||(Arch.Length>0&&Arch!="AMD64")){Result(15,"os","needWindows");return;}
        if(!DevicesRead){Result(17,"readError","incomplete");return;}
        if(CandidateCount==0){Result(11,"noCard","pciOnly");return;}
        if(CandidateCount>1){Result(12,"many","ambiguous");return;}
        var target=Cards.Single(x=>x.Candidate);
        if(installed&&sameDevice==false){Result(13,"changed","original");return;}
        if(!target.Exact){Result(13,"subsystem","pciOnly");return;}
        if(!target.Net||target.Status>0||(target.DriverKnown&&!target.Ready)){
            Result(14,"driver","driverHelp");return;
        }
        if(components.Any(item=>item!="partial"&&(!installed||item=="other"))){
            Result(16,"componentsFound","review");return;
        }
        if(Regex.IsMatch(policy,@"^(Restricted|AllSigned)\b|ConstrainedLanguage|NoLanguage|RestrictedLanguage",RegexOptions.IgnoreCase)){
            Result(18,"restricted","policyHelp");return;
        }
        if(!target.DriverKnown||Build==0||Arch.Length==0||policy.Length==0||components.Contains("partial")||
           (installed&&(!sameDevice.HasValue||!components.Contains("service")||!components.Contains("proxy")))){
            // Unknown driver metadata is not a reason to prevent a second PnP check by Setup.
            Result(0,"partial","incomplete");return;
        }
        Result(0,"pass","scope");
    }
    internal string Radios {
        get {
            if(!DevicesRead) return P("readError");
            if(Cards.Count==0) return P("none");
            return String.Join("\n\n", Cards.Select(x=>x.Display));
        }
    }
    internal string Report() {
        var lines=new List<string> {
            Reason,Advice,"", Language.L("app")+" 1.3.1  ·  "+P("title"),
            P("machine")+"    "+Computer, P("system")+"    "+OS, P("radio"), Radios,
            P("candidateCount")+"    "+(DevicesRead?CandidateCount.ToString():P("unknown")),
            P("selection")+"    "+AdapterResult
        };
        if(installed)lines.Add(P("installedCard")+"    "+P(!sameDevice.HasValue?"unknown":sameDevice.Value?"same":"changed"));
        lines.Add("Windows PowerShell    "+Policy);
        lines.Add(P("existing")+"    "+Conflicts);
        if(verdict!="pass")lines.Add("\n"+P("scope"));
        return String.Join("\n",lines).Replace("\n","\r\n");
    }
    static string Field(ManagementObject row,string field,int limit=90) {
        string value = Convert.ToString(row[field]);
        value=Regex.Replace(value,@"[\p{Cc}\p{Cf}\s]+"," ").Trim();
        return value.Length>limit?value.Substring(0,limit):value;
    }
    static void Query(string query,Action<ManagementObject> visit,string scope=@"root\cimv2") {
        var options=new EnumerationOptions { ReturnImmediately=true, Rewindable=false, Timeout=TimeSpan.FromSeconds(7) };
        using(var search=new ManagementObjectSearcher(scope,query,options))
        using(var results=search.Get()) foreach(ManagementObject row in results) using(row) visit(row);
    }
    internal void Machine() {
        try { Arch=(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "").ToUpperInvariant();
              if(!Regex.IsMatch(Arch,@"^(AMD64|X86|ARM64|ARM|IA64)$")) Arch=""; } catch {Arch="";}
        try { int.TryParse(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber","")),out Build); } catch {}
        try {Query("SELECT Manufacturer,Model FROM Win32_ComputerSystem",row=>{ Vendor=Field(row,"Manufacturer",48); Model=Field(row,"Model",64); });} catch{}
    }
    internal static Radio Describe(string id,string name,string pnpClass,int status,string pnpStatus,Profiles ids,bool nativeWifi=false) {
        var match=Regex.Match(id,@"^(PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|USB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4})(?:&|\\)",RegexOptions.IgnoreCase);
        bool net=String.Equals(pnpClass,"Net",StringComparison.OrdinalIgnoreCase);
        bool wifi=nativeWifi||Regex.IsMatch(name,@"wireless|wi[- ]?fi|802\.11|无线|WLAN|Dual Band|network controller|网络控制器|Killer.*AX|MediaTek.*MT79|FastConnect|Qualcomm.*QCA",RegexOptions.IgnoreCase);
        if(name.IndexOf('\\')>=0)name="";
        if(!match.Success) {
            if(!wifi||!net||!Regex.IsMatch(id,@"^(?:SD|ACPI|PCI|USB)\\",RegexOptions.IgnoreCase))return null;
            return new Radio{Name=name,Hardware=id.Split('\\')[0],Net=net,Status=status,PnpStatus=pnpStatus};
        }
        var prefix=match.Groups[1].Value.ToUpperInvariant();
        string[] rule;
        bool candidate=ids.Items.TryGetValue(prefix,out rule);
        if(!candidate && !(wifi && (net || status!=0 || pnpClass=="")) && !(net && prefix.StartsWith("USB") && !Regex.IsMatch(name,@"Ethernet|GbE|LAN Adapter.*Ethernet|以太网|RNDIS|Bluetooth", RegexOptions.IgnoreCase))) return null;
        // Retain the generic hardware model and revision only. Never export the instance suffix.
        string hardware=prefix;
        foreach(Match tag in Regex.Matches(id.Split('\\')[1],@"&(?:SUBSYS_[0-9A-F]{8}|REV_[0-9A-F]{2,4})(?=&|$)",RegexOptions.IgnoreCase)) hardware+=tag.Value.ToUpperInvariant();
        var full=ids.Adapter.Match(id);
        return new Radio {Name=name, Hardware=hardware, Candidate=candidate,
            Exact=candidate&&full.Success&&(rule[1]=="*"||rule[1].Equals(full.Groups[3].Value,StringComparison.OrdinalIgnoreCase)),
            ProviderPattern=candidate?rule[2]:null,Net=net,Status=status,PnpStatus=pnpStatus};
    }
    internal void Devices() {
        var lookup=new Dictionary<string,Radio>(StringComparer.OrdinalIgnoreCase);
        Profiles ids;
        try {ids=new Profiles();}catch{return;}
        // Include unsupported wireless devices even if the label lacks a Wi-Fi keyword.
        // This supplemental lookup must not change the installer's PCI matching decision.
        var nativeWifi=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try {
            Query("SELECT PnPDeviceID FROM MSFT_NetAdapter WHERE HardwareInterface=True AND (NdisPhysicalMedium=9 OR NdisPhysicalMedium=1 OR InterfaceType=71)",
                row=>nativeWifi.Add(Convert.ToString(row["PnPDeviceID"])),@"root\StandardCimv2");
        } catch {}
        try {
            Query("SELECT DeviceID,Name,PNPClass,Status,ConfigManagerErrorCode,Present FROM Win32_PnPEntity WHERE DeviceID LIKE 'PCI%' OR DeviceID LIKE 'USB%' OR PNPClass='Net'",row=>{
                int code;
                if(!int.TryParse(Field(row,"ConfigManagerErrorCode"),out code)) code=-1;
                if(Object.Equals(row["Present"],false) || code==45) return;
                string id=Convert.ToString(row["DeviceID"]);
                Radio radio=Describe(id,Field(row,"Name"),Field(row,"PNPClass"),code,Field(row,"Status",24),ids,nativeWifi.Contains(id));
                if (radio!=null) lookup[id]=radio;
            });
            DevicesRead=true;
        } catch {return;}
        if(installed){
            string device=Flags.InstalledInstance(ids.Adapter);
            if(device!=null)sameDevice=lookup.ContainsKey(device);
        }
        if(lookup.Count>0) {
            try {
                Query("SELECT DeviceID,DriverProviderName,DriverVersion,InfName FROM Win32_PnPSignedDriver WHERE DeviceClass='NET' OR DeviceClass='WinAWDL'",row=>{
                    Radio radio;
                    if(!lookup.TryGetValue(Convert.ToString(row["DeviceID"]),out radio))return;
                    radio.Provider=Field(row,"DriverProviderName",48);
                    radio.Version=Field(row,"DriverVersion",32);
                    string inf=Convert.ToString(row["InfName"]);
                    radio.HasInf=inf.Length>0;
                    radio.Oem=ids.Oem.IsMatch(inf);
                });
            } catch {}
        }
        Cards.AddRange(lookup.Values.OrderByDescending(x=>x.Exact).ThenByDescending(x=>x.Candidate));
    }
    internal static Probe Run(bool installed=false) {
        Probe m=new Probe{installed=installed};
        var t1=System.Threading.Tasks.Task.Run(()=>m.Machine());
        var t2=System.Threading.Tasks.Task.Run(()=>m.Devices());
        var t3=System.Threading.Tasks.Task.Run(()=>{try {m.policy=Flags.Policy();}catch{}});
        var t4=System.Threading.Tasks.Task.Run(()=>{try {m.components=Flags.Components();}catch{}});
        System.Threading.Tasks.Task.WaitAll(t1,t2,t3,t4);
        m.Evaluate();
        return m;
    }
    internal static Probe Example(bool matched) {
        var m=new Probe {Vendor="PC", Model="Demo", Arch="AMD64", Build=26100,
            policy="RemoteSigned · FullLanguage",components=new string[0],DevicesRead=true};
        var radio=Describe(matched?@"PCI\VEN_10EC&DEV_C852&SUBSYS_123410EC&REV_01\DEMO_PRIVATE":@"PCI\VEN_17CB&DEV_1103&SUBSYS_123417CB&REV_01\DEMO_PRIVATE",matched?"Realtek 8852CE WiFi 6E PCI-E NIC":"Qualcomm Wi-Fi 6E","Net",0,"OK",new Profiles());
        radio.Oem=radio.HasInf=true; radio.Provider=matched?"Realtek":"Qualcomm";radio.Version="1.0.0";
        m.Cards.Add(radio);
        m.Evaluate();
        return m;
    }
    internal static void SelfTest() {
        var m=Example(true); var ids=new Profiles();
        if (!m.Clear || m.Report().Contains("DEMO_PRIVATE") || Example(false).Clear || !Example(false).Report().Contains("17CB")) throw new Exception("Model test");
        m.Vendor="";m.Model="";m.Evaluate();if(!m.Clear)throw new Exception("Brand independence");
        m=Example(true);m.Cards.Add(Example(true).Cards[0]);m.Evaluate();if(m.Clear||m.CandidateCount!=2)throw new Exception("Dual radio");
        m=Example(true);m.Cards.Add(Example(false).Cards[0]);m.Evaluate();if(!m.Clear||m.CandidateCount!=1)throw new Exception("Unrelated adapter");
        m=Example(true);m.policy="Restricted · FullLanguage";m.Evaluate();if(m.SetupExitCode!=18)throw new Exception("Policy");
        m=Example(true);m.policy="Unrestricted · FullLanguage";m.Evaluate();if(!m.Clear)throw new Exception("Unrestricted");
        m=Example(true);m.components=new[]{"receipt","service","process","proxy"};m.Evaluate();if(m.SetupExitCode!=16)throw new Exception("Conflicts");
        m.installed=true;m.sameDevice=true;m.Evaluate();if(!m.Clear)throw new Exception("Installed components");
        m.sameDevice=false;m.Evaluate();if(m.SetupExitCode!=13||m.Clear)throw new Exception("Changed adapter");
        m=Example(true);m.Cards[0].Oem=false;m.Evaluate();if(m.SetupExitCode!=14)throw new Exception("Driver");
        m=Example(true);m.Cards[0].Provider=null;m.Evaluate();if(m.SetupExitCode!=0||m.Clear)throw new Exception("Allow PnP confirmation");
        m=Example(true);m.DevicesRead=false;m.Evaluate();if(m.SetupExitCode!=17)throw new Exception("Unknown");
        m=Example(true);m.Arch="ARM64";m.Evaluate();if(m.SetupExitCode!=15)throw new Exception("Architecture");
        m=Example(false);if(m.SetupExitCode!=11)throw new Exception("No card");
        m=Example(true);m.Cards.Add(Example(true).Cards[0]);m.Evaluate();if(m.SetupExitCode!=12)throw new Exception("Multiple cards");
        ProbeStrings.Verify();
        string saved=Language.Current;
        try {
            foreach(var locale in Language.Codes){
                Language.Select(locale);
                if(!m.Report().StartsWith(m.Reason+"\r\n",StringComparison.Ordinal)||m.Report().Contains("DEMO_PRIVATE")||m.SetupExitCode!=12)
                    throw new Exception("Localized diagnostic report "+locale);
            }
        }finally{Language.Select(saved);}
        Radio Card(string id) => Describe(id,"Wi-Fi","Net",0,"OK",ids);
        foreach(string prefix in ids.Items.Keys){
            var c=Card(prefix+@"&SUBSYS_00948086&REV_01\DEMO_PRIVATE");
            c.HasInf=true;c.Oem=ids.Oem.IsMatch("OEM24.INF");
            c.Provider=prefix.Contains("8086")?"Intel Corporation":prefix.Contains("10EC")?"Realtek":"MediaTek";
            if(!c.Candidate || !c.Ready || c.Display.Contains("DEMO_PRIVATE"))throw new Exception("Adapter "+prefix);
            c.Provider="Unknown";if(c.Ready)throw new Exception("Unknown driver");
            if(prefix.Contains("8086")){c.Provider="Rivet Networks";if(!c.Ready)throw new Exception("Killer driver");}
            if(prefix.Contains("10EC")){c.Provider="Microsoft";if(c.Ready!=prefix.EndsWith("C822"))throw new Exception("Microsoft driver");}
            if(prefix.Contains("14C3")){c.Provider="AMD";if(c.Ready==Regex.IsMatch(prefix,"7902|7925|7927|6639"))throw new Exception("AMD driver");}
        }
        if(Card(@"PCI\VEN_8086&DEV_E440&SUBSYS_02748086&REV_21\TEST").Exact)throw new Exception("E440 subsystem");
        if(Card(@"PCI\VEN_8086&DEV_7E40&SUBSYS_02748086&REV_1\TEST").Exact)throw new Exception("Malformed revision");
        if(Describe(@"PCI\VEN_10EC&DEV_8168&REV_01\TEST","Realtek PCIe GbE","Net",0,"OK",ids)!=null) throw new Exception("Ethernet");
        var other=Describe(@"PCI\VEN_17CB&DEV_1103&REV_01\DEMO_PRIVATE","Unknown model","Net",0,"OK",ids,true);
        if(other==null||other.Candidate||other.Display.Contains("DEMO_PRIVATE"))throw new Exception("Unlisted wireless device");
        m=Example(true);m.Cards.Add(Card(@"USB\VID_2357&PID_0150\DEMO_PRIVATE"));m.Evaluate();
        if(!m.Clear||m.CandidateCount!=1||m.Report().Contains("DEMO_PRIVATE"))throw new Exception("USB");
        if(ids.Oem.IsMatch("net.inf")||ids.Oem.IsMatch(@"C:\oem42.inf"))throw new Exception("Non OEM INF");
    }
}
