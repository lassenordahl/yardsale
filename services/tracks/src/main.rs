//! Everyone's tracks: takes runs in from phones, and once a day makes one small file of them for Cloudflare to give out.
mod bake;
mod crowd;
mod mountain;
mod publish;
mod rans;
mod run;
mod server;
mod store;

use publish::Publisher;
use server::{Service, lock};
use std::io::{Error, Result};
use std::path::PathBuf;
use std::str::FromStr;
use std::time::{Duration, Instant, SystemTime};
use store::{Kept, Snapshot, Store};

const HELP: &str = "yardsale-tracks <command>

  serve             take runs in, and make and send the mountain every BAKE_HOURS
  bake              make the mountain now, into DATA/public
  publish           send DATA/public to Cloudflare now
  publish --dry-run everything but the sending (no account needed)
  import FILE       keep the runs of a file the game wrote (my-runs.bin)
  crowd FILE N      for trying things: N made-up runs like those in FILE, over 40 days
  stats             what is kept

  From the environment:
  DATA=./data  LISTEN=127.0.0.1:8178  MOUNTAIN=178  BAKE_HOURS=24  MOST_DISK_MB=2000
  SENDER_HEADER=x-forwarded-for  phones come through a tunnel (Tailscale Funnel; Cloudflare's is cf-connecting-ip):
                        tell them apart by the address it writes there
  PREFIX=               what the tunnel leaves before the paths (/yardsale), when it has other services too
  PUBLISH=1             serve sends each new mountain; without it, it only makes them
  WORKER=yardsale-mountain  the name it has on Cloudflare
  DOMAIN=               a name on a domain of that account to give it, instead of its workers.dev address
  WRANGLER=wrangler     and CLOUDFLARE_API_TOKEN, CLOUDFLARE_ACCOUNT_ID, which only wrangler reads";

fn setting<T: FromStr>(name: &str, otherwise: T) -> Result<T> {
    match std::env::var(name) {
        Ok(v) => v.parse().map_err(|_| Error::other(format!("{name}={v:?} makes no sense"))),
        Err(_) => Ok(otherwise),
    }
}

fn now() -> u64 {
    SystemTime::now().duration_since(SystemTime::UNIX_EPOCH).map_or(0, |d| d.as_secs())
}
fn today() -> u32 {
    (now() / 86_400) as u32
}

/// Make the mountain and put it among the files to send. Whether there is a new one.
fn make(from: &Snapshot, mountain: i32, publisher: &Publisher) -> Result<bool> {
    let began = Instant::now();
    let limits = bake::Limits { bytes: publish::MOST_FILE_BYTES as usize, crowd: 3.0 };
    let (bytes, r) = bake::bake(from, mountain, today(), &limits)?;
    // Never give out what cannot be read back.
    if mountain::read(&bytes).is_none_or(|m| m.runs as usize != r.runs) {
        return Err(Error::other("the mountain does not read back; not kept"));
    }
    let new = publisher.stage(&bytes, mountain, r.runs, now())?;
    println!(
        "mountain of {} runs, {} with a line in it, {:.0} km skied, {:.0} km drawn (to {:.1} m a square metre), {:.2} MB, {:.1} s{}",
        r.runs, r.drawn, r.skied_km, r.drawn_km, r.crowd, r.bytes as f64 / 1e6, began.elapsed().as_secs_f64(), if new { "" } else { ", as before" }
    );
    Ok(new)
}

fn main() {
    if let Err(e) = go() {
        eprintln!("{e}");
        std::process::exit(1);
    }
}

fn go() -> Result<()> {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let args: Vec<&str> = args.iter().map(|s| s.as_str()).collect();
    if matches!(args[..], [] | ["help" | "--help" | "-h", ..]) {
        println!("{HELP}");
        return Ok(());
    }
    let data = PathBuf::from(setting("DATA", "data".to_string())?);
    let mountain: i32 = setting("MOUNTAIN", 178)?;
    let open = || Store::open(&data.join("runs"), setting::<u64>("MOST_DISK_MB", 2000)? << 20, 60);
    let publisher = Publisher { dir: data.clone(), worker: setting("WORKER", "yardsale-mountain".into())?, domain: std::env::var("DOMAIN").ok(), wrangler: setting("WRANGLER", "wrangler".into())? };
    match args[..] {
        ["serve"] => {
            let hours: u64 = setting::<u64>("BAKE_HOURS", 24)?.max(6);
            let send = setting("PUBLISH", 0)? == 1;
            let at: String = setting("LISTEN", "127.0.0.1:8178".into())?;
            let mut service = Service::new(open()?, mountain, publisher.public(), std::env::var("SENDER_HEADER").ok());
            service.prefix = setting("PREFIX", String::new())?;
            let service = service;
            let http = tiny_http::Server::http(&at).map_err(|e| Error::other(format!("{at}: {e}")))?;
            println!("on {at}, {} runs kept, a mountain every {hours} h{}", lock(&service.store).runs(), if send { ", sent to Cloudflare" } else { ", not sent" });
            std::thread::scope(|s| {
                s.spawn(|| {
                    // A mountain made and not sent is sent the next time round, new runs or not.
                    let mut unsent = false;
                    let mut hour = 0;
                    loop {
                        if let Err(e) = service.tidy(today()) {
                            eprintln!("could not let old runs go: {e}");
                        }
                        hour += 1;
                        if (hour - 1) % hours != 0 {
                            std::thread::sleep(Duration::from_secs(3600));
                            continue;
                        }
                        let from = lock(&service.store).snapshot();
                        if from.runs() > 0 {
                            let done = make(&from, mountain, &publisher).and_then(|new| {
                                unsent |= new;
                                if send && unsent {
                                    publisher.send(now(), false)?;
                                    unsent = false;
                                    println!("sent");
                                }
                                Ok(())
                            });
                            if let Err(e) = done {
                                eprintln!("no new mountain out: {e}");
                            }
                        }
                        std::thread::sleep(Duration::from_secs(3600));
                    }
                });
                service.listen(&http, today);
            });
        }
        ["bake"] => {
            make(&open()?.snapshot(), mountain, &publisher)?;
        }
        ["publish"] => println!("{}", publisher.send(now(), false)?),
        ["publish", "--dry-run"] => println!("{}", publisher.send(now(), true)?),
        ["import", file] => {
            let w = run::ways();
            let runs = run::read(&std::fs::read(file)?, mountain, 100_000).map_err(Error::other)?;
            let kept: Vec<Kept> = runs.iter().filter(|r| run::plausible(r).is_ok()).map(|r| Kept { id: run::id(r), chains: run::chains(r, &w) }).collect();
            println!("{} of {} runs are new", open()?.add(today(), &kept)?, runs.len());
        }
        ["crowd", file, count] => {
            let runs = run::read(&std::fs::read(file)?, mountain, 100_000).map_err(Error::other)?;
            let count = count.parse().map_err(|_| Error::other("how many?"))?;
            println!("{} runs made up", crowd::fill(&mut open()?, &runs, count, today(), 40)?);
        }
        ["stats"] => {
            let s = open()?;
            println!("{} runs, {:.1} MB", s.runs(), s.bytes() as f64 / 1e6);
        }
        _ => return Err(Error::other(HELP)),
    }
    Ok(())
}
