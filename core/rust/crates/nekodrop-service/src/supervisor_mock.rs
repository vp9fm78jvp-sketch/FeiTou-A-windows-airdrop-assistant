// SPDX-License-Identifier: GPL-2.0-only
use super::*;
use crate::card_catalog::ChipKind;
#[derive(Default)]
struct Sim {
    saved_mode: Option<NetMode>,
    saved_peer_channel: i32,
    no_rotation: bool,
    ops: Vec<String>,
    lines: Vec<Output>,
    generation: u64,
    radio: bool,
    awdl: bool,
    proxy: bool,
    busy: bool,
    current: Option<WlanNetwork>,
    silent: bool,
    no_gateway: bool,
    restore_fail: bool,
    fail_proxy: bool,
}
pub struct MockHardwareBackend {
    instance_id: String,
    profile: AdapterProfile,
    sim: Mutex<Sim>,
}
impl MockHardwareBackend {
    pub fn new(chip: ChipKind) -> Self {
        Self {
            instance_id: r"PCI\mock".into(),
            profile: builtin_profiles()
                .into_iter()
                .find(|p| p.chip == chip)
                .unwrap(),
            sim: Default::default(),
        }
    }
    fn state(&self) -> std::sync::MutexGuard<'_, Sim> {
        self.sim.lock().unwrap_or_else(|e| e.into_inner())
    }
    fn record(&self, name: &str) {
        self.state().ops.push(name.into())
    }
    pub fn line(&self, line: &str) {
        let mut m = self.state();
        let generation = m.generation;
        m.lines.push(Output {
            generation,
            radio: true,
            line: line.into(),
        })
    }
    fn awdl_status(&self, rx: u64) {
        let mut m = self.state();
        let generation = m.generation;
        m.lines.push(Output {
            generation,
            radio: false,
            line: format!("peers 1 | rx action 42, data 24 | unicast rx {rx} | sync tree"),
        });
    }
    fn ordered(&self, ops: &[&str]) {
        let m = self.state();
        let mut all = m.ops.iter();
        for op in ops {
            assert!(all.any(|x| x == op), "missing {op} in {:?}", m.ops)
        }
    }
}
impl HardwareBackend for MockHardwareBackend {
    fn bind_pending(&self, _: &CardInfo) -> bool {
        false
    }
    fn background(&self, job: Box<dyn FnOnce() + Send>) -> Option<std::thread::JoinHandle<()>> {
        job();
        None
    }
    fn still_off_bus(&self, _: &CardInfo) -> bool {
        self.record("probe-off-bus");
        true
    }
    fn initialize(&self) -> Result<()> {
        self.record("initialize");
        Ok(())
    }
    fn known(&self) -> KnownNetworks {
        self.record("load");
        KnownNetworks::memory()
    }
    fn persist(&self, cfg: &ServiceConfig) {
        self.state().saved_mode = Some(cfg.mode);
        self.state().saved_peer_channel = cfg.peer_channel;
        self.record("save")
    }
    fn find(&self, _: Option<&str>) -> Option<CardInfo> {
        self.record("find");
        let proxy = self.state().proxy;
        Some(CardInfo {
            instance_id: self.instance_id.clone(),
            hardware_id: self.profile.hardware_id(),
            profile: self.profile.clone(),
            service: if proxy {
                self.profile.proxy_service.clone()
            } else {
                "vendor".into()
            },
            inf_path: if proxy { "proxy.inf" } else { "vendor.inf" }.into(),
            provider: "vendor".into(),
            network_interface_id: Some(Uuid::nil()),
            problem: 0,
            started: true,
        })
    }
    fn candidates(&self) -> Vec<CardCandidate> {
        self.record("candidates");
        vec![CardCandidate {
            hardware_id: self.profile.hardware_id(),
            name: "mock".into(),
            recognized: true,
        }]
    }
    fn manual(&self, _: &str, _: &str) {
        self.record("manual")
    }
    fn native(&self, _: &CardInfo) -> Native {
        self.record("current");
        self.record("profiles");
        self.record("radio-state");
        self.record("windows-mac");
        Native {
            current: self.state().current.clone(),
            saved: vec![SavedProfile {
                ssid: "Home".into(),
                auto_connect: true,
                passphrase: Some("password".into()),
                ..Default::default()
            }],
            mac: Some("123456789abc".into()),
            radio: Some(true),
        }
    }
    fn wired(&self) -> bool {
        self.record("wired");
        false
    }
    fn backup(&self, _: &CardInfo) -> Result<()> {
        self.record("backup");
        self.record("save-ipv4");
        self.record("save-wake");
        Ok(())
    }
    fn bind_proxy(&self, _: &CardInfo) -> Result<()> {
        self.record("proxy");
        let mut m = self.state();
        if m.fail_proxy {
            return Err("proxy failed".into());
        }
        m.proxy = true;
        Ok(())
    }
    fn bind_vendor(&self, _: &CardInfo, _: &str) -> Result<()> {
        self.record("vendor");
        let mut m = self.state();
        if std::mem::take(&mut m.busy) {
            return Err("driver bind pending".into());
        }
        m.proxy = false;
        Ok(())
    }
    fn restart(&self, _: &CardInfo) -> bool {
        self.record("restart");
        true
    }
    fn restore(
        &self,
        _: &CardInfo,
        preferred: &str,
        r: Option<bool>,
        connect: bool,
        _: &dyn Fn() -> bool,
    ) -> bool {
        self.record("restore-ipv4");
        if r.is_some() {
            self.record("restore-radio")
        }
        self.record("restore-wlan");
        if connect {
            self.state().ops.push(format!("prefer {preferred}"));
            self.record("connect-default")
        }
        !std::mem::take(&mut self.state().restore_fail)
    }
    fn sync_wake(&self, _: &CardInfo, _: &dyn Fn() -> bool) {
        self.record("sync-wake")
    }
    fn tap(&self) -> Option<Adapter> {
        self.record("tap");
        Some(Adapter {
            id: Uuid::from_u128(10),
            ..Default::default()
        })
    }
    fn station(&self, _: &Adapter, n: &WlanNetwork, _: &ServiceConfig, _: &str) -> Result<String> {
        self.record(&format!("station:{}", n.bssid));
        self.record("apply-ipv4");
        Ok("sta.conf".into())
    }
    fn release(&self, _: Uuid) -> Result<()> {
        self.record("release");
        Ok(())
    }
    fn has_gateway(&self, _: Uuid) -> bool {
        self.record("gateway");
        !self.state().no_gateway
    }
    fn ping(&self, _: Uuid) -> Gateway {
        self.record("ping");
        let ip = std::net::Ipv4Addr::new(192, 168, 1, 1);
        let m = self.state();
        if m.no_gateway {
            Gateway::Missing
        } else if m.silent {
            Gateway::Silent(ip)
        } else {
            Gateway::Alive(ip)
        }
    }
    fn dns(&self, _: Uuid, _: Instant) {
        self.record("dns")
    }
    fn radio(&self, _: RadioLaunch, g: u64) -> Result<()> {
        self.record("radio");
        let mut m = self.state();
        m.radio = true;
        m.generation = g;
        Ok(())
    }
    fn awdl(&self, _: i32, _: bool, _: bool, _: bool, no_rotation: bool, _: u64) -> Result<()> {
        self.record("awdld");
        self.state().no_rotation = no_rotation;
        self.state().awdl = true;
        Ok(())
    }
    fn stop(&self, _: ChipTraits, only: bool) -> bool {
        let mut m = self.state();
        if only {
            m.ops.push("stop-awdl".into())
        } else if m.radio || m.awdl {
            m.ops.push("kill".into());
            m.radio = false
        }
        m.awdl = false;
        true
    }
    fn command(&self, line: &str) {
        self.record(line)
    }
    fn alive(&self, r: bool) -> bool {
        let m = self.state();
        if r {
            m.radio
        } else {
            m.awdl
        }
    }
    fn output(&self) -> Vec<Output> {
        std::mem::take(&mut self.state().lines)
    }
}
fn setup(cfg: ServiceConfig, chip: ChipKind) -> (Supervisor, Arc<MockHardwareBackend>, Instant) {
    let h = Arc::new(MockHardwareBackend::new(chip));
    let s = Supervisor::with_backend(cfg, &RadioPluginHost::default(), h.clone());
    (s, h, Instant::now())
}
fn sec(n: u64) -> Duration {
    Duration::from_secs(n)
}
fn boot(s: &Supervisor, h: &MockHardwareBackend, t: Instant) {
    s.boot();
    s.tick(t);
    h.line(r#"{"v":1,"event":"ready","channel":6}"#);
    s.tick(t);
    assert_eq!(s.snapshot()["radio"], "on")
}
#[cfg_attr(test, test)]
fn concurrent() {
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    assert!(s.lock().rt.down.is_some());
    boot(&s, &h, t);
    assert_eq!(s.lock().rt.down, None);
    h.line("event: bss 11:22:33:44:55:66 6 -42 wpa2-psk 486F6D65");
    h.line(r#"{"event":"bss","ssid":"Home","channel":36,"dbm":-55,"security":"wpa2-psk","bssid":"11:22:33:44:55:77"}"#);
    h.line("event: scan-done");
    s.tick(t + sec(1));
    assert_eq!(s.snapshot()["networks"].as_array().unwrap().len(), 1);
    h.line("ready on channel 6");
    h.line("event: wifi connected");
    s.tick(t + sec(2));
    assert_eq!(s.lock().rt.known.find("Home").unwrap().last_success_ms, 0);
    s.tick(t + sec(23));
    assert!(s.lock().rt.known.find("Home").unwrap().last_success_ms > 0);
    assert!(!s.snapshot().to_string().contains("password"));
    h.line("event: wifi disconnected");
    s.tick(t + sec(24));
    assert_eq!(s.lock().rt.down, Some(t + sec(24)));
    h.state().restore_fail = true;
    s.handle_command(1, &json!({"do":"stop"}));
    s.tick(t + sec(24));
    h.ordered(&[
        "backup",
        "save-ipv4",
        "save-wake",
        "proxy",
        "radio",
        "awdld",
        "scan",
        "kill",
        "station:11:22:33:44:55:77",
        "apply-ipv4",
        "radio",
        "awdld",
        "ping",
        "dns",
        "kill",
        "release",
        "vendor",
        "restore-ipv4",
        "restore-wlan",
        "restart",
        "connect-default",
        "sync-wake",
    ]);
    assert_eq!(s.snapshot()["radio"], "off");
}
fn setup_ax203_ma() -> (Supervisor, Arc<MockHardwareBackend>, Instant) {
    let mut hw = MockHardwareBackend::new(ChipKind::Iwx);
    hw.instance_id = r"PCI\VEN_8086&DEV_7E40&SUBSYS_02748086&REV_20\3&1".into();
    hw.profile = crate::card_catalog::match_active(&hw.instance_id).unwrap();
    let h = Arc::new(hw);
    let cfg = ServiceConfig { idle_seconds: 15, ..Default::default() };
    let s = Supervisor::with_backend(cfg, &RadioPluginHost::default(), h.clone());
    (s, h, Instant::now())
}
#[cfg_attr(test, test)]
fn ax203_vendor_idle_no_restore() {
    let (s, h, t) = setup_ax203_ma();
    s.boot();
    s.tick(t);
    s.tick(t + sec(120));
    assert!(s.snapshot()["feiTouAX203"] == true);
    assert!(s.snapshot()["mode"] == "off");
    assert!(!h.state().ops.iter().any(|v| matches!(v.as_str(),
        "proxy" | "restore-wlan" | "sync-wake" | "restore-ipv4" | "connect-default" | "restore-radio")));
}
#[cfg_attr(test, test)]
fn ax203_ma_manual_session() {
    let (s, h, t) = setup_ax203_ma();
    let send = |id, cmd, n| s.dispatch(id, &cmd, t + sec(n));
    let tick = |n| s.tick(t + sec(n));
    let start = |n| {
        send(1, json!({"do":"mode","mode":"ondemand"}), n);
        tick(n);
        h.line("ready on channel 6");
        tick(n);
        assert_eq!(s.snapshot()["mode"], "ondemand");
        assert_eq!(s.snapshot()["effectiveMode"], "ondemand");
        assert_eq!(h.state().saved_mode, Some(NetMode::Off));
        assert_eq!(h.state().no_rotation, s.snapshot()["pinChannel"]==6);
        assert!(h.state().proxy);
    };
    let returned = || {
        assert_eq!(s.snapshot()["mode"], "off");
        assert_eq!(h.state().saved_mode, Some(NetMode::Off));
        assert!(!h.state().proxy);
        assert!(!h.state().radio);
    };
    s.boot();
    tick(0);
    send(1, json!({"do":"client-open"}), 0);
    send(1, json!({"do":"panel-visible","on":true}), 0);
    send(1, json!({"do":"wake"}), 0);
    send(1, json!({"do":"wake","fromBle":true}), 0);
    send(1, json!({"do":"mode","mode":"concurrent"}), 0);
    tick(1);
    returned();
    start(2);
    send(1, json!({"do":"wake"}), 14);
    send(1, json!({"do":"panel-visible","on":true}), 15);
    send(1, json!({"do":"idle-seconds","seconds":15}), 16);
    tick(18);
    returned(); // panel left open

    start(19);
    s.on_client_disconnect(99); // short-lived status pipe
    send(2, json!({"do":"client-open"}), 20);
    send(1, json!({"do":"touch"}), 20);
    h.line("event: peer-channel 44");
    tick(21);
    let generation = h.state().generation;
    tick(141); // still preparing a large /Upload
    assert_eq!(h.state().generation, generation);
    assert!(h.state().radio);
    send(1, json!({"do":"touch"}), 142);
    send(2, json!({"do":"touch"}), 143);
    send(1, json!({"do":"transfer-done"}), 144);
    send(1, json!({"do":"client-quit"}), 145);
    tick(250);
    assert!(h.state().radio);
    send(2, json!({"do":"transfer-done"}), 251);
    tick(255);
    assert!(h.state().radio);
    tick(256);
    returned();

    send(2, json!({"do":"pin-channel","channel":6}), 257);
    start(257);
    send(2, json!({"do":"touch"}), 258);
    send(2, json!({"do":"idle-seconds","seconds":90}), 259);
    tick(389); // missing completion, no progress
    returned();
    start(390);
    s.on_client_disconnect(2);
    tick(391);
    returned();

    send(1, json!({"do":"client-open"}), 392);
    start(393);
    h.state().awdl = false;
    tick(394);
    returned();
    assert_eq!(s.snapshot()["radio"], "error");
    send(1, json!({"do":"wake","retry":true}), 395);
    tick(395);
    h.line("ready on channel 6");
    tick(396);
    assert!(h.state().proxy);
    send(1, json!({"do":"client-quit"}), 397);
    send(1, json!({"do":"wake","retry":true}), 397);
    tick(397);
    returned();
    send(1, json!({"do":"client-open"}), 398);
    tick(398);
    returned();
    start(399);
    s.woke(t + sec(410));
    tick(411);
    returned();
}
#[cfg_attr(test, test)]
fn ax203_ma_first_unicast() {
    let (s, h, t) = setup_ax203_ma();
    let send = |cmd, n| s.dispatch(1, &cmd, t + sec(n));
    let tick = |n| s.tick(t + sec(n));
    let start = |n| {
        send(json!({"do":"mode","mode":"ondemand"}), n);
        tick(n);
        h.line("ready on channel 6");
        tick(n);
        assert!(h.state().awdl);
    };
    let status = |rx: u64, n| {
        h.awdl_status(rx);
        tick(n);
    };
    let deadline = || s.lock().rt.session.as_ref().unwrap().prepare_until;
    s.boot();
    tick(0);
    send(json!({"do":"client-open"}), 0);

    // Multicast alone does not reserve a channel. A real connection blocks
    // an otherwise eligible automatic move, once per explicit session.
    start(1);
    assert!(!h.state().no_rotation);
    send(json!({"do":"idle-seconds","seconds":240}), 1);
    let generation = h.state().generation;
    status(0, 2);
    assert_eq!(deadline(), None);
    h.line("event: peer-channel 44");
    status(1, 5);
    assert_eq!(deadline(), Some(t + sec(125)));
    // A stall indication must not restart the radio during preparation.
    for n in [10, 26] {
        h.line("tx: 50 submitted, 0 done, 0 failed");
        tick(n);
    }
    status(20, 124);
    assert_eq!(h.state().generation, generation);
    tick(125);
    assert!(h.state().generation > generation);
    h.line("ready on channel 44");
    tick(126);
    status(1, 127);
    assert_eq!(deadline(), Some(t + sec(125))); // new daemon, same session
    send(json!({"do":"stop"}), 128);
    tick(128);
    assert!(!h.state().proxy);

    // The first sample can already be nonzero. The same limit applies to
    // the fixed-address retry, even if more data arrives just before expiry.
    send(json!({"do":"pin-channel","channel":6}), 129);
    start(130);
    assert!(h.state().no_rotation);
    send(json!({"do":"idle-seconds","seconds":15}), 130);
    status(3, 132);
    status(9, 251);
    assert!(h.state().radio);
    tick(252);
    assert!(!h.state().proxy);

    // A real transfer supersedes preparation. No additional delay after
    // completion, an explicit stop, or a failed AWDL process.
    start(260);
    status(1, 261);
    send(json!({"do":"touch"}), 262);
    send(json!({"do":"transfer-done"}), 263);
    status(2, 267);
    assert!(h.state().radio);
    tick(268);
    assert!(!h.state().proxy);
    start(270);
    status(1, 271);
    send(json!({"do":"stop"}), 272);
    tick(272);
    assert!(!h.state().proxy);
    start(280);
    status(1, 281);
    h.state().awdl = false;
    tick(282);
    assert!(!h.state().proxy);
    assert_eq!(s.snapshot()["radio"], "error");
}
#[cfg_attr(test, test)]
fn ax203_ma_settles_before_following() {
    let (s, h, t) = setup_ax203_ma();
    let tick = |n| s.tick(t + sec(n));
    let mode = |m: &str, n| {
        s.dispatch(1, &json!({"do":"mode","mode":m}), t + sec(n));
        tick(n);
    };
    s.boot();
    tick(0);
    s.dispatch(1, &json!({"do":"client-open"}), t);
    // A long idle service and a slow bind do not count towards readiness.
    mode("ondemand", 100);
    h.line("ready on channel 6");
    tick(108);
    let generation = h.state().generation;
    h.line("event: peer-channel 44");
    tick(109);
    assert_eq!(s.snapshot()["peerHint"], 44);
    tick(119); // over 10 seconds after Ready
    h.line("ready on channel 6"); // repeated Ready cannot reset the clock
    tick(127);
    assert_eq!(s.snapshot()["radioGeneration"], generation);
    assert_eq!(s.snapshot()["channel"], 6);
    tick(128);
    assert_eq!(s.snapshot()["radioGeneration"], generation + 1);
    assert_eq!(s.snapshot()["channel"], 44);
    assert_eq!(h.state().saved_peer_channel, 0);

    // The target's hint, radio counters and a stray unicast are insufficient
    // to cache 44. Ignore stale stats from the previous daemon, too.
    h.line("ready on channel 44");
    h.line("event: peer-channel 44");
    h.line("rx: 220 frames, 12 addressed to us, 35 AWDL action frames");
    h.state().lines.push(Output {
        generation,
        radio: false,
        line: "peers 1 | unicast rx 20 | sync tree".into(),
    });
    tick(129);
    let snap = s.snapshot();
    assert_eq!(snap["rxAwdl"], 35);
    assert_eq!(snap["rxAddressed"], 12);
    assert_eq!(snap["awdlUnicast"], 0);
    assert_eq!(s.lock().config.peer_channel, 0);
    h.awdl_status(1);
    tick(130);
    assert_eq!(s.snapshot()["awdlUnicast"], 1);
    assert_eq!(h.state().saved_peer_channel, 0);
    h.awdl_status(2);
    tick(131);
    assert_eq!(h.state().saved_peer_channel, 44);
    mode("off", 132);
    assert_eq!(s.snapshot()["awdlUnicast"], 0);
    assert_eq!(s.snapshot()["rxAwdl"], 0);
    assert_eq!(s.snapshot()["rxAddressed"], 0);

    // A remembered channel can seed the next automatic attempt. If that
    // attempt gets no unicast it must not keep seeding later attempts.
    mode("ondemand", 135);
    assert_eq!(s.snapshot()["channel"], 44);
    assert_eq!(s.snapshot()["awdlUnicast"], 0);
    assert_eq!(s.snapshot()["rxAwdl"], 0);
    assert_eq!(s.snapshot()["rxAddressed"], 0);
    h.line("ready on channel 44");
    tick(136);
    mode("off", 137);
    assert_eq!(h.state().saved_peer_channel, 0);
    mode("ondemand", 140);
    assert_eq!(s.snapshot()["channel"], 6);
    mode("off", 141);
}
#[cfg_attr(test, test)]
fn ax203_ma_hint_stability_and_fixed_retry() {
    let (s, h, t) = setup_ax203_ma();
    let tick = |n| s.tick(t + sec(n));
    let start = |pin, n| {
        s.dispatch(1, &json!({"do":"pin-channel","channel":pin}), t + sec(n));
        s.dispatch(1, &json!({"do":"mode","mode":"ondemand"}), t + sec(n));
        tick(n);
        h.line("ready on channel 6");
        tick(n);
    };
    s.boot();
    tick(0);
    s.dispatch(1, &json!({"do":"client-open"}), t);
    start(6, 1);
    let generation = h.state().generation;
    h.line("event: peer-channel 44");
    h.awdl_status(0);
    tick(2);
    tick(130);
    let snap = s.snapshot();
    assert_eq!(snap["pinChannel"], 6);
    assert_eq!(snap["peerHint"], 44);
    assert_eq!(snap["awdlUnicast"], 0);
    assert_eq!(snap["radioGeneration"], generation);
    assert_eq!(h.state().saved_peer_channel, 0);
    assert!(h.state().no_rotation);
    s.dispatch(1, &json!({"do":"mode","mode":"off"}), t + sec(131));
    tick(131);

    // Only the user can return to automatic mode. Discard the old hint.
    start(0, 135);
    assert!(!h.state().no_rotation);
    assert_eq!(s.snapshot()["peerHint"], 0);
    let generation = h.state().generation;
    h.line("event: peer-channel 44");
    tick(136);
    h.line("event: peer-channel 149");
    tick(150);
    tick(155); // Ready for 20 s, latest hint only 5 s old
    h.line("event: peer-channel 149");
    tick(164);
    assert_eq!(s.snapshot()["radioGeneration"], generation);
    assert_eq!(s.snapshot()["peerHint"], 149);
    tick(165);
    assert_eq!(s.snapshot()["channel"], 149);
    assert_eq!(s.snapshot()["radioGeneration"], generation + 1);
    assert_eq!(h.state().saved_peer_channel, 0);
}
#[cfg_attr(test, test)]
fn demand() {
    let (s, h, t) = setup(
        ServiceConfig {
            mode: NetMode::OnDemand,
            quick_release_ondemand: true,
            idle_seconds: 15,
            ..Default::default()
        },
        ChipKind::Iwx,
    );
    s.boot();
    s.tick(t);
    let wake = json!({"do":"wake","fromBle":true});
    s.dispatch(1, &wake, t);
    s.tick(t);
    h.line("ready on channel 6");
    s.tick(t);
    assert!(!h.state().no_rotation);
    s.dispatch(1, &json!({"do":"transfer-done"}), t);
    s.tick(t + sec(4));
    assert!(h.state().radio);
    s.tick(t + sec(5));
    assert!(!h.state().radio);
    s.dispatch(1, &wake, t + sec(10));
    s.tick(t + sec(10));
    assert!(!h.state().radio);
    s.dispatch(1, &wake, t + sec(42));
    s.tick(t + sec(42));
    h.line("ready on channel 6");
    s.tick(t + sec(42));
    s.tick(t + sec(58));
    assert!(!h.state().radio);
    h.ordered(&[
        "proxy",
        "radio",
        "kill",
        "vendor",
        "restore-radio",
        "proxy",
        "radio",
        "kill",
        "vendor",
    ])
}
#[cfg_attr(test, test)]
fn modes() {
    use NetMode::*;
    assert!(should_resume_after_quit(Concurrent, false));
    assert!(should_resume_after_quit(OnDemand, true));
    assert!(!should_resume_after_quit(Off, true));
    assert!(!should_resume_after_quit(OnDemand, false));
    assert!(!wake_can_start(true, false, true, false, false));
    assert!(wake_can_start(true, true, false, true, true));
    assert!(!wake_can_start(false, false, false, true, false));
    assert!(can_skip_start(false, true, false, true, RadioState::Off));
    assert!(!can_skip_start(true, true, false, true, RadioState::Off));
    assert!(keep_user_wifi_off(Concurrent, true));
    assert!(!keep_user_wifi_off(OnDemand, true));
    assert!(!keep_user_wifi_off(Off, true));
    assert!(can_switch_awdl(Concurrent, Off, true, true, false, true));
    assert!(!can_switch_awdl(Off, OnDemand, true, true, true, false));
    assert!(!awdl_pipe_confirmed(true, true, true, 4, 4));
    assert!(awdl_pipe_confirmed(false, false, true, 4, 5));
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Mt7925);
    h.state().current = Some(WlanNetwork {
        ssid: "Home".into(),
        channel: 36,
        passphrase: Some("password".into()),
        ..Default::default()
    });
    boot(&s, &h, t);
    h.line("client connected");
    h.line("event: wifi connected");
    s.tick(t);
    assert!(s.lock().mode_selection_noop(Concurrent));
    s.handle_command(1, &json!({"do":"mode","mode":"off"}));
    s.tick(t);
    h.line("client gone");
    s.tick(t);
    assert_eq!(s.snapshot()["stationRetained"], true);
    assert!(h.state().radio);
    s.handle_command(1, &json!({"do":"mode","mode":"concurrent"}));
    s.tick(t);
    h.line("client connected");
    s.tick(t);
    assert_eq!(s.snapshot()["stationRetained"], false);
    h.state().busy = true;
    assert_eq!(
        s.handle_command(1, &json!({"do":"client-quit"})),
        [json!({"event":"client-quit"})]
    );
    s.tick(t);
    s.handle_command(2, &json!({"do":"client-open"}));
    s.tick(t + sec(2));
    s.tick(t + sec(3));
    h.ordered(&[
        "stop-awdl",
        "awdld",
        "kill",
        "vendor",
        "vendor",
        "restore-wlan",
        "proxy",
        "radio",
    ]);
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    h.state().current = Some(WlanNetwork {
        ssid: "Campus".into(),
        security: "WPA2-Enterprise".into(),
        ..Default::default()
    });
    s.boot();
    s.tick(t);
    assert_eq!(s.snapshot()["concurrentFallback"], "enterprise");
    assert_eq!(s.snapshot()["effectiveMode"], "ondemand");
    assert!(!h.state().proxy);
    // On demand, the hand-back returns to the network Windows was on (#473).
    s.tick(t);
    s.handle_command(1, &json!({"do":"wake"}));
    s.tick(t + sec(1));
    h.line("ready on channel 6");
    s.tick(t + sec(2));
    assert!(h.state().proxy);
    s.tick(t + sec(200));
    s.tick(t + sec(201));
    assert!(!h.state().proxy);
    h.ordered(&["prefer Campus", "connect-default"]);
}
/// The periodic "wifi: connected, ..." statistics must not read as a lost connection:
/// in 3.0.5-alpha they did, and the service scanned, joined again and restarted the radio
/// about every 40 s.
#[cfg_attr(test, test)]
fn wifi_statistics_keep_the_connection() {
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    h.state().current = Some(WlanNetwork {
        ssid: "Home".into(),
        security: "WPA2-Personal".into(),
        passphrase: Some("password".into()),
        channel: 36,
        ..Default::default()
    });
    s.boot();
    s.tick(t);
    h.line("ready on channel 6");
    h.line("event: wifi connected");
    s.tick(t + sec(1));
    assert_eq!(s.snapshot()["wifi"], "connected");
    let generation = h.state().generation;
    for n in (6..180).step_by(5) {
        h.line("wifi: connected, 1352 packets in, 1450 out; frames to the AP 1457 submitted");
        s.tick(t + sec(n));
        assert_eq!(s.snapshot()["wifi"], "connected");
    }
    let m = h.state();
    assert_eq!(m.generation, generation);
    assert!(!m.ops.iter().any(|o| o.starts_with("scan")), "{:?}", m.ops)
}
#[cfg_attr(test, test)]
fn watchdog() {
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    boot(&s, &h, t);
    h.line(r#"{"event":"stats","rx":0}"#);
    s.tick(t);
    h.line(r#"{"event":"stats","rx":0}"#);
    s.tick(t + sec(61));
    assert_eq!(s.snapshot()["deaf"], true);
    h.line("event: peer-sequence 3 6,44,149");
    h.line("event: peer-channel 44");
    s.tick(t + sec(62));
    h.line("ready on channel 44");
    s.tick(t + sec(63));
    s.tick(t + sec(154));
    assert_eq!(s.snapshot()["channel"], 6);
    h.line("ready on channel 44");
    for n in [155, 171, 172, 188] {
        if n == 172 {
            h.line("ready on channel 44")
        }
        h.line("tx: 50 submitted, 0 done, 0 failed");
        s.tick(t + sec(n))
    }
    assert_eq!(s.snapshot()["channel"], 6);
    h.line("ready on channel 6");
    s.tick(t + sec(189));
    h.state().radio = false;
    s.tick(t + sec(190));
    assert_eq!(s.snapshot()["radio"], "error");
    s.tick(t + sec(194));
    assert!(!h.state().radio);
    s.tick(t + sec(195));
    assert!(h.state().radio);
    h.line(r#"{"event":"fault","kind":"off_bus","detail":"off bus"}"#);
    s.tick(t + sec(196));
    assert!(s.lock().config.card_off_bus);
    assert!(!h.state().ops.contains(&"vendor".into()));
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    boot(&s, &h, t);
    h.line("firmware/DMA error: failed");
    s.tick(t + sec(1));
    assert!(s.lock().rt.hold);
    assert!(!h.state().proxy);
    s.handle_command(1, &json!({"do":"wake","retry":true}));
    s.tick(t + sec(2));
    assert!(h.state().proxy);
}
#[cfg_attr(test, test)]
fn commands() {
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    boot(&s, &h, t);
    let send = |cmd| s.dispatch(1, &cmd, t);
    let cards = send(json!({"do":"cards"}));
    assert!(cards[0]["models"][0]["vendor"].is_string());
    assert!(cards[0]["candidates"][0]["hw"].is_string());
    assert_eq!(
        send(json!({"do":"card-manual","hw":"bad"}))[0]["error"],
        "this model does not fit this card"
    );
    send(json!({"do":"panel-visible","on":true}));
    assert!(s.lock().visible_panels.contains(&1));
    s.on_client_disconnect(1);
    assert!(s.lock().visible_panels.is_empty());
    send(json!({"do":"wifi-disconnect"}));
    s.tick(t);
    h.line("ready on channel 6");
    s.tick(t);
    send(json!({"do":"wifi-scan","ssid":"Cafe"}));
    s.tick(t);
    h.line("event: bss 01:02:03:04:05:06 6 -55 wpa2-psk 43616665");
    h.line("event: scan-done");
    s.tick(t);
    assert_ne!(
        send(json!({"do":"wifi-connect","ssid":"Cafe","password":"a\nbad"}))[0]["error"],
        ""
    );
    assert_eq!(
        send(json!({"do":"wifi-connect","ssid":"Cafe","password":"password","hidden":true}))[0],
        json!({"event":"wifi-connect","ssid":"Cafe","error":""})
    );
    send(json!({"do":"wifi-auto","ssid":"Cafe","on":false}));
    assert_eq!(s.snapshot()["known"][0]["auto"], false);
    send(json!({"do":"wifi-forget","ssid":"Cafe"}));
    assert!(s.lock().rt.user_off);
    for opt in [
        "fast-unlock",
        "coex-plan",
        "high-throughput",
        "data-plane-accel",
        "station-wifi6",
        "quick-release-ondemand",
        "keep-windows-mac",
    ] {
        send(json!({"do":opt,"on":opt!="keep-windows-mac"}));
    }
    send(json!({"do":"pin-channel","channel":44}));
    send(json!({"do":"idle-seconds","seconds":9999}));
    let v = send(json!({"do":"status"}));
    assert_eq!(v[0]["idleSeconds"], 600);
    assert_eq!(v[0]["pinChannel"], 44);
    assert_eq!(v[0]["keepWindowsMac"], false);
    assert_eq!(v[0]["stationWifi6"], true);
    s.shutdown();
    assert!(!h.state().radio)
}

#[cfg_attr(test, test)]
fn retry_and_cancel() {
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    boot(&s, &h, t);
    let old = h.state().generation;
    h.state().awdl = false;
    s.tick(t + sec(1));
    assert_eq!(s.snapshot()["radio"], "error");
    s.dispatch(1, &json!({"do":"wake","fromBle":true}), t + sec(2));
    s.tick(t + sec(2));
    assert_eq!(h.state().generation, old);
    s.tick(t + sec(6));
    assert!(h.state().generation > old);
    h.state().lines.push(Output {
        generation: old,
        radio: true,
        line: "ready on channel 149".into(),
    });
    s.tick(t + sec(7));
    assert_eq!(s.snapshot()["radio"], "starting");
    let mut now = t + sec(8);
    for delay in [10, 20, 30, 30] {
        h.line("bring-up failed: out of DMA memory");
        s.tick(now);
        assert_eq!(s.lock().rt.retry_at, Some(now + sec(delay)));
        now += sec(delay);
        s.tick(now);
        now += sec(1)
    }
    h.line("bring-up failed: DMA memory below 4 GiB: only 123 pages");
    s.tick(now);
    assert!(s.lock().rt.dma_until.is_some());
    assert!(!h.state().proxy);
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    h.state().fail_proxy = true;
    s.boot();
    s.tick(t);
    s.tick(t + sec(1));
    assert!(!h.state().radio);
    assert_eq!(s.snapshot()["radio"], "error");
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    s.boot();
    s.handle_command(1, &json!({"do":"mode","mode":"off"}));
    s.tick(t);
    assert!(!h.state().ops.contains(&"proxy".into()));
}
#[cfg_attr(test, test)]
fn manual_join() {
    let (s, h, t) = setup(ServiceConfig::default(), ChipKind::Iwx);
    boot(&s, &h, t);
    let connect = json!({"do":"wifi-connect","ssid":"Office","password":"a secret","hidden":true});
    assert_eq!(s.dispatch(1, &connect, t)[0]["error"], "");
    h.line(r#"{"event":"bss","ssid_hex":"4F6666696365","channel":36,"dbm":-50,"security":"wpa3-sae","bssid":"10:00:00:00:00:01"}"#);
    h.line(r#"{"event":"scan","state":"done"}"#);
    s.tick(t);
    h.line("ready on channel 6");
    h.line("event: wifi connected");
    s.tick(t + sec(1));
    h.state().silent = true;
    s.tick(t + sec(23));
    assert_eq!(
        s.lock()
            .rt
            .known
            .find("Office")
            .unwrap()
            .last_manual_success_ms,
        0
    );
    h.state().silent = false;
    s.tick(t + sec(40));
    assert!(
        s.lock()
            .rt
            .known
            .find("Office")
            .unwrap()
            .last_manual_success_ms
            > 0
    );
    h.state().silent = true;
    for i in 1..=4 {
        s.tick(t + sec(40 + 15 * i))
    }
    h.ordered(&["ping", "dns", "rejoin"]);
    h.line("event: wifi failed");
    s.tick(t + sec(101));
    assert_eq!(s.lock().rt.failed.len(), 1);
    s.dispatch(1, &json!({"do":"wifi-disconnect"}), t + sec(102));
    s.tick(t + sec(102));
    assert!(s.snapshot()["stationTapId"].is_null());
}
#[cfg_attr(test, test)]
fn control_contract() {
    let (s, h, t) = setup(
        ServiceConfig {
            mode: NetMode::OnDemand,
            quick_release_ondemand: true,
            ..Default::default()
        },
        ChipKind::Iwx,
    );
    s.boot();
    s.tick(t);
    let send = |cmd| s.dispatch(1, &cmd, t);
    send(json!({"do":"wake"}));
    s.tick(t);
    h.line("ready on channel 6");
    s.tick(t);
    send(json!({"do":"transfer-done"}));
    send(json!({"do":"touch"}));
    s.tick(t + sec(6));
    assert!(h.state().radio);
    send(json!({"do":"idle-seconds","seconds":-1}));
    assert_eq!(s.snapshot()["idleSeconds"], 15);
    send(json!({"do":"panel-visible","visible":true}));
    s.tick(t + sec(20));
    assert!(h.state().radio);
    send(json!({"do":"panel-visible","on":false}));
    send(json!({"do":"client-quit"}));
    send(json!({"do":"wake","retry":true}));
    assert!(s.lock().config.paused_after_quit);
    send(json!({"do":"client-open"}));
    send(json!({"do":"wake"}));
    s.tick(t + sec(21));
    s.tick(t + sec(22));
    h.ordered(&["proxy", "kill", "vendor", "proxy"]);
    let reply = send(json!({"do":"card-manual","hw":r"PCI\VEN_14C3&DEV_7961","model":"mt7922"}));
    assert_eq!(reply[0], json!({"event":"card-manual","error":""}));
    assert_eq!(s.snapshot()["manualModel"], "mt7922");
    let snapshot = s.snapshot();
    let expected="event feiTouReady feiTouAX203 radio mode modeChanging stationRetained effectiveMode channel country fastUnlock coexPlan pinChannel highThroughput dataPlaneAccel stationWifi6 supportedOptions keepWindowsMac quickReleaseOnDemand idleSeconds card manualCard manualModel wifi stationTapId detail deaf ssid scanning wifiError concurrentFallback networks known radioGeneration peerHint rxAwdl rxAddressed awdlUnicast";
    for key in ["radioGeneration","peerHint","rxAwdl","rxAddressed","awdlUnicast"] {
        assert!(snapshot[key].is_u64(), "{key}");
    }
    assert_eq!(
        snapshot.as_object().unwrap().len(),
        expected.split_whitespace().count()
    );
    for key in expected.split_whitespace() {
        assert!(snapshot.get(key).is_some(), "{key}")
    }
}
#[cfg_attr(test, test)]
fn sleep_and_wake() {
    let cfg = |off_bus| ServiceConfig {
        mode: if off_bus {
            NetMode::Off
        } else {
            NetMode::Concurrent
        },
        card_off_bus: off_bus,
        ..Default::default()
    };
    let launches = |h: &MockHardwareBackend| {
        let m = h.state();
        m.ops.iter().filter(|o| *o == "radio").count()
    };
    let (s, h, t) = setup(cfg(false), ChipKind::Iwx);
    boot(&s, &h, t);
    let before = launches(&h);
    s.tick(t + sec(1));
    assert_eq!(launches(&h), before);
    // Started before the sleep: once, however many times Windows reports it.
    s.woke(t + sec(10));
    s.tick(t + sec(11));
    assert_eq!(launches(&h), before + 1);
    s.woke(t + sec(12));
    s.tick(t + sec(13));
    assert_eq!(launches(&h), before + 1);

    // Off and healthy: nothing to do. Off the bus: look at the card again.
    let (s, h, t) = setup(cfg(true), ChipKind::Iwx);
    h.state().proxy = true;
    s.lock().rt.vendor_returned = true;
    s.woke(t);
    s.tick(t);
    h.ordered(&["probe-off-bus"]);
    s.lock().config.card_off_bus = false;
    let quiet = h.state().ops.len();
    s.woke(t + sec(1));
    s.tick(t + sec(1));
    assert!(!h.state().ops[quiet..].iter().any(|o| o == "kill"));
}
#[cfg_attr(test, test)]
fn pci_sessions_are_explicit_and_reversible() {
    let mut tested = 0;
    let mut backends = HashSet::new();
    for profile in builtin_profiles() {
        if profile.bus != crate::card_catalog::RadioBusKind::Pci || !profile.active {
            continue;
        }
        let mut hw = MockHardwareBackend::new(profile.chip);
        hw.instance_id = format!(r"{}&SUBSYS_00948086&REV_20\3&1", profile.hardware_id());
        hw.profile = crate::card_catalog::match_active(&hw.instance_id).unwrap();
        let engine = radio_backends::chip_exe_name(hw.profile.chip);
        backends.insert(engine);
        let h = Arc::new(hw);
        let cfg = ServiceConfig { mode: NetMode::Concurrent, ..Default::default() };
        let s = Supervisor::with_backend(cfg, &RadioPluginHost::default(), h.clone());
        let t = Instant::now();
        s.boot();
        s.tick(t);
        let snap = s.client_snapshot();
        assert_eq!(snap["feiTouReady"],true);
        assert_eq!(snap["feiTouAX203"],false);
        assert_eq!(snap["mode"],"off");
        s.dispatch(1,&json!({"do":"client-open"}),t);
        s.dispatch(1,&json!({"do":"mode","mode":"concurrent"}),t);
        s.dispatch(1,&json!({"do":"wake","fromBle":true}),t);
        s.tick(t + sec(1));
        assert!(!h.state().ops.iter().any(|s| matches!(s.as_str(),
            "proxy" | "restore-wlan" | "sync-wake" | "restore-ipv4" | "connect-default" | "restore-radio")));
        s.dispatch(1,&json!({"do":"mode","mode":"ondemand"}),t + sec(2));
        s.tick(t + sec(2));
        h.line("ready on channel 6");
        s.tick(t + sec(3));
        assert_eq!(s.snapshot()["mode"],"ondemand");
        assert_eq!(h.state().saved_mode,Some(NetMode::Off));
        assert!(h.state().proxy);
        assert!(h.state().radio);
        s.on_client_disconnect(1);
        s.tick(t + sec(4));
        assert!(!h.state().proxy);
        assert!(!h.state().radio);
        assert_eq!(s.snapshot()["mode"],"off");
        h.ordered(&["backup","proxy","radio","vendor"]);
        tested += 1;
    }
    assert_eq!(tested,35);
    assert_eq!(backends.len(),5);
}
pub fn selftest() {
    pci_sessions_are_explicit_and_reversible();
    ax203_vendor_idle_no_restore();
    ax203_ma_manual_session();
    ax203_ma_first_unicast();
    ax203_ma_settles_before_following();
    ax203_ma_hint_stability_and_fixed_retry();
    sleep_and_wake();
    concurrent();
    demand();
    modes();
    watchdog();
    wifi_statistics_keep_the_connection();
    commands();
    manual_join();
    retry_and_cancel();
    control_contract()
}
