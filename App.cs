// SPDX-License-Identifier: GPL-2.0-only
using System;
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
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyProduct("飞投 · AirDrop for AX203")]
[assembly:AssemblyTitle("飞投")]

internal sealed class Desktop {
    const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AutoKey="FeiTouAX203";
    const string AppLock=@"Local\FeiTou-83D2-v1";
    const string ShowEvent=@"Local\FeiTou-83D2-show-v1";
    readonly string name="飞投 "+Environment.MachineName;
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
    ComboBox Devices=>Ui<ComboBox>("Devices");
    void Visible(string n,bool value){Ui<FrameworkElement>(n).Visibility=value?Visibility.Visible:Visibility.Collapsed;}
    void Set(string key,string value){Ui<TextBlock>(key).Text=value;}
    void Click(string key,Action a){Btn(key).Click+=(s,e)=>Guard(a);}
    static string Safe(string s)=>new string((s??"").Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).Take(96).ToArray());
    static string Size(long v)=>v>=1073741824?(v/1073741824.0).ToString("0.00")+" GB":v>=1048576?(v/1048576.0).ToString("0.0")+" MB":v>=1024?(v/1024.0).ToString("0.0")+" KB":v+" 字节";
    void Result(string heading,string hint){Set("Result",heading);Set("Detail",hint);}
    void Status(string label,string title,string hint,bool good=false){
        Set("Phase",label);Set("Heading",title);Set("Hint",hint);
        Ui<System.Windows.Shapes.Ellipse>("Light").Fill=new SolidColorBrush(good?Color.FromRgb(94,235,184):Color.FromRgb(182,206,255));
        if(tray!=null)tray.Text="飞投 · "+label;
    }
    void Progress(long done,long total){
        var bar=Ui<ProgressBar>("Bar");bar.IsIndeterminate=total<=0;bar.Value=total<=0?0:Math.Min(100,done*100.0/total);Visible("Bar",true);
    }
    void Post(int id,Action a){if(!w.Dispatcher.HasShutdownStarted)w.Dispatcher.BeginInvoke(new Action(()=>{if(id==epoch&&!exiting)Guard(a);}));}
    void Guard(Action a){try{a();}catch(Exception ex){Result("操作未完成",Safe(ex.Message));}}
    void Trace(string stage){
        if(testing)return;
        try{Directory.CreateDirectory(data);string f=Path.Combine(data,"session.log");if(File.Exists(f)&&new FileInfo(f).Length>512*1024)File.WriteAllText(f,""); File.AppendAllText(f,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+stage+Environment.NewLine,Wire.Utf8);}catch{}
    }
    void Show(){if(!w.IsVisible)w.Show();w.WindowState=WindowState.Normal;w.Activate();}
    void Alert(string msg){if(tray!=null && (!w.IsVisible||!w.IsActive))tray.ShowBalloonTip(3800,"飞投",msg,Forms.ToolTipIcon.Info);}
    static Stream Resource(string key)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(key);
    Desktop(bool test){
        testing=test;
        if (testing) name="飞投 PC"; // Use a neutral example name in public UI test images.
        using(var xml=Resource("Panel.xaml"))w=(Window)XamlReader.Load(xml);
        using(var icon=Resource("FeiTou.ico"))w.Icon=BitmapFrame.Create(icon,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        if(!testing)w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height-16);
        Set("Computer","本机名称   "+name);Btn("Folder").ToolTip=folder;
        Click("Toggle",()=>{if(phase==Phase.Idle)Begin(false);else if(!Busy||Confirm("结束投送会中断当前传输。仍要结束吗？"))Stop(false);});
        Click("Retry",()=>{if(phase==Phase.Idle)Begin(true);else if(!Busy && Confirm("请先在 iPhone 上取消当前投送。将重新建立连接并固定到信道 6，期间 Wi-Fi 仍可能中断。继续吗？"))Stop(true);});
        Click("Folder",()=>{Directory.CreateDirectory(folder);Process.Start(new ProcessStartInfo("explorer.exe",Wire.Arg(folder)){UseShellExecute=true});});
        Click("Allow",()=>Respond(true));Click("Deny",()=>Respond(false));
        Click("Pick",()=>{var dlg=new OpenFileDialog{Multiselect=true,Title="选择要隔空投送的文件",CheckFileExists=true};if(dlg.ShowDialog(w)==true)Choose(dlg.FileNames);});
        Click("Clear",()=>Choose(new string[0]));Click("Send",SendNow);
        Click("Copy",()=>{if(!string.IsNullOrEmpty(copyValue)){Clipboard.SetText(copyValue);Btn("Copy").Content="已复制";}});
        Click("Quit",Quit);
        Click("Help",()=>MessageBox.Show(w,"从 iPhone 发送\n打开无线局域网和蓝牙，关闭个人热点。电脑开启投送后，从 iPhone 分享菜单进入隔空投送，选择「"+name+"」，再在电脑上确认接收。\n\n发往 iPhone\n在手机上允许「所有人（10 分钟）」，保持亮屏。拖入文件或输入文字，选中手机后发送。一般文字将作为 UTF-8 文本文件发送。若系统要求陌生人代码，本版暂无法完成此验证。\n\n一直等待时\n先在手机取消，再点兼容重试，重新选择电脑。大量视频建议先测试一条。关闭窗口会收进托盘。若需立即恢复 Wi-Fi，请点结束投送。\n\n阶段记录在 "+Path.Combine(data,"session.log"),"飞投帮助",MessageBoxButton.OK,MessageBoxImage.Information));
        Editor.TextChanged+=(s,e)=>Refresh();
        Devices.SelectionChanged+=(s,e)=>Refresh();
        w.PreviewDragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)&&!Busy?DragDropEffects.Copy:DragDropEffects.None;e.Handled=e.Data.GetDataPresent(DataFormats.FileDrop);};
        w.PreviewDrop+=(s,e)=>{if(!Busy&&e.Data.GetDataPresent(DataFormats.FileDrop)){e.Handled=true;Guard(()=>Choose((string[])e.Data.GetData(DataFormats.FileDrop)));}};
        w.Closing+=(s,e)=>{if(!exiting&&!testing){e.Cancel=true;w.Hide();Alert(phase==Phase.Idle?"已收进托盘，待机不占用无线网卡。":"投送仍在进行，点击托盘图标可返回或结束。");}};
        var login=Ui<CheckBox>("AtLogin");
        if(!test){
            using(var k=Registry.CurrentUser.OpenSubKey(RunPath))login.IsChecked=k?.GetValue(AutoKey)!=null;
            login.Click+=(s,e)=>{try{using(var k=Registry.CurrentUser.CreateSubKey(RunPath)){
                if(login.IsChecked==true)k.SetValue(AutoKey,Wire.Arg(Assembly.GetExecutingAssembly().Location)+" --tray");else k.DeleteValue(AutoKey,false);
            }}catch{login.IsChecked=login.IsChecked!=true;Result("未能修改登录设置","请检查当前用户的权限。");}};
            tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text="飞投 · 待机",Visible=true};
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("打开飞投",null,(s,e)=>Show());menu.Items.Add("退出飞投",null,(s,e)=>Quit());
            tray.ContextMenuStrip=menu;tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Show();};
            tray.BalloonTipClicked+=(s,e)=>Show();timer.Tick+=(s,e)=>Guard(Tick);timer.Start();
        }
        Refresh();
    }
    bool Confirm(string msg)=>MessageBox.Show(w,msg,"飞投",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Quit(){
        if(Busy&&!Confirm("仍有传输进行中，退出会中断本次传输。继续吗？"))return;
        exiting=true;timer.Stop();CloseTransport();if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}Application.Current.Shutdown();
    }
    void Choose(string[] paths){
        if(Busy)return;
        if(paths.Any(x=>!File.Exists(x)||x.StartsWith(@"\\"))) {Result("请选择本地文件","暂不支持文件夹或网络共享路径。");return;}
        selected=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Set("Names",selected.Length==0?"":selected.Length+" 个文件  ·  "+Safe(Path.GetFileName(selected[0]))+(selected.Length>1?" 等":""));Refresh();
    }
    void Refresh(){
        Visible("Outgoing",receiving==null);Visible("Selection",selected.Length>0);Visible("Editor",selected.Length==0);
        Visible("Placeholder",selected.Length==0&&Editor.Text.Length==0);
        Btn("Pick").IsEnabled=Btn("Clear").IsEnabled=Editor.IsEnabled=!Busy;
        bool canLook=phase==Phase.Active&&ready&&!finished;
        if(canLook && HasContent!=wantLook && !Busy && engine!=null){wantLook=HasContent;Command(new {@do="look",on=wantLook});}
        bool showPeers=canLook&&peers.Count>0&&HasContent;
        Visible("Devices",showPeers);Visible("Scan",!showPeers);
        Set("Scan",canLook?(HasContent?"请在 iPhone 上允许「所有人（10 分钟）」":"添加文件或文字后查找 iPhone"):"投送开启后可查找附近的 iPhone");
        Btn("Send").IsEnabled=sending!=null||(showPeers&&Devices.SelectedIndex>=0&&!Busy);
        Btn("Send").Content=sending==null?"发送":"取消发送";
        Btn("Toggle").IsEnabled=phase!=Phase.Ending;
        Btn("Toggle").Content=phase==Phase.Idle?"开启隔空投送":phase==Phase.Ending?"正在结束…":"结束投送，恢复 Wi-Fi";
        Btn("Retry").IsEnabled=!Busy&&!finished;
        Visible("Retry",phase==Phase.Active&&!compat&&!Busy&&!finished||phase==Phase.Idle&&retryHint);
    }
    bool retryHint;
    void UpdatePeers(){
        var old=Devices.SelectedItem is KeyValuePair<string,string> kv?kv.Key:null;
        Devices.ItemsSource=peers.ToArray();Devices.SelectedIndex=peers.Count==0?-1:Math.Max(0,peers.Keys.ToList().IndexOf(old));Refresh();
    }
    void Change(Phase p){phase=p;entered=Now;Trace("state "+p);Refresh();}
    void Begin(bool fallback){
        if(phase!=Phase.Idle||!Confirm("这台电脑只有一张 AX203 无线网卡。开启投送会临时占用它，Wi-Fi 和 Clash Party 连接可能断开。传完或空闲超时后自动归还网卡。\n\n现在开启"+(fallback?"兼容模式":"隔空投送")+"吗？"))return;
        retryHint=false;compat=fallback;restarting=false;OpenControl();
    }
    void OpenControl(){
        int id=++epoch;
        Change(Phase.Checking);Status("正在检查","检查无线服务","确认设备与驱动匹配后才会启用投送。");
        pipe=new Control();pipe.Connect(m=>Post(id,()=>State(m)),why=>Post(id,()=>Fail(why)));
    }
    bool Ctrl(object cmd){
        if(testing)return true;
        try{pipe.Send(cmd);return true;}catch{Fail("与无线服务的通信中断，请检查 Wi-Fi 是否已恢复。");return false;}
    }
    void StartSession(){
        owned=true;ready=firstContact=answered=wantLook=finished=tlsError=false;lastHold=contact=linkFail=0;
        Change(Phase.Starting);
        Status("正在开启",compat?"正在建立兼容连接":"正在建立投送连接","等待无线接口和接收端同时就绪，请先不要在手机上选择电脑。");
        if(!Ctrl(new {@do="client-open"})||!Ctrl(new {@do="pin-channel",channel=compat?6:0}))return;
        Ctrl(new {@do="mode",mode="ondemand"});
    }
    void State(Map m){
        string radio=m.Get("radio");
        bool off=radio=="off"&&!m.Yes("modeChanging")&&m.Get("mode")=="off";
        if(!m.Yes("feiTouAX203")){Fail("服务或网卡与本机专版不匹配，已取消投送。");return;}
        if(phase==Phase.Checking){
            if(!off&&radio!="error"){Fail("无线服务仍在忙。请等网卡恢复后重试。");return;}
            StartSession();return;
        }
        if(phase==Phase.Ending){if(off)Returned();return;}
        if(phase==Phase.Idle)return;
        if(radio=="error"){Fail("无线驱动未能就绪。请检查 Wi-Fi，必要时使用开始菜单的应急恢复。");return;}
        if(phase==Phase.Starting&&radio=="on"&&m.Get("mode")=="ondemand"){
            int id=epoch;
            try{
                if(!testing)engine=new Air(name,folder,Path.Combine(data,"keys"),m=>Post(id,()=>Event(m)),line=>Post(id,()=>Diag(line)),()=>Post(id,()=>{if(phase==Phase.Active)Fail("接收引擎退出。请重新开启投送。");}));
                Change(Phase.Active);Status("正在启动","正在打开接收端","等待隔空投送接口就绪。");linkFail=Now;
            }catch(Exception e){Fail("无法启动投送组件。"+Safe(e.Message));return;}
        }
        if(phase==Phase.Active){
            if(off){if(Busy)Result("传输中断","无线服务已经停止，请核对已保存的文件。");Returned();return;}
            if(m.Get("mode")=="off"){Stop(false);return;}
            Set("Channel",(compat?"兼容模式":"AX203")+(m.Num("channel")>0?"  ·  信道 "+m.Get("channel"):""));
        }
    }
    void Stop(bool retry){
        if(phase==Phase.Idle||phase==Phase.Ending)return;
        restarting=retry;
        if(!owned){CloseTransport();Reset();Status("待机","已取消开启","没有接管无线网卡。");return;}
        Change(Phase.Ending);Status("正在结束","正在归还无线网卡","请稍候，Windows 将重新管理 Wi-Fi。");
        HideOffer();Visible("Bar",false);
        if(!Ctrl(new {@do="mode",mode="off"}))return;
        ShutdownEngine();
    }
    void ShutdownEngine(){
        Air current=engine;engine=null;current?.Dispose();
        if(tempFile!=null){try{File.Delete(tempFile);}catch{}tempFile=null;}
    }
    void CloseTransport(){
        epoch++;
        if(pipe!=null){
            try{if(owned){pipe.Send(new {@do="mode",mode="off"});pipe.Send(new {@do="client-quit"});}}catch{}
            pipe.Dispose();pipe=null;
        }
        ShutdownEngine();owned=false;
    }
    void Reset(){
        ready=answered=finished=false;receiving=sending=null;peers.Clear();HideOffer();Visible("Bar",false);Change(Phase.Idle);UpdatePeers();Set("Channel","Intel AX203");
    }
    void Returned(){
        bool again=restarting;restarting=false;
        CloseTransport();Reset();
        if(again){compat=true;OpenControl();return;}
        Status("待机","投送已结束","Windows 已接管无线网卡。Wi-Fi 和代理连接可能还需要几秒钟恢复。");
    }
    void Fail(string detail){
        bool wasActive=owned;restarting=false;Trace("fault "+(int)phase);CloseTransport();retryHint=wasActive;Reset();
        Status("需要检查","本次投送未完成",detail);
        Result("排查提示",wasActive?"已请求归还网卡。如果 Wi-Fi 未恢复，请退出飞投，再使用开始菜单中的应急恢复。":"请检查是否已正确安装本机专版。未开启投送。");
    }
    void WaitForPeer(){
        if(Busy||finished||!ready)return;
        Status(compat?"兼容模式 · 可接收":"可接收","选择「"+name+"」","在 iPhone 上分享文件并选择「隔空投送」。空闲约 4 分钟后会结束投送。",true);
    }
    void Tick(){
        if(phase==Phase.Idle)return;
        double elapsed=Now-entered;
        if(phase==Phase.Checking){if(elapsed>10)Fail("服务检查超时，未启动投送。");return;}
        if(phase==Phase.Starting&&elapsed>38){Fail("无线驱动启动超时，已请求归还网卡。");return;}
        if(phase==Phase.Ending&&elapsed>36){Fail("尚未确认无线网卡已归还。请检查 Wi-Fi 或使用应急恢复。");return;}
        if(Now-lastPoll>=1.5){lastPoll=Now;if(!Ctrl(new {@do="status"}))return;}
        if(phase!=Phase.Active)return;
        if(finished){if(Now-lastAction>7)Stop(false);return;}
        if(!ready&&Now-linkFail>18){Fail("等待无线接口超时。请检查蓝牙和驱动，再试兼容模式。");return;}
        if(!ready)return;
        if(!Busy&&firstContact&&Now-contact>25){
            if(Now-contact>125){retryHint=true;Result("手机没有发出文件请求","请在手机取消后重试。若仍然卡住，先只发一张照片。");Stop(false);return;}
            Status("连接已建立 · "+(int)(Now-contact)+" 秒",tlsError?"连接协商未完成":"仍在等手机发出请求",
                compat?"若手机一直显示等待，请取消后重新选择电脑，或先发一张照片。":"可先在手机上取消，再点「兼容重试」。如果正在准备视频，可以继续等待。");
        }
        if(Busy&&Now-lastAction>128){retryHint=true;Result("传输超时","长时间没有进度。请核对实际保存的文件后重新投送。");Stop(false);}
    }
    void Diag(string line){
        if(phase!=Phase.Active||Busy||finished)return;
        if(!firstContact&&line.IndexOf("connection from [",StringComparison.OrdinalIgnoreCase)>=0){
            contact=Now;firstContact=true;Trace("tcp-connected");Hold(true);if(phase!=Phase.Active)return;
            Status("已连接","等待手机提交文件","连接已到达电脑。手机可能正在准备照片或视频，收到请求后会在这里显示。",true);
        }
        if(line.IndexOf("TLS handshake",StringComparison.OrdinalIgnoreCase)>=0&&line.Contains("failed")){tlsError=true;Trace("tls-failed");}
    }
    void Hold(bool force=false){
        lastAction=Now;
        if(force||Now-lastHold>=3){lastHold=Now;Ctrl(new {@do="touch"});}
    }
    void Done(string title,string detail,bool error=false){
        receiving=sending=null;answered=false;firstContact=false;lastAction=Now;finished=true;retryHint=error;
        Trace(error?"ended-incomplete":"completed");
        if(tempFile!=null){try{File.Delete(tempFile);}catch{}tempFile=null;}
        HideOffer();Visible("Bar",false);Result(title,detail);
        Status(error?"未完成":"已结束",title,"即将归还网卡，Windows 将自动尝试重新连接 Wi-Fi。",!error);
        Alert(title);Refresh();Ctrl(new {@do="transfer-done"});
    }
    bool Command(object cmd){
        if(testing)return true;
        try{engine.Send(cmd);return true;}catch{Fail("投送引擎没有响应。请重新开启。");return false;}
    }
    void HideOffer(){Visible("Invite",false);Set("Offer","");Set("OfferDetail","");}
    void Respond(bool accept){
        string id=receiving;if(id==null||answered)return;
        answered=true;HideOffer();if(!Command(new {@do="answer",id,accept}))return;
        if(accept){Status("已同意","等待文件传入","请让 iPhone 保持亮屏。准备大视频可能需要一些时间。",true);Hold(true);}
        else Done("已拒绝接收","未保存这次投送的文件。");
    }
    void Offer(Map m){
        string id=m.Get("id");
        if(id.Length==0)return;
        if(Busy||finished){if(receiving!=id)Command(new {@do="answer",id,accept=false});return;}
        object[] files=m.List("files");object[] urls=m.List("urls");
        rxTotal=m.Num("total");receiving=id;answered=false;
        receivedLink=urls.Length>0?Convert.ToString(urls[0]):null;
        string summary=files.Length>0?files.Length+" 个文件"+(rxTotal>0?" · "+Size(rxTotal):""):urls.Length+" 个链接";
        string sender=Safe(m.Get("sender","附近的设备"));
        string preview=String.Join("、",files.OfType<Map>().Take(2).Select(f=>Safe(f.Get("name"))));
        if(files.Length>2)preview+=" 等";
        Set("Offer",sender+" 想发送 "+summary);Set("OfferDetail",preview.Length>0?preview:Safe(receivedLink));
        Status("收到请求","确认这次投送","请核对发送者和文件，只接收你认识的设备发来的内容。",true);
        Visible("Invite",true);Refresh();Trace("ask files="+files.Length+" bytes="+rxTotal);Hold(true);
        if(!testing){Alert("收到新的隔空投送请求");Show();Btn("Allow").BringIntoView();}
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
        Btn("Copy").Content=receivedLink==null?"复制文字":"复制链接";Visible("Copy",!string.IsNullOrEmpty(copyValue));receivedLink=null;
    }
    void Event(Map m){
        if(phase!=Phase.Active)return;
        string type=m.Get("event"),id=m.Get("id"),state=m.Get("state");
        long done=m.Num("done"),total=m.Num("total");
        if(type!="incoming"&&type!="peer"&&type!="peer_gone"&&type!="send")Trace("event "+Safe(type));
        switch(type){
            case "link": if(!m.Yes("up")&&ready)LostLink();break;
            case "receiving":
                if(m.Yes("on")){ready=true;WaitForPeer();Refresh();}else if(ready)LostLink();
                break;
            case "peer":if(id.Length!=0){peers[id]=Safe(m.Get("name","iPhone"));UpdatePeers();}break;
            case "peer_gone":peers.Remove(id);UpdatePeers();break;
            case "asked":Offer(m);break;
            case "answered":
                if(receiving==id&&m.Get("how")!="accepted")Done("接收请求已结束","请求已过期、被拒绝或已由手机取消。",true);break;
            case "incoming":
                if(receiving!=id||!answered)break;
                if(total<=0)total=rxTotal;
                Progress(done,total);Status("接收中","正在保存到电脑",Size(done)+(total>0?" / "+Size(total):"")+"   ·   请让手机保持亮屏。",true);
                Hold();break;
            case "stored":
                if(receiving!=id||!answered)break;
                object[] names=m.List("names");Remember(m,names);
                Done("已保存 "+names.Length+" 项",String.Join("、",names.Take(2).Select(x=>Safe(x as string)))+(names.Length>2?" 等":"")+"   ·   飞投接收");break;
            case "lost":
                if(receiving==id)Done("接收中断",m.Get("reason").Contains("before upload")?"请求已确认，手机在上传前断开了连接。可以先发一张照片再重试。":"传输未完成，请检查接收文件夹后重新投送。",true);break;
            case "send":
                if(sending!=id)break;
                if(state=="sent"){string label=selected.Length>0?selected.Length+" 个文件":"文字或网址";sending=null;if(selected.Length>0)Choose(new string[0]);else Editor.Clear();Done("发送成功",label+" 已送达。");}
                else if(state=="failed"||state=="refused"||state=="declined"||state=="cancelled")Done("未发送完成",state=="declined"?"对方拒绝了投送。":state=="cancelled"?"已取消发送。":"请确认手机亮屏且允许接收。若要求陌生人代码，本版暂不支持。",true);
                else {if(state=="sending"){Progress(done,total);Status("发送中","正在发往手机",Size(done)+(total>0?" / "+Size(total):""),true);}else if(state=="finishing")Status("发送中","等待对方保存","请继续让手机保持亮屏。",true);Hold();}
                break;
            case "fatal":case "error":Fail("投送引擎报告异常，已请求归还无线网卡。请检查接收目录和剩余空间。");break;
        }
    }
    void LostLink(){
        ready=false;linkFail=Now;wantLook=false;peers.Clear();UpdatePeers();Trace("link-down");
        Status("连接中断","正在等待无线接口恢复","如果连接未恢复，程序将自动结束投送。");
    }
    void SendNow(){
        if(sending!=null){Command(new {@do="cancel",id=sending});return;}
        if(!ready||Busy||finished||!HasContent||!(Devices.SelectedItem is KeyValuePair<string,string> peer))return;
        string[] files=selected;string text=Editor.Text;
        string id="s"+Guid.NewGuid().ToString("N").Substring(0,12);
        object cmd;
        if(files.Length==0&&Uri.TryCreate(text.Trim(),UriKind.Absolute,out Uri addr)&&(addr.Scheme=="https"||addr.Scheme=="http")&&!text.Trim().Any(Char.IsWhiteSpace)){
            cmd=new {@do="send",id,peer=peer.Key,urls=new[]{addr.AbsoluteUri}};
        }else{
            if(files.Length==0){
                string dir=Path.Combine(data,"outbox");Directory.CreateDirectory(dir);
                tempFile=Path.Combine(dir,"文字-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+id.Substring(1,5)+".txt");
                using(var fs=new FileStream(tempFile,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(fs,Wire.Utf8))writer.Write(text);
                files=new[]{tempFile};
            }
            if(files.Any(f=>!File.Exists(f))){Result("未找到文件","请重新选择要发送的文件。");return;}
            cmd=new {@do="send",id,peer=peer.Key,files};
        }
        sending=id;Refresh();Status("发送请求","等待 "+peer.Value+" 接收","请在 iPhone 上确认投送。",true);Trace("outgoing");Hold(true);if(phase==Phase.Active)Command(cmd);
    }
    void Snapshot(string path){
        var body=(FrameworkElement)w.Content;
        body.Width=504;body.Height=668;
        body.Measure(new Size(504,668));body.Arrange(new Rect(0,0,504,668));body.UpdateLayout();
        var bmp=new RenderTargetBitmap(504,668,96,96,PixelFormats.Pbgra32);
        var bg=new DrawingVisual();using(var dc=bg.RenderOpen())dc.DrawRectangle(w.Background,null,new Rect(0,0,504,668));
        bmp.Render(bg);bmp.Render(body);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(path))png.Save(f);
    }
    void TestStates(string path){
        Action<bool,string> check=(ok,msg)=>{if(!ok)throw new Exception(msg);};
        Snapshot(Path.Combine(path,"idle.png"));
        Change(Phase.Checking);
        State(Wire.Parse(@"{""feiTouAX203"":true,""radio"":""off"",""mode"":""off""}"));
        check(phase==Phase.Starting&&!ready,"unexpected initial");
        State(Wire.Parse(@"{""feiTouAX203"":true,""radio"":""on"",""mode"":""ondemand"",""channel"":6}"));
        Event(Wire.Parse(@"{""event"":""ready""}"));check(!ready,"false ready");
        Event(Wire.Parse(@"{""event"":""receiving"",""on"":true}"));
        Diag("INFO connection from [fe80::1]:64000");
        check(firstContact&&!Busy&&ready,"connection");
        Event(Wire.Parse(@"{""event"":""asked"",""id"":""r1"",""sender"":""iPhone"",""files"":[{""name"":""海边.mov""},{""name"":""云朵.mov""}],""total"":58654321,""waits"":true}"));
        check(Busy&&!answered&&Ui<Border>("Invite").Visibility==Visibility.Visible,"prompt");
        Snapshot(Path.Combine(path,"invite.png"));Respond(true);
        Event(Wire.Parse(@"{""event"":""incoming"",""id"":""r1"",""done"":20480,""total"":40960}"));
        check(Ui<ProgressBar>("Bar").Value==50,"progress");
        Event(Wire.Parse(@"{""event"":""stored"",""id"":""r1"",""names"":[""海边.mov"",""云朵.mov""]}"));
        check(finished&&!Busy,"done");Returned();check(phase==Phase.Idle&&!owned,"return");
        Change(Phase.Checking);State(Wire.Parse(@"{""feiTouAX203"":false}"));check(!owned&&phase==Phase.Idle,"hardware guard");
        File.WriteAllText(Path.Combine(path,"ui-ok.txt"),"PASS: idle, guard, on, receiving, first TCP connection, explicit offer, accepted, progress, saved, off");
    }
    static int Recover(){
        if(MessageBox.Show("仅在 Wi-Fi 无法恢复时使用。请退出飞投。继续会停用投送服务，并尝试归还无线网卡。以后需要重新启用服务才能投送。继续吗？","飞投 · 应急恢复",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 0;
        var ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        using(var p=Process.Start(new ProcessStartInfo(ps,"-NoProfile -NonInteractive -File "+Wire.Arg(Path.Combine(Wire.Root,"restore.ps1"))){UseShellExecute=true,Verb="runas"})){
            p.WaitForExit();MessageBox.Show(p.ExitCode==0?"已检查 Intel 无线网卡，投送服务已停用。":"恢复未完成。请保留安装目录和备份，检查设备管理器中的 Intel 无线网卡。","飞投");return p.ExitCode;
        }
    }
    [STAThread] static int Main(string[] args){
        bool test=args.Length==2&&(args[0]=="--selftest"||args[0]=="--ui-test");
        try{
            if(test){
                string dir=Path.GetFullPath(args[1]);Directory.CreateDirectory(dir);
                new Desktop(true).TestStates(dir);if(args[0]=="--selftest")LoopTest.Run(dir);return 0;
            }
            if(args.Length==1&&args[0]=="--recover")return Recover();
            using(var gate=new Mutex(true,AppLock,out bool first))
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,ShowEvent)){
                if(!first){show.Set();return 0;}
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var desk=new Desktop(false);
                var listener=ThreadPool.RegisterWaitForSingleObject(show,(o,b)=>desk.w.Dispatcher.BeginInvoke(new Action(desk.Show)),null,-1,false);
                app.Exit+=(s,e)=>{listener.Unregister(null);desk.CloseTransport();desk.tray?.Dispose();};
                if(args.Length!=1||args[0]!="--tray")desk.Show();
                return app.Run();
            }
        }catch(Exception e){
            if(test){File.WriteAllText(Path.Combine(args[1],"failure.log"),e.ToString());return 1;}
            MessageBox.Show("操作未完成。\n"+e.Message,"飞投",MessageBoxButton.OK,MessageBoxImage.Error);return 1;
        }
    }
}
