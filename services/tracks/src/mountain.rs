//! The one file every phone draws the mountain from. Three layers in it, each as fine as it can be seen:
//!   traffic  how many runs went over each 8 m square: every run of every skier counts here
//!   strokes  pieces of real lines, up to 64 m, about a quarter of a byte a metre
//!   cells    the strokes by 128 m square, each square a stream of its own
//! docs/shared-tracks.md has the layout; MountainFile.cs reads it.
use crate::rans::{Decoder, Encoder, Table};
use crate::run::{FINE, Step};

pub const CELL: i32 = 1600; // 128 m, in units of 8 cm
pub const SQUARE: i32 = 100; // 8 m
/// Cells across, and squares across: 4608 m, the whole mountain.
pub const CELLS: usize = 36;
pub const SQUARES: usize = CELLS * (CELL / SQUARE) as usize;
pub const HALF: i32 = CELLS as i32 * CELL / 2;
pub const LONGEST: usize = 16;
pub const AGES: u8 = 8;
const MAGIC: &[u8; 4] = b"YMTN";
const VERSION: u16 = 1;

#[derive(Clone, Debug, PartialEq)]
pub struct Stroke {
    /// Units.
    pub x: i32,
    pub z: i32,
    /// The heading into its first step, and out of its last: its own, where the pen came down or was lifted.
    pub before: u8,
    pub after: u8,
    pub age: u8,
    pub steps: Vec<Step>,
}

pub struct Mountain {
    pub mountain: i32,
    /// The day it was made, days since 1970.
    pub day: u32,
    /// Every run counted in it.
    pub runs: u32,
    /// log2(1 + runs over it) in quarters: 0..63.
    pub traffic: Vec<u8>,
    pub cells: Vec<Vec<Stroke>>,
}

const TURN: usize = 4;
const SINK: usize = 8;
const CLEAN: usize = 4;
const SLIP: usize = 5;
const FLOW: usize = 8;

/// Which table a turn is read from, by the change of heading before it.
fn turn_context(last: u8) -> usize {
    match (last as i8).unsigned_abs() {
        0..=1 => 0,
        2..=4 => 1,
        5..=9 => 2,
        _ => 3,
    }
}

fn flow_context(left: u8, up: u8) -> usize {
    match left as u32 + up as u32 {
        0 => 0,
        1..=7 => 1,
        8..=15 => 2,
        16..=25 => 3,
        26..=37 => 4,
        38..=51 => 5,
        52..=70 => 6,
        _ => 7,
    }
}

struct Models {
    count: Table,
    age: Table,
    turn: Vec<Table>,
    sink: Vec<Table>,
    clean: Vec<Table>,
    slip: Vec<Table>,
    flow: Vec<Table>,
}

/// Walks everything there is to write in the order it is read, telling a sink each symbol and its table.
trait Sink {
    fn symbol(&mut self, model: usize, context: usize, value: usize);
    fn raw(&mut self, value: u32, bits: u32);
}

// Models by number: 0 count, 1 age, 2 turn, 3 sink, 4 clean, 5 slip, 6 flow.
const SHAPES: [(usize, usize); 7] = [(1, LONGEST), (1, AGES as usize), (TURN, 256), (SINK, SINK), (CLEAN, CLEAN), (SLIP, SLIP), (FLOW, 64)];

fn walk_cell(strokes: &[Stroke], cx: i32, cz: i32, out: &mut impl Sink) {
    for s in strokes {
        out.symbol(0, 0, s.steps.len() - 1);
        out.symbol(1, 0, s.age as usize);
        out.raw((s.x - cx) as u32, 11);
        out.raw((s.z - cz) as u32, 11);
        out.raw(s.before as u32, 8);
        let (mut heading, mut bend, mut sink, mut clean, mut slip) = (s.before, 0u8, 0, 0, 2);
        let ends = [s.after];
        for h in s.steps.iter().map(|k| k.heading).chain(ends) {
            // A line that bends goes on bending: what is written is how the bend changes.
            let turned = h.wrapping_sub(heading);
            let change = turned.wrapping_sub(bend);
            out.symbol(2, turn_context(bend), change as usize);
            (heading, bend) = (h, turned);
        }
        for k in &s.steps {
            let (a, b, c) = ((k.state & 7) as usize, (k.state >> 3 & 3) as usize, (k.state >> 5) as usize);
            out.symbol(3, sink, a);
            out.symbol(4, clean, b);
            out.symbol(5, slip, c);
            (sink, clean, slip) = (a, b, c);
        }
    }
}

fn walk_traffic(traffic: &[u8], out: &mut impl Sink) {
    for (i, &t) in traffic.iter().enumerate() {
        let left = if i % SQUARES > 0 { traffic[i - 1] } else { 0 };
        let up = if i >= SQUARES { traffic[i - SQUARES] } else { 0 };
        out.symbol(6, flow_context(left, up), t as usize);
    }
}

struct Counts(Vec<Vec<Vec<u64>>>);
impl Sink for Counts {
    fn symbol(&mut self, m: usize, c: usize, v: usize) {
        self.0[m][c][v] += 1;
    }
    fn raw(&mut self, _: u32, _: u32) {}
}

struct Writing<'a> {
    models: &'a Vec<Vec<Table>>,
    encoder: Encoder,
}
impl Sink for Writing<'_> {
    fn symbol(&mut self, m: usize, c: usize, v: usize) {
        self.encoder.put(&self.models[m][c], v);
    }
    fn raw(&mut self, v: u32, bits: u32) {
        self.encoder.raw(v, bits);
    }
}

fn corner(cell: usize) -> (i32, i32) {
    ((cell % CELLS) as i32 * CELL - HALF, (cell / CELLS) as i32 * CELL - HALF)
}

pub fn cell_of(x: i32, z: i32) -> Option<usize> {
    let (cx, cz) = ((x + HALF).div_euclid(CELL), (z + HALF).div_euclid(CELL));
    ((0..CELLS as i32).contains(&cx) && (0..CELLS as i32).contains(&cz)).then(|| cz as usize * CELLS + cx as usize)
}

pub fn square_of(fx: i32, fz: i32) -> Option<usize> {
    let (sx, sz) = ((fx + HALF * FINE).div_euclid(SQUARE * FINE), (fz + HALF * FINE).div_euclid(SQUARE * FINE));
    ((0..SQUARES as i32).contains(&sx) && (0..SQUARES as i32).contains(&sz)).then(|| sz as usize * SQUARES + sx as usize)
}

/// Header, tables, traffic, how long each cell is, the cells.
pub fn write(m: &Mountain) -> Vec<u8> {
    let mut counts = Counts(SHAPES.iter().map(|&(c, n)| vec![vec![0; n]; c]).collect());
    walk_traffic(&m.traffic, &mut counts);
    for (i, cell) in m.cells.iter().enumerate() {
        let (x, z) = corner(i);
        walk_cell(cell, x, z, &mut counts);
    }
    let models: Vec<Vec<Table>> = counts.0.iter().map(|m| m.iter().map(|c| Table::from_counts(c)).collect()).collect();
    let mut out = Vec::new();
    out.extend(MAGIC);
    out.extend(VERSION.to_le_bytes());
    out.extend((CELLS as u16).to_le_bytes());
    out.extend(m.mountain.to_le_bytes());
    out.extend(m.day.to_le_bytes());
    out.extend(m.runs.to_le_bytes());
    for t in models.iter().flatten() {
        for f in &t.freq {
            out.extend(f.to_le_bytes());
        }
    }
    let stream = |f: &dyn Fn(&mut Writing)| {
        let mut w = Writing { models: &models, encoder: Encoder::default() };
        f(&mut w);
        w.encoder.finish()
    };
    let traffic = stream(&|w| walk_traffic(&m.traffic, w));
    out.extend((traffic.len() as u32).to_le_bytes());
    out.extend(traffic);
    let cells: Vec<Vec<u8>> = m.cells.iter().enumerate().map(|(i, c)| { let (x, z) = corner(i); stream(&|w| walk_cell(c, x, z, w)) }).collect();
    for (bytes, cell) in cells.iter().zip(&m.cells) {
        out.extend((bytes.len() as u32).to_le_bytes());
        out.extend((cell.len() as u32).to_le_bytes());
    }
    for c in cells {
        out.extend(c);
    }
    out
}

/// Read back whole: how the service checks a file before anyone is given it.
pub fn read(bytes: &[u8]) -> Option<Mountain> {
    let mut at = 0;
    let mut take = |n: usize| { let s = bytes.get(at..at + n)?; at += n; Some(s) };
    let u32_ = |b: &[u8]| u32::from_le_bytes(b.try_into().unwrap());
    if take(4)? != MAGIC || take(2)? != VERSION.to_le_bytes() || take(2)? != (CELLS as u16).to_le_bytes() {
        return None;
    }
    let (mountain, day, runs) = (u32_(take(4)?) as i32, u32_(take(4)?), u32_(take(4)?));
    let mut tables = Vec::new();
    for (contexts, n) in SHAPES {
        let mut of = Vec::new();
        for _ in 0..contexts {
            of.push(Table::from_freq(take(n * 2)?.chunks(2).map(|b| u16::from_le_bytes([b[0], b[1]])).collect())?);
        }
        tables.push(of);
    }
    let mut next = tables.into_iter();
    let mut one = || next.next().unwrap();
    let t = Models { count: one().remove(0), age: one().remove(0), turn: one(), sink: one(), clean: one(), slip: one(), flow: one() };
    let n = u32_(take(4)?) as usize;
    let mut d = Decoder::new(take(n)?)?;
    let mut traffic = vec![0u8; SQUARES * SQUARES];
    for i in 0..traffic.len() {
        let left = if i % SQUARES > 0 { traffic[i - 1] } else { 0 };
        let up = if i >= SQUARES { traffic[i - SQUARES] } else { 0 };
        traffic[i] = d.get(&t.flow[flow_context(left, up)]) as u8;
    }
    if d.overrun() {
        return None;
    }
    let index: Vec<(usize, usize)> = take(CELLS * CELLS * 8)?.chunks(8).map(|b| (u32_(&b[..4]) as usize, u32_(&b[4..]) as usize)).collect();
    let mut cells = Vec::new();
    for (i, (size, count)) in index.into_iter().enumerate() {
        let data = take(size)?;
        let mut cell = Vec::new();
        if count > 0 {
            let (cx, cz) = corner(i);
            let mut d = Decoder::new(data)?;
            for _ in 0..count {
                let n = d.get(&t.count) + 1;
                let age = d.get(&t.age) as u8;
                let (x, z, before) = (cx + d.raw(11) as i32, cz + d.raw(11) as i32, d.raw(8) as u8);
                let (mut heading, mut bend) = (before, 0u8);
                let mut headings = [0u8; LONGEST + 1];
                for h in &mut headings[..=n] {
                    bend = bend.wrapping_add(d.get(&t.turn[turn_context(bend)]) as u8);
                    heading = heading.wrapping_add(bend);
                    *h = heading;
                }
                let (mut a, mut b, mut c) = (0, 0, 2);
                let steps = headings[..n].iter().map(|&heading| {
                    (a, b, c) = (d.get(&t.sink[a]), d.get(&t.clean[b]), d.get(&t.slip[c]));
                    Step { heading, state: (a | b << 3 | c << 5) as u8 }
                }).collect();
                cell.push(Stroke { x, z, before, after: headings[n], age, steps });
                if d.overrun() {
                    return None;
                }
            }
        }
        cells.push(cell);
    }
    (at == bytes.len()).then_some(Mountain { mountain, day, runs, traffic, cells })
}
