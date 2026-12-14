// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Retain the resource key and arguments so changing the UI language never
// replays a transfer or interprets a device name as a format string.
internal sealed class Phrase {
    readonly string key, literal;
    readonly object[] args;
    internal Phrase(string key, object[] args) { this.key=key; this.args=args; }
    Phrase(string value) { literal=value; }
    public static implicit operator Phrase(string value) => new Phrase(value);
    internal static Phrase Join(params object[] pieces) => new Phrase("",pieces);
    public override string ToString() => key==null ? literal??"" : key.Length==0 ? string.Concat(args) : Language.L(key,args);
}

internal static class Language {
    internal static readonly string[] Codes={"zh-CN","en","ru","es","pt-PT","fr","de","ja","ko","zh-TW"};
    internal static readonly string[] Names={"简体中文","English","Русский","Español","Português","Français","Deutsch","日本語","한국어","繁體中文"};
    const string Settings=@"Software\FeiTou";
    static readonly Dictionary<string,Dictionary<string,string>> catalogs=ReadAll();
    static string current="en";
    internal static string Current => current;
    internal static int Index => Array.IndexOf(Codes,current);
    static Dictionary<string,Dictionary<string,string>> ReadAll(){
        var all=new Dictionary<string,Dictionary<string,string>>();
        foreach(string code in Codes){
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("FeiTou.i18n."+code+".json")){
                if(input==null)continue;
                using(var r=new StreamReader(input,Encoding.UTF8,true))
                    all[code]=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(r.ReadToEnd());
            }
        }
        return all;
    }
    internal static string Resolve(string code){
        string tag=(code??"").Trim().Replace('_','-').ToLowerInvariant();
        if(tag=="zh" || tag.StartsWith("zh-")){
            if(tag.Contains("hant") || tag.EndsWith("-tw") || tag.EndsWith("-hk") || tag.EndsWith("-mo"))return "zh-TW";
            return "zh-CN";
        }
        var lang=tag.Split('-')[0];
        if(lang=="pt")return "pt-PT";
        return Codes.Contains(lang)?lang:"en";
    }
    internal static void Init(bool test){
        if(test){Select("zh-CN");return;}
        string preference=null;
        try{using(var key=Registry.CurrentUser.OpenSubKey(Settings))preference=key?.GetValue("Language") as string;}catch{}
        Select(Codes.Contains(preference)?preference:Resolve(CultureInfo.CurrentUICulture.Name));
    }
    internal static bool Save(){
        try{
            using(var key=Registry.CurrentUser.CreateSubKey(Settings)){
                key.SetValue("Language",current,RegistryValueKind.String);
                return true;
            }
        }catch{return false;}
    }
    internal static void Select(string code){
        current=catalogs.ContainsKey(code)?code:"en";
    }
    internal static string L(string key, params object[] args){
        var id=current;
        if(!catalogs[id].TryGetValue(key,out var value)||string.IsNullOrWhiteSpace(value))
            value=catalogs["en"][key];
        return args.Length==0?value:string.Format(CultureInfo.InvariantCulture,value,args);
    }
    internal static Phrase T(string key, params object[] args) => new Phrase(key,args);
    static string Slots(string s)=>string.Join(",",Regex.Matches(s,@"\{\d+\}").Cast<Match>().Select(m=>m.Value).OrderBy(x=>x));
    internal static void Verify(){
        var source=catalogs["en"];
        if(Codes.Length!=Names.Length || Codes.Length!=catalogs.Count)throw new InvalidDataException("Language count");
        foreach(var code in Codes){
            var entries=catalogs[code];
            if(entries.Count!=source.Count||Resolve(code)!=code)throw new InvalidDataException("Catalog "+code);
            foreach(var item in source){
                if(!entries.TryGetValue(item.Key,out var value) || string.IsNullOrWhiteSpace(value) || Slots(value)!=Slots(item.Value))
                    throw new InvalidDataException(code+" / "+item.Key);
                string.Format(CultureInfo.InvariantCulture,value,"{device}","test");
            }
        }
        if(Resolve("zh-Hant-HK")!="zh-TW" || Resolve("zh-SG")!="zh-CN" || Resolve("pt-BR")!="pt-PT" || Resolve("it-IT")!="en")
            throw new InvalidDataException("Locale resolution");
    }
}

internal sealed partial class Desktop {
    static Window BuildPrompt(Window owner,string title,string message,bool confirmation){
        var dialog=new Window{
            Title=title, ShowInTaskbar=owner==null, ResizeMode=ResizeMode.NoResize,
            Width=Math.Min(462,SystemParameters.WorkArea.Width-20), SizeToContent=SizeToContent.Height,
            WindowStartupLocation=owner!=null && owner.IsVisible?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen,
            Background=Brushes.White, Foreground=new SolidColorBrush(Color.FromRgb(18,32,58)),
            FontSize=14, FontFamily=owner?.FontFamily??new FontFamily("Segoe UI, Microsoft YaHei UI, Yu Gothic UI, Malgun Gothic"),
            Language=System.Windows.Markup.XmlLanguage.GetLanguage(Language.Current)
        };
        if(owner!=null && owner.IsVisible){dialog.Owner=owner;dialog.Icon=owner.Icon;}
        var panel=new StackPanel{Margin=new Thickness(22,20,22,18)};
        var scroll=new ScrollViewer{MaxHeight=Math.Max(110,SystemParameters.WorkArea.Height-190),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        scroll.Content=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,LineHeight=22};
        panel.Children.Add(scroll);
        var row=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
        Button ActionButton(string key,bool primary){
            var b=new Button{Content=Language.L(key),MinWidth=86,Padding=new Thickness(15,8,15,8),Margin=new Thickness(6,2,0,2),
                Background=new SolidColorBrush(primary?Color.FromRgb(32,88,198):Color.FromRgb(233,239,250)),
                Foreground=primary?Brushes.White:new SolidColorBrush(Color.FromRgb(32,71,149)),BorderThickness=new Thickness(0)};
            if(owner!=null)b.Style=owner.Resources[typeof(Button)] as Style;
            b.Click+=(s,e)=>dialog.DialogResult=primary;
            row.Children.Add(b);
            return b;
        }
        Button cancel=null;
        if(confirmation){cancel=ActionButton("cancelAction",false);cancel.IsCancel=true;}
        var action=ActionButton(confirmation?"continueAction":"okAction",true);
        var initial=cancel??action;
        initial.IsDefault=true;
        dialog.Tag=initial;
        dialog.Loaded+=(s,e)=>initial.Focus();
        panel.Children.Add(row);
        dialog.Content=panel;
        return dialog;
    }
    static bool Prompt(Window owner,string title,string message,bool confirmation) =>
        BuildPrompt(owner,title,message,confirmation).ShowDialog()==true;
    readonly Dictionary<string,Phrase> captions=new Dictionary<string,Phrase>();
    bool languageReady;
    string copyKey="copy";
    void Set(string id,Phrase value){
        captions[id]=value;
        Ui<System.Windows.Controls.TextBlock>(id).Text=value?.ToString()??"";
    }
    void RenderTray(){
        if(tray==null)return;
        string text=Language.L("app")+" · "+Ui<System.Windows.Controls.TextBlock>("Phase").Text;
        tray.Text=text.Length>63?text.Substring(0,63):text;
        tray.ContextMenuStrip.Items[0].Text=Language.L("open");
        tray.ContextMenuStrip.Items[1].Text=Language.L("quit");
    }
    void InitLanguage(){
        var menu=Ui<System.Windows.Controls.ComboBox>("Languages");
        menu.ItemsSource=Language.Names;
        menu.SelectedIndex=Language.Index;
        Set("Phase",Language.T("idle"));
        Set("Heading",Language.T("welcome"));
        Set("Hint",Language.T("intro"));
        Set("Computer",Language.T("computer",name));
        Result(Language.T("tip"),Language.T("network"));
        languageReady=true;
        ApplyLanguage();
        menu.SelectionChanged+=(s,e)=>{
            if(!languageReady||menu.SelectedIndex<0||Language.Index==menu.SelectedIndex)return;
            Language.Select(Language.Codes[menu.SelectedIndex]);
            ApplyLanguage();
            if(!testing && !Language.Save())Result(Language.T("operationFail"),Language.T("languageFail"));
        };
    }
    void ApplyLanguage(){
        w.Title=Language.L("title");
        w.Language=System.Windows.Markup.XmlLanguage.GetLanguage(Language.Current);
        w.FontFamily=new System.Windows.Media.FontFamily(
            Language.Current=="ja"?"Yu Gothic UI, Meiryo, Segoe UI":
            Language.Current=="ko"?"Malgun Gothic, Segoe UI":
            Language.Current=="zh-TW"?"Microsoft JhengHei UI, Segoe UI":
            Language.Current=="zh-CN"?"Microsoft YaHei UI, Segoe UI":
            "Segoe UI, Microsoft YaHei UI");
        var menu=Ui<System.Windows.Controls.ComboBox>("Languages");
        menu.ToolTip=Language.L("language");
        System.Windows.Automation.AutomationProperties.SetName(menu,Language.L("language"));
        foreach(var pair in captions)Ui<System.Windows.Controls.TextBlock>(pair.Key).Text=pair.Value?.ToString()??"";
        Ui<System.Windows.Controls.TextBlock>("Brand").Text=Language.L("app");
        Ui<System.Windows.Controls.TextBlock>("OutgoingTitle").Text=Language.L("outgoing");
        Ui<System.Windows.Controls.TextBlock>("Placeholder").Text=Language.L("placeholder");
        Btn("Folder").Content=Language.L("folder");
        Set("ReceiverTitle",Language.T("receiverList"));
        System.Windows.Automation.AutomationProperties.SetName(Devices,Language.L("receiverList"));
        Btn("Allow").Content=Language.L("allow");
        Btn("Deny").Content=Language.L("deny");
        Btn("Pick").Content="＋ "+Language.L("pick");
        Btn("Clear").Content=Language.L("clearFiles");
        RenderFiles();
        Btn("Copy").Content=Language.L(copyKey);
        Btn("Help").Content=Language.L("help");
        Btn("CheckDevice").Content=Language.L("checkDevice");
        Btn("Quit").Content=Language.L("quit");
        Ui<System.Windows.Controls.CheckBox>("AtLogin").Content=Language.L("login");
        RenderActions();
        RenderTray();
    }
    // Display only. Do not refresh peer discovery, clear the draft or re-open the service.
    void RenderActions(){
        bool found=CanList&&peers.Count>0;
        Btn("Rescan").Content=Language.L(phase==Phase.Idle?"findPhones":"rescan");
        Set("Found",found?Language.T("foundCount",peers.Count):(Phrase)"");
        Set("Scan",CanList?ScanHint():Language.T(phase==Phase.Idle?"scan":phase==Phase.Ending||finished?"ending":
            phase==Phase.Checking?"checking":reopened&&phase==Phase.Active?"refreshing":"starting"));
        Phrase tip=Language.T("phoneSetup");
        if(sending!=null)tip=Language.T("acceptPhone");
        else if(finished||phase==Phase.Ending)tip=Language.T("willRestore");
        else if(CanList&&paused)tip=Language.T("discoverFail");
        else if(CanList&&recipientLeft)tip=Language.T("phoneMissing");
        else if(found&&HasRecipient)tip=Language.T("phoneReady",((System.Collections.Generic.KeyValuePair<string,string>)Devices.SelectedItem).Value);
        else if(found)tip=Language.T("choosePhone");
        else if(CanList&&HasContent&&slowSearch)tip=Language.T("tapRefresh");
        else if(CanList&&(HasContent||lookingToSend))tip=Language.T("waitingList");
        Set("SendTip",tip);
        Btn("Retry").Content=Language.L(compat&&(phase==Phase.Active||phase==Phase.Idle&&retryHint)?"autoRetry":"retry");
        Btn("Send").Content=Language.L(sending==null?"send":"cancel");
        Btn("Toggle").Content=Language.L(phase==Phase.Idle?"start":phase==Phase.Ending?"ending":"stop");
    }
}
