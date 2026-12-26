//! A made-up crowd, to size things by: real runs moved some tens of metres, each a little differently.
use crate::run::{Run, chains, id, ways};
use crate::store::{Kept, Store};

struct Rng(u64);
impl Rng {
    fn unit(&mut self) -> f64 {
        self.0 = self.0.wrapping_add(0x9e37_79b9_7f4a_7c15);
        let mut z = self.0;
        z = (z ^ z >> 30).wrapping_mul(0xbf58_476d_1ce4_e5b9);
        z = (z ^ z >> 27).wrapping_mul(0x94d0_49bb_1331_11eb);
        ((z ^ z >> 31) >> 11) as f64 / (1u64 << 53) as f64
    }
}

/// `count` runs over the `days` before `today`.
pub fn fill(store: &mut Store, from: &[Run], count: usize, today: u32, days: u32) -> std::io::Result<usize> {
    let (w, mut rng, mut added) = (ways(), Rng(31), 0);
    for d in 0..days {
        let n = count * (d as usize + 1) / days as usize - count * d as usize / days as usize;
        let mut batch = Vec::with_capacity(n);
        for _ in 0..n {
            let mut run = from[(rng.unit() * from.len() as f64) as usize].clone();
            // From the same start, then apart: 1500 texels is 60 m.
            let mut wide = || (rng.unit() + rng.unit() - 1.0) * 1500.0;
            let (ax, az, bx, bz) = (wide(), wide(), wide(), wide());
            let (f, phase) = (0.02 + 0.03 * rng.unit(), rng.unit() * 7.0);
            for (k, key) in run.keys.iter_mut().enumerate() {
                let (grow, swing) = ((k as f64 / 50.0).min(1.0), 0.3 * (k as f64 * f + phase).sin());
                key.x += (grow * (ax + bx * swing)).round() as i32;
                key.z += (grow * (az + bz * swing)).round() as i32;
            }
            batch.push(Kept { id: id(&run), chains: chains(&run, &w) });
        }
        added += store.add(today + 1 + d - days, &batch)?;
    }
    Ok(added)
}
