//! Where the phones send their runs. They get the mountain from Cloudflare; the copy here is to try things with.
use crate::run::{self, chains, id, plausible, ways};
use crate::store::{Kept, Store};
use std::collections::HashMap;
use std::io::Read;
use std::path::{Path, PathBuf};
use std::sync::{Mutex, MutexGuard};
use tiny_http::{Header, Method, Request, Response, Server};

pub const MOST_BODY: usize = 512 << 10;
pub const MOST_RUNS: usize = 50;
/// From one address in a day. A run is three minutes, so this is fifteen hours of skiing; a household shares one.
const MOST_FROM_ONE: usize = 300;
/// From everyone in a day: 200 MB of disk.
const MOST_IN_A_DAY: usize = 200_000;

#[derive(Default)]
struct Today {
    day: u32,
    all: usize,
    /// Addresses are kept here for the day, in memory only, and never written down.
    from: HashMap<String, usize>,
}

pub struct Service {
    pub store: Mutex<Store>,
    today: Mutex<Today>,
    ways: [(i32, i32); 256],
    pub mountain: i32,
    pub public: PathBuf,
    /// Behind a tunnel, the header it writes the sender's address in. Without one, anyone could write that header.
    pub sender_header: Option<String>,
    /// What a tunnel shared with other services puts before our paths: "/yardsale". Paths without it are answered too.
    pub prefix: String,
}

pub struct Answer(pub u16, pub serde_json::Value);

/// A thread that fell over must not take the service with it: what is locked is whole between calls.
pub fn lock<T>(m: &Mutex<T>) -> MutexGuard<'_, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}

impl Service {
    pub fn new(store: Store, mountain: i32, public: PathBuf, sender_header: Option<String>) -> Service {
        Service { store: Mutex::new(store), today: Default::default(), ways: ways(), mountain, public, sender_header, prefix: String::new() }
    }

    /// What the clock does, new runs or not: old runs go, and yesterday's addresses are forgotten.
    pub fn tidy(&self, day: u32) -> std::io::Result<()> {
        let mut t = lock(&self.today);
        if t.day != day {
            *t = Today { day, ..Default::default() };
        }
        drop(t);
        lock(&self.store).drop_old(day)
    }

    /// Runs from a phone. A 200 says each is kept, known already or refused for good: the phone may forget them all.
    pub fn take(&self, body: &[u8], from: &str, day: u32) -> Answer {
        let say = |code, why: &str| Answer(code, serde_json::json!({ "error": why }));
        let runs = match run::read(body, self.mountain, MOST_RUNS) {
            Ok(r) => r,
            Err(why) => return say(400, &why),
        };
        let sent = runs.len();
        {
            let mut t = lock(&self.today);
            if t.day != day {
                *t = Today { day, ..Default::default() };
            }
            let mine = t.from.get(from).copied().unwrap_or(0);
            if mine + sent > MOST_FROM_ONE || t.all + sent > MOST_IN_A_DAY {
                return say(429, "enough for today");
            }
            t.all += sent;
            t.from.insert(from.to_string(), mine + sent);
        }
        let kept: Vec<Kept> = runs
            .iter()
            .filter(|r| plausible(r).is_ok())
            .map(|r| Kept { id: id(r), chains: chains(r, &self.ways) })
            .filter(|k| !k.chains.is_empty())
            .collect();
        match lock(&self.store).add(day, &kept) {
            Ok(new) => Answer(200, serde_json::json!({ "kept": new, "known": kept.len() - new, "refused": sent - kept.len() })),
            Err(e) => {
                eprintln!("could not keep runs: {e}");
                say(503, "try again later")
            }
        }
    }

    fn file(&self, url: &str) -> Option<Vec<u8>> {
        // Only names this service makes: letters, digits, and one dot.
        let rest = url.strip_prefix("/v1/")?;
        let (m, name) = rest.split_once('/')?;
        let plain = |s: &str| !s.is_empty() && s.bytes().all(|b| b.is_ascii_alphanumeric());
        let (stem, kind) = name.split_once('.')?;
        if m != self.mountain.to_string() || !plain(stem) || !plain(kind) {
            return None;
        }
        std::fs::read(Path::new(&self.public).join("v1").join(m).join(name)).ok()
    }

    fn path<'a>(&self, url: &'a str) -> &'a str {
        url.strip_prefix(self.prefix.as_str()).filter(|rest| rest.starts_with('/')).unwrap_or(url)
    }

    pub fn answer(&self, mut request: Request, day: u32) {
        let from = request
            .headers()
            .iter()
            .find(|h| self.sender_header.as_deref().is_some_and(|name| h.field.as_str().as_str().eq_ignore_ascii_case(name)))
            // Of a list, the last is the one the tunnel itself wrote.
            .map(|h| h.value.as_str().rsplit(',').next().unwrap_or("").trim().to_string())
            .or_else(|| request.remote_addr().map(|a| a.ip().to_string()))
            .unwrap_or_default();
        let Answer(code, json) = match (request.method().clone(), self.path(&request.url().to_string())) {
            (Method::Post, "/v1/runs") => {
                let mut body = Vec::new();
                let read = request.as_reader().take(MOST_BODY as u64 + 1).read_to_end(&mut body);
                match read {
                    Ok(_) if body.len() > MOST_BODY => Answer(413, serde_json::json!({ "error": "too much at once" })),
                    Ok(_) => self.take(&body, &from, day),
                    Err(_) => return,
                }
            }
            (Method::Get, "/healthz") => {
                let s = lock(&self.store);
                Answer(200, serde_json::json!({ "runs": s.runs(), "bytes": s.bytes() }))
            }
            (Method::Get, url) => match self.file(url) {
                Some(bytes) => {
                    let _ = request.respond(Response::from_data(bytes));
                    return;
                }
                None => Answer(404, serde_json::json!({ "error": "nothing here" })),
            },
            _ => Answer(405, serde_json::json!({ "error": "no" })),
        };
        let kind = Header::from_bytes("Content-Type", "application/json").unwrap();
        let _ = request.respond(Response::from_string(json.to_string()).with_status_code(code).with_header(kind));
    }

    pub fn listen(&self, server: &Server, clock: impl Fn() -> u32 + Sync) {
        std::thread::scope(|s| {
            for _ in 0..4 {
                s.spawn(|| {
                    while let Ok(r) = server.recv() {
                        let day = clock();
                        // One bad request is one bad request.
                        let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| self.answer(r, day)));
                    }
                });
            }
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::run::{tests::turns, write};
    use crate::store::tests::scratch;
    use std::io::Write;
    use std::net::TcpStream;

    fn service(name: &str) -> (PathBuf, Service) {
        let dir = scratch(name);
        let store = Store::open(&dir.join("runs"), 1 << 30, 60).unwrap();
        let s = Service::new(store, 178, dir.join("public"), Some("x-forwarded-for".into()));
        (dir, s)
    }

    #[test]
    fn a_batch_sent_twice_is_kept_once() {
        let (dir, s) = service("twice");
        let mut still = turns(0, 0, 100, 0.5);
        for k in &mut still.keys {
            (k.x, k.z) = (5, 5);
        }
        let body = write(&[turns(0, 0, 300, 0.7), turns(500, 0, 300, 0.7), still], 178);
        let Answer(code, a) = s.take(&body, "a", 50);
        assert_eq!((code, a["kept"].as_u64(), a["known"].as_u64(), a["refused"].as_u64()), (200, Some(2), Some(0), Some(1)));
        let Answer(code, a) = s.take(&body, "a", 50);
        assert_eq!((code, a["kept"].as_u64(), a["known"].as_u64()), (200, Some(0), Some(2)));
        assert_eq!(s.take(b"junk", "a", 50).0, 400);
        std::fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn nobody_can_fill_the_mountain_alone() {
        let (dir, s) = service("alone");
        for n in 0..12 {
            let batch: Vec<_> = (0..MOST_RUNS as i32).map(|i| turns(n * 900 + i * 11, 0, 60, 0.6)).collect();
            let code = s.take(&write(&batch, 178), "a", 50).0;
            assert_eq!(code, if (n as usize + 1) * MOST_RUNS <= MOST_FROM_ONE { 200 } else { 429 });
        }
        let one = write(&[turns(77, 77, 60, 0.6)], 178);
        assert_eq!(s.take(&one, "b", 50).0, 200, "others still can");
        assert_eq!(s.take(&one, "a", 51).0, 200, "and tomorrow so can they");
        std::fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn addresses_are_forgotten_by_the_clock() {
        let (dir, s) = service("forget");
        s.take(&write(&[turns(0, 0, 60, 0.6)], 178), "a", 50);
        s.tidy(50).unwrap();
        assert_eq!(lock(&s.today).from.len(), 1);
        s.tidy(51).unwrap();
        assert!(lock(&s.today).from.is_empty());
        assert_eq!(lock(&s.store).runs(), 1);
        s.tidy(110).unwrap();
        assert_eq!(lock(&s.store).runs(), 0);
        std::fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn over_http() {
        let (dir, mut s) = service("http");
        s.prefix = "/yardsale".into();
        std::fs::create_dir_all(dir.join("public/v1/178")).unwrap();
        std::fs::write(dir.join("public/v1/178/latest.json"), "{}").unwrap();
        std::fs::write(dir.join("secret"), "x").unwrap();
        let server = Server::http("127.0.0.1:0").unwrap();
        let at = server.server_addr().to_ip().unwrap();
        let ask = |head: &str, body: &[u8]| {
            let mut c = TcpStream::connect(at).unwrap();
            write!(c, "{head} HTTP/1.1\r\nHost: x\r\nConnection: close\r\nX-Forwarded-For: 9.9.9.9, 1.2.3.4\r\nContent-Length: {}\r\n\r\n", body.len()).unwrap();
            let _ = c.write_all(body);
            let mut out = String::new();
            let _ = c.read_to_string(&mut out);
            out.get(9..12).unwrap_or("").to_string()
        };
        std::thread::scope(|scope| {
            scope.spawn(|| s.listen(&server, || 50));
            assert_eq!(ask("POST /v1/runs", &write(&[turns(0, 0, 300, 0.7)], 178)), "200");
            assert_eq!(ask("POST /v1/runs", b"junk"), "400");
            assert_eq!(ask("GET /v1/178/latest.json", b""), "200");
            assert_eq!(ask("GET /v1/178/../../../secret", b""), "404");
            assert_eq!(ask("GET /healthz", b""), "200");
            assert_eq!(ask("GET /yardsale/healthz", b""), "200");
            assert_eq!(ask("GET /yardsale/v1/178/latest.json", b""), "200");
            assert_eq!(ask("POST /yardsale/v1/runs", b"junk"), "400");
            assert_eq!(ask("GET /yardsale/v1/178/../../../secret", b""), "404");
            assert_eq!(ask("GET /yardsalehealthz", b""), "404");
            assert_eq!(ask("GET /other/healthz", b""), "404");
            assert_eq!(ask("DELETE /v1/runs", b""), "405");
            for _ in 0..4 {
                server.unblock();
            }
        });
        assert_eq!(lock(&s.store).runs(), 1);
        assert_eq!(lock(&s.today).from.keys().collect::<Vec<_>>(), ["1.2.3.4"], "not the one the sender made up");
        std::fs::remove_dir_all(dir).unwrap();
    }
}
