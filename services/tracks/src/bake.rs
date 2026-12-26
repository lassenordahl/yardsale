//! From every run kept to one file of a fixed size. All of them are counted in the traffic; each has its loneliest
//! stretch drawn; then the newest lines fill in wherever the snow can still show another one.
use crate::mountain::{self, AGES, CELLS, LONGEST, Mountain, SQUARES, Stroke, cell_of, square_of};
use crate::run::{Chain, FINE, ways};
use crate::store::Snapshot;

pub struct Limits {
    pub bytes: usize,
    /// Metres of line on a square metre past which more cannot be told apart.
    pub crowd: f32,
}

#[derive(Debug)]
pub struct Report {
    pub runs: usize,
    pub drawn: usize,
    pub skied_km: f64,
    pub drawn_km: f64,
    pub bytes: usize,
    pub crowd: f32,
}

const METRES: f32 = 4.0;
const SQUARE_M2: f32 = 64.0;

/// How snowed over a line is, by its days.
pub fn age(days: u32) -> u8 {
    [1, 2, 4, 7, 14, 28, 42].iter().filter(|&&d| days >= d).count() as u8
}

/// The pieces of a chain: from step, how many. None is a stub.
fn pieces(steps: usize) -> impl Iterator<Item = (usize, usize)> {
    let n = steps.div_ceil(LONGEST);
    (0..n).map(move |i| (steps * i / n, steps * (i + 1) / n - steps * i / n))
}

/// Every place a chain steps to, in 1/256 units: one more than it has steps.
fn walk(chain: &Chain, ways: &[(i32, i32); 256], out: &mut Vec<(i32, i32)>) {
    out.clear();
    let (mut x, mut z) = (chain.x * FINE, chain.z * FINE);
    out.push((x, z));
    for s in &chain.steps {
        x += ways[s.heading as usize].0;
        z += ways[s.heading as usize].1;
        out.push((x, z));
    }
}

pub fn bake(from: &Snapshot, mountain: i32, today: u32, limits: &Limits) -> std::io::Result<(Vec<u8>, Report)> {
    let ways = ways();
    let mut places = Vec::new();
    let runs = from.runs();

    // How many runs crossed each square: a run counts once however it winds about there.
    let mut over = vec![0u32; SQUARES * SQUARES];
    let mut last = vec![u32::MAX; SQUARES * SQUARES];
    let mut steps = 0u64;
    from.newest_first(|n, _, k| {
        for c in &k.chains {
            walk(c, &ways, &mut places);
            steps += c.steps.len() as u64;
            for q in places.iter().filter_map(|p| square_of(p.0, p.1)) {
                if last[q] != n as u32 {
                    last[q] = n as u32;
                    over[q] += 1;
                }
            }
        }
    })?;
    drop(last);

    // Each run's own stretch: where the fewest others went.
    let mut own = vec![u32::MAX; runs];
    let mut load = vec![0f32; SQUARES * SQUARES];
    from.newest_first(|n, _, k| {
        let (mut best, mut at, mut i) = (f32::MAX, Vec::new(), 0);
        for c in &k.chains {
            walk(c, &ways, &mut places);
            for (a, len) in pieces(c.steps.len()) {
                let squares: Vec<usize> = places[a..a + len].iter().filter_map(|p| square_of(p.0, p.1)).collect();
                let crowd = squares.iter().map(|&q| (over[q] as f32).ln()).sum::<f32>() / squares.len().max(1) as f32 + 8.0 / len as f32;
                if crowd < best && !squares.is_empty() {
                    (best, at, own[n]) = (crowd, squares, i);
                }
                i += 1;
            }
        }
        for q in at {
            load[q] += METRES / SQUARE_M2;
        }
    })?;

    let mut crowd = limits.crowd;
    loop {
        let mut load = load.clone();
        let mut cells: Vec<Vec<Stroke>> = vec![Vec::new(); CELLS * CELLS];
        let (mut drawn, mut drawn_steps) = (0, 0u64);
        from.newest_first(|n, day, k| {
            let mut i = 0;
            let mut any = false;
            for c in &k.chains {
                walk(c, &ways, &mut places);
                for (a, len) in pieces(c.steps.len()) {
                    let mine = own[n] == i;
                    i += 1;
                    let on = &places[a..a + len];
                    if !mine {
                        let full: f32 = on.iter().filter_map(|p| square_of(p.0, p.1)).map(|q| load[q]).sum::<f32>() / len as f32;
                        if full >= crowd {
                            continue;
                        }
                        for q in on.iter().filter_map(|p| square_of(p.0, p.1)) {
                            load[q] += METRES / SQUARE_M2;
                        }
                    }
                    let (x, z) = ((on[0].0 + FINE / 2).div_euclid(FINE), (on[0].1 + FINE / 2).div_euclid(FINE));
                    let Some(cell) = cell_of(x, z) else { continue };
                    let s = &c.steps;
                    cells[cell].push(Stroke {
                        x,
                        z,
                        before: s[a.saturating_sub(1)].heading,
                        after: s[(a + len).min(s.len() - 1)].heading,
                        age: age(today.saturating_sub(day)).min(AGES - 1),
                        steps: s[a..a + len].to_vec(),
                    });
                    any = true;
                    drawn_steps += len as u64;
                }
            }
            drawn += any as usize;
        })?;
        // Quarters of a doubling.
        let traffic = over.iter().map(|&n| ((1.0 + n as f32).log2() * 4.0).round().min(63.0) as u8).collect();
        let m = Mountain { mountain, day: today, runs: runs as u32, traffic, cells };
        let bytes = mountain::write(&m);
        if bytes.len() <= limits.bytes {
            let report = Report {
                runs,
                drawn,
                skied_km: steps as f64 * METRES as f64 / 1000.0,
                drawn_km: drawn_steps as f64 * METRES as f64 / 1000.0,
                bytes: bytes.len(),
                crowd,
            };
            return Ok((bytes, report));
        }
        if crowd < 0.01 {
            // Even one stretch each is too much: the oldest go without.
            let own_left = own.iter().filter(|&&o| o != u32::MAX).count();
            if own_left == 0 {
                return Err(std::io::Error::other(format!("{} bytes with no line in it, and the limit is {}", bytes.len(), limits.bytes)));
            }
            let keep = own_left * 3 / 4;
            let mut left = keep;
            for o in &mut own {
                if *o != u32::MAX {
                    if left == 0 { *o = u32::MAX } else { left -= 1 }
                }
            }
        } else {
            crowd *= (limits.bytes as f32 / bytes.len() as f32).clamp(0.3, 0.92);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::run::{chains, id, tests::turns};
    use crate::store::{Kept, Store, tests::scratch};

    fn filled(name: &str, runs: usize) -> (std::path::PathBuf, Store) {
        let dir = scratch(name);
        let mut s = Store::open(&dir, 1 << 30, 60).unwrap();
        let w = ways();
        let all: Vec<Kept> = (0..runs)
            .map(|i| {
                // A crowd down one gully, and every tenth somebody somewhere of their own.
                let r = if i % 10 == 0 { turns(-40_000 + i as i32 * 37 % 80_000, -20_000, 400, 0.7) } else { turns(i as i32 % 90, i as i32 % 70, 400, 0.6) };
                Kept { id: id(&r), chains: chains(&r, &w) }
            })
            .collect();
        for (d, c) in all.chunks(runs.div_ceil(5)).enumerate() {
            s.add(1000 + d as u32, c).unwrap();
        }
        (dir, s)
    }

    #[test]
    fn everyone_is_counted_and_everyone_is_drawn() {
        let (dir, s) = filled("bake", 1000);
        let runs = s.runs();
        let (bytes, r) = bake(&s.snapshot(), 178, 1004, &Limits { bytes: 10_000_000, crowd: 1.0 }).unwrap();
        let m = mountain::read(&bytes).expect("reads back");
        assert_eq!((m.runs as usize, r.drawn), (runs, runs), "{r:?}");
        assert!(r.drawn_km < r.skied_km * 0.5, "the crowd is thinned: {r:?}");
        assert_eq!(*m.traffic.iter().max().unwrap(), ((1.0 + (runs as f32) * 0.9).log2() * 4.0).round() as u8);
        assert_eq!(mountain::write(&m), bytes, "and writes the same again");
        assert_eq!(bake(&s.snapshot(), 178, 1004, &Limits { bytes: 10_000_000, crowd: 1.0 }).unwrap().0, bytes, "the same runs, the same file");
        std::fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn the_file_is_never_over_its_size() {
        let (dir, s) = filled("size", 1000);
        for limit in [120_000, 60_000, 45_000] {
            let (bytes, r) = bake(&s.snapshot(), 178, 1004, &Limits { bytes: limit, crowd: 3.0 }).unwrap();
            assert!(bytes.len() <= limit, "{r:?}");
            assert_eq!(mountain::read(&bytes).unwrap().runs as usize, s.runs(), "all still counted");
        }
        assert!(bake(&s.snapshot(), 178, 1004, &Limits { bytes: 5000, crowd: 3.0 }).is_err(), "no room for a mountain at all");
        std::fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn a_broken_file_is_seen_to_be() {
        let (dir, s) = filled("broken", 50);
        let (bytes, _) = bake(&s.snapshot(), 178, 1004, &Limits { bytes: 10_000_000, crowd: 1.0 }).unwrap();
        assert!(mountain::read(&bytes[..bytes.len() - 1]).is_none());
        assert!(mountain::read(&bytes[1..]).is_none());
        std::fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn no_runs_is_an_empty_mountain() {
        let dir = scratch("none");
        let s = Store::open(&dir, 1 << 30, 60).unwrap();
        let (bytes, _) = bake(&s.snapshot(), 178, 1, &Limits { bytes: 10_000_000, crowd: 1.0 }).unwrap();
        assert!(mountain::read(&bytes).unwrap().cells.iter().all(|c| c.is_empty()));
        std::fs::remove_dir_all(dir).unwrap();
    }

    /// The file SharedMountainTests.cs reads in the game's tests, and what it must find there. If this fails the format
    /// has changed: raise its version, and write the two anew with WRITE_TESTDATA=1.
    #[test]
    fn the_game_reads_the_same() {
        let (dir, s) = filled("same", 300);
        let (bytes, _) = bake(&s.snapshot(), 178, 1004, &Limits { bytes: 10_000_000, crowd: 1.0 }).unwrap();
        std::fs::remove_dir_all(dir).unwrap();
        let m = mountain::read(&bytes).unwrap();
        let (mut hash, mut strokes, mut steps) = (0xcbf2_9ce4_8422_2325u64, 0, 0);
        let mut add = |v: i32| hash = (hash ^ v as u32 as u64).wrapping_mul(0x100_0000_01b3);
        for &t in &m.traffic {
            add(t as i32);
        }
        for s in m.cells.iter().flatten() {
            strokes += 1;
            steps += s.steps.len();
            for v in [s.x, s.z, s.before as i32, s.after as i32, s.age as i32] {
                add(v);
            }
            for k in &s.steps {
                add(k.heading as i32);
                add(k.state as i32);
            }
        }
        let found = format!("{} {} {} {:016x}\n", m.runs, strokes, steps, hash);
        let at = concat!(env!("CARGO_MANIFEST_DIR"), "/testdata/mountain");
        if std::env::var("WRITE_TESTDATA").is_ok() {
            std::fs::create_dir_all(concat!(env!("CARGO_MANIFEST_DIR"), "/testdata")).unwrap();
            std::fs::write(format!("{at}.bin"), &bytes).unwrap();
            std::fs::write(format!("{at}.txt"), &found).unwrap();
        }
        assert_eq!(std::fs::read(format!("{at}.bin")).unwrap(), bytes);
        assert_eq!(std::fs::read_to_string(format!("{at}.txt")).unwrap(), found);
    }
}
