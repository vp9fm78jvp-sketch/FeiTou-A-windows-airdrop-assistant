// SPDX-License-Identifier: GPL-2.0-only
//! FeiTou binds the single PCI instance selected during elevated setup. The
//! writable service settings never supply hardware IDs or plugin overrides.
use crate::{card, card_catalog, storage};
use serde::Deserialize;
use std::{fs, io, path::{Path, PathBuf}};

#[derive(Clone, Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct Installation {
    format: String,
    target: String,
    instance: String,
    proxy_inf: String,
}

fn invalid() -> io::Error {
    io::Error::new(io::ErrorKind::InvalidData, "Missing or invalid FeiTou installation record")
}

impl Installation {
    pub fn load() -> io::Result<Self> {
        let exe = std::env::current_exe()?;
        let root = exe.parent().ok_or_else(invalid)?;
        let program_files = storage::reg(
            r"SOFTWARE\Microsoft\Windows\CurrentVersion", "ProgramFilesDir"
        ).ok_or_else(invalid)?;
        let expected = PathBuf::from(program_files).join("FeiTou");
        if !root.as_os_str().eq_ignore_ascii_case(expected.as_os_str()) {
            return Err(invalid());
        }
        let record = root.join("FeiTou.install.json");
        storage::check(root)?;
        storage::check(&record)?;
        if fs::metadata(&record)?.len() > 64*1024 {
            return Err(invalid());
        }
        Self::parse(&fs::read_to_string(record)?, root)
    }

    fn parse(json: &str, root: &Path) -> io::Result<Self> {
        let info: Self = serde_json::from_str(json.trim_start_matches('\u{feff}'))
            .map_err(|_| invalid())?;
        let id = regex::Regex::new(
            r"(?i-u)\APCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}&SUBSYS_[0-9A-F]{8}&REV_[0-9A-F]{2}\\[A-Z0-9_&.-]+\z"
        ).unwrap();
        if info.format != "FeiTou-Auto-v2"
            || !info.target.eq_ignore_ascii_case(root.to_str().ok_or_else(invalid)?)
            || !id.is_match(&info.instance)
            || !regex::Regex::new(r"(?i-u)\Aoem[0-9]+\.inf\z").unwrap().is_match(&info.proxy_inf)
            || !card_catalog::supported_pci(&info.instance)
        {
            return Err(invalid());
        }
        Ok(info)
    }

    pub fn matches(&self, id: &str) -> bool {
        self.instance.eq_ignore_ascii_case(id)
    }

    pub fn find(&self, requested: Option<&str>) -> Option<card::CardInfo> {
        if requested.is_some_and(|id| !self.matches(id)) {
            return None;
        }
        let c = card::find(Some(&self.instance))?;
        if !self.matches(&c.instance_id) ||
            card_catalog::match_active(&self.instance).as_ref() != Some(&c.profile) {
            return None;
        }
        // A published WinAWDL package from a different installation must not
        // be treated as our proxy even if its provider/service looks familiar.
        if card::bound_to_proxy(&c) {
            let inf = Path::new(&c.inf_path).file_name()?.to_str()?;
            if !inf.eq_ignore_ascii_case(&self.proxy_inf) {
                return None;
            }
        } else if !card::is_vendor_driver(&c) {
            return None;
        }
        Some(c)
    }

    pub fn unique(&self) -> bool {
        card::unique_pci_instance(&self.instance)
    }
}

#[cfg_attr(test,test)]
pub fn selftest() {
    let root = Path::new(r"C:\Program Files\FeiTou");
    let parse = |instance: &str| {
        let record = serde_json::json!({
            "format":"FeiTou-Auto-v2","target":root,
            "instance":instance,"proxyInf":"oem12.inf"
        });
        Installation::parse(&record.to_string(), root)
    };
    let id = r"PCI\VEN_8086&DEV_7E40&SUBSYS_02748086&REV_20\3&1";
    let item = parse(id).unwrap();
    assert!(item.matches(&id.to_ascii_lowercase()));
    assert!(!item.matches(&id.replace("3&1","3&2")));
    assert!(!item.matches(&id.replace("8086","10EC")));
    for bad in [
        r"USB\VID_2357&PID_0150\00E04C000001",
        r"PCI\VEN_8086&DEV_7E40",
        r"PCI\VEN_8086&DEV_E440&SUBSYS_00008086&REV_20\3&1",
        r"PCI\VEN_FFFF&DEV_FFFF&SUBSYS_00008086&REV_20\3&1",
        r"PCI\VEN_8086&DEV_7E40&SUBSYS_02748086&REV_20\*\2",
    ] {
        assert!(parse(bad).is_err());
    }
    assert!(Installation::parse("{}",root).is_err());
}
