// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static Language;

internal sealed class Check {
    readonly Window w;
    Probe data;

    internal static void Show(Window owner) {
        var dialog=new Check();
        dialog.w.Owner=owner;
        dialog.w.Loaded+=(s,e)=>dialog.Refresh();
        dialog.w.ShowDialog();
    }

    T Get<T>(string name) where T:class {return (T)w.FindName(name);}
    void Set(string label,string text) {Get<TextBlock>(label).Text=text;}
    static Brush Color(string color) {return (Brush)new BrushConverter().ConvertFromString(color);}

    Check() {
        var asm=Assembly.GetExecutingAssembly();
        using(var s=asm.GetManifestResourceStream("View.xaml")) w=(Window)XamlReader.Load(s);
        using(var icon=asm.GetManifestResourceStream("FeiTou.ico")) {
            var decoder=new IconBitmapDecoder(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var img=decoder.Frames.OrderByDescending(x=>x.PixelWidth).First();
            if(img.CanFreeze)img.Freeze();
            w.Icon=img;Get<Image>("Logo").Source=img;
        }
        w.Title=L("app")+" · "+L("checkHeading");
        w.Language=XmlLanguage.GetLanguage(Language.Current);
        w.Height=Math.Min(w.Height,Math.Max(w.MinHeight,SystemParameters.WorkArea.Height-14));
        w.Width=Math.Min(w.Width,Math.Max(w.MinWidth,SystemParameters.WorkArea.Width-14));
        Set("TitleLabel",L("checkHeading"));
        Set("Brand",L("app")+"  ·  "+asm.GetName().Version.ToString(3));
        foreach(var key in new[]{"Computer","Os","Cards","Match","Existing"})
            Set(key+"Label",L("check"+key));
        foreach(var key in new[]{"Retry","Save","Copy"})
            Get<Button>(key).Content=L("check"+key);
        Set("Notice",L("checkNotice"));
        Get<Button>("Retry").Click+=(s,e)=>Refresh();
        Get<Button>("Save").Click+=(s,e)=>Save();
        Get<Button>("Copy").Click+=(s,e)=>{
            try { Clipboard.SetText(data.Report());Set("Notice",L("checkCopied")); }
            catch {Set("Notice",L("checkCopyError"));}
        };
    }

    void State(bool done) {
        Get<ProgressBar>("Progress").Visibility=done?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("Details").Visibility=done?Visibility.Visible:Visibility.Collapsed;
        foreach(var name in new[]{"Retry","Copy","Save"}) Get<Button>(name).IsEnabled=done;
        Get<ScrollViewer>("Scroll").ScrollToTop();
    }
    void Render(Probe p) {
        data=p;
        Set("Computer",p.Computer);
        Set("Os",p.OS);
        Set("Cards",p.Radios);
        Set("Policy",p.Policy);
        Set("Existing",p.Conflicts);
        Set("Headline",p.Reason);
        Set("Advice",p.Advice);
        Set("Match",p.AdapterResult);
        Get<TextBlock>("Match").Foreground=Color(!p.DevicesRead?"#475A78":p.AdapterReady?"#00684E":"#954617");
        Get<TextBlock>("Headline").Foreground=Color(p.Clear?"#00684E":"#884011");
        Get<Border>("Banner").Background=Color(p.Clear?"#DEF6EE":"#FFF0DC");
        State(true);
    }
    async void Refresh() {
        State(false);
        Set("Headline",L("checkWaiting"));
        Set("Advice",L("checkReading"));
        Set("Notice",L("checkNotice"));
        Get<TextBlock>("Headline").Foreground=Color("#1649A7");
        Get<Border>("Banner").Background=Color("#EAF1FF");
        try {
            var scan=Task.Run(()=>Probe.Run(true));
            if(await Task.WhenAny(scan,Task.Delay(24000))==scan) {
                var p=await scan;
                if(w.IsVisible) Render(p);
                return;
            }
        } catch {}
        if(!w.IsVisible) return;
        Get<ProgressBar>("Progress").Visibility=Visibility.Collapsed;
        Set("Headline",L("checkFailed"));
        Set("Advice",L("checkProbeTimeout"));
        Get<Button>("Retry").IsEnabled=true;
    }
    void Save() {
        try {
            var picker=new SaveFileDialog { Title=L("checkSave"),FileName=L("app")+"-"+L("checkDevice")+".txt",
                Filter=L("checkFileType")+" (*.txt)|*.txt",DefaultExt=".txt",AddExtension=true,OverwritePrompt=true };
            if(picker.ShowDialog(w)!=true) return;
            if(!picker.FileName.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)) {Set("Notice",L("checkFileHint"));return;}
            File.WriteAllText(picker.FileName,data.Report(),new UTF8Encoding(true));
            Set("Notice",L("checkSaved"));
        } catch {Set("Notice",L("checkSaveError"));}
    }

    // Never show a window or query hardware from the UI self-test.
    internal static void SelfTest(string dir) {
        string previous=Language.Current;
        try {
            foreach(string code in Language.Codes) {
                Language.Select(code);
                var dlg=new Check();
                dlg.Snapshot(Probe.Example(true), Path.Combine(dir,code=="zh-CN"?"check.png":"check."+code+".png"));
                dlg.Render(Probe.Example(false));
                if(!dlg.Get<Button>("Retry").IsEnabled || !dlg.Get<Button>("Copy").IsEnabled ||
                    !dlg.Get<Button>("Save").IsEnabled || dlg.Get<TextBlock>("Match").Text!=dlg.data.AdapterResult)
                    throw new InvalidOperationException("Compatibility dialog: "+code);
                if(code=="zh-CN")dlg.Snapshot(dlg.data,Path.Combine(dir,"check-unsupported.png"));
            }
        } finally {Language.Select(previous);}
    }
    void Snapshot(Probe p,string path) {
        Render(p);
        var root=(FrameworkElement)w.Content;
        const int width=648,height=591;
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var dv=new DrawingVisual();
        using(var dc=dv.RenderOpen()){
            dc.DrawRectangle(w.Background,null,new Rect(0,0,width,height));
            dc.DrawRectangle(new VisualBrush(root),null,new Rect(22,17,width-44,height-33));
        }
        target.Render(dv);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
        using(var file=File.Create(path))encoder.Save(file);
    }
}
