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

## Milestone 3 — first playable (2026-12-20)

**Latest.** Seed 178 skis from the summit to the bottom with the keyboard, in the Mac build.

- `Ski.Sim.Mountain`: `CoreSurface` (world.mjs `sampler`), `Powder` (powder.mjs `bakePowder`) and `SkierGround`
  (skier.mjs's ground: `visualSurfaceAt`, `rideHeight` with the 1.8 m soak, its normal, `snowAt`, `downhillHeadingAt`).
- `Ski.Sim.Play`: `SkiControls` (view.js `readSkiInput`: steer toward a screen side, slide, pole, tuck, the hike latch,
  air spins and flips), `ChaseCam` (the chase-orbit with tilt, orbit, lens, high, distance and its stream radius) and
  `SkiSession` (spawn, standUp with the hop, nameTrick, the air pivot, the summit drop, R/B/Shift+B/T, the finish at the
  base ring and the lift five seconds later).
- `Ski.Game`: an `ISkiInput` adapter (keyboard now; scripted for shots; touch later), the box-rig skier, the beacon
  flag, the camera sliders (C) and HUD in UI Toolkit, and camera and beacon saved as JSON in `persistentDataPath`.
- Tests: `SessionTests` (the core sampler reads the grid, a summit run reaches the base, the beacon is where R starts,
  trick names as the web names them) and `AllocationTests`.

![mid-run](captures/m3-midrun.png)

The shot pulls the camera in to 2.5 units; the game keeps the web's default (11 units, about 150 m back with a 32°
lens), where the skier is small, as on the web.

**Performance pass.** Measured first, then changed where it paid:

- One sim frame costs 6 µs on the core and about 0.4 ms on the outer mountain, which is `Winter` sampled about 80 times
  (5 µs each). `Winter` allocated about 330 B per sample (a `List` per `nearby()`); pooled lists, no garbage now.
- Tiles: each worker keeps its generator and buffers instead of a fresh one per tile, with memo caches trimmed at 20k
  entries: 18 ms a tile instead of about 64 ms, and about 10 KB of garbage once warm instead of 1–3 MB. Finished tiles
  upload through the advanced Mesh API (one interleaved 24-byte vertex: float position, 16-bit normal, half snow) from
  pooled buffers into pooled GameObjects and meshes, at most four a frame. The wanted set is only replanned after the
  focus moves a unit, without allocating.
- HUD in UI Toolkit (retained; text rebuilt only when what it shows changes, at most every 90 ms), shared materials on
  our own `Ski/Solid` shader (the built-in primitive material is magenta in a URP player), ProfilerMarkers on the step,
  the follow, the tiles and the HUD.
- `tools/dev capture perf --size 2560x1440`: 30 s of scripted skiing, unpaced, FrameTimingManager percentiles into
  `trace.json` ([this run](captures/m3-perf-trace.json)): frame p50 0.66 ms, p99 1.2 ms; main thread p50 0.36 ms; GPU
  p50 1.5 ms. With `--args=-ski-perf-phases`, the game loop (sim, camera, rig) grows the heap by 0 bytes; the HUD's
  text rebuilds about 85 KB/s; tile workers reaching new ground about 1 MB/s (incremental GC is on).
- Not done, on purpose: Burst for normals and smoothing (under 1 ms of a tile's 18 ms). The cost is `Winter`'s managed
  double maths, so the next slice ports it to Burst.

**Now / next / needs you:** see the newest milestone below.

## Milestone 4 — the world (2026-12-20)

**Latest.** The whole `prepareWorld` pipeline in its order, with placement goldens, and everything it builds in the scene.

- `Ski.Sim.World`: wind lip, lifts and benches, huts, surveyed runs, extra lifts, cliffs, lower runs, parks,
  `gradeRuns`, catwalks, ponds, chute, moguls, lift supports, cabins, guards, forest, kickers, lift meshes, race
  courses and the snowcat, lights and fences, animal tracks (`World.Prepare`, then `World.Furnish`). `WorldParityTests`
  check the 178 and 42 goldens from `reference/scripts/golden-world.mjs` (routes, runs, cliffs, parks, ponds, cabins,
  guards, kickers, tree counts, lamps, gates, landmarks).
- A grid index of run stations (`StationIndex`) answers "on a run?" in place of the JS's scan of every station: the world
  went from 6.9 s to 1.9 s (CoreCLR), same answers.
- Drawn: painted cabins, lift lines with chairs moving round them (instanced), snow guards, the snowcat, race gates and
  netting, piste netting and floodlight masts, rope lines, the park (start netting, the PARK banner, rope lines with
  openings, crossed poles, boxes with coping), kickers with their painted art, lake sheets (frozen, half and open, the
  web's shader) and shore boulders, the rock outcrops at the lift stations, animal tracks, debris in the open snow
  (sticks, brush, logs instanced per variant, a blue wash under each, buried spruce tops in the forest), and the forest
  (5 forms, 2 detail levels, instanced from a GraphicsBuffer, culled per frame).
- Streamed tiles carry their stands of trees (into the groves the skier collides with, out again on unload) and, now
  and then, a kicker (scenery, as on the web).
- Ride surfaces: kicker decks, the berms along the groomed runs (`Berms`, the skier rides them), park and pond caps,
  groom weight, the mogul field kept sharp through the normal smoothing.
- `tools/dev capture landmark --args="-ski-at Park"` looks down on any landmark.

![park](captures/m4-park.png)
![pond](captures/m4-pond.png)

Departures, for now: the shadows are Unity's own sun shadows, blotchy and too dark; milestone 8 puts in the web's
baked horizon and structure shadows. The ground is still lit flat (milestone 8's ground shader). The park banner is
drawn in Arial Black, not Poppins (no Poppins in this repo).

The world takes about 5.4 s to prepare in the Mono player (normals 1.1 s, chunks 0.8 s): Burst and IL2CPP are for
milestone 8.

**Needs you.** The kicker art says "Red Bull", as `ramps.mjs` draws it on the web. This repo is public: keep the
brand name, or should the kickers carry something else? Ported as is until you say.

## Milestone 5 — snow and collisions (2026-12-20)

**Latest.** What the skier runs into, ducks under, knocks over and presses into the snow.

- `SolidGrid` (solids.mjs): the built things (lift lines, guards, the snowcat, cabins, piste netting and floodlight
  masts, the park's fences) read from their painted meshes onto 0.4 m cells, kept where they cross a 1.7 m body. A cable
  overhead is open, a tower is a wall. Built once on the worker with the resort, handed to the skier's ground.
- Trees as before (trunk stops, branches brush, saplings and buried tops are skied through).
- Rope lines: the skier folds down to pass under (skier.mjs ropeAhead/duck), from the world's and the park's ropes.
- Race gates fold (gates.mjs `Gates`): run over, blocked aside, jumped, a GS panel down as one with its cloth, the
  body told a pole is coming; a tumbling body sweeps them down. The drawn courses are their own dynamic meshes,
  rewritten only on the frames a pole moves.
- `Snowfield` (snowfield.mjs): sparse 128-texel tiles over the whole mountain; press, pile, stamp, sample. The rider
  reads packed snow and ruts ahead from it. On the GPU it is a 3072² wrapping window that takes only the changed rows,
  through one 128² staging texture and `Graphics.CopyTexture`. The skis stamp it once milestone 6 gives them ankles and
  toes; the ground shader draws it in milestone 8.
- Snow under the skier as before: powder bake, rock where the cover runs out, chute ice, lake ice and the park boxes'
  slick decks.
- Tests: `GatesTests` and `SnowfieldTests` (gates.test.mjs and snowfield.test.mjs ported), `SolidsTests` (a lift's
  terminal is solid and the span between towers open; a cabin wall and a tree trunk stop the skier).

**Now.** Milestone 6: the character.

## Milestone 6 — the character (2026-12-20)

**Latest.** The skier is the web's: the pose library, the animator, the painted box rig and the painted skis.

- `Ski.Sim.Pose`: three's vector and quaternion maths as value types (`Vec`, `Quat`, with three's own slerp and
  matrix-to-quaternion), the skeleton (`Skeleton.Forward`), the flat stance frame and `SolveRoot` (frame.mjs), and the
  library. The library is baked once from `poses.json` by `reference/scripts/golden-pose.mjs` (buildLibrary's settled
  feet and planted skis), 121 poses; the game loads `StreamingAssets/ski/pose-library.json`.
- `Animator` (ride/animate.mjs): poses by style and turn phase, release, slide, skate, pole, tuck and crouch, the
  landing, the back seat, the gate reach-and-block; then the feet each on their own snow, the squat, the posture stood up
  out of the slope, the head levelled, the legs lowered into reach and the knees by two-bone IK. Allocation-free.
  `PoseParityTests`: every library pose stands where buildLibrary put it (to 1e-15 m), and a 15 s scripted animator
  trace for each ski style tracks the web to 2e-15 m.
- `SkierBody` (skier.mjs poseRide and stampRide): the joints stood on the rider's frame, over bumps and settling after a
  landing; a rope duck drawn as a tuck; then the skis pressed into the snowfield (the carve's line, the skid's smear,
  the pile thrown to the outside, the powder trough).
- `SkierView` (rig.mjs, segments mode): rounded boxes per bone and joint, boots, poles and the hat, on a toon shader
  (three's MeshToonMaterial: the paint, four flat tones of the key light, the hemisphere light). The skis are the
  baked `ski/mesh.mjs` meshes with each side's half of the art.
- `tools/assets/skier_paint.py` draws the paint (paint.mjs's strokes from its seeded generator, in its order) into
  `Resources/Textures/Skier/`.
- The ground shader now reads the tracks: the moved snow's shading, and the trench lowering the surface's depth
  (conservative depth, so early-Z still runs), so a ski is seen in its own track as on the web.
- Landmark drops (view.js `skiDropFor`): `Session.Drop("Course")`, Slalom, Ramp, Park, Chute and the rest;
  `tools/dev capture midrun --args="-ski-drop Course -ski-cam-dist 0.5 -ski-cam-tilt 25 -ski-frames 60"` for a close look.
- The snowfield no longer allocates per stroke, and keeps evicted and cleared tile buffers for reuse.

![skier on the Course](captures/m6-skier.png)
![skier across the summit face](captures/m6-summit.png)

Departures: the lettering is Helvetica Neue Bold (and Bold Italic) where the web asks for weight 900, which a browser
on this Mac also settles on. In deep powder the skis are under the snow, as on the web.

**Needs you.** The ski art carries the makers' names as the web draws them (HEAD Worldcup Rebels, Nordica Enforcer 94,
Atomic Bent 110), though `paint.mjs`'s header says it carries none. Like the kicker's "Red Bull", ported as is in a
public repo until you say otherwise.

**Now.** Milestone 7: crashes (the ragdoll on PhysX, tumbles, the yardsale, standing up).

## Burst terrain (2026-12-20)

**Latest.** The outer tiles and seed regeneration run on a Burst port of `Winter` instead of the managed one.

- `Ski.Terrain.Burst` (`unity/Assets/Ski/Terrain/`, engine-free, unsafe): `WinterB` is `Winter` (hash, noise, fBm,
  the cone, the ray-tree flank warp, the eleven landforms, rock, the knot envelope, snow, powder) and `Wild` as one
  blittable, read-only struct, the same functions in the same order. Its memo caches (sites, knots, foundation grids,
  powder knots, crowns, wild cells) are fixed open-addressing tables in a `WinterCache` block the caller owns, one per
  thread, emptied when half full like `Winter.TrimCaches`; no managed references, no allocation. `Js` repeats
  `JsMath` in a form Burst compiles. Unity.Mathematics is not used: its double overloads are the same intrinsics as
  System.Math, and System.Math keeps the assembly compiling in the fast lane (which now passes `-unsafe`).
- One departure inside the port: pow(x, 3) and pow(x, 2) are rounded once (an exact Dekker product), because Burst's
  pow costs about 50 ns and the snow envelope calls it twelve times a sample. Against an exact cube over 2M values,
  wherever it and the platform's `Math.Pow` differ (0.14%), `Math.Pow` is the one further off; macOS's pow(x, 2)
  differs from x·x 0.13% of the time, while V8's fdlibm pow squares exactly. So the port is, if anything, nearer the JS.
  The managed `Winter` stays the spec, unchanged.
- `Ski.Game`: `TileGroundBuffers` schedules a tile as three `IJobParallelFor`s: its knot grid and its wild cells
  (`TileWindow`, each worked out once, in parallel), then its vertices (height, snow, wild lift, rim normals) reading
  them; samples outside the window fall back to the job thread's own cache (`TerrainCaches`, one per job thread, made
  on first use). `TileStreamer` schedules those from the main thread and hands the finished ground to a worker task
  for the rest (groom, the frozen border, normals, smoothing, stands, kickers); the workers' groom survey and tree
  checks use a `BurstSampler` (Burst direct calls). `RegenerateJob` regenerates a seed's core grid a row an index;
  `CoreTerrain` runs it before preparing the world, and takes the core's rim normals from the Burst sampler.

Parity:

- Fast lane (`WinterBParityTests`, the port as plain C# against `Winter`): 4,000 points × 7 values (layers, raw layers,
  grade, wild lift) for seeds 178 and 42: 27,992 and 27,993 of 28,000 bit-exact, the rest within 3.6e-15 (the pow
  rounding); five tiles (heights, snow, rim normals, with and without the window) and regenerated rows bit-exact; a
  warm cache allocates nothing; `Cube`/`Square` are correctly rounded.
- EditMode (`BurstTerrainTests`, the Burst-compiled jobs, checked to be Burst and not the managed fallback): 20,000
  random points for seeds 178 and 42: 96–97% of values bit-exact against `Winter`, worst 1.6e-12, none over 1e-9; the
  JS goldens `terrain-42.bin` and `terrain-7.bin` to 4.8e-13; the four `tiles-178.json` tiles exactly as the managed
  worker (0 floats over 1e-12); regenerate(178) is `winter.bin` bit for bit (0 of 1,046,530 floats differ) and
  regenerate(42) bit for bit with the managed regenerate over the rows compared (200–231).

Measured:

Measured (this Mac, shared with other sessions' builds, so ±20%; base = `2cd84aa` with the same timing log added):

| | managed `Winter` | Burst `WinterB` |
| --- | --- | --- |
| Tile ground (heights, snow, lift, rim normals), EditMode | 78–105 ms a tile (Mono, one thread) | 3.7 ms a tile (one tile on 9 job workers), 4.0 ms a tile with four in flight |
| Same, fast lane (CoreCLR, one thread) | 27–42 ms a tile, 37 KB garbage a tile | 14 ms a tile as plain C#, 0.3 KB a tile (none once warm) |
| A tile in the player (terrain shot, 4 in flight) | 107–115 ms on a worker | 13–14 ms ground job, scheduled to seen done, then 9–10 ms finishing on a worker |
| 152 tiles streamed (terrain shot, seed 178 / 42) | 4.4–4.7 s / 4.7 s | 1.1–1.2 s / 1.5 s |
| Regenerate seed 42, player | 21.1–26.7 s | 0.49 s |
| Regenerate seed 42, EditMode / fast lane | ~17 s (Mono, from 32 rows) / 6.0 s (CoreCLR) | 0.46–0.66 s / 2.9 s (plain C#, one thread) |
| Core rim normals at start (player) | 0.9–1.2 s | 0.31–0.46 s (Burst direct calls) |

Garbage: the ground no longer allocates (the managed generator grew dictionaries and wild `Feature` objects, 37 KB a
tile; at the old ten tiles a second that is about 370 KB/s, the bulk of the "tile workers about 1 MB/s" above). What
remains per tile is the finishing (groom lists, stands, kicker geometry, the task and its closure) and the axis
strips. The perf capture could not show a before/after rate: its scripted run stops in deep powder by a cabin (88–91 m,
0 tiles live) in most runs on every branch, so no tiles stream in it; in the runs here, with tiles paused or not,
heap growth was 145–278 KB/s on both builds (frame p50 1.9–2.8 ms, p99 6–18 ms, noisy under the shared load).

![terrain shot: base | Burst | difference ×4](captures/burst-terrain-compare.png)

The terrain shot from the base build, from this one, and their difference: the same ground; the only difference is
which fringe tiles had arrived when the shot was taken (152 against 154).

**Next.** Finishing now costs about as much as the ground (9–10 ms a tile: groom, normals and smoothing, stands,
kickers): Burst for those, and for `SkierGround`'s outer `Winter` (the rider samples it about 80 times a frame off the
core, 0.4 ms) is the next win. The job caches take about 0.6 MB a job thread (2 MB while regenerating); size them
down for phones.

**Needs you.** Nothing.
