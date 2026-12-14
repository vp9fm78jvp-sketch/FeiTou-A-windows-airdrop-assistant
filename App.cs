// SPDX-License-Identifier: GPL-2.0-only
using System;
using static Language;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Map=System.Collections.Generic.Dictionary<string,object>;
[assembly:AssemblyVersion("1.3.1.0")]
[assembly:AssemblyProduct("飞投 · AirDrop for Windows")]
[assembly:AssemblyTitle("飞投")]

internal sealed partial class Desktop {
    const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AutoKey="FeiTouAX203";
    const string AppLock=@"Local\FeiTou-83D2-v1";
    const string ShowEvent=@"Local\FeiTou-83D2-show-v1";
    readonly string name="飞投 "+Environment.MachineName;
    readonly string adapterName;
    readonly string data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FeiTou");
    readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","飞投接收");
    readonly Stopwatch clock=Stopwatch.StartNew();
    double Now=>clock.Elapsed.TotalSeconds;
    readonly Window w;
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
    readonly Dictionary<string,string> peers=new Dictionary<string,string>();
    Forms.NotifyIcon tray;
    readonly bool testing;
    Control pipe;
    Air engine;
    enum Phase{Idle,Checking,Starting,Active,Ending}
    Phase phase=Phase.Idle;
    bool compat,restarting,ready,owned,firstContact,answered,wantLook,finished,tlsError,exiting;
    double entered,contact,lastAction,lastHold,lastPoll,linkFail;
    int epoch;
    string receiving,sending,receivedLink,copyValue,tempFile;
    string[] selected=new string[0];
    long rxTotal;
    bool Busy=>receiving!=null||sending!=null;
    bool HasContent=>selected.Length>0||!String.IsNullOrWhiteSpace(Editor.Text);
    T Ui<T>(string n) where T:FrameworkElement => (T)w.FindName(n);
    Button Btn(string id)=>Ui<Button>(id);
    TextBox Editor=>Ui<TextBox>("Editor");
    ListBox Devices=>Ui<ListBox>("Devices");
    bool updatingPeers,recipientLeft,lookingToSend;
    bool CanList=>phase==Phase.Active&&ready&&radioOn&&!finished;
    bool HasRecipient=>Devices.SelectedItem is KeyValuePair<string,string> row&&peers.ContainsKey(row.Key);
    bool CanSend=>CanList&&!paused&&!Busy&&HasContent&&HasRecipient;
    void Visible(string n,bool value){Ui<FrameworkElement>(n).Visibility=value?Visibility.Visible:Visibility.Collapsed;}

    void Click(string key,Action a){Btn(key).Click+=(s,e)=>Guard(a);}
    static string Safe(string s)=>new string((s??"").Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).Take(96).ToArray());
    static string Size(long v)=>v>=1073741824?(v/1073741824.0).ToString("0.00")+" GB":v>=1048576?(v/1048576.0).ToString("0.0")+" MB":v>=1024?(v/1024.0).ToString("0.0")+" KB":v+" B";
    void Result(Phrase heading,Phrase hint){Set("Result",heading);Set("Detail",hint);}
    void Status(Phrase label,Phrase title,Phrase hint,bool good=false){
        Set("Phase",label);Set("Heading",title);Set("Hint",hint);
        Ui<System.Windows.Shapes.Ellipse>("Light").Fill=new SolidColorBrush(good?Color.FromRgb(94,235,184):Color.FromRgb(182,206,255));
        RenderTray();
    }
    void Progress(long done,long total){
        var bar=Ui<ProgressBar>("Bar");bar.IsIndeterminate=total<=0;bar.Value=total<=0?0:Math.Min(100,done*100.0/total);Visible("Bar",true);
    }
    void Post(int id,Action a){if(!w.Dispatcher.HasShutdownStarted)w.Dispatcher.BeginInvoke(new Action(()=>{if(id==epoch&&!exiting)Guard(a);}));}
    void Guard(Action a){try{a();}catch(Exception ex){Result(T("operationFail"),Safe(ex.Message));}}
    void Trace(string stage){
        if(testing)return;
        try{Directory.CreateDirectory(data);string f=Path.Combine(data,"session.log");if(File.Exists(f)&&new FileInfo(f).Length>512*1024)File.WriteAllText(f,""); File.AppendAllText(f,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+stage+Environment.NewLine,Wire.Utf8);}catch{}
    }
    void Show(){if(!w.IsVisible)w.Show();w.WindowState=WindowState.Normal;w.Activate();}
    void Alert(Phrase msg){if(tray!=null && (!w.IsVisible||!w.IsActive))tray.ShowBalloonTip(3800,L("app"),msg.ToString(),Forms.ToolTipIcon.Info);}
    static Stream Resource(string key)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(key);
    // Display only. The service, never this label, determines whether it can use the installed radio.
    static string InstalledAdapter(){
        try{
            var receipt=new FileInfo(Path.Combine(Wire.Root,"FeiTou.install.json"));
            if(receipt.Exists&&receipt.Length<=16384&&(receipt.Attributes&FileAttributes.ReparsePoint)==0){
                var record=Wire.Parse(File.ReadAllText(receipt.FullName,Wire.Utf8));
                if(record.Get("format")=="FeiTou-Auto-v2"&&record.TryGetValue("adapterName",out var value)&&value is string label){
                    string model=Safe(label).Trim();
                    if(model.Length>0)return model;
                }
            }
        }catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException){}
        return "Wi-Fi";
    }
    static bool AdapterReady(Map state){
        // Only consult the legacy flag if the new service flag is absent.
        string key=state.ContainsKey("feiTouReady")?"feiTouReady":"feiTouAX203";
        return state.TryGetValue(key,out var value)&&value is bool allowed&&allowed;
    }
    void StandbyAdapter(){
        Set("RadioModel",adapterName);
        Set("Channel","");
    }
    Desktop(bool test){
        testing=test;
        if (testing) name="飞投 PC"; // Use a neutral example name in public UI test images.
        adapterName=testing?"Intel(R) Wi-Fi 6 AX210 160MHz":InstalledAdapter();
        using(var xml=Resource("Panel.xaml"))w=(Window)XamlReader.Load(xml);
        StandbyAdapter();
        using(var icon=Resource("FeiTou.ico"))w.Icon=BitmapFrame.Create(icon,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        if(!testing)w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height-16);
        Btn("Folder").ToolTip=folder;
        Click("Toggle",()=>{if(phase==Phase.Idle)Begin(false);else if(!Busy||Confirm(L("stopAsk")))Stop(false);});
        Click("Retry",()=>{if(phase==Phase.Idle)Begin(!compat);else if(!Busy && Confirm(L(compat?"autoRetryAsk":"retryAsk")) && !Busy && !finished && phase==Phase.Active)Stop(true);});
        Click("Rescan",()=>{
            if(phase==Phase.Idle)Begin(false,true);
            else Rescan();
        });
        Click("Folder",()=>{Directory.CreateDirectory(folder);Process.Start(new ProcessStartInfo("explorer.exe",Wire.Arg(folder)){UseShellExecute=true});});
        Click("Allow",()=>Respond(true));Click("Deny",()=>Respond(false));
        Click("Pick",()=>{var dlg=new OpenFileDialog{Multiselect=true,Title=L("pickTitle"),CheckFileExists=true};if(dlg.ShowDialog(w)==true)TakeFiles(dlg.FileNames);});
        Ui<ItemsControl>("FileRows").AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>{
            if(e.OriginalSource is Button button&&button.Tag is string file){e.Handled=true;Guard(()=>RemoveFile(file));}
        }));
        Click("Clear",()=>{if(Choose(new string[0]))Result(T("tip"),T("network"));});Click("Send",SendNow);
        Click("Copy",()=>{if(!string.IsNullOrEmpty(copyValue)){Clipboard.SetText(copyValue);copyKey="copied";Btn("Copy").Content=L(copyKey);}});
        Click("Quit",Quit);
        Click("CheckDevice",()=>{if(phase==Phase.Idle && !Busy)Check.Show(w);});
        Click("Help",()=>Prompt(w,L("helpTitle"),L("helpText",name,Path.Combine(data,"session.log")),false));
        Editor.TextChanged+=(s,e)=>Refresh();
        Devices.SelectionChanged+=(s,e)=>{
            if(updatingPeers)return;
            if(HasRecipient){recipientLeft=false;lookingToSend=true;}
            Refresh();
        };
        AttachDropHandlers();
        w.Closing+=(s,e)=>{if(!exiting&&!testing){e.Cancel=true;w.Hide();Alert(phase==Phase.Idle?T("trayIdle"):T("trayActive"));}};
        var login=Ui<CheckBox>("AtLogin");
#if COMPANION
        login.Visibility=Visibility.Collapsed;
#endif
        if(!test){
#if !COMPANION
            using(var k=Registry.CurrentUser.OpenSubKey(RunPath))login.IsChecked=k?.GetValue(AutoKey)!=null;
            login.Click+=(s,e)=>{try{using(var k=Registry.CurrentUser.CreateSubKey(RunPath)){
                if(login.IsChecked==true)k.SetValue(AutoKey,Wire.Arg(Assembly.GetExecutingAssembly().Location)+" --tray");else k.DeleteValue(AutoKey,false);
            }}catch{login.IsChecked=login.IsChecked!=true;Result(T("loginFail"),T("permissions"));}};
#endif
            tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text=L("app"),Visible=true};
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add(L("open"),null,(s,e)=>Show());menu.Items.Add(L("quit"),null,(s,e)=>Quit());
            tray.ContextMenuStrip=menu;tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Show();};
            tray.BalloonTipClicked+=(s,e)=>Show();timer.Tick+=(s,e)=>Guard(Tick);timer.Start();
        }
        InitLanguage();
        Refresh();
    }
    bool Confirm(string msg)=>Prompt(w,L("app"),msg,true);
    void Quit(){
        if(Busy&&!Confirm(L("quitAsk")))return;
        exiting=true;timer.Stop();CloseTransport();ReleaseStaged();if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}Application.Current.Shutdown();
    }
    void Refresh(){
        Visible("Outgoing",receiving==null);Visible("Selection",selected.Length>0);Visible("Editor",selected.Length==0);
        Visible("Placeholder",selected.Length==0&&Editor.Text.Length==0);
        Btn("Pick").IsEnabled=Btn("Clear").IsEnabled=Editor.IsEnabled=!Busy;
        Ui<ItemsControl>("FileRows").IsEnabled=!Busy;
        Btn("Rescan").IsEnabled=phase==Phase.Idle||CanRescan;
        Btn("CheckDevice").IsEnabled=phase==Phase.Idle&&!Busy;
        bool showPeers=CanList&&peers.Count>0;
        Visible("Devices",showPeers);Visible("DeviceEmpty",!showPeers);
        Devices.IsEnabled=showPeers&&!Busy&&!paused;
        RenderActions();
        Btn("Send").IsEnabled=sending!=null||CanSend;
        WaitForPeer();

        Btn("Toggle").IsEnabled=phase!=Phase.Ending;

        Btn("Retry").IsEnabled=!Busy&&!finished;
        Visible("Retry",phase==Phase.Active&&!Busy&&!finished||phase==Phase.Idle&&retryHint);
    }
    bool retryHint;
    void UpdatePeers(){
        var old=Devices.SelectedItem is KeyValuePair<string,string> kv?kv.Key:null;
        // A new nearby phone must never silently replace the chosen destination.
        var rows=peers.ToArray();
        int next=old==null?-1:Array.FindIndex(rows,item=>item.Key==old);
        if(old!=null&&next<0&&CanList&&!Busy)recipientLeft=true;
        updatingPeers=true;
        try{
            Devices.ItemsSource=rows;
            Devices.SelectedIndex=next;
        }finally{updatingPeers=false;}
        Refresh();
    }
    void Change(Phase p){phase=p;entered=Now;Trace("state "+p);Refresh();}
    void Begin(bool fallback,bool fromPicker=false){
        if(phase!=Phase.Idle||!Confirm(L("enableAsk",L(fallback?"compat":"airdrop"),adapterName)))return;
        lookingToSend=fromPicker;
        retryHint=false;compat=fallback;restarting=false;OpenControl();
    }
    void OpenControl(){
        int id=++epoch;
        Change(Phase.Checking);Status(T("checking"),T("checkService"),T("checkDriver"));
        pipe=new Control();pipe.Connect(m=>Post(id,()=>State(m)),why=>Post(id,()=>Fail(why)));
    }
    bool Ctrl(object cmd){
        if(testing)return true;
        try{pipe.Send(cmd);return true;}catch{Fail(T("pipeLost"));return false;}
    }
    void StartSession(){
        owned=true;ready=firstContact=answered=wantLook=finished=tlsError=false;lastHold=contact=linkFail=0;
        ResetDiscovery();Change(Phase.Starting);
        Status(T("starting"),compat?T("compatConnect"):T("connect"),T("waitReady"));
        if(!Ctrl(new {@do="client-open"})||!Ctrl(new {@do="pin-channel",channel=compat?6:0}))return;
        Ctrl(new {@do="mode",mode="ondemand"});
    }
    void State(Map m){
        string radio=m.Get("radio");
        bool off=radio=="off"&&!m.Yes("modeChanging")&&m.Get("mode")=="off";
        if(!AdapterReady(m)){Fail(T("mismatch"));return;}
        if(phase==Phase.Checking){
            if(!off&&radio!="error"){Fail(T("serviceBusy"));return;}
            StartSession();return;
        }
        if(phase==Phase.Ending){if(off)Returned();return;}
        if(phase==Phase.Idle)return;
        if(radio=="error"){Fail(T("driverFail"));return;}
        bool opening=phase==Phase.Starting&&radio=="on"&&m.Get("mode")=="ondemand"&&!m.Yes("modeChanging");
        if(opening)Change(Phase.Active);
        if(phase==Phase.Active){
            if(off){if(Busy)Result(T("interrupted"),T("serviceOff"));Returned();return;}
            if(m.Get("mode")=="off"){Stop(false);return;}
            ObserveRadio(m,opening);
            if(opening){OpenEngine(false);if(phase!=Phase.Active)return;}
            string card=Safe(m.Get("card")).Trim();
            Set("RadioModel",compat?T("compat"):(Phrase)(card.Length>0?card:adapterName));
            Set("Channel",m.Num("channel")>0?Phrase.Join("  ·  ",T("channel",m.Num("channel"))):(Phrase)"");
        }
    }
    void Stop(bool retry){
        if(phase==Phase.Idle||phase==Phase.Ending)return;
        restarting=retry;
        if(!owned){CloseTransport();Reset();Status(T("idle"),T("canceled"),T("untouched"));return;}
        Change(Phase.Ending);Status(T("stopping"),T("restoring"),T("waitRestore"));
        HideOffer();Visible("Bar",false);
        if(!Ctrl(new {@do="mode",mode="off"}))return;
        ShutdownEngine();
    }
    Air DetachEngine(){
        ++engineEpoch;
        Air current=engine;engine=null;
        if(tempFile!=null){try{File.Delete(tempFile);}catch{}tempFile=null;}
        return current;
    }
    void ShutdownEngine(){DetachEngine()?.Dispose();}
    void CloseTransport(){
        epoch++;
        if(pipe!=null){
            try{if(owned){pipe.Send(new {@do="mode",mode="off"});pipe.Send(new {@do="client-quit"});}}catch{}
            pipe.Dispose();pipe=null;
        }
        ShutdownEngine();owned=false;
    }
    void Reset(){
        recipientLeft=lookingToSend=false;
        ready=answered=finished=false;receiving=sending=null;peers.Clear();HideOffer();Visible("Bar",false);Change(Phase.Idle);UpdatePeers();StandbyAdapter();
    }
    void Returned(){
        bool again=restarting;restarting=false;
        CloseTransport();Reset();
        if(again){compat=!compat;OpenControl();return;}
        Status(T("idle"),T("ended"),T("restored"));
    }
    void Fail(Phrase detail){
        bool wasActive=owned;restarting=false;Trace("fault "+(int)phase);CloseTransport();retryHint=wasActive;Reset();
        Status(T("attention"),T("incomplete"),detail);
        Result(T("troubleshooting"),wasActive?T("recoverTip"):T("installTip"));
    }
    void WaitForPeer(){
        if(Busy||!CanList||firstContact||mdnsFailed||paused)return;
        Phrase label=compat?T("readyCompat"):T("ready");
        if(HasRecipient){
            var target=(KeyValuePair<string,string>)Devices.SelectedItem;
            Status(label,HasContent?T("sendReady"):T("phoneReady",target.Value),T(HasContent?"sendHow":"pickPayload"),true);
        }else if(HasContent||lookingToSend){
            Status(label,peers.Count==0?T(slowSearch?"nothingYet":"discovering"):T("choosePhone"),
                T(peers.Count>0&&HasContent?"tapPhone":"phoneSetup"),true);
        }else Status(label,T("select",name),reopened?T("reselectPC"):T("share"),true);
    }
    void Tick(){
        if(phase==Phase.Idle)return;
        double elapsed=Now-entered;
        if(phase==Phase.Checking){if(elapsed>10)Fail(T("checkTimeout"));return;}
        if(phase==Phase.Starting&&elapsed>38){Fail(T("driverTimeout"));return;}
        if(phase==Phase.Ending&&elapsed>36){Fail(T("restoreTimeout"));return;}
        if(Now-lastPoll>=1.5){lastPoll=Now;if(!Ctrl(new {@do="status"}))return;}
        if(phase!=Phase.Active)return;
        if(finished){if(Now-lastAction>7)Stop(false);return;}
        DiscoveryTick();
        if(phase!=Phase.Active)return;
        if(!ready&&Now-linkFail>18){Fail(T("linkTimeout"));return;}
        if(!ready)return;
        if(!Busy&&firstContact&&Now-contact>25){
            if(Now-contact>125){retryHint=true;Result(T("noRequest"),T("tryPhoto"));Stop(false);return;}
            Status(T("elapsed",(int)(Now-contact)),tlsError?T("handshake"):T("waiting"),
                compat?T("reselect"):T("tryCompat"));
        }
        if(Busy&&Now-lastAction>128){retryHint=true;Result(T("timeout"),T("stalled"));Stop(false);}
    }
    void Diag(string line){
        if(phase!=Phase.Active||Busy||finished)return;
        DiscoveryDiagnostic(line);
        if(!firstContact&&line.IndexOf("connection from [",StringComparison.OrdinalIgnoreCase)>=0){
            contact=Now;firstContact=true;linkDropped=false;retryAt=0;Refresh();Trace("tcp-connected");Hold(true);if(phase!=Phase.Active)return;
            Status(T("connected"),T("prepare"),T("prepareHint"),true);
        }
        if(line.IndexOf("TLS handshake",StringComparison.OrdinalIgnoreCase)>=0&&line.Contains("failed")){tlsError=true;Trace("tls-failed");}
    }
    void Hold(bool force=false){
        lastAction=Now;
        if(force||Now-lastHold>=3){lastHold=Now;Ctrl(new {@do="touch"});}
    }
    void Done(Phrase title,Phrase detail,bool error=false){
        receiving=sending=null;answered=false;firstContact=false;lastAction=Now;finished=true;retryHint=error;
        Trace(error?"ended-incomplete":"completed");
        if(tempFile!=null){try{File.Delete(tempFile);}catch{}tempFile=null;}
        HideOffer();Visible("Bar",false);Result(title,detail);
        Status(error?T("unfinished"):T("complete"),title,T("willRestore"),!error);
        Alert(title);Refresh();Ctrl(new {@do="transfer-done"});
    }
    object testCommand;
    bool Command(object cmd){
        if(testing){testCommand=cmd;return true;}
        try{engine.Send(cmd);return true;}catch{Fail(T("unresponsive"));return false;}
    }
    void HideOffer(){Visible("Invite",false);Set("Offer","");Set("OfferDetail","");}
    void Respond(bool accept){
        string id=receiving;if(id==null||answered)return;
        answered=true;HideOffer();if(!Command(new {@do="answer",id,accept}))return;
        if(accept){Status(T("accepted"),T("waitingFiles"),T("largeVideo"),true);Hold(true);}
        else Done(T("declined"),T("nothingSaved"));
    }
    void Offer(Map m){
        string id=m.Get("id");
        if(id.Length==0)return;
        if(Busy||finished){if(receiving!=id)Command(new {@do="answer",id,accept=false});return;}
        object[] files=m.List("files");object[] urls=m.List("urls");
        rxTotal=m.Num("total");receiving=id;answered=false;
        receivedLink=urls.Length>0?Convert.ToString(urls[0]):null;
        Phrase summary=files.Length>0?T("files",files.Length):T("links",urls.Length);
        if(files.Length>0 && rxTotal>0)summary=Phrase.Join(summary," · ",Size(rxTotal));
        Phrase sender=String.IsNullOrWhiteSpace(m.Get("sender"))?T("nearby"):(Phrase)Safe(m.Get("sender"));
        string preview=String.Join(", ",files.OfType<Map>().Take(2).Select(f=>Safe(f.Get("name"))));
        if(files.Length>2)preview+=" …";
        Set("Offer",T("offer",sender,summary));Set("OfferDetail",preview.Length>0?preview:Safe(receivedLink));
        Status(T("request"),T("confirm"),T("verify"),true);
        Visible("Invite",true);Refresh();Trace("ask files="+files.Length+" bytes="+rxTotal);Hold(true);
        if(!testing){Alert(T("newRequest"));Show();Btn("Allow").BringIntoView();}
    }
    void Remember(Map m,object[] names){
        copyValue=receivedLink;
        try{
            if(string.IsNullOrEmpty(copyValue)&&names.Length==1&&String.Equals(m.Get("folder"),folder,StringComparison.OrdinalIgnoreCase)){
                string leaf=(string)names[0];
                if(Path.GetFileName(leaf)==leaf&&leaf.IndexOf(':')<0&&leaf.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)){
                    var f=new FileInfo(Path.Combine(folder,leaf));
                    if(f.Exists&&f.Length<=1048576&&(f.Attributes&FileAttributes.ReparsePoint)==0)copyValue=File.ReadAllText(f.FullName,Wire.Utf8);
                }
            }
        }catch{copyValue=null;}
        copyKey=receivedLink==null?"copy":"copyUrl";Btn("Copy").Content=L(copyKey);Visible("Copy",!string.IsNullOrEmpty(copyValue));receivedLink=null;
    }
    void Event(Map m){
        if(phase!=Phase.Active)return;
        string type=m.Get("event"),id=m.Get("id"),state=m.Get("state");
        long done=m.Num("done"),total=m.Num("total");
        switch(type){
            case "ready":Search();break;
            case "link":Trace("link up="+m.Yes("up"));if(!m.Yes("up")&&(ready||peers.Count>0))LostLink();break;
            case "receiving":
                Trace("receiver on="+m.Yes("on")+" port="+m.Num("port")+" status="+
                    (m.Get("reason")=="port_held"?"port-held":m.Get("reason").Length>0?"error":"normal"));
                if(m.Yes("on")){
                    ready=true;searchSince=Now;slowSearch=false;
                    Search();WaitForPeer();Refresh();
                }else if(ready)LostLink();
                break;
            case "looking":case "unwilling":DiscoveryEvent(m);break;
            case "peer":
                // Looking can resolve a peer while the listener is still binding.
                // The engine need not repeat its peer event once we are ready.
                if(id.Length!=0&&!finished){
                    BindingResponded();
                    string phone=Safe(m.Get("name")).Trim();
                    if(phone.Length==0)phone="iPhone";
                    if(peers.TryGetValue(id,out var known)&&known==phone)break;
                    peers[id]=phone;
                    Trace("peers="+peers.Count);UpdatePeers();
                }
                break;
            case "peer_gone":if(peers.Remove(id)){Trace("peers="+peers.Count);UpdatePeers();}break;
            case "asked":Offer(m);break;
            case "answered":
                if(receiving==id&&m.Get("how")!="accepted")Done(T("requestEnded"),T("expired"),true);break;
            case "incoming":
                if(receiving!=id||!answered)break;
                if(total<=0)total=rxTotal;
                Progress(done,total);Status(T("receiving"),T("saving"),Phrase.Join(Size(done)+(total>0?" / "+Size(total):""),"   ·   ",T("keepAwake")),true);
                Hold();break;
            case "stored":
                if(receiving!=id||!answered)break;
                object[] names=m.List("names");Remember(m,names);
                Done(T("saved",names.Length),String.Join(", ",names.Take(2).Select(x=>Safe(x as string)))+(names.Length>2?" …":""));break;
            case "lost":
                if(receiving==id)Done(T("receiveLost"),m.Get("reason").Contains("before upload")?T("lostBefore"):T("checkInbox"),true);break;
            case "send":
                if(sending!=id)break;
                if(sendStage!=state){
                    sendStage=state;
                    Trace("send "+DiagnosticValue(state,"connecting","asking","waiting","sending","finishing","sent","failed","refused","declined","cancelled")
                          +" reason="+DiagnosticValue(m.Get("reason"),"gone","unreachable","broken","no_answer","stalled"));
                }
                if(state=="sent"){Phrase label=selected.Length>0?T("files",selected.Length):T("textOrLink");sending=null;if(selected.Length>0)Choose(new string[0]);else Editor.Clear();Done(T("sent"),T("delivered",label));}
                else if(state=="failed"||state=="refused"||state=="declined"||state=="cancelled"){
                    string reason=m.Get("reason");
                    Done(T("sendFail"),T(state=="declined"?"refused":state=="cancelled"?"sendCanceled":
                        reason=="stalled"||reason=="broken"?"stalled":reason=="gone"?"noPeer":"phoneTip"),true);
                }
                else {if(state=="sending"){Progress(done,total);Status(T("sending"),T("toPhone"),Size(done)+(total>0?" / "+Size(total):""),true);}else if(state=="finishing")Status(T("sending"),T("savingPeer"),T("keepAwake"),true);Hold();}
                break;
            case "fatal":case "error":Fail(T("fatal"));break;
        }
    }
    void LostLink(){
        ready=false;linkFail=Now;linkDropped=true;paused=false;hiddenPeers=0;beacon=null;
        bindingProof=-10;
        if(!Busy){firstContact=false;tlsError=false;reopened=true;}
        peers.Clear();UpdatePeers();Trace("link-down");
        Status(T("disconnected"),T("reconnecting"),T("willEnd"));
    }
    void SendNow(){
        if(sending!=null){Command(new {@do="cancel",id=sending});return;}
        if(!CanSend||!(Devices.SelectedItem is KeyValuePair<string,string> peer))return;
        string[] files=selected;string text=Editor.Text;
        string id="s"+Guid.NewGuid().ToString("N").Substring(0,12);
        object cmd;
        if(files.Length==0&&Uri.TryCreate(text.Trim(),UriKind.Absolute,out Uri addr)&&(addr.Scheme=="https"||addr.Scheme=="http")&&!text.Trim().Any(Char.IsWhiteSpace)){
            cmd=new {@do="send",id,peer=peer.Key,urls=new[]{addr.AbsoluteUri}};
        }else{
            if(files.Length==0){
                string dir=Path.Combine(data,"outbox");Directory.CreateDirectory(dir);
                tempFile=Path.Combine(dir,"FeiTou-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+id.Substring(1,5)+".txt");
                using(var fs=new FileStream(tempFile,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(fs,Wire.Utf8))writer.Write(text);
                files=new[]{tempFile};
            }
            if(files.Any(f=>!File.Exists(f))){Result(T("missing"),T("chooseAgain"));return;}
            cmd=new {@do="send",id,peer=peer.Key,files};
        }
        sending=id;Refresh();Status(T("requestSent"),T("waitPeer",peer.Value),T("acceptPhone"),true);Trace("outgoing");Hold(true);if(phase==Phase.Active)Command(cmd);
    }
    void Snapshot(string path,int width=566,int height=730){
        var body=(FrameworkElement)w.Content;
        body.Width=width;body.Height=height;
        body.Measure(new Size(width,height));body.Arrange(new Rect(0,0,width,height));body.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var bg=new DrawingVisual();using(var dc=bg.RenderOpen())dc.DrawRectangle(w.Background,null,new Rect(0,0,width,height));
        bmp.Render(bg);bmp.Render(body);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(path))png.Save(f);
    }
    void TestStates(string path){
        Action<bool,string> check=(ok,msg)=>{if(!ok)throw new Exception(msg);};
        Language.Verify();
        var languages=Ui<ComboBox>("Languages");
        check(languages.Items.Count==10,"language picker");
        Action<string,Action> cycle=(screen,verify)=>{
            for(int i=0;i<languages.Items.Count;i++){
                int before=epoch;
                languages.SelectedIndex=i;
                string code=Language.Codes[i];
                check(Language.Current==code && w.Title==L("title") && epoch==before,screen+" "+code);
                check(Btn("Folder").Content.ToString()==L("folder") && Ui<TextBlock>("Computer").Text==L("computer",name),"header "+code);
                verify();
                if(screen=="idle"||screen=="invite"||screen=="ready"||screen=="choose"||screen=="selected"||screen=="search"){
                    Snapshot(Path.Combine(path,screen+(i==0?"":"."+code)+".png"));
                }
            }
            languages.SelectedIndex=0;
        };
        cycle("idle",()=>{
            check(phase==Phase.Idle && Ui<TextBlock>("Heading").Text==L("welcome"),"idle locale");
            check(Ui<StackPanel>("ReceiverArea").Visibility==Visibility.Visible&&Ui<TextBlock>("ReceiverTitle").Text==L("receiverList"),"missing device area");
            check(Btn("Rescan").Content.ToString()==L("findPhones")&&Btn("Rescan").IsEnabled&&!Btn("Send").IsEnabled,"search action");
            var warning=L("enableAsk",L("airdrop"),adapterName);
            check(warning.Contains(adapterName)&&Ui<TextBlock>("RadioModel").Text==adapterName,"adapter missing in warning");
            var prompt=BuildPrompt(null,L("app"),warning,true);
            check(prompt.Title==L("app") && ((Button)prompt.Tag).IsDefault && ((Button)prompt.Tag).Content.ToString()==L("cancelAction"),"localized confirmation");
            check(Btn("Toggle").Content.ToString()==L("start"),"toggle locale");
        });
        TestDrop(path,check);
        Editor.Text="Draft {0} · 测试";
        cycle("editor",()=>check(Editor.Text=="Draft {0} · 测试","lost draft"));
        Editor.Clear();
        Choose(new[]{Assembly.GetExecutingAssembly().Location});
        cycle("files",()=>check(selected.Length==1 && Ui<TextBlock>("Names").Text==L("queueCount",1),"selection"));
        Choose(new string[0]);
        Change(Phase.Checking);
        State(Wire.Parse(@"{""feiTouReady"":true,""feiTouAX203"":false,""radio"":""off"",""mode"":""off""}"));
        check(phase==Phase.Starting&&!ready,"unexpected initial");
        State(Wire.Parse(@"{""feiTouReady"":true,""feiTouAX203"":false,""card"":""Intel AX210 / AX211 / AX411"",""radio"":""on"",""mode"":""ondemand"",""channel"":6}"));
        Event(Wire.Parse(@"{""event"":""ready""}"));check(!ready,"false ready");
        Event(Wire.Parse(@"{""event"":""receiving"",""on"":true}"));
        cycle("ready",()=>check(ready && phase==Phase.Active && Ui<TextBlock>("Heading").Text==L("select",name)&&
            Ui<TextBlock>("RadioModel").Text=="Intel AX210 / AX211 / AX411"&&Ui<TextBlock>("Channel").Text.Contains(L("channel",6)),"ready"));
        // Exercise the real picker with simulated engine callbacks. A name is
        // presentation only. The opaque key must match the explicitly chosen row.
        Choose(new[]{Assembly.GetExecutingAssembly().Location});
        cycle("search",()=>check(Ui<Border>("DeviceEmpty").Visibility==Visibility.Visible&&
            Btn("Rescan").IsEnabled&&!Btn("Send").IsEnabled&&Ui<TextBlock>("Heading").Text==L("discovering"),"search with file"));
        Event(new Map{{"event","peer"},{"id","p0"},{"name","iPhone 15"}});
        check(Devices.SelectedIndex==-1&&!CanSend,"auto-selected first phone");
        Event(new Map{{"event","peer"},{"id","p2"},{"name","iPhone 16 Pro"}});
        cycle("choose",()=>check(Devices.Items.Count==2&&Devices.SelectedIndex==-1&&!CanSend&&
            Ui<TextBlock>("Found").Text==L("foundCount",2),"must choose a recipient"));
        Devices.SelectedIndex=1;
        cycle("selected",()=>check(CanSend&&Btn("Send").IsEnabled&&(string)Devices.SelectedValue=="p2"&&
            Ui<TextBlock>("Heading").Text==L("sendReady")&&Ui<TextBlock>("SendTip").Text==L("phoneReady","iPhone 16 Pro"),"explicit recipient"));
        Snapshot(Path.Combine(path,"wide.png"),1440,700);
        Snapshot(Path.Combine(path,"compact.png"),468,648);
        Event(new Map{{"event","peer_gone"},{"id","p0"}});
        check(CanSend&&(string)Devices.SelectedValue=="p2","selection lost when list changed");
        Event(new Map{{"event","peer"},{"id","p3"},{"name","iPhone 16 Pro"}});
        Event(new Map{{"event","peer_gone"},{"id","p2"}});
        check(!CanSend&&!Btn("Send").IsEnabled&&Devices.SelectedIndex==-1&&Devices.Items.Count==1&&
            Ui<TextBlock>("SendTip").Text==L("phoneMissing"),"silently retargeted to another phone");
        testCommand=null;SendNow();check(testCommand==null,"sent without a choice");
        Event(new Map{{"event","peer_gone"},{"id","p3"}});
        Choose(new string[0]);lookingToSend=recipientLeft=false;
        TestDiscovery(check);
        Diag("INFO connection from [fe80::1]:64000");
        check(firstContact&&!Busy&&ready,"connection");
        Event(Wire.Parse(@"{""event"":""asked"",""id"":""r1"",""sender"":""iPhone"",""files"":[{""name"":""海边.mov""},{""name"":""云朵.mov""}],""total"":58654321,""waits"":true}"));
        check(Busy&&!answered&&Ui<Border>("Invite").Visibility==Visibility.Visible,"prompt");
        cycle("invite",()=>{
            check(receiving=="r1"&&!answered && Ui<TextBlock>("Offer").Text.Contains(L("files",2)),"pending offer");
            check(Ui<TextBlock>("OfferDetail").Text.Contains("海边.mov") && Btn("Allow").Content.ToString()==L("allow"),"offer detail");
        });
        int beforeOffer=engineEpoch;
        ObserveBinding(12,17);Rescan();DiscoveryTick();
        check(beforeOffer==engineEpoch&&retryAt==0&&Busy,"restarted during offer");
        Respond(true);
        Event(Wire.Parse(@"{""event"":""incoming"",""id"":""r1"",""done"":20480,""total"":40960}"));
        cycle("progress",()=>check(Ui<ProgressBar>("Bar").Value==50 && Ui<TextBlock>("Hint").Text.Contains(L("keepAwake")) && receiving=="r1" && answered,"progress"));
        Event(Wire.Parse(@"{""event"":""stored"",""id"":""r1"",""names"":[""海边.mov"",""云朵.mov""]}"));
        cycle("complete",()=>check(finished&&!Busy && Ui<TextBlock>("Result").Text==L("saved",2),"done"));
        Returned();check(phase==Phase.Idle&&!owned,"return");
        check(Ui<TextBlock>("Channel").Text==""&&Ui<TextBlock>("RadioModel").Text==adapterName,"idle adapter");
        foreach(var model in new[]{"Realtek RTL8852CE","MediaTek MT7925 (RZ717)"}){
            Change(Phase.Checking);
            State(new Map{{"feiTouReady",true},{"radio","off"},{"mode","off"}});
            State(new Map{{"feiTouReady",true},{"card",model},{"radio","on"},{"mode","ondemand"},{"channel",149}});
            check(owned&&phase==Phase.Active&&Ui<TextBlock>("RadioModel").Text==model,"adaptive model "+model);
            Returned();
        }
        // A v1 service has only the AX203 capability flag.
        Change(Phase.Checking);
        State(new Map{{"feiTouAX203",true},{"radio","off"},{"mode","off"}});
        State(new Map{{"feiTouAX203",true},{"radio","on"},{"mode","ondemand"},{"channel",149}});
        Event(new Map{{"event","receiving"},{"on",true}});
        Event(new Map{{"event","peer"},{"id","a"},{"name","iPhone"}});
        Event(new Map{{"event","peer"},{"id","b"},{"name","iPhone"}});
        Devices.SelectedIndex=1;
        Choose(new[]{Assembly.GetExecutingAssembly().Location});
        Btn("Send").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var last=Wire.Parse(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(testCommand));
        check(last.Get("do")=="send"&&last.Get("peer")=="b"&&last.List("files").Length==1&&sending!=null&&
            !Devices.IsEnabled&&!Btn("Rescan").IsEnabled,"wrong recipient in send command");
        Event(new Map{{"event","send"},{"id",sending},{"state","sent"}});
        check(finished&&!Busy&&!HasContent,"outbound completion");Returned();
        Change(Phase.Checking);State(Wire.Parse(@"{""feiTouAX203"":false}"));check(!owned&&phase==Phase.Idle,"hardware guard");
        Change(Phase.Checking);State(new Map{{"feiTouReady",false},{"feiTouAX203",true},{"mode","off"},{"radio","off"}});
        check(!owned&&phase==Phase.Idle,"adaptive guard takes precedence over the old flag");
        check(!AdapterReady(new Map())&&!AdapterReady(new Map{{"feiTouReady","True"}}),"require explicit readiness");
        cycle("error",()=>check(Ui<TextBlock>("Hint").Text==L("mismatch"),"localized error"));
        File.WriteAllText(Path.Combine(path,"languages-ok.txt"),"PASS 10 languages, keys and placeholders, OS locale fallback, idle, typed draft, file selection, ready, unanswered offer, 50% progress, completion, failure. "+String.Join(", ",Language.Codes));
        File.WriteAllText(Path.Combine(path,"ui-ok.txt"),"PASS: idle, adaptive and legacy guards, simulated Intel, Realtek and MediaTek, on, active discovery with empty draft, visible recipient panel, two choices, no automatic selection, lost peer, explicit send by ID, link recovery, retry limit, generation guard, receiving, first TCP connection, explicit offer, accepted, progress, saved, off");
    }
#if !COMPANION
    static int Recover(){
        if(!Prompt(null,L("recoverTitle"),L("recoverAsk"),true))return 0;
        var ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        using(var p=Process.Start(new ProcessStartInfo(ps,"-NoProfile -NonInteractive -File "+Wire.Arg(Path.Combine(Wire.Root,"restore.ps1"))){UseShellExecute=true,Verb="runas"})){
            p.WaitForExit();Prompt(null,L("app"),p.ExitCode==0?L("recoverOk"):L("recoverFail"),false);return p.ExitCode;
        }
    }
#endif
    [STAThread] static int Main(string[] args){
        // The installer reuses this executable before the service exists.
        // Stay out of all normal startup, tray, preference and radio paths.
        if(args.Length==2 && args[0]=="--setup-check")return SetupDiagnostics.Run(args[1]);
        bool test=args.Length==2&&(args[0]=="--selftest"||args[0]=="--ui-test");
        try{
            Language.Init(test);
#if COMPANION
            if((!test||args[0]=="--selftest")&&!Wire.RuntimeAvailable()){
                if(test)throw new InvalidOperationException(L("needsInstall"));
                Prompt(null,L("app"),L("needsInstall"),false);return 1;
            }
#endif
            if(test){
                string dir=Path.GetFullPath(args[1]);Directory.CreateDirectory(dir);
                SetupDiagnostics.SelfTest(dir);
                new Desktop(true).TestStates(dir);if(args[0]=="--selftest")LoopTest.Run(dir);return 0;
            }
#if !COMPANION
            if(args.Length==1&&args[0]=="--recover")return Recover();
#else
            if(args.Length!=0)return 1;
#endif
            using(var gate=new Mutex(true,AppLock,out bool first))
#if COMPANION
            using(var marker=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\FeiTou-83D2-desktop121",out bool newMarker))
#endif
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,ShowEvent)){
                if(!first){
                    show.Set();
#if COMPANION
                    if(newMarker)Prompt(null,L("app"),L("exitOld"),false);
#endif
                    return 0;
                }
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var desk=new Desktop(false);
                var listener=ThreadPool.RegisterWaitForSingleObject(show,(o,b)=>desk.w.Dispatcher.BeginInvoke(new Action(desk.Show)),null,-1,false);
                app.Exit+=(s,e)=>{listener.Unregister(null);desk.CloseTransport();desk.ReleaseStaged();desk.tray?.Dispose();};
                if(args.Length!=1||args[0]!="--tray")desk.Show();
                return app.Run();
            }
        }catch(Exception e){
            if(test){File.WriteAllText(Path.Combine(args[1],"failure.log"),e.ToString());return 1;}
            Prompt(null,L("app"),L("operationFail")+"\n"+e.Message,false);return 1;
        }
    }
}
