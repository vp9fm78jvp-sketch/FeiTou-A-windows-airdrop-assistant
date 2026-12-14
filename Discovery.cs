// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.IO;
using static Language;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal sealed partial class Desktop {
    // A control session can own several successive engines. Never deliver a queued
    // callback from a retired listener to its successor, even inside the same session.
    int engineEpoch,autoRestarts,boundIndex;
    long boundRadio,peerHint,hiddenPeers;
    double searchSince,retryAt,lastSample,lastRadioTrace,bindingProof;
    bool radioOn,reopened,mdnsFailed,paused,searchFailed,slowSearch,linkDropped,retiring;
    bool? beacon;
    string lastRadio,sendStage,pendingReason;
    const int MaxAutomaticRestarts=2;

    void ResetDiscovery(){
        boundRadio=peerHint=0; boundIndex=autoRestarts=0;
        radioOn=reopened=retiring=false;lastSample=lastRadioTrace=-10;
        lastRadio=sendStage=null;retryAt=0;
    }

    // Read only the public interface index. Do not alter the default route,
    // select a VPN adapter or change network configuration.
    int ReadAwdlIndex(){
        if(testing)return 0;
        try{
            foreach(var iface in NetworkInterface.GetAllNetworkInterfaces())
                if(String.Equals(iface.Name,"awdl0",StringComparison.OrdinalIgnoreCase))
                    return iface.GetIPProperties().GetIPv6Properties()?.Index??0;
        }catch(NetworkInformationException){}catch(NotSupportedException){}
        return 0;
    }
    bool CurrentEngine(int run)=>run==engineEpoch&&phase==Phase.Active;
    void OpenEngine(bool refresh){
        if(Busy||finished||phase!=Phase.Active||retiring)return;
        var prior=DetachEngine();
        recipientLeft=false;reopened=refresh;ready=wantLook=firstContact=tlsError=false;
        mdnsFailed=paused=searchFailed=slowSearch=linkDropped=false;beacon=null;
        retryAt=0;bindingProof=-10;hiddenPeers=0;linkFail=searchSince=Now;
        peers.Clear();UpdatePeers();
        Status(refresh?T("refreshing"):T("launch"),refresh?T("refreshing"):T("opening"),
               refresh?T("refreshHint"):T("waitInterface"));
        int id=epoch,run=engineEpoch;
        Action<Action> post=a=>Post(id,()=>{if(CurrentEngine(run))a();});
        Action launch=()=>{
            retiring=false;linkFail=Now;
            try{
                if(!testing)engine=new Air(name,folder,Path.Combine(data,"keys"),
                    m=>post(()=>Event(m)),line=>post(()=>Diag(line)),()=>post(()=>Fail(T("engineExit"))));
            }catch(Exception e){Fail(T("engineFail",Safe(e.Message)));return;}
            Trace("engine generation="+run+" refresh="+refresh);
        };
        if(prior==null){launch();return;}
        // Leave time for discovery to withdraw its records before rebinding the
        // port. Keep Stop responsive and re-check both epochs on the dispatcher.
        retiring=true;
        System.Threading.ThreadPool.QueueUserWorkItem(_=>{
            try{prior.Close(8000);}catch(Exception){post(()=>Fail(T("engineExit")));return;}
            post(launch);
        });
    }
    void Search(){
        if(wantLook||finished||Busy||phase!=Phase.Active)return;
        wantLook=true;searchSince=Now;
        Trace("look-start");
        Command(new {@do="look",on=true});
    }
    bool CanRescan=>phase==Phase.Active&&radioOn&&!Busy&&!finished&&(ready||mdnsFailed)
                    &&(!firstContact||Now-contact>25);
    void Rescan(){
        if(!CanRescan)return;
        Trace("refresh manual");
        OpenEngine(true);
    }
    void ScheduleRecovery(string reason){
        if(Busy||finished||phase!=Phase.Active||retiring)return;
        if(retryAt>0){
            if(reason=="announcer"||(reason=="browser"&&pendingReason=="binding"))pendingReason=reason;
            return;
        }
        if(autoRestarts>=MaxAutomaticRestarts){
            Trace("refresh limit");
            if(!firstContact&&reason=="announcer")Status(T("attention"),T("reconnecting"),T("discoverFail"));
            Refresh();return;
        }
        Trace("refresh pending "+reason);
        pendingReason=reason;retryAt=Now+1.5;
    }
    // The engine may already have recovered the new interface by itself.
    // A live peer is proof for a binding change, not for an announcer failure.
    void BindingResponded(){
        bindingProof=Now;
        if(retryAt>0&&pendingReason=="binding"){
            retryAt=0;Trace("binding recovered");
        }
    }
    // Called only with a service snapshot. The generation also increments when
    // releasing the device, so compare it only while still in on-demand mode.
    void ObserveRadio(Map m,bool initial){
        string radio=m.Get("radio");
        radioOn=radio=="on"&&m.Get("mode")=="ondemand"&&!m.Yes("modeChanging");
        long generation=m.Num("radioGeneration");
        long hint=m.Num("peerHint");
        string summary=(radio=="on"||radio=="starting"||radio=="off"?radio:"transition")
            +" generation="+generation+" ch="+m.Num("channel")+" pin="+m.Num("pinChannel")
            +" hint="+hint+" deaf="+m.Yes("deaf");
        if(summary!=lastRadio||Now-lastRadioTrace>=5){
            lastRadio=summary;lastRadioTrace=Now;
            Trace("radio "+summary+" awdl="+m.Num("rxAwdl")+" addressed="+m.Num("rxAddressed")
                +" unicast="+m.Num("awdlUnicast"));
        }
        if(peerHint!=hint){peerHint=hint;RenderActions();}
        if(!radioOn){Refresh();return;}
        int index=0;
        if(initial||Now-lastSample>=2||generation!=boundRadio){
            index=ReadAwdlIndex();lastSample=Now;
        }
        ObserveBinding(generation,index);
        Refresh();
    }
    void ObserveBinding(long generation,int index){
        bool newRadio=boundRadio>0&&generation>0&&generation!=boundRadio;
        bool newIndex=boundIndex>0&&index>0&&boundIndex!=index;
        if(newRadio)boundIndex=0;
        if(generation>0)boundRadio=generation;
        if(index>0)boundIndex=index;
        if(!newRadio&&!newIndex)return;
        Trace("binding changed radio="+newRadio+" interface="+newIndex);
        if(Busy||finished||(firstContact&&!linkDropped))return;
        if(linkDropped&&Now-bindingProof<3)return;
        ScheduleRecovery("binding");
    }
    void DiscoveryTick(){
        if(retryAt>0&&Now>=retryAt&&radioOn){
            retryAt=0;
            if(!Busy&&!finished&&!firstContact){
                if(pendingReason=="browser"&&!searchFailed)return;
                ++autoRestarts;Trace("refresh automatic "+autoRestarts);
                if(pendingReason=="browser"){
                    if(!Command(new {@do="look",on=false}))return;
                    wantLook=false;slowSearch=false;Search();return;
                }
                OpenEngine(true);return;
            }
        }
        if(ready&&!slowSearch&&Now-searchSince>15){slowSearch=true;Refresh();}
        if(Btn("Rescan").IsEnabled!=CanRescan)Refresh();
    }
    Phrase ScanHint(){
        if(mdnsFailed||paused||searchFailed)return T("discoverFail");
        if(compat&&(peerHint==44||peerHint==149))return T("channelHint",peerHint);
        if(hiddenPeers>0)return T("peerHidden");
        if(beacon==false)return T("bleUnavailable");
        return T(slowSearch?"noPeer":"discovering");
    }
    void DiscoveryEvent(Map m){
        if(m.Get("event")=="unwilling"){
            // halt() always resets this count to zero. It is not a rejection.
            hiddenPeers=Math.Max(0,m.Num("count"));
            Trace("hidden count="+hiddenPeers);
        }else{
            bool on=m.Yes("on");
            beacon=on&&m.ContainsKey("beacon")?(bool?)m.Yes("beacon"):null;
            searchFailed=!on&&m.Get("why").Length>0;
            Trace("looking on="+on+" beacon="+(beacon?.ToString()??"unknown")+" fault="+searchFailed);
            if(searchFailed)ScheduleRecovery("browser");
        }
        RenderActions();
    }
    // Only fixed categories and counters reach session.log. Never persist engine
    // lines, which can contain addresses, peer identities or destination paths.
    static string DiagnosticValue(string value,params string[] known){
        return String.IsNullOrEmpty(value)?"none":Array.IndexOf(known,value)>=0?value:"other";
    }
    void DiscoveryDiagnostic(string line){
        if(line.Contains("mdns: cannot open the socket on interface")){
            mdnsFailed=true;Trace("mdns bind-failed");
            if(!firstContact)Status(T("attention"),T("reconnecting"),T("discoverFail"));
            ScheduleRecovery("announcer");
            Refresh();
        }else if(line.Contains("mdns:")&&line.Contains("asked for")){BindingResponded();Trace("mdns query");}
        else if(line.Contains("pausing discovery")){
            paused=true;Trace("mdns paused");
            if(!firstContact)Status(T("disconnected"),T("reconnecting"),T("refreshHint"));
            Refresh();
        }else if(line.Contains("responding again")){
            paused=false;BindingResponded();Trace("mdns resumed");WaitForPeer();Refresh();
        }else if(line.Contains("does not answer yet"))Trace("probe waiting");
        else if(line.Contains("refuses this computer"))Trace("probe refused");
        else if(line.Contains("receiving address rotated"))Trace("address changed");
        else if(line.Contains("cannot look for receivers"))Trace("browser bind-failed");
        else if(line.Contains("no Bluetooth beacon"))Trace("beacon unavailable");
        else if(line.Contains("Bluetooth beacon re-pulsed"))Trace("beacon retry");
    }
    // All transitions below are synthetic. No pipe, radio or Bluetooth handle
    // is opened by Desktop(true). Advancing retryAt avoids wall-clock sleeps.
    void TestDiscovery(Action<bool,string> check){
        if(!testing)throw new InvalidOperationException();
        Action online=()=>Event(new Map{{"event","receiving"},{"on",true}});
        Action due=()=>{check(retryAt>0,"missing recovery");retryAt=Now;DiscoveryTick();};
        check(!HasContent&&wantLook&&CanRescan,"search did not start with an empty draft");
        check(DiagnosticValue("unexpected detail","gone")=="other","unfiltered diagnostic detail");
        int preparation=engineEpoch;
        Event(new Map{{"event","link"},{"up",false}});
        ObserveBinding(6,10);ObserveBinding(7,12);
        check(retryAt>0&&!ready,"missing changed binding");
        Event(new Map{{"event","peer"},{"id","early"},{"name","iPhone"}});
        check(peers.Count==1&&Devices.Visibility!=System.Windows.Visibility.Visible,"premature devices");
        online();
        check(Devices.Items.Count==1&&Devices.SelectedIndex==-1&&retryAt==0&&CurrentEngine(preparation),"early peer lost on bind");
        Event(new Map{{"event","peer_gone"},{"id","early"}});
        Event(new Map{{"event","looking"},{"on",false},{"why","test"}});
        due();
        check(ready&&wantLook&&CurrentEngine(preparation)&&autoRestarts==1,"browser retry replaced receiver");
        autoRestarts=0; // separate scenario for binding and listener failures
        Event(new Map{{"event","looking"},{"on",true},{"beacon",false}});
        check(ScanHint().ToString()==L("bleUnavailable"),"beacon status");
        Event(new Map{{"event","unwilling"},{"count",1}});
        check(ScanHint().ToString()==L("peerHidden"),"visibility status");
        Event(new Map{{"event","unwilling"},{"count",0}});
        Event(new Map{{"event","looking"},{"on",false}});
        check(hiddenPeers==0&&retryAt==0&&!searchFailed,"normal halt caused recovery");
        Event(new Map{{"event","looking"},{"on",true},{"beacon",true}});
        Event(new Map{{"event","peer"},{"id","p1"},{"name","iPhone"}});
        check(Devices.Visibility==System.Windows.Visibility.Visible&&!Btn("Send").IsEnabled,"empty peer picker");
        Editor.Text="test";
        check(!Btn("Send").IsEnabled,"need explicit receiver");
        Devices.SelectedIndex=0;
        check(Btn("Send").IsEnabled,"cannot send draft");
        Editor.Clear();
        check(wantLook&&Devices.SelectedIndex==0&&!Btn("Send").IsEnabled,"cleared draft lost peer");
        Editor.Text="draft";
        int former=engineEpoch;
        ObserveBinding(7,12);ObserveBinding(7,12);
        check(retryAt==0,"repeated snapshot");
        Event(new Map{{"event","link"},{"up",false}});
        check(!ready&&wantLook&&peers.Count==0,"stale link");
        ObserveBinding(9,0);ObserveBinding(9,16);online();due();
        check(!CurrentEngine(former)&&!ready&&autoRestarts==1&&Editor.Text=="draft","rebind failed");
        online();ObserveBinding(9,16);
        check(ready&&wantLook&&retryAt==0&&reopened,"rebind loop");
        Diag("mdns: cannot open the socket on interface 16");
        check(mdnsFailed&&ScanHint().ToString()==L("discoverFail"),"silent bind failure");
        due();online();
        Event(new Map{{"event","looking"},{"on",false},{"why","test"}});
        check(autoRestarts==MaxAutomaticRestarts&&retryAt==0&&searchFailed,"unbounded recovery");
        former=engineEpoch;Rescan();online();
        check(!CurrentEngine(former)&&!searchFailed&&wantLook&&Editor.Text=="draft","manual refresh");
        compat=true;peerHint=44;Refresh();
        check(ScanHint().ToString()==L("channelHint",44)&&Btn("Retry").Content.ToString()==L("autoRetry"),"pinned hint");
        compat=false;peerHint=0;Editor.Clear();
        searchSince=Now-16;DiscoveryTick();
        check(ScanHint().ToString()==L("noPeer"),"deadline");
        Diag("INFO connection from [fe80::1]:64000");former=engineEpoch;
        Rescan();ObserveBinding(10,17);online();
        check(firstContact&&!CanRescan&&CurrentEngine(former)&&retryAt==0,"interrupted TCP preparation");
    }
}
