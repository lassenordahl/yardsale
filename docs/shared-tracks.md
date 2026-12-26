# Everyone's tracks

Everybody skis the same mountain, so they can ski on each other's tracks. Phones send their runs to a small service at home
(`services/tracks`, Rust). Once a day it makes one file of the whole mountain, 10 MB at the most, and puts it on Cloudflare, where
the phones get it. Shared tracks are only drawn: the rider never feels them.

**Not built yet:** the game's own sending and fetching. Today the game draws a file it is given
(`-ski-tracks <file>`, or `shared-tracks.bin` in its data folder). When it does send, "the game has no networking" in `app-store.md` and
`store/listing.md`, and the privacy policy, must change.

## How 100,000 runs go into 10 MB

100,000 runs are about 180,000 km. In 10 MB that is under half a bit a metre, so not every line can be kept whole. The file has layers:

| Layer | What | Who is in it |
| --- | --- | --- |
| Traffic | How many runs crossed each 8 m square, on a log scale | Every run, all of it |
| Strokes | Real pieces of line, up to 64 m, 0.38 bytes a metre | Every run's loneliest stretch, then the newest lines until the snow is full |
| Cells | Strokes by 128 m square, each packed on its own | The phone unpacks only the few round the skier |

"Full" is 3 m of line on a square metre. If the file is still too big, that is lowered until it fits. If even one stretch
each is too much, the oldest runs keep only their place in the traffic. Runs are snowed over after 60 days.

Measured 2026-12-25 on an M2 Pro, with 100,000 made-up runs (400 really skied by the game's rider, moved and bent; real players
spread out more, so their file will be nearer the 10 MB):

| | |
| --- | --- |
| File | 6.08 MB; 15,874 km drawn of 179,400 km skied; all 100,000 runs have a line in it |
| Making it | 1.5 s, 71 MB of memory |
| The runs on the service's disk | 97 MB |
| The phone's memory | 9 MB, and 19 MB for the window of tiles round the skier |

## What it uses of Cloudflare's free plan

Only static files on a Worker that has no script. Requests for those are free and unlimited
([billing](https://developers.cloudflare.com/workers/static-assets/billing-and-limitations/), read 2026-12-25), so the number of players
does not matter. There is no R2, KV, D1 or Durable Object, so there is nothing that counts up or bills.

`publish.rs` refuses to send, before `wrangler` is started, when any of these is passed:

| | Free plan | Ours |
| --- | --- | --- |
| One file | 25 MiB | 10 MB |
| Files | 20,000 | 8 |
| Sends a day | none stated | 4 (one is made a day) |
| Worker requests | 100,000 a day | none: a script among the files is refused |

Cloudflare's pages do not say if a request for a file that is not there counts as a Worker request. The limits are the
account's, shared with its other Workers. This guards only what this service does.

## Running it

```bash
cd services/tracks && cargo build --release
```

```bash
./target/release/yardsale-tracks help
```

To put it on Cloudflare:

1. Sign in with `wrangler login`, or make an API token that may edit Workers scripts and set `CLOUDFLARE_API_TOKEN` and
   `CLOUDFLARE_ACCOUNT_ID` where the service runs. Only `wrangler` reads them. Never put them in this repository, which is public.
2. `yardsale-tracks publish --dry-run` does everything but the sending.
3. `PUBLISH=1 yardsale-tracks serve` takes runs in and sends a new mountain each day.

`WORKER` (`yardsale-mountain`) is its name on Cloudflare. A Worker of that name already there is replaced, so do not give it the name
of another project.

The service listens on 127.0.0.1 only. For phones to reach it, run a Cloudflare tunnel to it and set `BEHIND_CLOUDFLARE=1`, so that it
tells senders apart by the address Cloudflare gives. Do not set that without the tunnel: anyone could then write their own.
Stop `serve` before `import` or `crowd`, which write to the same folder.

## What it takes in

- `POST /v1/runs`: the game's own file of runs (`RunFile`, gzipped), 512 KB and 50 runs at most. A 200 means the phone may forget them all.
  Runs are known by a hash of their line, so sending twice is harmless.
- `GET /healthz`: how many runs, how many bytes.
- `GET /v1/178/latest.json` and the file it names: the same as on Cloudflare, to try things with.
- 300 runs a day from one address, 200,000 from everyone, 2 GB of disk (`MOST_DISK_MB`); past that the oldest days go.
- Lines no skier could have made are refused. A patient person could still send made-up ones: they would be seen, not felt.
- No names, accounts or device ids. Addresses are held in memory for the day, to count by, and never written down.

## The file (YMTN 1)

Little-endian. Written by `mountain.rs`, read by `MountainFile.cs`; `testdata/mountain.bin` is checked by the tests of both.

1. `YMTN`, version (u16), cells across (u16, 36), mountain (i32), day (u32), runs (u32).
2. Frequency tables (u16, each adds up to 16384): stroke length, age, turn x4, sink x8, clean x4, slip x5, traffic x8.
3. Traffic: its size (u32), then 576 x 576 squares, each log2(1 + runs) in quarters, coded by the two squares beside it.
4. For each of 36 x 36 cells: bytes (u32) and strokes (u32). Then the cells.

A stroke is its length (1-16 steps of 4 m), age (8 classes), start (11 + 11 bits, units of 8 cm), the heading into it (8 bits), then
the change of bend at each step and out of the last, then each step's sink, cleanness and slip. All of it is packed with
[rANS](https://arxiv.org/abs/1311.2540), 14-bit, a byte at a time.
