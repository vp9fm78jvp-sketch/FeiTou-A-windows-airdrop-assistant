// SPDX-License-Identifier: GPL-2.0-only
//! Rust microkernel daemon for NekoDrop (`nekodrop-service`).
//!
//! Modes:
//! - `--selftest`: runs offline hardware catalog, NPP-Radio v1 plugin host, parser, and state machine checks.
//! - `--dump-radio-launches`: prints every card's planned radio command line (byte-compatible with C# `RadioLaunchDump`).
//! - `--dump-profiles`: prints all built-in + loaded plugin hardware profiles as JSON.
//! - `--give-back`: hands the Wi-Fi card back to the vendor driver and restores backed-up Windows WLAN profiles.
//! - `--status`: prints station TAP, card, bound driver, current Wi-Fi, and config summary.
//! - `--console`: runs interactively in a console window serving `\\.\pipe\nekodrop`.
//! - (default on Windows): registers with Windows Service Control Manager (`NekoDropService`).

#![allow(dead_code)]
#![recursion_limit = "256"] // serde_json! for the control-pipe state snapshot
mod awdl_policy;
mod card;
mod card_catalog;
mod config;
mod control_parser;
mod control_pipe;
mod icmp;
mod installation;
mod known_networks;
mod passive_wake_gate;
mod process_runner;
mod radio_backends;
mod radio_launch_dump;
mod radio_plugin_host;
mod service_log;
mod station_dns;
mod storage;
mod supervisor;
mod tap_mac;
mod tap_net;
mod wifi_selection;
mod wlan;
mod wlan_backup;
mod wlan_ipv4;
mod wlan_user_data;
mod wlan_wake;

use config::ServiceConfig;
use control_pipe::ControlPipeServer;
use radio_plugin_host::RadioPluginHost;
use std::path::PathBuf;
use std::sync::Arc;
use supervisor::Supervisor;
use tracing_subscriber::EnvFilter;

const SERVICE_NAME: &str = "NekoDropService";

fn default_config_path() -> PathBuf {
    let base = std::env::var_os("ProgramData")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(r"C:\ProgramData"));
    base.join("nekodrop").join("service.json")
}

fn default_data_dir() -> PathBuf {
    default_config_path()
        .parent()
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(r"C:\ProgramData\nekodrop"))
}

fn run_give_back() -> std::process::ExitCode {
    let Ok(install) = installation::Installation::load() else {
        eprintln!("Could not validate the installed Wi-Fi adapter record.");
        return std::process::ExitCode::FAILURE;
    };
    if !install.unique() || install.find(None).is_none() {
        eprintln!("Installed Wi-Fi adapter is missing or ambiguous.");
        return std::process::ExitCode::FAILURE;
    }
    // The Windows backend stops children via Handle::current().block_on().
    // Standalone recovery runs outside the regular service worker.
    let Ok(rt) = tokio::runtime::Runtime::new() else {
        return std::process::ExitCode::FAILURE;
    };
    let _guard = rt.enter();
    let cfg = ServiceConfig::load(&default_config_path());
    let sup = Supervisor::new(cfg, install.clone());
    sup.shutdown();
    if sup.state() == supervisor::RadioState::Error {
        eprintln!("Could not confirm that Windows' Wi-Fi driver started.");
        return std::process::ExitCode::FAILURE;
    }
    #[cfg(windows)]
    if let Some(c) = install.find(None).filter(|c| c.started && c.problem == 0 && card::is_vendor_driver(c)) {
        if let Some(wlan_id) = c.network_interface_id {
            let deadline = std::time::Instant::now() + std::time::Duration::from_secs(60);
            let _ =
                wlan_backup::restore(&default_data_dir(), wlan_id, &c.instance_id, None, &|| {
                    std::time::Instant::now() >= deadline
                });
        }
    } else {
        eprintln!("Could not confirm the installed adapter returned to its vendor driver.");
        return std::process::ExitCode::FAILURE;
    }
    std::process::ExitCode::SUCCESS
}

fn run_status() -> std::process::ExitCode {
    let cfg = ServiceConfig::load(&default_config_path());
    match tap_net::station_tap_find(cfg.station_tap_id) {
        None => println!("station TAP: no nekodrop TAP-Windows adapter found"),
        Some(tap) => println!(
            "station TAP: {} {} ({})",
            tap.name,
            tap.id,
            if tap.up { "Up" } else { "Down" }
        ),
    }
    let found = installation::Installation::load().ok().and_then(|install| install.find(None));
    match &found {
        None => println!("card: none found"),
        Some(c) => {
            println!(
                "card: {}\n  driver service {}, INF {}, taken by nekodrop: {}",
                c.instance_id,
                c.service,
                c.inf_path,
                card::taken_by_proxy(c)
            );
            let p = &c.profile;
            let caps = &p.capabilities;
            let vendor = radio_backends::vendor_of(p.chip)
                .map(|v| format!("{v:?}"))
                .unwrap_or_else(|| "Plugin".into());
            println!(
                "  profile: {} {} ({}:{}), radio {:?} ({} backend), concurrent Wi-Fi {}, register BAR >= 0x{:x}",
                p.vendor_name,
                p.family_name,
                p.vendor_id,
                p.device_id,
                p.chip,
                vendor,
                caps.supports_concurrent_wifi,
                caps.min_bar_bytes
            );
            let bound = if card::bound_to_proxy(c) {
                "nekodrop's register proxy".to_string()
            } else if card_catalog::is_vendor_provider_match(p, &c.provider) {
                format!("{}'s driver", p.vendor_name)
            } else {
                "not recognised as the vendor's driver".to_string()
            };
            println!("  bound driver provider \"{}\": {}", c.provider, bound);
        }
    }
    #[cfg(windows)]
    {
        let net = found
            .as_ref()
            .and_then(|c| c.network_interface_id)
            .and_then(|wlan_id| wlan::current(false, Some(wlan_id)));
        match net {
            None => println!("wifi: not connected or no Windows WLAN interface"),
            Some(n) => println!(
                "wifi: \"{}\" {} channel {}, {}",
                n.ssid, n.bssid, n.channel, n.security
            ),
        }
    }
    println!(
        "mode {}, start channel {}, country \"{}\", peer channel {}",
        cfg.mode.as_wire_str(),
        cfg.start_channel,
        cfg.country,
        cfg.peer_channel
    );
    std::process::ExitCode::SUCCESS
}

fn main() -> std::process::ExitCode {
    tracing_subscriber::fmt()
        .with_writer(std::io::stderr)
        .with_env_filter(EnvFilter::from_default_env().add_directive("info".parse().unwrap()))
        .init();

    let args: Vec<String> = std::env::args().skip(1).collect();
    if args.iter().any(|a| a == "--selftest") {
        return match run_selftest() {
            Ok(msg) => {
                println!("{msg}");
                std::process::ExitCode::SUCCESS
            }
            Err(e) => {
                eprintln!("nekodrop-service selftest failed: {e}");
                std::process::ExitCode::FAILURE
            }
        };
    }

    if args.iter().any(|a| a == "--dump-radio-launches") {
        use std::io::{self, Write};
        let mut out = io::BufWriter::new(io::stdout().lock());
        for line in radio_launch_dump::lines() {
            let _ = writeln!(out, "{line}");
        }
        let _ = out.flush();
        return std::process::ExitCode::SUCCESS;
    }

    if args.iter().any(|a| a == "--dump-profiles") {
        let plugins = RadioPluginHost::default();
        println!(
            "{}",
            serde_json::to_string_pretty(&Supervisor::dump(&plugins)).unwrap()
        );
        return std::process::ExitCode::SUCCESS;
    }

    if args.iter().any(|a| a == "--give-back") {
        return run_give_back();
    }

    if args.iter().any(|a| a == "--status") {
        return run_status();
    }

    if args.iter().any(|a| a == "--console") {
        let rt = tokio::runtime::Runtime::new().expect("tokio runtime");
        return match rt.block_on(run_service_loop(None, tokio::sync::watch::channel(None).1)) {
            Ok(()) => std::process::ExitCode::SUCCESS,
            Err(e) => {
                tracing::error!("console service failed: {e}");
                std::process::ExitCode::FAILURE
            }
        };
    }

    if args.iter().any(|a| a == "--help" || a == "-h") {
        println!(
            "Usage: nekodrop-service [--selftest | --dump-radio-launches | --dump-profiles | --give-back | --status | --console]"
        );
        return std::process::ExitCode::SUCCESS;
    }

    #[cfg(windows)]
    {
        if let Err(e) = run_windows_service() {
            tracing::error!(
                "Windows Service dispatcher failed (use --console for interactive mode): {e}"
            );
            return std::process::ExitCode::FAILURE;
        }
        std::process::ExitCode::SUCCESS
    }
    #[cfg(not(windows))]
    {
        let rt = tokio::runtime::Runtime::new().expect("tokio runtime");
        let _ = rt.block_on(run_service_loop(None, tokio::sync::watch::channel(None).1));
        std::process::ExitCode::SUCCESS
    }
}

async fn run_service_loop(
    external_stop: Option<tokio::sync::watch::Receiver<bool>>,
    mut wake: tokio::sync::watch::Receiver<Option<std::time::Instant>>,
) -> std::io::Result<()> {
    let cfg_path = default_config_path();
    let cfg = ServiceConfig::load(&cfg_path);
    let install = installation::Installation::load()?;
    tracing::info!(
        "FeiTou on-demand service: {} PCI profiles",
        card_catalog::builtin_profiles().iter().filter(|p| p.active && p.bus == card_catalog::RadioBusKind::Pci).count()
    );

    let pipe = Arc::new(ControlPipeServer::new());
    let pipe_for_cb = pipe.clone();
    let logs = pipe.clone();
    let file = Arc::new(service_log::ServiceLog::open(default_data_dir()));
    file.line("service starting");
    let lines = file.clone();
    let sup = Arc::new(
        Supervisor::new(cfg, install)
            .with_log_callback(Arc::new(move |line| {
                lines.line(line);
                logs.broadcast_log(line)
            }))
            .with_state_callback(Arc::new(move |snap| pipe_for_cb.broadcast_state(snap))),
    );

    let (stop_tx, stop_rx) = match external_stop {
        Some(rx) => (None, rx),
        None => {
            let (tx, rx) = tokio::sync::watch::channel(false);
            (Some(tx), rx)
        }
    };

    if let Some(tx) = stop_tx {
        tokio::spawn(async move {
            let _ = tokio::signal::ctrl_c().await;
            let _ = tx.send(true);
        });
    }

    #[cfg(windows)]
    {
        tokio::task::spawn_blocking({
            let driver = sup.clone();
            move || driver.boot()
        })
        .await
        .map_err(std::io::Error::other)?;

        let sup_snap = sup.clone();
        let sup_cmd = sup.clone();
        let sup_disc = sup.clone();
        let done = Arc::new(std::sync::atomic::AtomicBool::new(false));
        let finish = done.clone();
        let driver = sup.clone();
        let mut stop = stop_rx.clone();
        let worker = tokio::task::spawn_blocking(move || {
            while !finish.load(std::sync::atomic::Ordering::Acquire) && !*stop.borrow_and_update() {
                driver.tick(std::time::Instant::now());
                let rest = std::time::Instant::now();
                std::thread::sleep(std::time::Duration::from_millis(200));
                // Without a power event, a rest this long means Windows slept.
                if rest.elapsed() > std::time::Duration::from_secs(30) {
                    driver.woke(rest)
                }
                if wake.has_changed().unwrap_or(false) {
                    if let Some(at) = *wake.borrow_and_update() {
                        driver.woke(at)
                    }
                }
            }
            driver.shutdown()
        });
        let result = pipe
            .run(
                Arc::new(move || sup_snap.client_snapshot()),
                Arc::new(move |cid, cmd| {
                    // This build exposes only the commands needed for a manual transfer.
                    let allowed = match cmd["do"].as_str().unwrap_or("") {
                        "status" | "client-open" | "client-quit" | "touch" | "transfer-done" => true,
                        "mode" => cmd["mode"] == "off" ||
                            (cmd["mode"] == "ondemand" && sup_cmd.snapshot()["feiTouReady"] == true),
                        "pin-channel" => cmd["channel"] == 0 || cmd["channel"] == 6,
                        _ => false,
                    };
                    if allowed { sup_cmd.handle_command(cid, cmd) } else { Vec::new() }
                }),
                Arc::new(move |cid| sup_disc.on_client_disconnect(cid)),
                stop_rx,
            )
            .await;
        done.store(true, std::sync::atomic::Ordering::Release);
        let stopped = worker.await;
        file.line("service stopped");
        file.close();
        stopped.map_err(std::io::Error::other)?;
        result
    }
    #[cfg(not(windows))]
    {
        let _ = (sup, stop_rx);
        Ok(())
    }
}

#[cfg(windows)]
fn run_windows_service() -> windows_service::Result<()> {
    use std::ffi::OsString;
    use std::time::Duration;
    use windows_service::service::{
        PowerEventParam, ServiceControl, ServiceControlAccept, ServiceExitCode, ServiceState,
        ServiceStatus, ServiceType,
    };
    use windows_service::service_control_handler::{self, ServiceControlHandlerResult};
    use windows_service::{define_windows_service, service_dispatcher};

    define_windows_service!(ffi_service_main, my_service_main);

    fn my_service_main(_arguments: Vec<OsString>) {
        let (stop_tx, stop_rx) = tokio::sync::watch::channel(false);
        let (wake_tx, wake_rx) = tokio::sync::watch::channel(None);
        // Giving the card back takes seconds. Without "stop pending", Windows calls the
        // stop failed and an installer may go on while the service still runs.
        let stopping = Arc::new(std::sync::OnceLock::<
            service_control_handler::ServiceStatusHandle,
        >::new());
        let stop_status = stopping.clone();
        let status_handle =
            match service_control_handler::register(SERVICE_NAME, move |ev| match ev {
                ServiceControl::Stop | ServiceControl::Shutdown => {
                    if let Some(h) = stop_status.get() {
                        let _ = h.set_service_status(ServiceStatus {
                            service_type: ServiceType::OWN_PROCESS,
                            current_state: ServiceState::StopPending,
                            controls_accepted: ServiceControlAccept::empty(),
                            exit_code: ServiceExitCode::Win32(0),
                            checkpoint: 1,
                            wait_hint: Duration::from_secs(120),
                            process_id: None,
                        });
                    }
                    let _ = stop_tx.send(true);
                    ServiceControlHandlerResult::NoError
                }
                ServiceControl::PowerEvent(event) => {
                    if matches!(event, PowerEventParam::ResumeAutomatic) {
                        let _ = wake_tx.send(Some(std::time::Instant::now()));
                    }
                    ServiceControlHandlerResult::NoError
                }
                ServiceControl::Interrogate => ServiceControlHandlerResult::NoError,
                _ => ServiceControlHandlerResult::NotImplemented,
            }) {
                Ok(h) => h,
                Err(_) => return,
            };
        let _ = stopping.set(status_handle);

        let _ = status_handle.set_service_status(ServiceStatus {
            service_type: ServiceType::OWN_PROCESS,
            current_state: ServiceState::Running,
            controls_accepted: ServiceControlAccept::STOP
                | ServiceControlAccept::SHUTDOWN
                | ServiceControlAccept::POWER_EVENT,
            exit_code: ServiceExitCode::Win32(0),
            checkpoint: 0,
            wait_hint: Duration::default(),
            process_id: None,
        });

        if let Ok(rt) = tokio::runtime::Runtime::new() {
            let _ = rt.block_on(run_service_loop(Some(stop_rx), wake_rx));
        }

        let _ = status_handle.set_service_status(ServiceStatus {
            service_type: ServiceType::OWN_PROCESS,
            current_state: ServiceState::Stopped,
            controls_accepted: ServiceControlAccept::empty(),
            exit_code: ServiceExitCode::Win32(0),
            checkpoint: 0,
            wait_hint: Duration::default(),
            process_id: None,
        });
    }

    service_dispatcher::start(SERVICE_NAME, ffi_service_main)
}

fn run_selftest() -> Result<String, String> {
    installation::selftest();
    wlan::selftest();
    wlan_ipv4::selftest();
    wlan_backup::selftest();
    wlan_user_data::selftest();
    wlan_wake::selftest();
    station_dns::selftest();
    tap_net::selftest();
    known_networks::selftest();
    icmp::selftest();
    let profiles = card_catalog::builtin_profiles();
    if profiles.len() != 36 {
        return Err(format!("expected 36 profiles, got {}", profiles.len()));
    }
    let ax210 = card_catalog::classify_instance_id(r"PCI\VEN_8086&DEV_2725&SUBSYS_00248086\4&1")
        .ok_or_else(|| "failed to classify AX210 profile".to_string())?;
    let launch =
        radio_backends::build_radio_launch(&radio_backends::RadioStart::new(ax210.clone(), 149));
    if launch.exe_name != "nekodrop-radio.exe" {
        return Err(format!("unexpected AX210 radio exe: {}", launch.exe_name));
    }
    // Exercise the local subsystem path without touching the adapter. A stale
    // manual model or station config must not change native PCI detection.
    let id = r"PCI\VEN_8086&DEV_7E40&SUBSYS_02748086&REV_20\3&1";
    let ma = card_catalog::match_active(id)
        .ok_or_else(|| "failed to classify AX203 Ma".to_string())?;
    if ma.family_name != "AX203 (Ma, experimental)"
        || ma.capabilities.supports_concurrent_wifi
        || card_catalog::manual_profile(id, "so").as_ref() != Some(&ma)
        || card_catalog::match_active(&id.replace("02748086", "00908086"))
            .is_none_or(|p| p.family_name != "AX211 (Ma, experimental)")
    {
        return Err("AX203 Ma profile or subsystem guard failed".into());
    }
    let mut start = radio_backends::RadioStart::new(ma, 149);
    start.sta_conf = Some("stale.conf".into());
    let plan = radio_backends::build_radio_launch(&start);
    if plan.exe_name != "nekodrop-radio.exe"
        || plan.args.iter().any(|s| s == "--family" || s == "--sta-config")
    {
        return Err("AX203 Ma must use native PCI detection and on-demand mode".into());
    }
    let mut gate = passive_wake_gate::PassiveWakeGate::new();
    let now = std::time::Instant::now();
    if !gate.observe(now, false) {
        return Err("passive wake gate should trigger on first burst".into());
    }
    let mac =
        process_runner::stable_awdl_mac_from_parts("selftest-guid", 0x1234_5678, 1_700_000_000);
    if mac.len() != 17 || !mac.starts_with("02:") {
        return Err(format!("invalid stable AWDL MAC: {mac}"));
    }
    let _ = tap_mac::normalize_mac("aa-bb-cc-dd-ee-ff")
        .ok_or_else(|| "tap_mac normalize failed".to_string())?;
    if !wifi_selection::is_open("open") {
        return Err("wifi_selection::is_open(\"open\") returned false".into());
    }
    supervisor::selftest();
    Ok(format!(
        "nekodrop-service (rust) selftest passed ({} profiles, radio backends, WLAN backup, DPAPI, IPv4, wake, TAP, DNS, ICMP, mock supervisor lifecycle and NPP-Radio v1 checks ok)",
        profiles.len()
    ))
}
