//! A range coder (byte-wise rANS) with fixed tables: every cell of the mountain is a stream of its own, so a phone
//! reads only the ground near the skier.

pub const SCALE: u32 = 14;
const LOW: u32 = 1 << 23;

/// How often each symbol comes, as shares of 2^14. Every symbol keeps at least one share, so anything can be written.
#[derive(Clone)]
pub struct Table {
    pub freq: Vec<u16>,
    cum: Vec<u16>,
}

impl Table {
    pub fn from_freq(freq: Vec<u16>) -> Option<Table> {
        let mut cum = Vec::with_capacity(freq.len());
        let mut sum = 0u32;
        for &f in &freq {
            if f == 0 {
                return None;
            }
            cum.push(sum as u16);
            sum += f as u32;
        }
        (sum == 1 << SCALE).then_some(Table { freq, cum })
    }

    pub fn from_counts(counts: &[u64]) -> Table {
        let n = counts.len() as u64;
        let total: u64 = counts.iter().sum::<u64>().max(1);
        let room = (1u64 << SCALE) - n;
        let mut freq: Vec<u16> = counts.iter().map(|&c| (1 + c * room / total) as u16).collect();
        let left = (1u32 << SCALE) - freq.iter().map(|&f| f as u32).sum::<u32>();
        let most = (0..freq.len()).max_by_key(|&i| (freq[i], usize::MAX - i)).unwrap();
        freq[most] += left as u16;
        Table::from_freq(freq).expect("shares add up")
    }
}

#[derive(Default)]
pub struct Encoder {
    ops: Vec<(u16, u16)>,
}

impl Encoder {
    pub fn put(&mut self, table: &Table, symbol: usize) {
        self.ops.push((table.cum[symbol], table.freq[symbol]));
    }

    /// `bits` bits as they are (at most 14).
    pub fn raw(&mut self, value: u32, bits: u32) {
        debug_assert!(value < 1 << bits);
        self.ops.push(((value << (SCALE - bits)) as u16, 1 << (SCALE - bits)));
    }

    pub fn finish(self) -> Vec<u8> {
        if self.ops.is_empty() {
            return Vec::new();
        }
        let mut out = Vec::with_capacity(self.ops.len() / 2 + 4);
        let mut x = LOW;
        for &(start, freq) in self.ops.iter().rev() {
            let (start, freq) = (start as u32, freq as u32);
            let most = ((LOW >> SCALE) << 8) * freq;
            while x >= most {
                out.push(x as u8);
                x >>= 8;
            }
            x = ((x / freq) << SCALE) + x % freq + start;
        }
        out.extend_from_slice(&x.to_le_bytes());
        out.reverse();
        out
    }
}

pub struct Decoder<'a> {
    data: &'a [u8],
    at: usize,
    x: u32,
}

impl<'a> Decoder<'a> {
    pub fn new(data: &'a [u8]) -> Option<Self> {
        let head = data.get(..4)?;
        Some(Decoder { data, at: 4, x: u32::from_be_bytes(head.try_into().ok()?) })
    }

    fn advance(&mut self, start: u32, freq: u32) {
        self.x = freq * (self.x >> SCALE) + (self.x & ((1 << SCALE) - 1)) - start;
        while self.x < LOW {
            self.x = self.x << 8 | self.data.get(self.at).copied().unwrap_or(0) as u32;
            self.at += 1;
        }
    }

    pub fn get(&mut self, table: &Table) -> usize {
        let v = (self.x & ((1 << SCALE) - 1)) as u16;
        let s = table.cum.partition_point(|&c| c <= v) - 1;
        self.advance(table.cum[s] as u32, table.freq[s] as u32);
        s
    }

    pub fn raw(&mut self, bits: u32) -> u32 {
        let v = (self.x & ((1 << SCALE) - 1)) >> (SCALE - bits);
        self.advance(v << (SCALE - bits), 1 << (SCALE - bits));
        v
    }

    /// Whether it read past its end: a broken file.
    pub fn overrun(&self) -> bool {
        self.at > self.data.len()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn what_goes_in_comes_out() {
        let table = Table::from_counts(&[900, 50, 0, 3, 40]);
        let mut e = Encoder::default();
        let symbols: Vec<usize> = (0..5000).map(|i| if i % 9 == 0 { i % 5 } else { 0 }).collect();
        for (i, &s) in symbols.iter().enumerate() {
            e.put(&table, s);
            e.raw((i % 2048) as u32, 11);
        }
        let bytes = e.finish();
        let mut d = Decoder::new(&bytes).unwrap();
        for (i, &s) in symbols.iter().enumerate() {
            assert_eq!(d.get(&table), s);
            assert_eq!(d.raw(11), (i % 2048) as u32);
        }
        assert!(!d.overrun());
    }
}
