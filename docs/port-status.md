# Port status

Newest entries last. Each entry: what landed (latest), what is being worked on (now), what comes next, and what only
the owner can do (needs you).

## Milestone 0 — skeleton (2026-12-20)

**Latest.** Repo, `.gitignore`, README, Unity 6000.3.25f1 project in `unity/` (URP asset with MSAA 4x and HDR, Linear
colour, Input System as the active handler, Burst/Collections/Mathematics, the Test Framework), and the empty Boot
scene with `BootFlow`. `reference/web/` is frozen from lassenordahl.com `be4e7b3`: `npm test` passes all 137 of its
node tests and `npm run feel` prints the strips table. Tooling ported from derailed `c61d6d99` and green:

- `tools/dev doctor` — Editor, CLI, licence.
- `tools/dev check fast` — 1 engine-free test in under a second (bundled CoreCLR + Roslyn).
- `tools/dev test Ski` (cold, 14 s) and `tools/dev warm Ski` (10 s first, 2 s after).
- `tools/dev build` (40 s first, skipped when unchanged) and `tools/dev verify startup` (boot marker, clean log).
- `tools/dev capture empty` — the empty Boot scene:

![empty boot scene](captures/m0-empty.png)

**Now.** Milestone 1, terrain.

**Next.** `Winter` and the core grid in `Ski.Sim` with the seed-178 golden, chunk meshes, outer tiles, `relief`.

**Needs you.** Nothing.

## Milestone 1 — terrain (2026-12-20)

**Latest.** `winter.mjs`, `terrain.mjs` (regenerate), the `core.mjs` grid, `tiles.mjs` and `wild.mjs` are ported to
`Ski.Sim` (`Winter`, `Terrain`, `CoreGrid`, `Tiles`, `Wild`, with `JsMath` for V8's `Math.hypot`, `Math.round`,
`Math.imul` and fdlibm `log1p`). Parity, against goldens written by `reference/scripts/golden-*.mjs`:

- `Terrain.Regenerate(178)` reproduces `winter.bin` **bit for bit** (0 of 1,046,530 floats differ).
- Height and snow layers on a 97² grid for seeds 178, 42, 7 and 2024: worst difference about 1e-13.
- Tile strips, nearby tiles, four generated tiles and the wild lift, clearings and features: exact on CoreCLR. Under
  Unity's Mono, 2 near-zero floats in one tile differ by 5.5e-17, so that test allows 1e-12.

In Unity: the core is cut into 64 chunks (64² cells each) after `rimNormals` and two `smoothNormals` passes over the
whole grid on a worker thread (1.3 s). Outer tiles stream around a focus point (the camera for now; the skier later)
on two worker threads, each with its own `Winter`, finished as `stream.mjs` does: the core border copied verbatim, rim
normals from the lifted height function, two smoothing passes. `Ski/Ground` is a flat Lambert snow/rock shader
(cover = depth / 0.08). `Units` is the one place sim meets scene: metres, z mirrored, and so triangles reversed.

`tools/dev capture terrain` (seed 178 from the south-east, with a dark diagnostic sky; 152 tiles in 14 s):

![terrain overview](captures/m1-terrain.png)

`tools/dev relief` (Winter's layers over 92 units, 768², 7 s; `--compare <rev>` adds a before map and a difference):

![relief map](captures/m1-relief.jpg)

Departures and loose ends, all on purpose for now:

- No `gradeTile` (groom) or apron cover texture yet; they come with the world in milestone 4. The mogul pin in
  `smoothNormals` waits for groom too.
- Lit snow nearly matches the web sky colour (0xceddef) under flat lighting, so the ground shader's look waits for
  milestone 8. The m0 note still stands: the camera clear colour renders darker than set.
- Tile streaming allocates (the `TilesNear` list, per-tile arrays) and generates about 10 tiles a second; both are
  fine for now and get a pass with the perf trace in milestone 8.
- `check fast` now takes about 27 s, mostly regenerate and the four sample grids; filter it while iterating.

**Now.** Milestone 2, the rider headless: `rider`, `feel`, `skis`, `strips` in `Ski.Sim`, with the `ski-ride` tests and
trajectory goldens.

**Next.** Milestone 3, first playable.

**Needs you.** Nothing.

## Milestone 2 — the rider, headless (2026-12-20)

**Latest.** `ride/rider.mjs`, `feel.mjs`, `skis.mjs` and `strips.mjs` are in `Ski.Sim.Ride` (`Rider`, `Feel`, `Skis`,
`Strips`), allocation-free per step (a `V3` value type; events only on events). `Feel.cs` is generated from `feel.mjs`
by `reference/scripts/gen-feel-cs.mjs`, so the 71 numbers, ranges, groups and tooltips cannot drift.

Parity, against `tools/dev golden rider` (`reference/scripts/golden-rider.mjs`):

- The strips table (`ski-feel.mjs` / `strips.report()`) matches **exactly** for all three skis: every speed, airtime,
  radius, landing grade and trick.
- 14 scripted 20 s runs, sampled every 0.1 s (position, yaw, speed, edge, sink, pitch, wobble, grounded, crashed) with
  every event and its frame: carve S-turns on two skis, a slide stop, a tuck, a kicker pop with a spin, a backflip,
  powder turns on two skis, a tree crash, a one-legged flick, skating with poling, a hike up and back, a wavy run with
  sine steering, and a landing saved from the back seat. The same events on the same frames; worst difference about
  1e-12 (the test allows 1e-6), on CoreCLR and under Unity's Mono.
- All of `ski-ride.test.mjs` is ported as `RideTests` and passes.

Not here yet, on purpose: pond skimming. `rider.mjs` has no water; the mountain host (`mountain/skier.mjs`) decides it
with `skimSpeed`, so its trace comes with the host in milestone 3 and the ponds in milestone 4.

**Now.** Milestone 3, first playable: the keyboard adapter, the chase camera and its sliders, the mountain host for the
rider, a box-rig skier, the finish card, the auto-lift, R, B and T.

**Next.** Milestone 4, the world.

**Needs you.** Nothing.
