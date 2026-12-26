//! The mountain put where everyone gets it: static files on Cloudflare, sent with Cloudflare's own `wrangler`.
//!
//! What is sent is files and nothing else. No Worker script, so nobody's download is a Worker request; no R2, KV, D1 or
//! anything else that counts or bills. Requests for static files are free and unlimited on the free plan
//! (developers.cloudflare.com/workers/static-assets/billing-and-limitations, read 2026-12-25), so how many play does
//! not matter. What is left to run out of is checked here before each send, far under where the plan ends.
use sha2::{Digest, Sha256};
use std::fs;
use std::io::{Error, Result};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::time::{Duration, Instant};

/// The plan's: 25 MiB a file. Ours.
pub const MOST_FILE_BYTES: u64 = 10_000_000;
/// The plan's: 20,000 files. Ours: the list, the headers, and the last few mountains.
pub const MOST_FILES: usize = 8;
/// The plan has no number for this, but its API takes 1200 calls in five minutes; a send is about ten.
pub const MOST_SENDS_A_DAY: usize = 4;
/// Older mountains kept up, for a phone that read the list just before a new one came.
const KEPT: usize = 3;

const HEADERS: &str = "/v1/*/latest.json\n  Cache-Control: public, max-age=3600\n/v1/*.bin\n  Cache-Control: public, max-age=31536000, immutable\n";

pub struct Publisher {
    pub dir: PathBuf,
    pub worker: String,
    /// Where it is found, or None for its workers.dev address.
    pub domain: Option<String>,
    pub wrangler: String,
}

fn write_whole(path: &Path, bytes: &[u8]) -> Result<()> {
    let new = path.with_extension("new");
    fs::write(&new, bytes)?;
    fs::rename(new, path)
}

impl Publisher {
    pub fn public(&self) -> PathBuf {
        self.dir.join("public")
    }

    /// Put a mountain among the files to send. False when it is the one already there.
    pub fn stage(&self, bytes: &[u8], mountain: i32, runs: usize, now: u64) -> Result<bool> {
        let of = self.public().join(format!("v1/{mountain}"));
        fs::create_dir_all(&of)?;
        let hash: String = Sha256::digest(bytes)[..8].iter().map(|b| format!("{b:02x}")).collect();
        let name = format!("{hash}.bin");
        let list = of.join("latest.json");
        let old = fs::read_to_string(&list).unwrap_or_default();
        if old.contains(&hash) && of.join(&name).exists() {
            return Ok(false);
        }
        write_whole(&of.join(&name), bytes)?;
        // Newest first by when they were written; the new one stays whatever the clock says.
        let mut bins: Vec<(std::time::SystemTime, PathBuf)> = fs::read_dir(&of)?
            .filter_map(|e| {
                let e = e.ok()?;
                let p = e.path();
                (p.extension()? == "bin" && p.file_name()? != name.as_str()).then_some((e.metadata().ok()?.modified().ok()?, p))
            })
            .collect();
        bins.sort_by(|a, b| b.cmp(a));
        for (_, p) in bins.iter().skip(KEPT - 1) {
            fs::remove_file(p)?;
        }
        let json = serde_json::json!({ "format": 1, "mountain": mountain, "file": format!("/v1/{mountain}/{name}"), "bytes": bytes.len(), "runs": runs, "made": now });
        write_whole(&list, json.to_string().as_bytes())?;
        fs::write(self.public().join("_headers"), HEADERS)?;
        Ok(true)
    }

    fn config(&self) -> serde_json::Value {
        let mut c = serde_json::json!({
            "name": self.worker,
            "compatibility_date": "2026-12-01",
            "workers_dev": self.domain.is_none(),
            "preview_urls": false,
            "assets": { "directory": "./public" },
        });
        // A name of our own, on a domain the account has. Static files cost nothing there either.
        if let Some(d) = &self.domain {
            c["routes"] = serde_json::json!([{ "pattern": d, "custom_domain": true }]);
        }
        c
    }

    /// Everything that could go past the free plan. An error here is a send that does not happen.
    fn check(&self, now: u64) -> Result<Vec<u64>> {
        let refuse = |why: String| Err(Error::other(format!("not sent: {why}")));
        let name_ok = (1..=63).contains(&self.worker.len())
            && self.worker.bytes().all(|b| b.is_ascii_lowercase() || b.is_ascii_digit() || b == b'-')
            && !self.worker.starts_with('-')
            && !self.worker.ends_with('-');
        if !name_ok {
            return refuse(format!("{:?} is no name for a Worker", self.worker));
        }
        let (mut files, mut todo) = (0, vec![self.public()]);
        while let Some(d) = todo.pop() {
            for e in fs::read_dir(d)? {
                let e = e?;
                if e.file_type()?.is_dir() {
                    todo.push(e.path());
                    continue;
                }
                files += 1;
                // A script here would make every request a Worker request, 100,000 of them a day.
                if e.file_name().to_string_lossy().starts_with("_worker") {
                    return refuse("there is a script among the files".into());
                }
                let n = e.metadata()?.len();
                if n > MOST_FILE_BYTES {
                    return refuse(format!("{} is {n} bytes, over {MOST_FILE_BYTES}", e.path().display()));
                }
            }
        }
        if files > MOST_FILES {
            return refuse(format!("{files} files, over {MOST_FILES}"));
        }
        let sends: Vec<u64> = match fs::read_to_string(self.dir.join("sends.json")) {
            Ok(s) => serde_json::from_str(&s).map_err(|e| Error::other(format!("not sent: sends.json is broken: {e}")))?,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Vec::new(),
            Err(e) => return Err(e),
        };
        let today: Vec<u64> = sends.into_iter().filter(|&t| t + 86_400 > now).collect();
        if today.len() >= MOST_SENDS_A_DAY {
            return refuse(format!("{MOST_SENDS_A_DAY} sends in a day already"));
        }
        Ok(today)
    }

    /// Send what is staged. A dry run asks wrangler to do all but the sending, and needs no account.
    pub fn send(&self, now: u64, dry: bool) -> Result<String> {
        let mut sends = self.check(now)?;
        write_whole(&self.dir.join("wrangler.json"), serde_json::to_string_pretty(&self.config())?.as_bytes())?;
        if !dry {
            // Counted before it is tried: a send that fails over and over must not go on for ever.
            sends.push(now);
            write_whole(&self.dir.join("sends.json"), serde_json::to_string(&sends)?.as_bytes())?;
        }
        let log = self.dir.join("wrangler.log");
        let out = fs::File::create(&log)?;
        let mut c = Command::new(&self.wrangler);
        c.args(["deploy", "--config", "wrangler.json"]).current_dir(&self.dir).env("CI", "1").env("WRANGLER_SEND_METRICS", "false");
        if dry {
            c.arg("--dry-run");
        }
        let mut child = c.stdin(Stdio::null()).stdout(out.try_clone()?).stderr(out).spawn().map_err(|e| Error::other(format!("{}: {e}", self.wrangler)))?;
        let began = Instant::now();
        let status = loop {
            if let Some(s) = child.try_wait()? {
                break s;
            }
            if began.elapsed() > Duration::from_secs(600) {
                child.kill()?;
                child.wait()?;
                return Err(Error::other("wrangler took over ten minutes"));
            }
            std::thread::sleep(Duration::from_millis(200));
        };
        let said = fs::read_to_string(&log)?;
        if status.success() { Ok(said) } else { Err(Error::other(format!("wrangler failed ({status}): {said}"))) }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::store::tests::scratch;

    /// A wrangler that writes down how it was called.
    fn publisher(name: &str) -> Publisher {
        let dir = scratch(name);
        fs::create_dir_all(&dir).unwrap();
        let fake = dir.join("fake-wrangler");
        fs::write(&fake, "#!/bin/sh\necho \"$@\" >> calls.txt\n").unwrap();
        #[cfg(unix)]
        fs::set_permissions(&fake, std::os::unix::fs::PermissionsExt::from_mode(0o755)).unwrap();
        Publisher { wrangler: fake.to_str().unwrap().into(), dir, worker: "a-mountain".into(), domain: None }
    }
    fn calls(p: &Publisher) -> usize {
        fs::read_to_string(p.dir.join("calls.txt")).unwrap_or_default().lines().count()
    }

    #[test]
    fn only_files_are_sent() {
        let p = publisher("files");
        assert!(p.stage(b"one", 178, 5, 100).unwrap());
        assert!(!p.stage(b"one", 178, 5, 200).unwrap(), "the same mountain is not a new one");
        p.send(100, false).unwrap();
        assert_eq!(calls(&p), 1);
        let c: serde_json::Value = serde_json::from_str(&fs::read_to_string(p.dir.join("wrangler.json")).unwrap()).unwrap();
        let mut keys: Vec<&String> = c.as_object().unwrap().keys().collect();
        keys.sort();
        assert_eq!(keys, ["assets", "compatibility_date", "name", "preview_urls", "workers_dev"], "no script and nothing that bills");
        let named = Publisher { domain: Some("tracks.example.com".into()), dir: p.dir.clone(), worker: p.worker.clone(), wrangler: p.wrangler.clone() }.config();
        assert_eq!(named["routes"], serde_json::json!([{ "pattern": "tracks.example.com", "custom_domain": true }]));
        assert_eq!(named["workers_dev"], false);
        for i in 0..20 {
            p.stage(format!("mountain {i}").as_bytes(), 178, 5, 300).unwrap();
        }
        let list: serde_json::Value = serde_json::from_str(&fs::read_to_string(p.public().join("v1/178/latest.json")).unwrap()).unwrap();
        assert_eq!(fs::read(p.public().join(&list["file"].as_str().unwrap()[1..])).unwrap(), b"mountain 19");
        assert_eq!(fs::read_dir(p.public().join("v1/178")).unwrap().count(), KEPT + 1);
        fs::remove_dir_all(&p.dir).unwrap();
    }

    #[test]
    fn a_send_past_the_free_plan_does_not_happen() {
        let mut p = publisher("free");
        p.stage(b"one", 178, 5, 100).unwrap();
        for i in 0..MOST_SENDS_A_DAY as u64 {
            p.send(1000 + i, false).unwrap();
        }
        assert!(p.send(2000, false).unwrap_err().to_string().contains("sends in a day"));
        assert_eq!(calls(&p), MOST_SENDS_A_DAY);
        let tomorrow = 1000 + 86_400 + 10;
        p.stage(&vec![7; MOST_FILE_BYTES as usize + 1], 178, 5, tomorrow).unwrap();
        assert!(p.send(tomorrow, false).unwrap_err().to_string().contains("over 10000000"));
        p.stage(b"small", 178, 5, tomorrow).unwrap();
        for f in fs::read_dir(p.public().join("v1/178")).unwrap().flatten().filter(|f| f.metadata().unwrap().len() > 1000) {
            fs::remove_file(f.path()).unwrap();
        }
        fs::write(p.public().join("_worker.js"), "export default {}").unwrap();
        assert!(p.send(tomorrow, false).unwrap_err().to_string().contains("script"));
        fs::remove_file(p.public().join("_worker.js")).unwrap();
        for i in 0..MOST_FILES {
            fs::write(p.public().join(format!("{i}")), "x").unwrap();
        }
        assert!(p.send(tomorrow, false).unwrap_err().to_string().contains("files, over"));
        for i in 0..MOST_FILES {
            fs::remove_file(p.public().join(format!("{i}"))).unwrap();
        }
        fs::write(p.dir.join("sends.json"), "[1,").unwrap();
        assert!(p.send(tomorrow, false).is_err(), "not knowing how many is no reason to send");
        fs::remove_file(p.dir.join("sends.json")).unwrap();
        p.worker = "../x".into();
        assert!(p.send(tomorrow, false).is_err());
        assert_eq!(calls(&p), MOST_SENDS_A_DAY, "and wrangler was never asked");
        fs::remove_dir_all(&p.dir).unwrap();
    }
}
