//! A run as the game sends it (RunTrack.cs, RunFile version 1), and as the service keeps it: chains of equal 4 m steps,
//! two bytes each.
use flate2::read::GzDecoder;
use sha2::{Digest, Sha256};
use std::io::Read;

/// Texels are 4 cm; the service's own unit is 8 cm.
pub const TEXELS_PER_UNIT: i32 = 2;
/// A step is 4 m: 50 units. Places along a chain are kept in 1/256 units.
pub const STEP: f64 = 50.0;
pub const FINE: i32 = 256;
/// Half the mountain's square and a little over, in texels: 2300 m.
pub const EDGE: i32 = 57_500;
pub const MOST_KEYS: usize = 20_000;
const MAGIC: i32 = 0x4b52_5459;
const MOST_UNPACKED: u64 = 8 << 20;

#[derive(Clone, Copy, Debug, PartialEq, Default)]
pub struct Key {
    pub x: i32,
    pub z: i32,
    pub edge: i8,
    pub beta: i8,
    pub mark: u8,
    pub start: bool,
}

#[derive(Clone, Debug, PartialEq, Default)]
pub struct Run {
    pub age: u8,
    pub keys: Vec<Key>,
}

fn bad<T>(why: &str) -> Result<T, String> {
    Err(why.to_string())
}

struct In<R: Read>(R);
impl<R: Read> In<R> {
    fn i32(&mut self) -> Result<i32, String> {
        let mut b = [0; 4];
        self.0.read_exact(&mut b).map_err(|e| e.to_string())?;
        Ok(i32::from_le_bytes(b))
    }
    fn bytes(&mut self, n: usize) -> Result<Vec<u8>, String> {
        let mut b = Vec::new();
        self.0.by_ref().take(n as u64).read_to_end(&mut b).map_err(|e| e.to_string())?;
        if b.len() == n { Ok(b) } else { bad("cut short") }
    }
}

/// The runs in a file the game wrote. Nothing it says is trusted: sizes are bounded before they are believed.
pub fn read(bytes: &[u8], mountain: i32, most_runs: usize) -> Result<Vec<Run>, String> {
    let mut r = In(GzDecoder::new(bytes).take(MOST_UNPACKED.max(most_runs as u64 * 8000)));
    if r.i32()? != MAGIC {
        return bad("not a file of runs");
    }
    if r.i32()? != 1 {
        return bad("another version");
    }
    if r.i32()? != mountain {
        return bad("another mountain");
    }
    let n = r.i32()?;
    if n < 0 || n as usize > most_runs {
        return bad("too many runs");
    }
    let mut runs = Vec::new();
    let mut total = 0usize;
    for _ in 0..n {
        let age = r.bytes(1)?[0];
        let count = r.i32()?;
        if count < 0 || count as usize > MOST_KEYS {
            return bad("too long a run");
        }
        total += count as usize;
        runs.push((age, count as usize));
    }
    let strokes = r.i32()?;
    if strokes < 0 || strokes as usize > total {
        return bad("too many strokes");
    }
    let mut starts = Vec::new();
    for _ in 0..strokes {
        starts.push((r.i32()? as usize, r.i32()?, r.i32()?));
    }
    let mut cols = Vec::new();
    for _ in 0..5 {
        cols.push(r.bytes(total)?);
    }
    let (mut at, mut s) = (0, 0);
    let mut out = Vec::with_capacity(runs.len());
    for (age, count) in runs {
        let mut keys = Vec::with_capacity(count);
        let (mut x, mut z, mut dx, mut dz, mut e, mut b) = (0i32, 0i32, 0i8, 0i8, 0i8, 0i8);
        for k in 0..count {
            let start = s < starts.len() && starts[s].0 == at;
            if start {
                (x, z) = (starts[s].1, starts[s].2);
                s += 1;
                (dx, dz, e, b) = (0, 0, 0, 0);
            } else if k == 0 {
                return bad("a run with no start");
            } else {
                dx = dx.wrapping_add(cols[0][at] as i8);
                dz = dz.wrapping_add(cols[1][at] as i8);
                x = x.wrapping_add(dx as i32);
                z = z.wrapping_add(dz as i32);
            }
            if x.unsigned_abs() > EDGE as u32 || z.unsigned_abs() > EDGE as u32 {
                return bad("off the mountain");
            }
            e = e.wrapping_add(cols[2][at] as i8);
            b = b.wrapping_add(cols[3][at] as i8);
            keys.push(Key { x, z, edge: e, beta: b, mark: cols[4][at], start });
            at += 1;
        }
        out.push(Run { age, keys });
    }
    Ok(out)
}

/// The same file, written: for the tests.
#[cfg(test)]
pub fn write(runs: &[Run], mountain: i32) -> Vec<u8> {
    use std::io::Write;
    let mut o = flate2::write::GzEncoder::new(Vec::new(), flate2::Compression::default());
    let mut put = |b: &[u8]| o.write_all(b).unwrap();
    for v in [MAGIC, 1, mountain, runs.len() as i32] {
        put(&v.to_le_bytes());
    }
    for r in runs {
        put(&[r.age]);
        put(&(r.keys.len() as i32).to_le_bytes());
    }
    let mut starts = Vec::new();
    let mut cols: [Vec<u8>; 5] = Default::default();
    for r in runs {
        let (mut pdx, mut pdz, mut e, mut b) = (0i32, 0i32, 0i8, 0i8);
        for (k, key) in r.keys.iter().enumerate() {
            let (mut ddx, mut ddz) = (0, 0);
            if k == 0 || key.start {
                starts.push((cols[0].len() as i32, key.x, key.z));
                (pdx, pdz, e, b) = (0, 0, 0, 0);
            } else {
                let (dx, dz) = (key.x - r.keys[k - 1].x, key.z - r.keys[k - 1].z);
                (ddx, ddz) = (dx - pdx, dz - pdz);
                (pdx, pdz) = (dx, dz);
            }
            for (c, v) in [ddx as u8, ddz as u8, key.edge.wrapping_sub(e) as u8, key.beta.wrapping_sub(b) as u8, key.mark].into_iter().enumerate() {
                cols[c].push(v);
            }
            (e, b) = (key.edge, key.beta);
        }
    }
    put(&(starts.len() as i32).to_le_bytes());
    for (a, b, c) in starts {
        for v in [a, b, c] {
            put(&v.to_le_bytes());
        }
    }
    for c in &cols {
        put(c);
    }
    o.finish().unwrap()
}

/// Where the snow's depth is cut into eight (cm).
const SINKS: [u8; 7] = [2, 6, 11, 17, 23, 30, 38];

/// One step: which way it goes (256 to the turn) and what it leaves. Bits of `state`: sink 0-2, clean 3-4, slip 5-7 (0..4, 2 none).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Step {
    pub heading: u8,
    pub state: u8,
}

fn state(k: &Key) -> u8 {
    let sink = SINKS.iter().filter(|&&s| k.mark & 63 >= s).count() as u8;
    // Slip in 1/127 of half a turn: past 8 degrees it smears, past 30 it is sideways.
    let slip = match k.beta {
        ..=-22 => 0,
        -21..=-6 => 1,
        -5..=5 => 2,
        6..=21 => 3,
        _ => 4,
    };
    sink | (k.mark >> 6) << 3 | slip << 5
}

#[derive(Clone, Debug, PartialEq)]
pub struct Chain {
    /// Units.
    pub x: i32,
    pub z: i32,
    pub steps: Vec<Step>,
}

/// How far a step of each heading goes, in 1/256 units.
pub fn ways() -> [(i32, i32); 256] {
    std::array::from_fn(|h| {
        let a = h as f64 * std::f64::consts::TAU / 256.0;
        ((a.sin() * STEP * FINE as f64).round() as i32, (a.cos() * STEP * FINE as f64).round() as i32)
    })
}

/// A run as chains: a pair of dividers walked along each stroke. Each heading is taken from where the last step really
/// ended, so rounding never adds up.
pub fn chains(run: &Run, ways: &[(i32, i32); 256]) -> Vec<Chain> {
    let mut out = Vec::new();
    let mut from = 0;
    while from < run.keys.len() {
        let to = (from + 1..run.keys.len()).find(|&k| run.keys[k].start).unwrap_or(run.keys.len());
        let keys = &run.keys[from..to];
        from = to;
        if keys.len() < 3 {
            continue;
        }
        // The smooth line the game draws through its keys, four points to each.
        let at = |k: isize| {
            let k = k.clamp(0, keys.len() as isize - 1) as usize;
            (keys[k].x as f64 / TEXELS_PER_UNIT as f64, keys[k].z as f64 / TEXELS_PER_UNIT as f64)
        };
        let first = at(0);
        let (sx, sz) = (first.0.round() as i32, first.1.round() as i32);
        let (mut cx, mut cz) = (sx * FINE, sz * FINE);
        let mut steps = Vec::new();
        let mut last = first;
        for k in 0..keys.len() - 1 {
            let (p0, p1, p2, p3) = (at(k as isize - 1), at(k as isize), at(k as isize + 1), at(k as isize + 2));
            for q in 1..=4 {
                let t = q as f64 / 4.0;
                let c = |a: f64, b: f64, c: f64, d: f64| 0.5 * (2.0 * b + (c - a) * t + (2.0 * a - 5.0 * b + 4.0 * c - d) * t * t + (3.0 * b - a - 3.0 * c + d) * t * t * t);
                let p = (c(p0.0, p1.0, p2.0, p3.0), c(p0.1, p1.1, p2.1, p3.1));
                loop {
                    let (ox, oz) = (cx as f64 / FINE as f64, cz as f64 / FINE as f64);
                    if (p.0 - ox).hypot(p.1 - oz) < STEP {
                        break;
                    }
                    // Where the line leaves the circle of one step.
                    let (dx, dz, fx, fz) = (p.0 - last.0, p.1 - last.1, last.0 - ox, last.1 - oz);
                    let (a, b, c) = (dx * dx + dz * dz, fx * dx + fz * dz, fx * fx + fz * fz - STEP * STEP);
                    let t = if a < 1e-9 { 1.0 } else { ((-b + (b * b - a * c).max(0.0).sqrt()) / a).clamp(0.0, 1.0) };
                    let (wx, wz) = (last.0 + dx * t - ox, last.1 + dz * t - oz);
                    let heading = (wx.atan2(wz) * 256.0 / std::f64::consts::TAU).round() as i64 as u8;
                    steps.push(Step { heading, state: state(&keys[if q > 2 { k + 1 } else { k }]) });
                    cx += ways[heading as usize].0;
                    cz += ways[heading as usize].1;
                    if steps.len() > MOST_KEYS * 2 {
                        break;
                    }
                }
                last = p;
            }
        }
        if steps.len() >= 3 {
            out.push(Chain { x: sx, z: sz, steps });
        }
    }
    out
}

/// A run's name is what is in it: sent twice, it is the same run.
pub fn id(run: &Run) -> [u8; 16] {
    let mut h = Sha256::new();
    for k in &run.keys {
        h.update(k.x.to_le_bytes());
        h.update(k.z.to_le_bytes());
        h.update([k.edge as u8, k.beta as u8, k.mark, k.start as u8]);
    }
    h.finalize()[..16].try_into().unwrap()
}

/// Whether a run can be what somebody skied, as far as its line alone tells. It cannot tell a rude drawing from a run.
pub fn plausible(run: &Run) -> Result<(), &'static str> {
    if run.keys.len() < 10 {
        return Err("too short");
    }
    let (mut length, mut still) = (0.0, 0);
    for w in run.keys.windows(2) {
        let d = ((w[1].x - w[0].x) as f64).hypot((w[1].z - w[0].z) as f64) * 0.04;
        if w[1].start {
            // A jump, a fall or a lift; not across the map.
            if d > 400.0 {
                return Err("leaps about");
            }
            continue;
        }
        // The game puts a key down every 2 m, and never sooner.
        if d < 1.0 {
            still += 1;
        }
        length += d;
    }
    if still > run.keys.len() / 10 {
        return Err("does not move");
    }
    if length < 20.0 {
        return Err("too short");
    }
    Ok(())
}

#[cfg(test)]
pub mod tests {
    use super::*;

    /// Linked turns down the hill from (x, z) texels.
    pub fn turns(x: i32, z: i32, keys: usize, swing: f64) -> Run {
        let (mut fx, mut fz) = (x as f64, z as f64);
        let keys = (0..keys)
            .map(|k| {
                let a = swing * (k as f64 * 0.45).sin();
                if k > 0 {
                    fx += 50.0 * a.sin();
                    fz += 50.0 * a.cos();
                }
                Key { x: fx.round() as i32, z: fz.round() as i32, edge: (40.0 * (k as f64 * 0.45).cos()) as i8, beta: 0, mark: 12, start: k == 0 }
            })
            .collect();
        Run { age: 0, keys }
    }

    #[test]
    fn the_games_file_reads_back() {
        let mut a = turns(-3000, 40, 300, 0.9);
        a.keys[150].start = true;
        let runs = vec![a, turns(9, -9, 20, 0.2)];
        assert_eq!(read(&write(&runs, 178), 178, 10).unwrap(), runs);
    }

    #[test]
    fn a_broken_or_foreign_file_is_refused() {
        let bytes = write(&[turns(0, 0, 200, 0.7)], 178);
        assert!(read(&bytes, 179, 10).is_err());
        assert!(read(&bytes[..bytes.len() / 2], 178, 10).is_err());
        assert!(read(b"nonsense", 178, 10).is_err());
        assert!(read(&write(&vec![turns(0, 0, 20, 0.1); 11], 178), 178, 10).is_err());
        assert!(read(&write(&[turns(EDGE - 5, 0, 200, 1.4)], 178), 178, 10).is_err());
    }

    #[test]
    fn a_chain_stays_on_the_line() {
        let run = turns(0, 0, 900, 1.0);
        let w = ways();
        let chain = &chains(&run, &w)[0];
        let (mut x, mut z) = (chain.x * FINE, chain.z * FINE);
        let mut worst: f64 = 0.0;
        for s in &chain.steps {
            x += w[s.heading as usize].0;
            z += w[s.heading as usize].1;
            let (px, pz) = (x as f64 / FINE as f64 * 2.0, z as f64 / FINE as f64 * 2.0);
            let near = run
                .keys
                .windows(2)
                .map(|k| {
                    let (ax, az, bx, bz) = (k[0].x as f64, k[0].z as f64, k[1].x as f64, k[1].z as f64);
                    let t = (((px - ax) * (bx - ax) + (pz - az) * (bz - az)) / ((bx - ax).powi(2) + (bz - az).powi(2))).clamp(0.0, 1.0);
                    (px - ax - (bx - ax) * t).hypot(pz - az - (bz - az) * t)
                })
                .fold(f64::MAX, f64::min);
            worst = worst.max(near * 0.04);
        }
        assert!(worst < 0.2, "{worst} m off the line");
        assert!((chain.steps.len() as f64 * 4.0 - 899.0 * 2.0).abs() < 60.0, "{} steps", chain.steps.len());
    }

    #[test]
    fn scribbles_are_refused() {
        assert!(plausible(&turns(0, 0, 200, 0.8)).is_ok());
        assert!(plausible(&turns(0, 0, 5, 0.8)).is_err());
        let mut still = turns(0, 0, 200, 0.8);
        for k in &mut still.keys[20..] {
            (k.x, k.z) = (5, 5);
        }
        assert!(plausible(&still).is_err());
        let mut leaps = turns(0, 0, 200, 0.8);
        leaps.keys[100].start = true;
        for k in &mut leaps.keys[100..] {
            k.x += 30_000;
        }
        assert!(plausible(&leaps).is_err());
    }
}
