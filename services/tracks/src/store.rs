//! The runs, on the service's own disk: one file a day, added to at its end. Old days fall away, as snow covers tracks.
use crate::run::{Chain, Step};
use std::collections::HashSet;
use std::fs::{self, File, OpenOptions};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};

pub struct Kept {
    pub id: [u8; 16],
    pub chains: Vec<Chain>,
}

pub struct Store {
    dir: PathBuf,
    ids: HashSet<u128>,
    /// Oldest first: the day, how many runs, how many bytes.
    days: Vec<(u32, usize, u64)>,
    pub most_bytes: u64,
    pub most_days: u32,
}

fn encode(kept: &Kept) -> Vec<u8> {
    let mut b = vec![0; 4];
    b.extend(kept.id);
    b.extend((kept.chains.len() as u16).to_le_bytes());
    for c in &kept.chains {
        b.extend(c.x.to_le_bytes());
        b.extend(c.z.to_le_bytes());
        b.extend((c.steps.len() as u16).to_le_bytes());
        b.extend(c.steps.iter().flat_map(|s| [s.heading, s.state]));
    }
    let n = (b.len() - 4) as u32;
    b[..4].copy_from_slice(&n.to_le_bytes());
    b
}

/// The records of a day's file, and where the last whole one ends.
fn split(bytes: &[u8]) -> (Vec<&[u8]>, usize) {
    let (mut out, mut at) = (Vec::new(), 0);
    while let Some(head) = bytes.get(at..at + 4) {
        let n = u32::from_le_bytes(head.try_into().unwrap()) as usize;
        let Some(body) = bytes.get(at + 4..at + 4 + n).filter(|b| b.len() >= 18) else { break };
        out.push(body);
        at += 4 + n;
    }
    (out, at)
}

fn decode(b: &[u8]) -> Option<Kept> {
    let id = b[..16].try_into().ok()?;
    let n = u16::from_le_bytes([b[16], b[17]]);
    let mut at = 18;
    let mut chains = Vec::with_capacity(n as usize);
    for _ in 0..n {
        let h = b.get(at..at + 10)?;
        let x = i32::from_le_bytes(h[..4].try_into().ok()?);
        let z = i32::from_le_bytes(h[4..8].try_into().ok()?);
        let len = u16::from_le_bytes([h[8], h[9]]) as usize;
        at += 10;
        let steps = b.get(at..at + len * 2)?.chunks(2).map(|s| Step { heading: s[0], state: s[1] }).collect();
        at += len * 2;
        chains.push(Chain { x, z, steps });
    }
    Some(Kept { id, chains })
}

impl Store {
    fn path(&self, day: u32) -> PathBuf {
        self.dir.join(format!("runs-{day:06}.log"))
    }

    pub fn open(dir: &Path, most_bytes: u64, most_days: u32) -> std::io::Result<Store> {
        fs::create_dir_all(dir)?;
        let mut s = Store { dir: dir.into(), ids: HashSet::new(), days: Vec::new(), most_bytes, most_days };
        let mut days: Vec<u32> = fs::read_dir(dir)?
            .filter_map(|e| e.ok()?.file_name().to_str()?.strip_prefix("runs-")?.strip_suffix(".log")?.parse().ok())
            .collect();
        days.sort();
        for day in days {
            let bytes = fs::read(s.path(day))?;
            let (records, end) = split(&bytes);
            for r in &records {
                s.ids.insert(u128::from_le_bytes(r[..16].try_into().unwrap()));
            }
            // Cut off a record left half written when the power went.
            if end < bytes.len() {
                OpenOptions::new().write(true).open(s.path(day))?.set_len(end as u64)?;
            }
            s.days.push((day, records.len(), end as u64));
        }
        Ok(s)
    }

    pub fn runs(&self) -> usize {
        self.days.iter().map(|d| d.1).sum()
    }
    pub fn bytes(&self) -> u64 {
        self.days.iter().map(|d| d.2).sum()
    }

    /// Keep these runs, on disk before it says so. How many were new.
    pub fn add(&mut self, day: u32, runs: &[Kept]) -> std::io::Result<usize> {
        // A clock set back never writes into the past.
        let day = day.max(self.days.last().map_or(0, |d| d.0));
        let mut bytes = Vec::new();
        let mut fresh = Vec::new();
        for r in runs {
            let id = u128::from_le_bytes(r.id);
            if self.ids.contains(&id) || fresh.contains(&id) {
                continue;
            }
            bytes.extend(encode(r));
            fresh.push(id);
        }
        if fresh.is_empty() {
            return Ok(0);
        }
        let mut f = OpenOptions::new().create(true).append(true).open(self.path(day))?;
        let before = f.metadata()?.len();
        if let Err(e) = f.write_all(&bytes).and_then(|_| f.sync_data()) {
            // Disk full: leave no half record for the next one to land on.
            let _ = f.set_len(before);
            return Err(e);
        }
        if self.days.last().is_none_or(|d| d.0 != day) {
            self.days.push((day, 0, 0));
        }
        let last = self.days.last_mut().unwrap();
        last.1 += fresh.len();
        last.2 += bytes.len() as u64;
        self.ids.extend(&fresh);
        self.drop_old(day)?;
        self.make_room()?;
        Ok(fresh.len())
    }

    /// Whole days go once snowed over. Called by the clock too, new runs or not: the privacy policy promises it.
    pub fn drop_old(&mut self, today: u32) -> std::io::Result<()> {
        while self.days.first().is_some_and(|d| d.0 + self.most_days <= today) {
            self.drop_oldest()?;
        }
        Ok(())
    }

    /// The oldest days go when there is no room, but never the one being written.
    fn make_room(&mut self) -> std::io::Result<()> {
        while self.days.len() > 1 && self.bytes() > self.most_bytes {
            self.drop_oldest()?;
        }
        Ok(())
    }

    fn drop_oldest(&mut self) -> std::io::Result<()> {
        let day = self.days[0].0;
        let bytes = fs::read(self.path(day))?;
        for r in split(&bytes).0 {
            self.ids.remove(&u128::from_le_bytes(r[..16].try_into().unwrap()));
        }
        fs::remove_file(self.path(day))?;
        self.days.remove(0);
        Ok(())
    }

    /// What there is to read, to be read without holding up who is adding to it.
    pub fn snapshot(&self) -> Snapshot {
        Snapshot { days: self.days.iter().map(|&(day, n, len)| (day, n, len, self.path(day))).collect() }
    }
}

pub struct Snapshot {
    days: Vec<(u32, usize, u64, PathBuf)>,
}

impl Snapshot {
    pub fn runs(&self) -> usize {
        self.days.iter().map(|d| d.1).sum()
    }

    /// Every run, the newest first, a day in memory at a time.
    pub fn newest_first(&self, mut each: impl FnMut(usize, u32, Kept)) -> std::io::Result<()> {
        let mut n = 0;
        for (day, _, len, path) in self.days.iter().rev() {
            let mut bytes = Vec::with_capacity(*len as usize);
            File::open(path)?.take(*len).read_to_end(&mut bytes)?;
            for r in split(&bytes).0.into_iter().rev() {
                if let Some(k) = decode(r) {
                    each(n, *day, k);
                }
                n += 1;
            }
        }
        Ok(())
    }
}

#[cfg(test)]
pub mod tests {
    use super::*;
    use crate::run::{chains, id, tests::turns, ways};

    pub fn scratch(name: &str) -> PathBuf {
        let d = std::env::temp_dir().join(format!("yardsale-tracks-{}-{name}", std::process::id()));
        let _ = fs::remove_dir_all(&d);
        d
    }
    pub fn kept(x: i32, keys: usize) -> Kept {
        let r = turns(x, 0, keys, 0.8);
        Kept { id: id(&r), chains: chains(&r, &ways()) }
    }

    #[test]
    fn runs_are_kept_once_and_outlive_a_restart() {
        let dir = scratch("store");
        let mut s = Store::open(&dir, 1 << 30, 60).unwrap();
        assert_eq!(s.add(100, &[kept(0, 100), kept(50, 100), kept(0, 100)]).unwrap(), 2);
        assert_eq!(s.add(101, &[kept(0, 100), kept(900, 100)]).unwrap(), 1);
        drop(s);
        // Half a record at the end, as a crash would leave.
        OpenOptions::new().append(true).open(dir.join("runs-000101.log")).unwrap().write_all(&[200, 0, 0, 0, 7]).unwrap();
        let mut s = Store::open(&dir, 1 << 30, 60).unwrap();
        assert_eq!(s.runs(), 3);
        assert_eq!(s.add(101, &[kept(900, 100)]).unwrap(), 0);
        assert_eq!(s.add(101, &[kept(1200, 100)]).unwrap(), 1);
        let mut seen = Vec::new();
        s.snapshot().newest_first(|n, day, k| seen.push((n, day, k.id))).unwrap();
        let ids = [kept(1200, 100).id, kept(900, 100).id, kept(50, 100).id, kept(0, 100).id];
        assert_eq!(seen, vec![(0, 101, ids[0]), (1, 101, ids[1]), (2, 100, ids[2]), (3, 100, ids[3])]);
        fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn the_disk_never_fills() {
        let dir = scratch("full");
        let mut s = Store::open(&dir, 20_000, 60).unwrap();
        for day in 0..200 {
            s.add(day, &(0..10).map(|i| kept(day as i32 * 100 + i, 60)).collect::<Vec<_>>()).unwrap();
            assert!(s.bytes() <= 20_000 + 4000);
        }
        assert_eq!(s.ids.len(), s.runs());
        assert_eq!(fs::read_dir(&dir).unwrap().count(), s.days.len());
        s.add(400, &[kept(7, 60)]).unwrap();
        assert_eq!(s.runs(), 1, "sixty days on, the rest are snowed over");
        fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn old_runs_go_by_the_clock_with_nobody_skiing() {
        let dir = scratch("clock");
        let mut s = Store::open(&dir, 1 << 30, 60).unwrap();
        s.add(100, &[kept(0, 40)]).unwrap();
        s.add(101, &[kept(900, 40)]).unwrap();
        s.drop_old(159).unwrap();
        assert_eq!(s.runs(), 2);
        s.drop_old(160).unwrap();
        assert_eq!(s.runs(), 1);
        s.drop_old(400).unwrap();
        assert_eq!((s.runs(), fs::read_dir(&dir).unwrap().count()), (0, 0), "the last day goes too");
        assert_eq!(s.add(400, &[kept(0, 40)]).unwrap(), 1, "and is forgotten");
        fs::remove_dir_all(dir).unwrap();
    }
}
