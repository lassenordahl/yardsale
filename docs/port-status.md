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

## Milestone 7 — crashes (2026-12-20)

**Latest.** A crash hands the skier to a ragdoll on PhysX, in the pose they were in, and they stand back up with the hop.

- `Ski.Sim.Play.Ragdoll` holds the rules, engine-free: the 13 body parts and 2 skis of `physics/body/spec.mjs` (masses,
  inertias, shapes), the joints with their ranges and muscles (tracking and limp gains, the protective curl), seeding
  from the posed body (`seedRagdoll`: each part where the pose has it, leaving at the rider's velocity and pitching over
  by crash reason, bouncing off trunks), the 17 joints read back for the rig (`bodiesToRigJoints`), the tumble nudge,
  clothing friction, ragdoll air drag, and the soft layer holding up and dragging a body (`bodyInSnow`).
  `RagdollPatch` samples the 96 m ground under a crash (`createLocalTerrain`), a slice a frame, ahead of the skier.
  `RagdollTests`: the seeded body draws the pose it came from (to 2e-15 m), the spin, the trunk bounce, the tumble gate,
  powder against groomed.
- `Ski.Game.RagdollBody` builds them once as rigidbodies and ConfigurableJoints (slerp drives for the muscles), parked
  kinematic below the mountain between crashes, and steps PhysX by script at 1/480 s while the skier is down: a heightfield
  mesh of the firm base, the near trees as capsules and built things as boxes (rebuilt as the body rolls on), the
  bindings holding the skis on, or a yardsale flinging both skis, both poles and the hat. The body dents the snowfield.
- The session reads the pelvis while down (`SkiSession.ICrashBody`), so the camera, gates and stand-up follow the body.
- `tools/dev capture midrun --args="-ski-drop Moguls -ski-crash 30 [-ski-yardsale] [-ski-standup 150] [-ski-ragdoll-trace]"`.

![down on the moguls](captures/m7-down.png)
![a yardsale](captures/m7-yardsale.png)
![back up after a hop](captures/m7-standup.png)

Departures:
- The web runs its full ski-snow model (station by station) on attached skis during a crash; here an attached ski is a
  low-friction box on the ground.
- Jolt's swing-twist cones are three ranges per joint here (flex, twist and side), each with the web's limits.
- Friction combines as an average, where Jolt takes the geometric mean.

Spray from crashes waits for the spray track (M8).

**Now.** The M8 and M9 tracks run in their own sessions (ground shader, trees, lights/night/spray, shell, Burst
terrain); they merge here one at a time with a full test run and a build after each.

## Milestone 8 — trees (2026-12-20)

**Latest.** The forest was drawn from milestone 4 on (`Sim/Trees/TreeShapes.cs`, `Game/World/Forest.cs`, `Ski/Canopy`,
`Ski/TreePocket`); this slice proves its geometry against the web and culls it by cell.

- `reference/scripts/golden-trees.mjs` writes `goldens/trees.json` and `trees.bin`: every form (mature, young and wind
  spruce from `glade/sculpted.mjs`, `stone-pine.mjs`, `larch.mjs`) through `trees.mjs detailLevels`, near and far
  levels (positions, normals, paint, indices) and the near-to-far vertex map. The script checks its copy of
  `detailLevels` against the meshes `plantBatches` itself builds.
- `TreeShapeTests` (fast lane): vertex and index counts, every index and the far map are **exact** for all five forms
  and both levels (mature 6373 → 950 vertices, young 3605 → 542, wind 5728 → 849, pine 13014 → 982, larch 6529 → 2797).
  Positions and paint match to one float32 ulp (one wind vertex is an ulp of `Math.sin` off); normals to 5e-5, the
  worst a sliver face of the wind form's snow net makes of that ulp.
- To get there, the shapes are now built in doubles as the JS builds its plain arrays, rounded once to float32 as
  `Float32BufferAttribute` does, with normals summed face by face in float32 like `computeVertexNormals` and three's
  `divideScalar` (a multiply by the reciprocal) in the far level. Before, larch normals and wind positions drifted.
- `Forest` sorts every grove's trees into 1.5-unit cells of the mountain when a grove comes or goes (`Groves.Version`),
  and tests each cell's box against the frustum before the web's per-tree crown sphere and distance blend. The draw
  stays one `RenderMeshPrimitives` per form and level from a structured buffer, and allocates nothing per frame (perf
  phase 3, the forest still drawing: 0 B/frame).
- Look: crowns, colours and snow loading checked against the live web game at the Course and the Chute.

![trees on the Course](captures/m8-trees-course.png)
![a spruce close by at the Chute](captures/m8-trees-close.png)

`capture perf --size 2560x1440` ([trace](captures/m8-trees-perf-trace.json)): frame p50 2.4 ms, p99 6.2 ms (about 160
fps at p99); main thread p50 0.8 ms; GPU p50 3.7 ms, p99 8.1 ms.

Departures and loose ends:

- The web has no wind sway (`paint.z` is "a future wind bend weight"), so neither does the port.
- The trees cast Unity sun shadows (`Canopy`'s ShadowCaster pass); the web casts none and draws `trees.mjs contacts`
  into the ground instead. That texture belongs to the ground shader's slice; until it lands the shadows stay.
- Perf phase 2 (HUD paused, game loop running) still grows the heap by about 830 B/frame; it is not the forest (phase
  3 keeps the forest and is at 0) but something in the game loop since milestone 3's 0.
- A cold first EditMode run in a fresh worktree failed `ShaderTests.Compiles("Solid")` once with "did not find shader
  kernel" while the Library imported; the rerun passed.

## Milestone 8 — lights, spray and the skier's shadow (2026-12-20, branch `claude/m8-lights-spray-5322a3`)

**Latest.** The time of day, the night, snow in the air, the skier's own shadow and the uphill chevrons.

- `Ski.Sim.Look`: `TimeOfDay` (view.js: the hour is chosen, not read off the clock, and starts at sunrise, 06:45; N
  flips to 22:00 and back to the daytime hour last chosen; the slider's label), over `Lights.LightAt`/`HourName`;
  `Spray` (spray.mjs: the float32 pool, emit, step, clear), `SprayLook` (skier.mjs's kinds: EDGE, PLUME, CLOUD,
  BURST, CHIPS and GRAIN, SHARD, SPRITZ, DUST, VEIL, WAKE, BILLOW, CREST, CLUMP, HANG), `SkierSpray` (skier.mjs
  emitSpray, the shade pool under a cloud, and stampRide's "snow in the air": carve, skid, ice, powder, rock),
  `SprayRandom` (a seeded LCG in Math.random's place), `SkierShadow` (where the shadow lands down the sun, the patch,
  how soft), `Chevrons` (the rider uniform), `NightLights` (the pools draped under every lamp, the glows).
- Parity: `tools/dev golden spray` runs spray.mjs and skier.mjs's own snow-in-the-air block (cut out of skier.mjs
  at run time) with the same seeded random numbers. Every puff of five kinds and six ride scenarios matches **bit for
  bit** (positions, sizes, life, seed, opacity, tint; the same random draws on the same frames); lightAt and hourName
  every 1/8 hour exactly. `LookTests`: also no garbage from the ride, emit and step, a summit run throwing snow
  through the hook, the day and N, the shadow landing on the snow, the chevrons, the pools.
- Drawn (`Game/Look`): the wash (one full-screen multiply after the world and its spray, before the lamps), the
  pools (one mesh, 152 lamps on seed 178), glows at lamp heads, haze and cabin windows (instanced from buffers, sized
  as three's points), spray and its shade (one instanced draw each from three float buffers uploaded only when they
  changed), the skier's silhouette drawn from the sun into 256² (4x MSAA) and laid on a 16-cell patch of snow, and
  the chevrons in the ground shader (`Chevrons.hlsl`, two marked lines in `Ground.shader`).
- `Stage.Time`, `Stage.SetHour(h)` (the Time slider, for the HUD) and `Stage.ToggleNight()` (N); the hour is kept in
  `ski-time.json`. `-ski-time <hour>` on any shot (captures default to sunrise, as the web does; `-ski-time 12` is the
  plain day).
- Hooks the main session owns: `SkiSession.Spray` (one line), the ride emission at the end of `SkierBody.Stamp` (one
  line), `EffectsView.Attach` in `SkiGame.Start` (one line). The rest of skier.mjs's emitters (landing BURST and CLOUD,
  crash BURST and CHIPS, gate hits, pond skims, ragdoll dents) call `session.Spray.Emit(x, y, z, vx, vy, vz, count,
  spread, grey, SprayLook.Burst)`: emitSpray's signature, mountain units.
- `Solid.shader`'s ShadowCaster pass named `vert`/`frag` without defining them, so `ShaderTests.Compiles("Solid")`
  failed on main too: it now uses URP's ShadowPassVertex/Fragment, as Ground does.

Day (12:00), dusk (18:30), night (22:00), and the Course from above at night:

![day](captures/m8-day.png)
![dusk](captures/m8-dusk.png)
![night](captures/m8-night.png)
![night over the Course](captures/m8-night-course.png)

Perf (`capture perf --size 2560x1440 --args="-ski-time 22"`, [trace](captures/m8-lights-perf-trace.json)): frame p50
3.3 ms, p99 8.9 ms; main thread p50 2.0 ms; GPU p50 5.7 ms (12:00: 6.0 ms, so the night costs nothing measurable).
With `-ski-perf-phases`, the last phase (everything of this slice still running, `SkiGame` off) grows the heap by
0 B/frame; the ride hook is allocation-free in `LookTests`.

Departures, on purpose:

- The sun does not move with the hour, as on the web (its shadows are baked there): an hour is the wash and the
  lamps. There is no fog on the web, so none here.
- The web adds the pools and glows to an sRGB frame and multiplies it by the wash. Here the wash's tint is decoded
  (a multiply carries through the curve), and the pool colour is added undecoded: decoded, pools on washed snow came
  out a dull yellow where the web's are near white.
- The lamps that follow the skier over the streamed outer mountain (view.js roamLights) are not ported yet: the
  core's 152 lamps are.
- No Time slider yet (the HUD's): `Stage.SetHour` is ready for it.

**Needs you.** Nothing.

## Milestone 9 — the shell (2026-12-20)

**Latest.** The page the web game is drawn in, and everything over its picture, in UI Toolkit: `index.html`'s header
and footer, `view.js`'s HUD, cards and signposts and `feel-panel.js`, in ld.css's language (black chrome, white type,
one monospace face, 11 px, square 1 px chips).

- **Chrome.** Header: the title, the Mountain dial (25–300 %, kept as `ski-size.json`) and Feel. Footer: a drop chip
  per landmark (`Session.Views`, `Drop(name)`), Distance with Reset (drop again), Tilt/Orbit/Lens/Height with Reset
  camera, and the help line. The picture is drawn between them (the camera's rect), as the web's canvas sits in its
  `main`. **C** hides the chrome for a full-screen picture; captures start without it. The wheel sets the distance.
- **On the picture.** The HUD line (`km/h · snow · tuck · air · hiking · back seat|sketchy|chatter · m · ↓ m to the
  bottom`), the ski picker (chips, model, stat bars, blurb; **1 2 3**; kept with the feel), the trick name (2.2 s), the
  hike hint after 0.7 s stopped, notes (2.6 s), the wipeout card (Wipeout/Yardsale, the REASONS line, *Stand up here ·
  Space*, *Summit · T*), the finish card (*Bottom of the mountain*, run time and metres, *Lift to the summit · T*; the
  session lifts after 5 s), the signposts (nearest reachable kind each side, 250 ms, the web's place list from the
  world, the outer mountain's surveyed runs and wild features), the touch hints and, on a phone, the how-to card.
- **Feel panel (F).** All 71 numbers of `Feel.cs` in feel.mjs's groups (Speed and Turn open), name, value in the
  panel's format, ↺ to the default, slider snapped to its step, about line, changed rows yellow; Reset all and Copy
  (JSON to the clipboard). Applied live to the rider; saved half a second after the last change as `ski-feel-v2.json`
  in `persistentDataPath`, the web's shape (`{v: 2, feel: {only what differs}, ski, savedAt}`), restored on start.
- **Adaptive resolution.** view.js `pace`: late frames (over 1.45× the display's interval in more than 14 % of 90)
  step URP's render scale down by 15 % to half; calm ones step it back up 12 % at a time, with the web's hold-off. The
  web's cap of 1500 pixels on the long side is ported too. Captures draw every pixel (`-ski-adaptive` to pace one,
  `-ski-full-res` to turn it off in play).
- **Touch.** `TouchSkiInput` behind `ISkiInput` (`DeviceSkiInput` merges it with the keyboard), compiled everywhere,
  read only where there is a touch screen: a held side turns, drag down slides (and flips forward in the air), push up
  tucks or hikes, both thumbs crouch and let go to pop, both swept down poles, a flick up is a quick crouch-and-pop, a
  tap stands up from a wipeout. Fingers on the shell's buttons are left to them.
- **Engine-free** in `Sim/Play/Shell*` (`ShellHud`, `ShellGuides`, `ShellFeel`, `ShellPace`, `ShellTouch`,
  `ShellText`), 12 tests in `ShellTests` (the HUD's words and its cards on a real run to the base ring, the feel store's
  round trip and rules, pacing windows, touch gestures, signpost picking, no garbage once warm), plus
  `ShellEditTests` (shots, style sheets, touch without a screen).
- Hooks outside the shell's files, all marked "M9 shell": `SkiGame.cs` (the device input, `Hud`, **F** and **1 2 3**
  through the HUD), `SkierGround.Wild`, and list-filling overloads of `Wild.Near` and `Groom.SurveyedRuns`.

`tools/dev capture hud | feel | finish | wipeout` (1280×720):

![HUD mid-run](captures/m9-hud.png)
![feel panel](captures/m9-feel.png)
![finish card](captures/m9-finish.png)
![wipeout card](captures/m9-wipeout.png)

The finish shot drops on the Course and draws the base ring three units below it; the wipeout shot lowers the
stable speed until the skis chatter (Too fast to hold). Neither is saved.

**Garbage.** The shell's helpers make none once warm (fast lane). `capture perf --args=-ski-perf-phases`
([trace](captures/m9-perf-trace.json)): with the HUD on 254 KB/s, with it off 347 KB/s, so the shell adds nothing
measurable; the game loop's own garbage (phase 2, tiles off) is not the shell's and is left for the perf pass.

**Departures** (look and feel, the owner's call):

- The face is Berkeley Mono where the machine has it installed (it is licensed, so not in this public repo), else Menlo;
  arrows and ↺ fall back to Apple Symbols.
- UI Toolkit blends in linear space, so the overlays' alphas are raised to give the web's darkness over snow (see the
  style sheet's header). Dark type on a white chip still reads a little thinner than on the web.
- No backdrop blur: what the feel panel covers (the ski picker, the right signpost) is put away while it is open.
- Not in the header: ← Tools, Explore mode and Copy link (no page, no URL); the Time dial belongs to the lights
  session (N).
- The feel panel keeps no tool-state sync or moves log (the web's remote save for agents).
- Touch is a stub on the keyboard's keys: no flick power or one-legged spin side (`RideInput.Jump` is not reachable
  through `HeldKeys`), the slide is on/off rather than by drag depth, a flick pops 0.22 s late, and the web's 600 ms
  guard before a tap stands up is not there. The phone layout (Menu, chrome hidden, closer camera, the skier riding
  high) is not done.
- No "Loading mountain…" / "Dropping in…" box: the shell comes up with the game.

**Needs you.**

- The 1500-pixel cap makes a 2560-wide window draw at 0.59 scale, as the web does. Keep it on desktop, or only on
  phones?
- `tools/dev build` shares one player cache between all worktrees, so a capture can run another session's player.
  Set `SKI_BUILD_ROOT` per worktree (this slice used `~/Library/Caches/ski-m9-shell`); worth making the default.

## M8-ground — the ground shader (2026-12-20)

The ground is drawn by the whole of the web's ground fragment shader (world.mjs `build`), with the bakes it reads.

- `Ski.Sim.GroundBake` (engine-free): the axis pieces and `coreIndex` (core.mjs), the apron cover map (`apronCover`,
  514²), the padded horizon heights and a CPU reference of the horizon march, the two sun bake cameras (structures
  ±13 at slope 2.2, relief ±28 at slope .81), the berm windrow texture, and the race paint's course constants.
  `reference/scripts/golden-ground.mjs` writes `reference/goldens/ground-178.json`; `GroundBakeTests` match it
  (texture hashes, camera matrices to 1e-12, paint constants to the GLSL's five places).
- `Ground.shader` is the fragment shader line for line in the mountain frame (`hash`, `noise2`, `spray`,
  `sprayLadder`, `raceDye`, `catTurn`, `coreIndex`, `coverAt`, `rockFace`, `corduroy`, `sunUv`): rock edges from the
  cover map, corduroy and the managed piste's grain, race dye and the turn arcs, powder, moguls, frost and glacier,
  the uphill chevrons, terrain (horizon) / structure / relief / tree-root / gate shadows in the web's blue, and the
  fleck dither. The snowfield track section and the trench depth stay as they were.
- `GroundShading` bakes on a task once the core is ready (heights, cover, root contacts, gate shadows, berms),
  marches the horizon on the GPU (`GroundHorizon.shader`, 1024²), and renders the two 2048² sun depth maps from the
  resort's ramps, outcrops and painted structures (`GroundDepth.shader`). Each GPU bake checks itself in the player
  against its reference and logs an error if it is off, which `verify startup` and captures refuse (the test Editor
  runs without a GPU). Hooks: one line in `Mountain.cs`, one in `SkiGame.cs`.
- Perf (2560×1440, `capture perf`): frame p50 2.3 ms, GPU p50 4.0 ms (3.7 on a second run), against 2.3 / 3.8 ms with
  the flat ground. Runs while another session's player or Editor was busy read 13 ms / 38 ms for the old and new
  shader alike, so compare perf only on an idle machine.

![web (left) and Unity (right) on the Course](captures/m8-ground-compare.jpg)
![the Course](captures/m8-ground-course.png)
![the summit face](captures/m8-ground-summit.png)

Departures, for the owner:
- The skier's own shadow is URP's sun shadow near the rider (within about one mountain unit), standing in for
  skier-shadow.mjs; other casters near the skier (a lift tower) also show it there, blockier than the web's.
- Streamed tiles take their cover from the vertex attribute rather than a per-tile cover map, and tree roots on tiles
  come from one 32-unit window around the skier rather than one map per tile.
- The groom attribute is now float32 (the ground vertex is 44 bytes).
- The web caps its render resolution at 1500 px on the long side and drops to half when frames run late; Unity
  draws at full resolution.
- The reference frame is the live site, which may be newer than be4e7b3.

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

## All tracks merged — the frame rate back (2026-12-20)

**Latest.** `main` now has every slice: M7 (crashes), the trees, lights/night/spray/shadow, the shell, the ground
shader and the Burst terrain. Each merge passed the fast lane, the EditMode tests, lint, a build and the startup check,
and a capture was looked at.

Once the ground shader and the rest were together, a 2560×1440 frame cost 16 ms (GPU p50 44 ms, as Unity reports it on
Metal), against 2 ms just before the ground shader went in. That was the ground's fragment program, not the merge
(the ground branch alone measured the same). A flat-coloured ground costs 1.5 ms, so nearly all of it was per-pixel
work in the port of `world.mjs`. The three costs, measured one at a time, and what was done about each:

- **The rock texture** (`rockFace`: about a dozen noise lookups) ran on every pixel and was then mixed in at weight 0
  on snow. It now runs only where rock shows (`bare > 0`), along with its dusting: the picture is the same pixel for
  pixel. 44 → 32 ms.
- **The shading that never moves.** The 16+16-tap structure and terrain shadow kernels, the horizon and the
  16-tap cover spline only depend on where the ground is, and the sun is fixed. `GroundShading.BakeShade` draws the
  core once from above with the ground shader's own code (new `ShadeBake` pass, shared code moved to
  `GroundCommon.hlsl`) into a 4096² RGBA8 texture, about 0.2 m a texel. The core reads one texel, and the outcrops and
  tiles still work it out per pixel. Off the core the kernels are now skipped where they are exactly zero (past the
  29-unit fade and outside the structure map). The rim noise stays per pixel.
- **The catwalk arcs**: the angle (`atan2`) is skipped outside the 0.15-unit band where an arc can weigh in. Exact.

Result: frame p50 7.6–9.2 ms, p99 13.5 ms ([trace](captures/m8-final-perf-trace.json)), about 110–130 fps at
1440p full scale. The Course and Moguls shots against the build without the bake differ by 0.4 and 2 levels on
average; the ground itself matches ([before | after](captures/final-ground-bake-compare.png)). Unity's Metal GPU time
(19–22 ms) counts queue time, so the frame time is the number to watch.

Departure: the baked shading is filtered at 0.2 m, so where shading changes over less than that (structure contact
edges) it is a touch softer than the per-pixel version. The rock edge itself is not, because the thresholds are still
applied per pixel.

**Next.**
- The perf run turns on wall-clock time, so its route changes with the frame rate and runs differ by ±1.5 ms. Make it
  turn on sim time for comparable traces.
- 64 MB for the shade bake is fine on a Mac. On a phone, bake it at 2048² or in 16-bit channels.
- Still not ported, as noted per slice: tree sway and contact texture, the roaming outer lamps, real touch input,
  and the "Loading mountain…" box.

**Needs you.** These are still open from earlier slices:
- The kicker art says "Red Bull", and the skis carry their makers' names, in a public repo.
- The 1500-pixel cap on desktop.

## Playtest fixes — smooth riding, sharp picture, spray, sane crashes (2026-12-21)

Lasse's first play on the Mac build: frame jitter going down, a blurry "through a mesh" picture, no snow off the skis,
and a ragdoll that flies off after a hit. All four, measured in the player:

- **Jitter.** The rider steps at a fixed 1/120 s and nothing smoothed the picture between steps, so a frame that took
  one step and the next two showed as a lurch. The camera, the drawn skier and its shadow are now carried on along the
  velocity by the leftover time (`SkiSession.ViewLead`, under 8 ms; the simulation is untouched). The perf trace's new
  move-error figure (each frame's move against speed × frame time, `-ski-perf-vsync`): p95 1.00 → 0.26–0.34.
  A capture-to-capture hitch hunt also found a lambda in `Parks.OnBox` that made 96 bytes of garbage on every snow
  sample (three a frame): player heap growth 450 → 175 KB/s, and no collection in a 30 s run. A new test,
  `ASessionFrameOnTheFurnishedMountainAllocatesNothing`, runs the session on seed 178's furnished world with spray.
- **Blur.** The web's 1500-pixel cap halved the picture on a 3024-wide Retina screen. Desktop now draws every pixel
  and the pace may take it down only to 70%, upscaled with FSR 1 (`m_UpscalingFilter: 3`). Phones keep the cap.
  Departure from the web, deliberate: the web's cap and its 50% floor apply on phones only.
- **Spray.** The snow was thrown (1300 puffs in a hockey stop) but drawn 1.5 px wide: the projection is flipped when
  drawing into a texture, `UNITY_MATRIX_P[1][1]` went negative and the size clamped. Fixed with `abs`.
  ![hockey stop](captures/fix-spray-hockey-stop.png)
- **Crash launch.** Seeded from the skier's pose, knees and elbows sit up to 23° off their hinge axis and a hip past its
  side limit; PhysX snapped them on the first step and the straightening legs threw the body up (+4 m/s, 1.6 m high
  off a 19 m/s hit). Joint limits are now springs sized by each part's inertia, stiffening over 0.4 s to near-hard
  (`RagdollBody.SoftLimits`), and depenetration is capped at 0.8 m/s. The same hit now leaves the body at the
  bounce's speed and it settles without kicks. `-ski-tree <m/s>` (straight into the nearest big tree) and
  `-ski-slide <frame>` (a hockey stop) are new mid-run capture flags; `-ski-ragdoll-trace` logs the seed and joints.
  ![after a hit](captures/fix-crash-settles.png)

Next: a few 70–200 ms stalls remain in paced play with the main thread idle (GPU or driver side); the snow-track
upload (one staging texture applied and copied per dirty tile) is the first suspect. Measurements were noisy while
another session ran its own player.

## Beyond the web game — time trial, finish lines, rock skids, bouncier gates, a superpipe (2026-12-21, Windows)

Built and checked on the Windows PC (branch `claude/kirkwood-race-iphone`), the first slice made there.

**Windows tooling.** `tools/host.py` has a `WindowsHost` (the Unity CLI under `%LOCALAPPDATA%`, `.exe` names, process
checks without signals, `taskkill` only for trees it started), and `build` makes a Windows 64-bit player
(`SKI_BUILD_TARGET`, read by `SidePlayBuild`). `doctor`, `check fast`, `warm`, `build`, `verify startup`, `capture`
and `lint` all pass on Windows. Set `SKI_BUILD_ROOT` to a roomy drive: the cache clone and the player are large.

**What landed.** All of it is the owner's ask, beyond the web version, so each is a departure on purpose:

- **Time trial** (`RaceClock`, engine-free): crossing a course's first gate starts the clock, its finish line stops it
  (both interpolated inside the frame), the session keeps the best per course. Skiing 22 m outside the piste or a drop
  elsewhere abandons the run. **G** (`SkiCommand.RaceRestart`, behind the input adapter, so touch can bind it later)
  puts the skier 7 m above the first gate of the course being run, or else the nearest one, clock reset.
  The HUD (`HudRace`) shows the course, the time (tenths running, hundredths at the finish), first time / new best /
  best, and the key.
- **Finish lines** (`FinishPaint`): a checkered line across the piste a little over a gate spacing past the last gate,
  two posts and a FINISH banner (`Textures/FinishBanner.png`, `tools/assets/race_signs.py`).
- **Bouncier gates** (`GateSpring.Bouncy`, 160/4 against the web's 190/8): a skied-through pole whips back further
  and shivers longer, and still stands still within 6 s.
- **Rock skids** (`RockSkid`): bare rock up to 32° is skidded down, steering cut to 15% and rubbing harder; from 40°
  it throws as on the web. The rocky-run test now uses 45° rock (it was 15°).
- **Superpipe** (`Superpipe`, `PipePaint`): 6.7 m walls, 20 m lip to lip, a 6.7 m-radius transition steepened to 80°
  at the coping (a height field cannot go vertical), 160 m long at 16–20°, decks, entry and exit ramps, and a run-out.
  Seed 178's core is 30–50° and crowded, so the pipe is cut into the slope and built up out of it (banks blend back to
  the snow over 10 m; the core ground is carved under it, faces included), on the open core site that moves the least
  snow (about ±16 m here). Sponsor banners on the decks and an arch at the drop-in, for **FIZZBOLT**, a made-up energy
  drink (`Textures/PipeBanner.png`). Drop into it from the **Pipe** view. **Lock-in** (`IAirGuide`): a launch off a
  wall is held in the pipe's vertical plane and brought down 0.7 m inside the coping it left, the skis turned to face
  down that wall (unless the rider spins); the bottom runs out onto the slope.

Captures (seed 178, fixed steps, scripted keys; `tools/dev capture race | race-finish | pipe | pipe-wide`):

![the clock running on the slalom](captures/trial-race-clock.png)
![over the finish line](captures/trial-race-finish.png)
![off the wall, held in the pipe](captures/trial-pipe-air.png)
![the drop-in](captures/trial-pipe-dropin.png)

**Tested.** `check fast` 154 passed (new: `RaceClockTests` including both seed-178 courses run from a restart by a
scripted line — giant slalom 0:12.81 over 165 m, slalom 0:16.70 over 253 m; `GateBounceTests`; `RockSkidTests`;
`SuperpipeTests`: profile, surface slope, a launch held and landed on the same wall at 18 m/s, the same launch drifting
out without the lock, a spin left alone, the run-out, seed 178's site clear of runs, lifts, floodlights and trees, and
no ground vertex or face through the pipe). The full warm EditMode set passed (185), the web parity goldens are
unchanged (the horizon bake is checked on the uncarved ground), `build`, `verify startup` and the captures above pass.
The session frame on the furnished world still allocates nothing.

**Not tested.** Feel: how the pipe rides by hand, whether 18 m/s into the wall is reachable from the drop-in, how
strong the lock-in should be, the rock skid's 32–40° band and the gates' bounce are untuned by play. The time trial's
HUD on a phone, and touch for the restart (no button yet). Nothing was run on the Mac or an iPhone.

**Needs you.**
- Ride the pipe and the courses; the knobs are `RockSkid` (degrees, steering, rub), `GateSpring.Bouncy`,
  `Superpipe.LandIn` and the guide's rates in `Superpipe.GuideAir`.
- The pipe's earthworks on seed 178 are big (cut and fill up to about 16 m, banks up to 50°+): fine to you, or should
  it go somewhere the mountain is gentler (off the core), or shorter than 160 m?
- A touch button for the race restart.
- A row of soft lighter patches shows along the shaded wall in the in-pipe capture; not chased.

## Kirkwood dressing — crags, lift loading areas and fences, cabins under the snow (2026-12-21, Windows)

Branch `claude/kirkwood-race-iphone`. The owner's asks, all beyond the web version (departures on purpose): more
substantial rock coming out of the mountain with several rock types, metal fences and little loading areas at the
lifts, cabins sometimes under the snow, and models painted like the trail maps. Reference notes and links (no images,
most are copyrighted): `docs/kirkwood-refs.md`.

- **Crags** (`Sim/World/Crags.cs`, `Game/World/CragField.cs`, `Shaders/Rock.shader`): seeded outcrops where the
  ground already shows rock or is steep and bare (cover below 1.2%), kept off runs, catwalks, lifts, lift areas, the
  15 m round every terminal, drifts, lamps, stages and trees. Four kinds: towers (stacked, knobbly beds narrowing up,
  5–15 m like The Wall's pinnacles), cliff bands, fins and boulder fields; four rock types by zone: breccia (pale
  angular clasts in a dark matrix), andesite (jointed, sheeted), rusty banded, granite (speckled, rounded, lichen).
  Volcanic types show lahar-bed ledges with snow on them, as on the Carson Spur. Faceted, flat-shaded, cast shadows.
  About 37 on seeds 178 and 42. They are solid as rock: the skier crashes into them with reason `rock` (chips fly).
- **Lift areas** (`Sim/World/LiftAreas.cs`, `Sim/Paint/LiftAreaPaint.cs`): at the bottom of each lift a packed pad
  graded flat into the slope (about 12 by 8 m, 1.5% up the line, banks easing back over 3 m), a rope maze in four switchbacks,
  galvanised side and front rails with dark caps and a yellow sign, the blue LOAD board under the up-going chairs and
  a red operator shack. At the top an unload ramp off the chair side, galvanised railing round the back of the
  terminal and along the ramp's far edge, and slatted wooden snow fences. A piece is left out (never moved) when
  something is in its way; each end is tried on both sides of the line. Snow fences across the line stand only on a
  crest (the ground beyond rises no more than 0.5 m): one across the slope above a top station on seed 178 caught
  the perf run's skier for 25 s, so a fence along the line was added on the far side instead.
- **Cabins under the snow** (`Sim/World/BuriedCabins.cs`): about a third of the cabins with room stand drifted to
  the eaves (the roof on a hump), a third wholly under (a smooth mound with the chimney and its smoke), the rest as
  before. The drifts and the pads are snow: they are raised into both the drawn and the bare mesh, the skier rides
  over them, and the chimney is solid. Parity checks undo them (`WorldResult.Drifts`) as they undo the pipe.
- **Trail-map paint**: the rock shader's palette is from Kirkwood photos and the Niehues painting (dark warm rock,
  slate-blue shade, snow lines on the ledges); the lift pieces use the painted-stroke meshes like the rest.

Captures (seed 178, sun at 11, fixed camera, skier for scale; `tools/dev capture crags | crags-far | lift-bottom |
lift-top | buried | buried-eaves`, `-ski-index` picks which one, `lift-top` here is `-ski-index 2`):

![a breccia tower close by](captures/dress-crags.jpg)
![the same from afar](captures/dress-crags-far.jpg)
![a lift's loading area](captures/dress-lift-bottom.jpg)
![a lift's top: ramp, railings, snow fences](captures/dress-lift-top.jpg)
![a cabin wholly under: the chimney](captures/dress-buried.jpg)
![a cabin drifted to the eaves](captures/dress-buried-eaves.jpg)

**Perf** (`capture perf --size 2560x1440`, twice each, same machine): before p50 3.21 / 3.26 ms, p99 6.53 / 6.65 ms,
GPU p50 2.97 / 3.00 ms; after p50 3.37 / 3.31 ms, p99 6.72 / 6.76 ms, GPU p50 3.04 / 2.96 ms. Heap growth 343–356
KB/s after against 330–403 before, at most one collection either way. World build at load is about 0.6 s longer
(world 5.0 → 5.6 s, resort 0.56 → 0.78 s).

**Tested.** `check fast` 167 passed (new `WorldDressTests`: crags on rock and off everything else on seeds 178 and
42, the same for a seed, closed outward-facing meshes standing out of the snow, the skier hits one as rock; every lift
has a loading area and top railings; the pad is flat and the skier stands on it; cabins drifted in with snow to ski
over; an under cabin's chimney shows and the skier rides over it; the summit run gets down with every fence, railing
and crag solid). Warm EditMode 198 passed (web parity goldens unchanged), `lint`, `build`, `verify startup`, the six
captures above (looked at) and the perf runs pass.

**Not tested.** By hand: riding into the rails, fences and crags, the maze as a skier (its ropes make the skier duck,
it does not queue). The summit-run test did not reproduce the snow-fence catch headless (its camera differs); the
player's perf run did, and is clean now. Nothing on the Mac or an iPhone (the crag shader is new on Metal).

**Needs you.**
- The towers still read a little like tall columns with stripes from close by; the breccia clasts are dabs, not
  chips. More or fewer crags (about 37 now), and taller?
- Burial share (a third under, a third to the eaves) and how big the mounds are.
- The bottom pads' earthworks (12 by 8 m, banked over 3 m) and the dark railing caps (Kirkwood's are dark green; orange instead?).
- "Paint models like the trail map" was done for the new rock and lift pieces only; a pass over the trees, cabins
  and terminals to the Niehues palette (`docs/kirkwood-refs.md`) is not done.

## iPhone prep — touch controls, phone HUD, iOS settings, a mobile tier, `build ios` (2026-12-21, Windows)

Branch `claude/kirkwood-race-iphone`. The owner's ask: prepare the game to run on an iPhone. This PC has no iOS
Build Support module, so everything up to the Xcode export was done and checked here; the export, Xcode, Metal on an
Apple GPU and the device itself were **not** run. Steps for the Mac and what to check: `docs/ios.md`.

- **Touch controls** (beyond the web game, whose touch is gestures only; a departure on purpose). `TouchPad`
  (engine-free) lays out thumb-sized controls in millimetres inside the safe area and turns fingers into the
  keyboard's `HeldKeys` and one-shot taps: ◀ ▶ (17 mm), JUMP (20 mm round; Space, and stand up), TUCK and SLIDE
  (14 mm; ↑ and ↓, so tricks in the air work as on the keys), and a top row VIEWS / ski / RETRY (G) / LIFT (T) /
  MENU (C). VIEWS opens the landmark drops as chips (Pipe included) over the thumb controls. Multi-touch; a thumb may
  slide to the other control of its cluster and keeps holding when it wanders. `TouchPadInput` reads the Input
  System's touch screen behind `ISkiInput` (plus `ISkiDrops` for a picked view, `SkiCommand.NextSki`);
  `DeviceSkiInput` merges it with the keyboard and the web's picture gestures, and the controls claim their fingers
  first so the picture never sees them. `TouchPadView` draws them (retained, no garbage). The owner's
  `SkiControls.cs` and `SkiSession.cs` are untouched.
- **Phone HUD.** On the phone layout the shell is scaled to about 0.18 mm a unit (`HudScale`: 11-unit type about
  2 mm, from `Screen.dpi`), overlays sit inside `Screen.safeArea` (`.over`), the chrome starts hidden (MENU shows it,
  Done hides it), the HUD line and race clock wrap in the room left of the top row, the ski card shows for a moment
  when the ski changes, signposts stay above the thumb controls, cards move up the screen.
- **iOS settings.** `com.lassenordahl.yardsale` (placeholder; it was `com.lassenordahl.ski`), landscape left/right
  only, Metal only, IL2CPP ARM64 (Release), iOS 15.0 minimum, automatic signing with no team, no camera/microphone,
  no accelerometer. `MobileTier.Apply` sets 60 fps, landscape autorotation and no screen sleep on a handheld.
- **Mobile tier.** Quality level `Mobile` (iPhone and Android default) on `SkiURPMobile` / `SkiRendererMobile`: MSAA
  2×, no HDR, shadows 1024² over 2 cascades to 160 m (400 m, 4 cascades, 2048² on desktop), no depth texture (no
  shader of ours reads it), no lens flares, intermediate texture only when needed, FSR 1 for the paced render scale
  (phones keep the web's 1500-pixel cap). Budgets (`MobileBudget`): shade bake 2048² (16 MB, not 64), tile workers
  half the cores (1–3; desktop stays 2–4 from `SystemInfo.processorCount`). A desktop run that stood in for a phone
  no longer leaves the next run on the mobile tier (players keep their quality level in prefs).
- **Metal.** Every shader of ours (20) compiles for Metal, every pass, vertex and fragment (`PhoneTests`, with the
  macOS Metal compiler since the iOS one is not installed). None uses geometry or tessellation stages; they use
  StructuredBuffers in vertex programs and the ground's conservative depth (target 4.5), which Metal on A-series has.
- **Tooling.** `tools/dev build ios` (`tools/build.py --target ios`) exports the Xcode project from its own cache
  clone (`<cache>/ski-ios`, so the host's Library is never switched) with `-buildTarget iOS`; it stops with a clear
  message when the iOS module is missing (as here). `SidePlayBuild` switches to iOS and pins IL2CPP/ARM64.
- **Simulating a phone on a desktop.** `-ski-phone` (mouse as touch, 6.1-inch density, an iPhone 15's insets, the
  mobile tier), `-ski-mobile` (tier only), `-ski-dpi`, `-ski-safe l,t,r,b`; capture shot `phone` (`-ski-views`).

`tools/dev capture phone --size 2556x1179 --args=-ski-phone` (an iPhone 15 Pro on its side, thumbs on ◀ and JUMP);
with `-ski-views`; and an iPhone SE (1334×750, 326 dpi, no insets):

![phone controls](captures/phone-controls.jpg)
![views menu](captures/phone-views.jpg)
![iPhone SE](captures/phone-se.jpg)

**Perf on Windows as a rough proxy** (RTX 2080, 16 cores, D3D12, `capture perf --size 2556x1179`; a desktop GPU
says little about an Apple one): desktop tier frame p50 3.21 / 3.62 ms, p99 6.90 / 6.83 ms, GPU p50 2.87 / 3.36 ms;
mobile tier at every pixel p50 2.41 ms, p99 4.85 ms, GPU 2.01 ms; mobile tier paced with the phone cap (render scale
0.59, FSR) p50 1.58 ms, p99 3.42 ms, GPU 1.43 ms ([trace](captures/phone-mobile-tier-perf-trace.json)). Main thread
about 1.1 ms either way. World build 5.7–5.8 s. Peak working set 1.06 GB (private 1.64 GB, D3D counts driver memory
there), managed heap 361 MB.

**Risks for the device, estimated:**
- *Load time.* The world is built on worker threads (Burst jobs, `Task.Run`) while frames keep coming, so iOS's
  launch watchdog is not at risk, but the screen shows only sky for roughly 8–15 s (two fast cores instead of
  sixteen). A loading box is still not ported.
- *Memory.* About 1.1 GB on Windows; within an iPhone with 6 GB (about 3 GB for an app), tight on 4 GB devices
  (about 2 GB). The 361 MB managed heap and the 4096² tree-contact map (16 MB plus mips) are the next things to trim.
- *Thermal.* Burst tile generation on 3 workers plus 60 fps; iOS drops to 30/15 fps when hot (already set).
- *Burst/IL2CPP on ARM64*: standard, but this code has never been AOT-compiled for iOS.

**Tested.** `check fast` 175 passed (new `TouchPadTests`: every control inside the safe area, apart and at least
7.5 mm (thumb controls 14 mm and up) on five iPhones; held keys and multi-touch; sliding between controls; taps once;
the views menu; a hidden pad; no garbage; scale and budgets). Warm EditMode 231 passed (new `PhoneTests`: scripted
touches on an Input System touch screen through `TouchPadInput` and `DeviceSkiInput` — steer + jump + pop, slide to
▶, tuck; every button one command; a picked view drops; the pad's fingers kept from the picture; all shaders for
Metal; the iOS player settings; the Mobile tier and its asset). `lint`, `build`, `verify startup`, the captures above
(looked at; the HUD/race box overlap with the top row on the SE and signposts under the thumbs were fixed after
looking) and the desktop `hud` shot (layout unchanged).

**Not tested.** Anything on an iPhone or a Mac: the iOS export (no module here), Xcode, signing, IL2CPP/Burst for
ARM64, Metal on an Apple GPU, real `Screen.dpi` and `Screen.safeArea`, multi-touch on glass, frame rate, memory and
heat. On Windows the touch path was tested with scripted Input System touches and the mouse-as-finger simulation,
not real fingers. Feel of the controls (sizes, slide-over, JUMP for standing up) is untuned by play.

**Needs you.**
- On the Mac: the steps in `docs/ios.md` (install iOS Build Support, sign in to Xcode, pick your team, run).
- The bundle id `com.lassenordahl.yardsale` is a placeholder; Xcode will ask for a unique one if it is taken.
- Controls layout and sizes, and whether the web's picture gestures should stay on alongside the buttons.
- Installing the iOS module on this PC needs an admin click (then `tools/dev build ios` can export here too).

## Kirkwood paint — rock that comes out of the mountain, a clean loading pad, the map grade, the HUD run unbroken (2026-12-21, Windows)

Branch `claude/kirkwood-race-iphone`. The owner's asks again ("more substantial rocks that come out of the mountain…
new, fun textures for various rock types", "collect more examples of pictures from the ski maps… paint 3d models to
look like it"), plus four problems seen in the lane 2–3 captures. All are departures from the web version on purpose.
New references: `docs/kirkwood-refs.md` §6 (19 more trail-map close-ups, kept local).

- **Crags rebuilt** (`Crags.cs`, `Rock.shader`). The towers were one brown column with evenly spaced white stripes and
  polka-dot clasts. Now a tower is a broad main block (8–12 m across) with two to four pinnacles leaning off its
  shoulders, one of them the summit, and a buttress or two downhill; bands are four to six overlapping blocks at
  uneven heights with low aprons. Each piece is built in uneven beds with ledges set back here and there, corners that
  stand out or cut back the whole way up (arêtes), tilted beds and broken tops; one painted tone per face. The shader
  paints like the Niehues cliffs: three values (blue-violet shade, blue-grey half light, warm sun), brush streaks down
  each face, dark wandering joints, warm light on the block tops, and snow in the ground's own colours on ledges and
  tops in uneven amounts, dabbed across the faces in clumps, banked at the foot. The palette starts from the ground's
  bare rock (`rockFace`). Types: breccia dark and mottled, andesite blue-grey and tightly jointed, rusty in soft muted
  ochre–rust–plum beds, granite pale and rounded (boulders). No loops left (the clast search is gone): cheaper on the phone.
- **Lift-bottom slabs** were the pad's corduroy and the load line: brush strokes given "up" as their across direction,
  which stands a stroke's width on edge — 0.4 m white slabs all through the maze (and a blue one at the load line).
  They are now bands of quads with every corner on the graded snow (`LiftAreaPaint.Band`), one tone a lane; the snow
  fences' foot drifts lie flat too.
- **HUD shot crash** (desktop `hud`, the scripted skier wiping out with "Hit something solid"): caused by lane 2. The
  skier, linked-turning down from the summit, hit the top station's snow fence along the line (`LiftAreas`, route 0)
  at frame 236. Snow fences are now skied through (a soft solid, like the web's soft objects: lath gives), drawn by
  their own painter; railings and shacks stay solid. The `hud` shot now logs an error, and so fails its capture, if
  the skier crashes during it. A rule keeping fences off every slope someone could come down was tried first: it left
  no fences at all on seeds 178 and 42.
- **Map grade** (`Painted.shader`, `Canopy.shader`): the painted structures (cabins, buried cabins' roofs, lift
  stations and towers, railings, shacks) get a face light and the sun's shadow: the side away from the sun and
  anything in shadow goes cool blue-violet, the sunlit side a touch warm, and strong pigments are muted toward warm
  earth (the web's orange huts read nearer the maps' wood browns). The strokes' own colours are kept; nothing in
  `Ski.Sim`'s paint changed, so the parity goldens stand. The firs' lit green moves from the web's cyan toward the
  maps' blue-green. A light touch, one combined grade, not variants.

Captures (seed 178, sun at 11 as lane 2's, same shots and angles; the crags shot picks the biggest crag, so with the
new shapes it is a different crag than lane 2's; `-ski-index 31` is the rusty band, `34` granite boulders):

![crags](captures/paint-crags.jpg)
![crags from afar](captures/paint-crags-far.jpg)
![a rusty band](captures/paint-crags-rusty.jpg)
![granite boulders](captures/paint-crags-granite.jpg)
![the loading pad, clean](captures/paint-lift-bottom.jpg)
![a lift's top](captures/paint-lift-top.jpg)
![a cabin under](captures/paint-buried.jpg)
![to the eaves](captures/paint-buried-eaves.jpg)
![the HUD run, before: crashed](captures/paint-hud-before.jpg)
![the HUD run, after](captures/paint-hud.jpg)
![crags on the Mobile tier](captures/paint-crags-mobile.jpg)

Before: `dress-*.jpg` in the entry above.

**Perf** (`capture perf --size 2560x1440`, twice each, this PC): desktop before p50 3.47 / 3.26 ms, p99 6.59 /
6.85, GPU 3.24 / 2.96; after p50 3.34 / 3.44, p99 6.67 / 6.81, GPU 3.01 / 3.14. `-ski-mobile` before p50 2.57 /
2.57, p99 5.05 / 5.04, GPU 2.23 / 2.22; after p50 2.57 / 2.70, p99 5.00 / 4.97, GPU 2.23 / 2.47. The same within
noise. World build unchanged (5.6–5.7 s, resort 0.8 s). Heap growth 373–428 KB/s, at most one collection either way.

**Tested.** `check fast` 178 passed (new: `ThePadsPaintLiesFlatOnTheSnow`, `SnowFencesAreSkiedThrough` including the
HUD shot's crash spot; the crag tests hold for the new shapes: on rock, off everything, closed outward meshes, towers
over 5 m, solid as rock). Warm EditMode 234 passed (every shader for Metal, `Rock`, `Painted` and `Canopy`
included). `lint`, `build`, `verify startup`, the captures above (looked at, on the desktop and the Mobile tier) and
the perf runs pass; the `hud` capture runs without a crash.

**Not tested.** Nothing on the Mac or an iPhone (Metal compiled only by the editor's macOS compiler). Riding into
the new crags and through the snow fences by hand. Night: the painted grade reads the main light, so painted
structures are a little cooler and darker at night (only glanced at, not captured).

**Needs you.**
- Snow fences are now skied through (soft). If you'd rather they stay solid, they need a placement rule that keeps
  them off any slope a skier can come down; the obvious one left none.
- The crag look: three values, joints and snow dabs. The knobs are in `Rock.shader` (the per-type `litC` / `shadeC`,
  the dab thresholds) and `Crags.Shape` (tower width and spire heights). Bigger or more crags?
- The map grade is deliberately light (`Painted.shader`: the 0.74 saturation, the shade tint). Stronger, toward the
  maps' wood browns, means changing the web palette itself (pigment.mjs ports), which the parity tests pin.
- The pond boulders near some stations (web `Tarns.Boulders`) are still the web's grey-and-white blocks, not repainted.

## Playtest feedback 2 — slower, wider, softer (2026-12-21)

Lasse's second play on the Mac build: seven notes. Every one is a deliberate departure from the web game. The faithful
port is still there and still pinned by the parity goldens; the departures sit on top of it.

- **Rider:** `RideTuning` (`Sim/Ride/RideTuning.cs`). `RideTuning.Web` changes nothing, and the parity traces,
  `RideTests` and `Strips` ride it. `SkiSession` rides `RideTuning.Owner()`.
- **Camera:** `CameraSettings.Web()`.
- **Kickers:** `Ramps.Geometry(..., groomedRunIn: false)`.

`PlaytestTwoTests` (fast lane) checks each departure against the web version it replaces.

1. **The skier 15% smaller, a wider view.** I did this with the camera alone, not by scaling the drawn skier. The
   skier's size is the simulation's: the PhysX ragdoll's masses and joints, the trench and pile widths, the spray, the
   shadow and the rope-ducking height all assume it. A drawn-only scale would pull those apart, and a real scale would
   change the physics.
   - On-screen size goes as 1 / (distance · tan(fov/2)). The defaults are now: lens 32° → 48°, tilt 55.7° → 52°,
     distance 11 → 8.33 units. `CameraSettings.DistanceFor` works the distance out so that the skier is exactly 0.85
     of the web size.
   - The skier also sits a little above the middle of the picture (`High` 0 → 0.3), so more of the way ahead (the
     bottom of the picture, the camera being down the hill) is in view. `ChaseCam.GroundSpan` measures the stretch of
     hill in the picture: on a 20° slope, 2.85 → 3.81 units ahead of the skier and 3.30 → 3.28 behind; 1/0.85 as wide
     across at the skier. The stream radius goes 11.8 → 14.6 units at 16:9, past both.
     Seen in a 1080p capture (seed 178, mid-run): the skier is small but readable and far more of the hill shows.
   - The saved sliders moved to `ski-camera-v2`, so an install that saved the old camera gets the new defaults.
     "Reset camera" now resets the distance too.
2. **30% slower, same lines.** Speeds scale by p = 0.7. The accelerations that make them scale by p²: gravity, the
   grip, slide and brake caps, the carve's drive and the skate push. Glide friction already goes with gravity, and
   quadratic air drag gives the same lines at any pace. So terminal speeds are 0.7 of the web's, and a held carve
   draws the same radius (within 12%).
   - Edge timings, swing and spin rates are left alone, so the controls answer as fast as before.
   - Crash, chatter, skim and planing speeds scale by p. The grip time constant scales by 1/p.
   - In the air, gravity scales by p^1.5 rather than p². Off the test kicker that gives 15.0 → 10.4 m/s at takeoff,
     1.93 → 2.35 s of air, and a clean landing. With p² the air would be slow motion; with no scaling the landings
     would be short and flat.
   - Cruise at 22°: 18.3 → 12.7 m/s. In a tuck: 25.1 → 17.4 m/s.
   - The feel panel still edits the web's numbers. The rider rides them paced, copied into a kept `Feel`, so nothing
     is allocated.
3. **The race ski's hook.** Once a carve takes the skis round past about 50° off the fall line, up to 55% of the
   carve's turn is held back, ramping in up to 95° (`SkiRide.Hook`). The race ski also comes off its edge 1.7 times
   faster when the turn is let go (`SkiRide.Release`).
   - Turning toward the fall line is not touched, so the time to dive in from a traverse is identical.
   - A turn held 0.9 s from the fall line at 9 m/s on 20° reaches at most 119° off it on the web, 103° paced without
     the damping, and 88° now.
4. **Kickers packed into the snow.**
   - `Ramp.shader` no longer paints the face art. It shades the deck the way the ground shades a groomed run: the same
     sky and sun ramp, terrain and contact shadows worked out at the deck's own height (`staticShade`), the same
     corduroy and fleck. Only the kicker's shape tells it from the snow round it. The deck geometry already blends
     into the terrain height at its edges and foot.
   - Where the in-run lies on a groomed run, its packed lane is not drawn, so the run's own corduroy leads up to the
     lip (`Ramps.Grid.Groomed` reads the groom pack, for the core and the tiles). On seed 178, 3523 in-run vertices go.
   - Removing the art also drops the "Red Bull" lettering from the picture. The `RampPaint` texture is still in the
     repo, unused.
5. **Open water takes a fallen skier.**
   - Frozen and unfrozen come from `Ponds.At`: frozen lakes, the hole in a half-frozen one, and the open centre
     (shore distance under 0.86) of an open one.
   - Over open water the ragdoll's ground patch now has its bottom `Ragdoll.LakeDepth` (1.6 m) under the surface.
   - `Ragdoll.InWater` holds up 85% of each part's weight once it is under and damps its motion. A body goes in and
     sinks at about 0.3 m/s, and the transparent water sheet draws over it.
   - Dents and spray stop on open water. Frozen lakes and the ice round an open one are unchanged.
6. **Fine litter.** About 12,800 seeded pieces over the core of seed 178 (3,618 twigs, 3,193 sprigs of brush, 6,007
   dark specks of needles and bark; `Debris.Fine`, `World.FineLitter`).
   - Each piece is a few hand-made triangles (6 to 30 vertices, twigs up to 0.5 m), drawn instanced with the debris
     (`DebrisField`, no wash, no garbage).
   - Density follows how treed the ground is (`Debris.Woods`): 0.98 pieces a cell under the trees against 0.048 in
     the open, 20 times as thick.
   - The litter is kept off runs, decks, ice, lakes and cabins, and thins out to 8% where the powder is deep (0.42 to
     0.62 m): 171 pieces where it is over 0.6 m, which is 12% of the core.
   - None of it is solid: it is never put into the groves or the solid grid. `NothingInTheFineLitterIsSolid` probes
     every piece away from the trees.
   - The powder map is now baked once in `CoreTerrain` and shared with the skier's ground.
   - See "Merged and checked" below: the pieces were not being drawn at all at first, and are now also bigger.
7. **Deeper powder, smooth edges.** The powder fields are unchanged on the mountain. Deep snow (past 0.12 m) rides
   1.3 times deeper. floatMax is 0.9 of the web's, and the drag of skis in the snow is 1.1 times the web's, on top of
   the pace.
   - On 25° deep powder: sink 0.365 → 0.555 m, speed 13.1 → 7.2 m/s (0.55 of the web, against 0.7 on packed snow).
   - The trench and the plume follow the sink, so they are deeper and bigger too.
   - The jolt at the edge came from the depth arriving in one step. Going in, the underdamped sink spring was kicked;
     coming out, the sink was clamped to the new depth at once and the skier popped up by the whole sink.
   - The depth the skis feel now follows the snow over 4 m of travel (`RiderState.FeltDepth`), reset on landing.
   - Across a hard step in the snow, the largest change of sink in one frame: going in, 0.033 → 0.018 m; coming out,
     0.375 → 0.013 m.

**Feel departures, the owner's call:** all of the above.

What was checked, and what changed after the merge, is under "Merged and checked" below.

## Side slopes — a held side is a traverse, not a climb (2026-12-22)

Lasse: "sometimes when im on a side terrain I do some jagged skiing instead of smoothly skiing sideways."

A held ←/→ steers to a direction on the screen, and the screen is framed on the line from the summit. Where the hill
falls across the screen, that direction points up the snow underfoot, so the skier climbed, stalled, dropped and climbed
again. A held side is now capped at a traverse of the hill the skier is on (`SkiControls.HeldOnTheSnow`), whose fall
line is read 14 m each way (`SkiSession.HillUnder`) so bumps do not twitch it. On tilted planes the hold settles across
the hill at a steady speed, where it pointed 130–178° off the fall line before (`SideSlopeTests`). Slopes that run down
the screen, near-flat ground and the downhill side are unchanged there.

Departure from the web, deliberate: `SkiControls.HoldOnSnow = false` is the web's rule.

Not changed: the rider rides a smoothed copy of the terrain, 10–30 cm off the drawn snow in the one trace looked at.

## Merged and checked — playtest 2, side slopes and the Kirkwood work together (2026-12-22)

- **Instanced meshes were missing from the built player.** `m_InstancingStripping` was "strip unused", and the painted
  material is only made at run time, so its instanced variant was stripped: no lift chairs, no sticks or logs, and none
  of the new litter. It is "keep all" now, and they are drawn.
- **Litter bigger.** Pieces are now 1.2-2.4 times their base size (0.7-1.3 before), and twigs, blades and flakes are
  about half as thick again.
- **A body goes into the lake** in the player: 1.43 m under the surface at the end of the shot. `-ski-lake` is a new
  mid-run capture flag that skis off the shore into the nearest open water.
- **Frame time**, held still at the same spots at 1440p on both builds (another copy of the game was open, so the
  numbers are high but comparable), before the instancing fix: Summit 16.8 -> 17.4 ms, Course 12.8 -> 15.2 ms, Powder
  9.7 -> 10.3 ms. The cost is the wider view: with the web's camera the merged build matches the old one.
  The final perf run, with chairs and litter drawn, is 17.3 ms p50 and 24.1 ms p99; its GPU time reads 46 ms p50, which
  has not been explained.
- `capture perf` now pins its skier against the avalanche fence under the summit, so it times one heavy view. It needs a
  route that gets down the hill.

Verified: `check fast` 197/197; all 253 EditMode-lane cases before the last fixes, and the 56 engine ones again after
them; `build`, `verify startup`, lint. The captures below were looked at (the kicker and powder ones predate the
instancing fix).

![litter in the woods](captures/playtest2-woods-litter.png)
![a kicker on the groomed run](captures/playtest2-kicker.png)
![gone into the lake](captures/playtest2-lake.png)
![deep powder](captures/playtest2-powder.png)

**Next:** the owner to judge the pace, camera, race ski and powder in play; `Resources/RampPaint` is unused.
`LookTests.SprayStepsWithoutGarbage` has failed once in a full run on two occasions and passed on every rerun.

## App Store prep — house skis, icon, loading screen, listing, `release ios` (2026-12-22)

Lasse's ask: everything for the App Store that can be done before the developer account exists. His own list, in order, is
`docs/app-store.md`.

- **Real brands removed** (App Review guideline 5.2). The skis were painted and named as Atomic, HEAD and Nordica models;
  they are now the Yardsale Gatecrasher (race), Lost Pole 94 (all-mountain) and Snorkel 110 (powder), in the same
  colours. `RampPaint.png` (Red Bull's logo) and `poses.json` (video sources and athletes' names) were unused but
  shipped; both are gone, and so is `ramp_paint.py`. A look departure from the web version, on purpose.
- **Icon** (`tools/assets/app_icon.py`), **loading screen** (`LoadingScreen`), "Yardsale" under the icon on iOS.
- **Phone text**: the first-run tips, the help line and the wipeout and finish buttons name the on-screen controls, not
  keys or gestures. MENU has a Privacy button (guideline 5.1.1).
- **Settings**: iPhone only (iPad untried), build number 1, hardware statistics off, encryption answered in Info.plist.
- **`tools/dev release ios`**: `--check` lists what is missing; without it, export, archive and sign; `--upload` sends it.
- **Store**: `docs/store/` has the listing text, privacy policy and five screenshots at two iPhone sizes.

**Tested.** On the Mac for the first time: the iOS export, and the ARM64 compile and link of all the game's native code
(IL2CPP and Burst, `UnityFramework` target, Xcode 15.4, unsigned; compiled just before main's
last merge, exported again after it). `check fast` 197 passed, EditMode 253 passed, `lint`, `build`, `verify startup`,
and the captures (loading screen, menu, tips, store set) looked at.

**Not tested.** The whole app target (Xcode 15.4 here has no iOS platform), signing, archive and upload (they need the account
and Xcode 26 or later), and anything on an iPhone.

**Needs you.** `docs/app-store.md`, from the top. Also seen in the captures: a signpost can cover the race clock on the
phone layout.

## Phone upright — no visible controls, side gestures, a menu at the top left (2026-12-22, Windows)

Branch `claude/portrait-hidden-controls`. The owner's feedback on the phone layout: "this will be played vertically,
it won't have controls. it should mostly just be hidden controls on the side, intuitive ones. we should have a little
menu in the top left to have these options. I should be able to change my skis". Departures from the web game on
purpose (the web is landscape), recorded with the captures below.

- **Portrait only.** iOS player settings: default orientation Portrait, autorotate to portrait only (no upside down,
  no landscape). `MobileTier.Apply` holds the same on a handheld. The simulated phone's insets are an iPhone 15 Pro's
  upright (59 pt top for the Dynamic Island, 34 pt bottom), landscape ones when the window is wide.
- **No visible controls.** The on-screen ◀ ▶ JUMP TUCK SLIDE and the top row are gone (`TouchPad*` became
  `PhoneMenu*`). Skiing is the web's thumb gestures anywhere on the screen (`ShellTouch`), now ported whole as the main
  input: hold a side to turn, drag that thumb down to slide (analogue: `(dy − 14) / 70` CSS px, as view.js), push up to
  tuck / hike, both thumbs held to crouch and let go to pop, both swept down when slow to pole (once per sweep), and
  the flick jump with the web's **power** (`.55 + rise / 160`) and **side** (one thumb: a one-leg push that starts a
  spin; two within 70 ms: straight up; tucked until the landing). These were the "not yet the web's" parts of
  `ShellTouch`; they matter now that gestures are the only input. `HeldKeys` gained touch-only fields (`Slide`, `Flip`,
  `Sweep`, `JumpPower`, `JumpSide`, zero from the keys) and `SkiControls.Read` reads them as view.js does (about 15
  lines; the keyboard path is unchanged). A simulated phone uses the phone's density for the CSS-pixel thresholds.
- **The menu.** A 9 mm icon at the top left of the safe area (it takes a finger 2.5 mm outside its box). It opens a
  panel: RUN (RETRY to the first gate, LIFT to the summit, SETTINGS = the page chrome: Mountain, Time, Feel, camera
  sliders, laid one dial a line and clear of the Dynamic Island and home bar, Done puts them away), DROP AT (every view
  as a chip, Pipe included) and SKIS (every ski by name and model, the one on inverted; tap to put it on, then its card
  shows for a moment with its name). On a screen too short for rows the skis become chips. While open every finger
  that comes down is the menu's (a tap outside closes it), so menu touches never steer; a thumb already skiing keeps
  skiing. **Pause choice: the game pauses while the menu or the settings are open** (the skier, ragdoll and race clock
  wait; the camera still follows the sliders). `ISkiDrops` became `ISkiMenu` (drop, ski, open); `SkiCommand.NextSki` is gone.
- **First-run card.** The phone shows its own how-to (the web's lines plus "Hold both thumbs, let go to pop" and "Menu,
  top left: views, skis, retry") on the first run only (`ski-howto.json`), fading at the first thumb, the menu, or 12 s.
- **HUD upright.** The HUD line and race clock sit in a column right of the menu icon; signposts stay below them and
  hide while the menu, the how-to or the ski card is up; cards, hike hint, notes and the trick moved for a tall screen;
  the keyboard help line and the views row are hidden in the phone's settings. The race clock's hint says
  `MENU › RETRY · restart the course` on the phone. Wipeout/finish buttons drop their key names on the phone.
- **Camera upright** (`ChaseCam`, `Portrait`). On a screen taller than wide the lens spans the width (vertical field
  of view `2·atan(tan(lens/2)/aspect)`: 32° → 63.7° on an iPhone 15 Pro), so the skier is as big as on a phone on its
  side and the extra height is slope; the skier is lifted 0.3 of the half height (less on an SE) so more of the slope
  coming toward the camera shows. The tile radius keeps the web's rule (`0.87·distance·reach` on a narrow screen),
  which covers what an upright camera sees; no holes in the captures. The phone's default distance is now the web's
  `SKI_DISTANCE` for phones, 5.5 (desktop 11). Wide screens: unchanged (a test pins it).

`tools/dev capture phone --size 997x2160 --args="-ski-phone -ski-frames 150 …"` (an iPhone 15 Pro's shape: Windows
clamps a 1179x2556 window to the 2160-pixel screen, so the same aspect a little smaller; density from the 6.1-inch
diagonal, 390 dpi) and an SE (`750x1334`, 326 dpi, no insets). Captures at `-ski-cam-dist 2.5` except the last.

![skiing, race clock running](captures/portrait-skiing.jpg)
![menu open](captures/portrait-menu.jpg)
![a ski picked: powder](captures/portrait-ski-picked.jpg)
![settings](captures/portrait-settings.jpg)
![first-run card](captures/portrait-howto.jpg)
![iPhone SE](captures/portrait-se.jpg)
![iPhone SE, menu](captures/portrait-se-menu.jpg)
![the phone's default distance, 5.5](captures/portrait-phone-distance.jpg)

**Tested.** `check fast` 178 passed (new `PhoneMenuTests`: every item inside the upright safe area of five iPhones,
apart and at least 6.9 mm; the icon toggles, closed the menu takes no other finger; open every finger is the menu's and
a pick is taken once and closes it; hidden takes nothing; no garbage; the portrait camera; `ShellTests`: the analogue
slide, flick power and side, the two-thumb flick, the sweep, a slow push is a tuck; the touch fields through
`SkiControls`). Warm EditMode 233 passed (`PhoneTests` with scripted Input System touches through `DeviceSkiInput`:
thumbs on the sides ski, both crouch, a half drag is half a slide; the menu's fingers hold nothing and never reach the
picture, a ski pick, RETRY/LIFT/SETTINGS each one command, a view drop, a skiing thumb kept while the menu opens and a
tap outside closes it; the iOS settings are portrait only). `lint`, `build`, `verify startup`, the captures above
(looked at; fixed after looking: race box showing through the panel, ski names overflowing, ski model clipped on the
SE, settings under the Dynamic Island and wrapping badly, signposts over the ski card and the how-to, HUD over the
small settings picture) and the desktop `hud` shot (layout unchanged).

**Not tested.** Anything on an iPhone (no iOS module here): real portrait rotation lock, real safe area, real fingers on
glass (the gesture thresholds and flick feel are the web's, untuned for a phone held upright), UI Toolkit buttons in
the settings and cards taking touches on iOS. The ski pick's effect on the rider was checked through the capture
(`-ski-pick 2` → `ski powder` logged) and the adapter test, not by an EditMode test of the whole game. Pause while
the menu is open was checked by the capture log (`paused True`), not by play.

**Needs you.**
- Play it: are the side gestures enough without any drawn hint after the first run? Pause on menu: keep, or keep
  skiing under the menu?
- The GS drop now runs into a crag within about 3 s of scripted linked turns ("Skied onto rock"; also on its side,
  so not from this change: the crags were rebuilt after the last phone captures). The captures here stop before it.
- Default phone distance 5.5 (the web's) makes the skier small upright; closer?

## Merged — the upright phone and the clear courses with playtest 2 and the App Store work (2026-12-22, Mac)

`claude/portrait-hidden-controls` and `claude/ramps-cornices-jumps` are in `main`. The iPhone is upright with no visible
controls; the sideways button layout is gone. Crags keep off the race courses and the drops' first seconds.

- **Camera.** The phone keeps the web's ratio (half the desktop's distance) under playtest 2's wider lens: 4.2.
  *Reset camera* goes back to it (`SkiPrefs.DefaultCamera`).
- **Fixed: RETRY at the bottom.** A finished run waits a few seconds for the lift; a course restarted in that time was
  carried off to the summit mid-run. `SkiSession.Spawn` now starts a new run. `DropTests` found it and has a test of its own.
- **Store.** Upright screenshots and new App Review notes. The pictures are 840x1826 Mac captures enlarged to the store's
  sizes (this screen is no taller); retake them on a real iPhone.

**Tested.** `check fast` 204, all EditMode tests, `build`, `verify startup`, and the iPhone 18 Pro Max Simulator: loads
upright, holding a side, tap to stand up, the menu, a drop into the pipe, SETTINGS and Done.

**Needs you.** The Course drop skied straight (or in the captures' turns) meets the mountain's own rock within about
5 s on seed 178. It is the web's terrain, not a crag, so it was left. Thumb feel and speed on a real iPhone.

## Playtest 3 — resort signs, painted rock, new trees, quicker turns (2026-12-24, Mac)

The first run on a real iPhone. All of this is the owner's call (quoted); the web's values stay in the code.

- **A shell of its own** (the phone only; the desktop keeps the web's). Real trail maps paint the mountain and print the
  signs, so the menus are signs over a painted map of this mountain: flat colour, a thin line inside the edge, plain
  capitals, set down the middle. Three sign styles after the maps the owner named, each with its own faces, colours and map
  (`MenuTheme`): **Carson** (after Kirkwood: Futura, teal, orange), **Sierra** (after Palisades Tahoe: condensed capitals,
  navy, burgundy), **Wasatch** (after Park City: wide light capitals, navy, brick). The faces are the iPhone's own; none
  is shipped. `Paintwork` prints any element in the style that is on; `Yardsale.uss` lays out; `MenuFlow` says which
  screen is up. A new screen needs only the last two.
- **Screens, cut to what they are for.** Title (Drop in), pause, trail map (thirteen numbered drops, easiest first), skis,
  settings (camera, light, signs), how to ski, feel. Gone from the phone: mountain size, the camera sliders, the ski
  statistics, the snow's name and the progress line. While skiing: speed and metres to go, and pause.
- **Rock** ("they're like these repeating textures"). Crags are blocks cut from flat planes (`Crags.Cuts`), and they, the
  bare ground and the blue ice are painted with one brush (`RockPaint.hlsl`): wide strokes, shorter ones in the gaps,
  dabs, flecks, wandering cracks, each stroke its own colour and lit by its own facing. Nothing tiles. The strokes cost
  about 2.6 ms of a 12.7 ms GPU frame on this Mac (`-ski-rock-plain` leaves them out).
- **Snow in the air** ("too hard to see, it should trail a bit more behind"): `SkierSpray.Trail`. A plume off the tails at
  any speed, left behind instead of carried along, with a clear blue shade. 0 is the web's, and the goldens hold it there.
- **A phone newer than the engine knows** reports 326 pixels an inch, which drew the shell small and made flicks short.
  `HudScale.Dpi` never lets a phone be bigger than 6.9 inches.
- **Trees** painted with the cabins' brush, in three styles (`PaintedTrees`; `-ski-trees 0|1|2`, 3 the web's). Boughs is on.
- **Not sluggish**: `RideTuning` Quick 1.6 and TurnRadius 0.75, and touch answers sooner. **Not zoomed out**: the skier is
  drawn 2.5 times as big as on the web's phone (Close 3.4, Far 1.7). **The diagonal lines** were the web's per-pixel
  fleck, sharpened by the phone's upscaling: off on a phone (`_FleckOff`).

![the screens](captures/playtest3-screens.jpg)
![the three sign styles](captures/playtest3-signs.jpg)
![rock](captures/playtest3-rocks.jpg)

Pictures are painted by `tools/assets/{logos,trail_map,rock_strokes}.py`; `capture screens` takes every screen in every
style in one run.

**Tested.** `check fast` 219, all EditMode tests, `build`, `verify startup`, every screen looked at in a 6.1-inch and an
SE's shape, and an iPhone 18 Pro Max Simulator: the title, settings, a drop from the trail map, a turn. It opens on the iPhone.

**Needs you.** Which sign style and which trees. Whether the turns are quick enough. Speed and heat with the painted rock
on the iPhone. The store screenshots show the old HUD.

## Playtest 4 — smaller signs, the height line, a beacon button (2026-12-24, Mac)

- **Smaller signs**, set low on the screen, so the summit and most of the painting stay in sight over every sheet (and the
  skier over the pause sheet). Nothing tapped is under 32 units (6 mm) tall.
- **The height line is back** ("I loved the height level thing on the left"): the mountain from summit to base down the
  left edge (`PhoneHud.Run`), the skier and the metres to go on it, and the beacon as a flag. The speed sign is speed alone.
- **A beacon on the phone.** The flag at the top right leaves one where the skier is (again moves it); under it, once there
  is one, the arrow goes back to it. After a fall the second button goes to it too. Pause removes it.
- Notes, tricks, the hike hint and the signposts sit under the skier, never on them; signposts step aside for a note.

![the screens](captures/playtest4-screens.jpg)
![skiing, with a beacon and without](captures/playtest4-hud.jpg)

**Tested.** `check fast` 220, all EditMode tests, `build`, `verify startup`, every screen in two phone shapes.

## Playtest 5 — the web's swing and speed, bigger jumps, one smooth mountain (2026-12-24, Mac)

- **The web's feel.** "I want the swinginess and speed that I have on my tools page": pace, turn-in, turn radius and race
  hook are the web's again (`RideTuning.Owner`), which takes back playtest 2's slower, wider turns and playtest 3's quicker
  ones. Packed snow is within 2.5 % of the web's speed and 3° of its turns; deep powder still floats a little more.
- **Bigger jumps.** `PopGain` 1.4, and a phone flick counts for more (`ShellTouch.PhoneFlickBase`): a one-thumb flick rises
  1.4 m (was .4), two thumbs 2.2 m (was .6). `SpinRoom` 1.25 keeps the longer air from starting a 360 it cannot finish.
- **The superpipe belongs to the slope.** Its banks run up to 30 m out, each as far as kickers, trees, water and lamps
  allow, to a rounded edge, on the gentlest site that is clear (it moved a little). Its snow is painted by the ground's own
  shader, and the groomed lines fade out over the banks. No litter lies on it.
- **No more hard patches in the snow.** They were the floodlights' pools: coarse sheets just over the snow, which its bumps
  cut through. The light now lies on the snow's own triangles (`NightLights.Drape`).
- **Signposts** sit in the bottom corners. **The height line** is straight. The race clock shows only by the first gate and
  while a run is timed.
- **A yardsale** shows no card: "Tap to stand up", and a tap does. There is no way to the summit from there.
- **Skis** swap under the flag: the ski button opens a tray of the three pairs; steering or a crash shuts it.
- **Quieter signs, coloured by what they are about** ("a bit too busy, make them have a lower opacity, and they should vary
  in colors based on their content"). No lines inside the edges; sheets at 70 % and signs at 88 % (in linear light), so the
  mountain shows through. `MenuTheme.Topic` gives each subject its colour: trails green, skis purple, settings slate, the
  beacon rust, races wine, kickers brown, snow and lakes blue, dangers road-sign yellow. A trail's number is printed on its
  difficulty mark, on the map and in the list. `MenuTests` holds every sign's words to 4.5:1 over sunlit snow.
- **The title is the real mountain**, seen from the superpipe's side at midday: every ridge, cliff, lake, hut, lift, run and
  tree where it is. The trail map has its own view, high in front, from which all its starts show. Both are painted by
  `tools/assets/trail_map.py`, stroke by stroke, from a capture of the game; the commands are at the top of that file. If the
  mountain changes, paint them again.

![the title and the trail map](captures/playtest5-screens.jpg)
![skiing, the ski tray, after a crash](captures/playtest5-hud.jpg)
![the superpipe in the slope](captures/playtest5-pipe.jpg)

**Tested.** `check fast` 231, all EditMode tests, `build`, `verify startup`, every screen in two phone shapes, the superpipe from six places. Not yet judged on the phone: smoothness and heat at dusk, when the floodlights light the snow itself.

## Playtest 6 — solid menus, faint signs while skiing, icons (2026-12-24, Mac)

- **Solid menus, see-through signs.** "I like the solid menus when im not playing the game. I just need the in game menus to
  have a low opacity." Every menu (pause too) is solid again, in its topic's colour. What is up while skiing is 42 % (signs)
  and 58 % (the ski tray, cards), in linear light. Its words are white with an ink edge (`Paintwork.Loud`), so they read on
  sunlit snow, rock and night alike.
- **Icons.** 26 of them, drawn as SVG by `tools/assets/icons.py` into `art/icons`, and as the pictures the game shows into
  `Resources/UI/Icons`. On the buttons, the menus' ways, every signpost, the how-to, the race clock and the crash. **The
  beacon is an avalanche transceiver**; the skis are a crossed pair; slowing down is a slice of pizza.
- Still to plan with the owner: a much larger choice of skis.

![the icons](captures/icons.png)
![the menus](captures/playtest6-menus.jpg)
![skiing, the ski tray, after a crash, at night](captures/playtest6-riding.jpg)

**Tested.** `check fast` 232, all EditMode tests, `build`, `verify startup`, every screen in two phone shapes and three sign
styles, and at night; the beacon, the ski tray and the way back tapped in the simulator.

## Playtest 7 — the superpipe down the mountain, a centred title, a smaller skiing screen (2026-12-24, Mac)

- **The superpipe runs straight down the slope, dug into it.** "I find it strange that the halfpipe is cut across the
  mountain instead of insulated and built into the core thing." It used to keep a built pipe's 18°, so on a 30–50° core it had
  to lie across the fall line, half of it standing out of the snow. Now its decks lie along the slope (a smoothed line of
  the snow itself) and the pipe is dug out between them, rolling in at the top and out at the bottom: 35° on seed 178, 7° off
  straight downhill, its floor at least 6 m under the snow beside it. A launch off a wall is measured from the pipe's own
  slope. The old rules for a site (pitch, least snow moved) are gone; finding one takes less time than it did.
- **The title's mountain is centred**, painted looking straight up the pipe, the summit over it. The trail map is repainted.
- **Everything on the skiing screen is about a fifth smaller**; what is tapped keeps its full 42 units.

![the title](captures/playtest7-title.jpg)
![the pipe](captures/playtest7-pipe.jpg)
![the skiing screen, before and after](captures/playtest7-riding.jpg)

**Tested.** `check fast` 232, all EditMode tests, `build`, `verify startup`, the pipe from every side, every screen in two phone
shapes and three sign styles.

## Playtest 8 — a jump that is seen and felt (2026-12-24, Mac)

"I cant tell when im charging and bending my leg, and I dont "feel" the energy coming out at this angle." Traced from thumb to
landing: the charge was full after .32 s and shown by nothing but a crouch seen from above; the launch threw no snow; and the
camera followed the skier's height, so a jump hardly moved on the screen.

- **The charge shows.** Both thumbs held: a ring on the snow fills (.58 s) and turns gold when it is full, the skier sinks
  deeper as it does with the arms drawn back, the camera leans in, and the phone ticks. Let go, or flick, to launch.
- **It is worth the wait.** On a 25° slope at 12 m/s a tap jumps .8 m and a full charge 4 m (it was 2.2). A flick out of a
  crouch keeps the charge. The thumb that lifts last no longer throws a spin into the jump.
- **The launch and the landing hit.** A ring and a burst of snow, the arms flung out, a knock of the camera, a thump in the
  hand by how hard it was. In the air the camera stays down and closes in, and a mark on the snow straight below shows the height.
- All of it is `RideTuning.Owner()` (`ChargeTime`, `ChargeGain`) and the game's own views; `RideTuning.Web` rides as before.
  The taps are UIKit's (`Plugins/iOS/JumpHaptics.mm`). There is still no sound in the game.

![charging, full, launch, rising, the top, landing](captures/playtest8-jump.jpg)

**Tested.** `check fast` 238, all EditMode tests, `build`, `verify startup`, the jump captured on the piste and in the trees, and a
two-thumb charge held and let go in the simulator. Not yet judged on the phone: the taps in the hand.

## Playtest 9 — haptics for the whole ride, a wider title mountain in light and shade (2026-12-24, Mac)

- **The ride is felt.** `RideTaps` (engine-free, tested) says what the hand gets: a soft push as each turn's edge bites, a rasp
  for as long as a skid lasts, a rattle on rock, the charge, the launch, the landing by how hard it was, a branch, a gate, a
  pole plant, and a crash that thumps and tumbles (longer for a yardsale). Gliding straight is quiet. Every button clicks.
  Settings has **Vibration: Off, Light, Full**. Sound is left for later: the owner wants the feel right first.
- **The title's mountain** is 35 % broader than life, as painted trail maps are, and lit from the left: a face in the sun
  against a deep sky, ribs and gullies in blue shade. The game's sun is behind the eye in that view and showed no form, so
  `trailmap` writes `relief.bin` (the mountain's shape) and `trail_map.py` lights it. The trail map itself is as it was.

![the title in the three styles, and the settings](captures/playtest9-title.jpg)

**Tested.** `check fast` 245, all EditMode tests, `build`, `verify startup`, every screen in two phone shapes. How the taps feel
can only be judged on the phone.

## Playtest 10 — a natural summit on the title (2026-12-24, Mac)

- The mountain ends in a smooth spike (60° for its last 27 m, on 37° slopes), which on the title looked like anything but a
  mountain top. The painter now re-makes the summit from ridge lines (`CREST`, `RIBS` in `trail_map.py`): a rocky main peak,
  a lower horn to its right, a shoulder to its left, sharp ribs running down, snow in the gullies, no trees on the cliffs.
  The runs and the lift that start up there are moved to lie on it.
- **Only the painting.** The snow that is skied, and the trail map (seen from above, where the spike hardly shows), are as
  they were. Re-shaping the real summit would change the first seconds of every run from the top: the owner's call.

![the title in the three styles](captures/playtest10-title.jpg)

**Tested.** `check fast` 245, all EditMode tests, `build`, `verify startup`, every screen in two phone shapes.

## Playtest 11 — a real summit, quicker turns, 90% speed, crashes with physics, a sponsored park (2026-12-25, Mac)

- **The summit is a ridge** (`SummitRidge`): the web's smooth cone is off the ground that is skied, not only the painting.
  Two rocky horns, a snowy notch between them where the run starts, ribs running down, and an open gully that leads out
  onto the old slopes 48 m down. Lift stations, cabins, fences and trees keep their ground. `Ground.shader` no longer paints
  the ground within 36 m of the top white whatever is there.
- **Turns answer the thumb** (`RideTuning.Bite`): the steering, the edge and the swing are up to five times as quick in the
  first moment of a new turn, and the web's after it. From a press to 5 degrees round, all-mountain skis on a groomed run at
  16 m/s: 233 ms to 100 from straight, 517 to 150 from the other turn. The body leans in sooner too.
- **90% speed** (`Pace` .9). The quicker edge won the speed back in linked turns, so a carve pushes less (`DriveGain` .75):
  straight, tucked and linked turns are all at 88 to 91% on every ski. Jumps are as high as before.
- **The shadow stays at the skis.** The sun stands 39 degrees up and much of this mountain is steeper, so on slopes facing
  away the shadow landed far off or never. The light for the skier's shadow now never falls flatter than 34 degrees to the
  snow, starts at the soles as drawn, and is not hidden by the snow's bumps. It leaves the skis only in the air.
- **Crashes** (`Ragdoll`): nothing bounces back off things any more. Something lower than the chest (a fence, a rail) stops
  the skis and the body goes over it head first: at 15 m/s, 6.5 m past the fence in a second, over in a full flip. Something
  tall stops all of it. Each binding lets go by itself at a real binding's twist and pull; poles and hat go when they would.
- **Standing up off rock** puts the skier on the nearest snow with a clear way down. It used to be possible to stand up on a
  rock face and crash again, over and over.
- **Bigger park features**: kickers 1.3 times the size every way (the same angle at the lip), boxes half as big again, a
  taller arch. **RAD GOAT** ("gives you whiplash"; now Brown Bear, see below), a made-up energy drink drawn by `tools/assets/sponsor.py`, has its emblem
  on every take-off and box, flags at every lip, cans by the parks, and the arch and superpipe banners (it replaces FIZZBOLT).
- New capture: `crash` (`-ski-into fence,tree,edge`), a strip of pictures of each crash.

![the summit, the park and a fence crash](captures/playtest11.jpg)

**Tested.** `check fast` 258, all EditMode tests, `build`, `verify startup`. Not yet skied by the owner: how quick the turns
feel, and whether the bigger kickers throw too far.

## Tree options — eight ways to make a tree, three breeds of each (2026-12-25, Mac)

The owner asked for trees nearer to [TreeGen](https://github.com/SamG-Coder/treegen-native)'s, "a mixture of being more solid
and more fluffy and painted", as options to pick from and combine.

- `TreeKit` has the pieces: solids (lumps, skirts, knife slabs, limbs) and brushed cards (needles, dabs, washes, dry brush),
  cut out and lit by `TreePaint.hlsl`. From TreeGen come two ideas, no code: foliage as sprays, dark at the socket and light
  at the tip, and a cluster lit as one round cushion. `TreeOptions` has the 24 recipes, each in all five forms.
- `-ski-trees N` plants one: N = 10 + 3 x (option - 1) + breed (A 0, B 1, C 2), so 4C is 21. The `treeoptions` capture
  photographs all of them in one stand (`-ski-only 10,21` for some).
- Cost on this Mac at a phone's size, mean and 95th percentile GPU ms: Boughs 10.3 / 16.1, 2B 10.6 / 19.2, 5A 9.7 / 15.9.
  Not measured on the phone.

![options 1 to 4](captures/tree-options-1.jpg)
![options 5 to 8](captures/tree-options-2.jpg)
![all 24 from skiing distance](captures/tree-options-far.jpg)

**Picked** (2026-12-25): the owner first asked for 3B's shape with 5A's snow (`Laden`, 40), then liked option 7 best, with a
little more snow. The forest is now 7C, the dry brush, laden on every other ledge of boughs (`TreeOptions.Picked`), and there
is no setting for it. Option 7 was reworked after the boards above: pointed tops, watercolour in uneven, bleeding pools, ink
blue-black that thins to grey. The others are still there by `-ski-trees N` (Boughs is 0).

![the forest, before and after the extra snow](captures/tree-picked.jpg)

## Playtest 12 — the lower mountain has places all the way down (2026-12-25, Mac)

The web's resort ends 400 m from the summit and the run is 1300 m; below it there was one long slope with small bumps.

- **`Country`** (`Sim/World/Country.cs`, beyond the web game) plans 236 places and six chairlifts over the rest, from the
  seed: rock peaks and spines made as the summit is, cliff bands, lakes, villages, canyons, jump lines, moguls, powder,
  boulder fields, old forest and larch groves. Each kind is spread round and down the mountain; none overlap. Straight down
  from the resort, whichever way, there are at least six; the longest empty stretch is 73 m in the middle case, 193 m at worst.
- **One ground.** `Country.Shape` is read by the tiles, the skier and the lights; the skier's is taken on the tiles' own
  triangles. The web's ground and its goldens are untouched. A place has its own snow and its own rock.
- **What stands there** (huts, masts, lakes, kickers, crags, collisions) is built by `Countryside` on a worker as the skier
  comes near, and let go behind. Planning runs beside the resort's, so loading takes no longer.
- **Tested** (`CountryTests`): a snow way through every place, no garbage, and a ride into each without looking: 25 falls
  in 236, all but a few of them into lakes, off cliffs or into canyon walls.
- **Signs, icons and starts**: four new icons, signposts name the places, six new starts in the trail list.
- **The paintings** are repainted from the whole visible side, with the crags, huts, lanes, lakes and lifts lower down.

![the title and six of the new places](captures/playtest12-country.jpg)
- New captures: `places` (one of each kind from the air, `-ski-nth`, `-ski-wide`) and `tour` (each skied into).

## Playtest 13 — a whole mountain: ridges, villages, and a valley floor where the run ends (2026-12-25, Mac)

The owner's words: ridges and sub-peaks that run into each other, not a pyramid; no "nipple", no square in the middle;
irregular forests with golden aspens; "wayyyyy more content"; a flat base with villages, car parks and a road out; a lift at every base.

- **The land** (`Sim/Mountain/Massif.cs`, `Winter(seed, ridges: true)`) takes the place of the web's cone at the root of the
  generator: a long summit crest, six more mountains joined to it by passes, spurs and ribs every way, down to a flat floor
  800 m under the summit. The web's mountain is still there without `ridges`, and its goldens are untouched. `WinterB` is
  the same land for Burst. The core is baked: `python3 tools/world-relief.py --core` writes `StreamingAssets/ski/range.bin`
  after any change to it (`MassifTests.TheBakedCoreIsTheGeneratorsOwn` says when it was forgotten).
- **The summit** is a crest of tops much of a height with the start in a saddle; `SummitCrags` breaks it back to rock.
- **The resort lays itself out** (`Country`, `Trails`): five villages on a ring road, lifts from each, and every lift
  reaches the summit by further lifts and cat tracks (`Climbs`); greens, blues and blacks down to the villages; some 800 places.
  Trails carry who marked them (`TrailMarker`): the resort marks the groomed ones; players will mark their own later.
- **Forests** (`Woods`) grow by height, sun, slope and gully, with glades, a ragged treeline and groves of golden aspen.
- **Villages** (`VillagePaint`, `Carpenter`): hotels, a square, a clock tower, terraces, car parks; the road out runs 1.3 km through
  a forest, with cars on it and on the ring road (`Traffic`, instanced, no garbage).
- **The run ends** on the valley floor.
- **Checked against the owner's goals** (`RangeGoalsTests`, fast lane): several tops from most sides, no cone at any distance,
  no edge at the resort's square, a foot that is no circle, forests not banded by distance, every village to the summit,
  a run that finishes in the valley, cars that leave by the forest road.
- Capture: `resort` (`-ski-only N`: villages, car park, road, summit, the range from two sides).

![villages, the road out, the summit and the range](captures/playtest13-range.jpg)

## Playtest 14 — the ride: pulls, presses, jumps and a racer's body (2026-12-25, Mac)

The owner's words: steep ridges bump me around; I glitch into the snow in turns; pull sideways to swing harder; jumps should be
higher and connected; in the air only a pull should turn me; the hand should feel different in the air, and feel pressure build on
an edge; the body does not look like racing; skis hidden in a carve; a spot on the ground; no carved tracks; a new icon and logo.

- **Steep ground** (`RideTuning.Legs/Span/AbsorbGain`): the body rides on a spring over the skis and the skis read a longer piece
  of snow. Straight down 24-48 degree ground: 6.9 hops a minute to 3.8, and the shake from 43.5 to about 31 m/s².
- **Out of the snow**: skis sink 0.42 m at most (`SinkMost`; this replaces playtest 5's deeper powder), the hips, knees and hands are
  lifted clear of it (a joint was up to 24 cm under), and the figure is drawn 0.6 m nearer the eye (`Toon.shader`), so the drawn
  snow's triangles no longer hide a ski on its edge.
- **Thumbs** (`ShellTouch.Sticks`, phone only): pulled out to its side a held turn tightens (81 to 141 degrees in 1.2 s). In the air a
  thumb is a stick: only pulling turns, a thumb held still does nothing, and a turn let go of squares up to land, finishing it if there is time.
- **Jumps**: a full charge clears 5.8 m (was 4), off the snow faster; a flick up to 0.18 s before the landing jumps off it.
- **Haptics** (`RideTaps`): clicks and pushes. A turn's pressure is three firm clicks, each harder, as the edge loads, and a push when it
  lets go; in the air a click each quarter turn and a knock for a whole one. A continuous hum (Core Haptics) was on the phone first:
  the owner found it a buzz, not smooth, and it is gone.
- **The body** (`Animator.RaceStance`): on snow at speed, low and forward, hips inside, the outside leg long, hands ahead, poles swept
  back; tapered limbs and gloves in `SkierView`.
- **Marks**: a clean carve leaves two blue lines and most of the plume stays down over them; other marks are lighter. No pole marks are
  drawn in the game; "pole marks" was read as the marks the skis leave.
- **No landing spot**: only the skier's own shadow is on the snow under a jump.
- **Logo and icon** (`tools/assets/logos.py`, `app_icon.py`): three pulls of a loaded brush, hand-set letters, on the title's painted sky.
- **Starts**: the way off the summit had no snow on it, so a run from the top crashed on rock in half a second, and Powder began above a
  lake. `SummitCrags.WayOff` lays snow in the start gully; `Country.Dry` moves Powder to the nearest dry fall line. The tests had only
  skied the web's mountain there: `EveryStartOnTheTrailMapSkisOff` now rides all of them on the game's own.
- **Trail map**: all eighteen starts are listed without scrolling, each with a pin.
- Tests: `PlaytestFourteenTests`, `RideTapsTests`. Capture: `pose` (the body from in front, the side and the game's view).

![carves, a hard turn, a tuck and the tracks](captures/playtest14-ride.jpg)

## Everyone's tracks — 100,000 runs in one file, and the service that makes it (2026-12-25, Mac)

**Latest.** Everybody can ski the same tracked-up mountain ([shared-tracks.md](shared-tracks.md)). Nothing is on Cloudflare yet.

- **The service** (`services/tracks`, Rust): takes runs in over HTTP, keeps 60 days of them, and once a day makes one file of the
  whole mountain, 10 MB at the most, that `wrangler` puts on Cloudflare as static files. It refuses to send anything near the end of
  the free plan. `cargo test`: 17 pass. `publish --dry-run` passes.
- **100,000 made-up runs** (400 skied by the game's rider, the rest moved and bent): a 6.08 MB file, made in 1.5 s with 71 MB of
  memory. All are counted, all have a line in it; 15,874 of the 179,400 km are drawn as real lines.
- **The game draws it** (`MountainFile`, `MountainPainter`, `SharedTracksView`; `-ski-tracks <file>`): opens in 0.3 s in the player,
  9 MB held and 19 MB for the window of tiles, painted on a thread. On this Mac at 720p, with and without: frame p50 3.92 and
  3.91 ms, p99 8.38 and 8.16 ms. Only looks: the rider does not feel them. With no file, nothing runs.
- Tests: `SharedMountainTests` (the game reads what the service wrote, damaged files, lines where they ran, no garbage), `SharedTracksTests`.

![the summit with 100,000 runs on it](captures/shared-tracks-100k.jpg)

**Then, the game's side** (`RunQueue`, `TracksMail`, `TracksLink`). Finished runs wait on disk and are sent in batches, an hour apart at the
least; the mountain is looked for once a day and put down at the start of the next run. Off: the addresses are empty, so the game still
never goes on the network.

- Tried with the real player against the service on the same Mac, 100,290 runs in it: with the service down the run waits on disk; with it up the
  run is sent and the mountain comes (1.8 s, drawn at once); the next day's comes with that run in it and is swapped in at the next drop.
- SHARE MY TRACKS in the phone's SETTINGS; it shows only when there is a service. The desktop has none yet.
- After a drop the tracks came up in patches for 3 to 4 s (worked out from the time a tile takes). Three threads (two on a phone) and more tiles a frame: 1.2 s for all of it, the
  nearest first.
- `tools/dev release ios --check` refuses addresses while the published privacy policy says that nothing is sent.
- Tests: `TracksMailTests` (outages, restarts, bad runs, a clock set wrong, damaged mountains).

![the setting](captures/share-my-tracks.jpg)

**Then, going live for the TestFlight testers.** The mountain is on Cloudflare, still without a run in it: static files only, at
`yardsale-tracks.lassenordahl.com`. The game's own addresses are still empty.

- The first DROP IN asks before anything is sent, and sharing is off until the answer is yes (App Store guideline 5.1.1).
- The service lets runs of 60 days ago go, and forgets the day's addresses, by the clock (`cargo test`: 19 pass). Runs will come in through
  Tailscale Funnel, which uses nothing of Cloudflare's.

![the question](captures/share-question.jpg)

**Then, on for real, from home** (Windows). The service runs on the owner's desktop PC from boot, and the game has its address:
`https://api.lassenordahl.com/yardsale`, a Cloudflare Tunnel, for sending and fetching both. Nothing is sent to Cloudflare's static files any more. The
privacy policy names Cloudflare alone. With the PC off, runs wait on the phones and the last mountain stays.

**Next.** An iPhone: memory, frame rate and the network there are not tried.

**Needs you.** An App Store Connect sign-in, a new TestFlight build, and new App Privacy answers there (`docs/store/listing.md`).

## Uneven trees that get out of the way, and Brown Bear (2026-12-25, Windows)

- **Trees** (`WildTrees`, `TreeOptions.Wild`, style 41): 7C's brush, inks and snow on an uneven frame. The trunk wanders, boughs come at
  odd heights and lengths, one side is fuller, and a stretch here and there is bare. Three of each form, and `Canopy.shader` leans
  and swells every tree its own way (`TreeSway`). TreeGen's irregularity was the aim; none of its code was opened or used. Near 2012
  triangles (was 2068), far 452 (was 426). The even forest is still `-ski-trees 30`.
- **See-through** (`TreeFade`): a tree the camera looks through to the skier, or that the skier stands under, fades to 16% of its
  foliage and eases back; its trunk goes with it (since playtest 15) but for the stump, to steer by. Only its nearest strokes are drawn, blended once, so it stays one clear picture.
  No garbage is made.
- **Brown Bear** ("gives you claws") replaces Rad Goat on the dye, flags, cans and both banners: two bears going for each other before a
  low sun, our own drawing (`tools/assets/sponsor.py`, which now runs on Windows too).
- Tests: `WildTreeTests`. Captures: `treefade` (run with `-ski-phone`) and `sponsor`.
- Speed on an RTX 2080 at 720p, even forest and uneven, two runs each: frame p50 2.08-2.09 and 2.09 ms, GPU p50 1.75-1.79 and 1.71-1.74 ms.
  Not measured on the iPhone: up to three times as many tree draw calls, and the fade.
- Checked, merged with main: `check fast` 322, `build`, `verify startup`, EditMode 369 of 370. `ShellEditTests.EverySignStylePrints` fails on Windows on main
  too: the sign styles ask for Futura and Avenir Next, which only a Mac has.

![the forest before and after](captures/wild-trees.jpg)
![a tree clearing off the skier](captures/tree-fade.jpg)
![the emblem, and a kicker in the park](captures/brown-bear.jpg)

## Playtest 15 — two-footed jumps, powder that gives back, races on the groomers (2026-12-25, Mac)

The owner's words: carving to the side jumps when I do not want it; I should hold both and let go, one foot after the other for spins;
lag near the end; race skis faster in a good carve with less spray; powder skis should bounce from turn to turn, and thin skis find that
hard; still spins when I hold in the air; courses on the wide groomers; the camera locks at a diagonal; ramps do not swing me up; two
bears, not goats; leaves see-through over me, and trees less symmetrical; the skier jitters; a tap on a sign takes me there; a better
beacon than a flag; and the mountain's rock like the spires.

- **Jumps** (`ShellTouch`): only from both thumbs down and let go. Together is one click and a straight jump; one after the other is two
  clicks and a push off the last foot: 0.13 s apart a full turn, 0.3 s two. The one-thumb flick is gone.
- **The air**: the skier turns as far as the thumb has been pulled and stops there; held still, nothing turns. Squared up 0.42 s before the snow, legs
  reaching, with a soft push in the hand.
- **Powder** (`RideTuning.Bounce`, `RiderState.Rhythm`): turns of an even length build a rhythm that throws the skier up out of the snow at each
  change of edge, with a pole plant. Even turns in deep snow: 16.7 m/s on powder skis (0.15 m deep, 0.38 m up), 14.6 on all-mountain, 9.1 on race
  skis, which sink; ragged turns on powder skis, 7.3.
- **Race skis**: a carve held clean drives on (14.0 m/s linked, was 13.2), throws less snow, and has one more click, sooner and harder.
- **Courses** (`Races`): beside the resort's two, slalom, giant slalom and downhill on the groomed trails, to one side with a way past where there is
  room. A scripted skier has to finish four in five of them (`EveryCourseDownTheMountainCanBeRaced`).
- **Camera** (`ChaseCam.Hill`): looks up the slope the skier is on, not at the summit: 6 degrees off it on average, was 37.
- **Jitter**: a held turn hunted either side of where it was going; it now settles (`SkiControls.Settle`). Longer, softer legs: 3.6 hops a minute on steep
  ridges and 29 m/s² (3.8 and 32).
- **Kickers** curve up to the lip (`RampSite.Swing`).
- **Rock** (`GroundCommon.rockPlane`): the ground's rock is cut into the crags' flat planes, in their colours.
- **No more freezes** (`WildScout`): the signposts worked out the cliffs and kickers 42 units round inside a frame: 0.18 s whenever the skier crossed
  into new cells, 1.5 s after a drop and each time 900 cells had been seen, which is why it came near the end. A thread of its own does it now: 40 s
  into the village on the Mac, no frame over 25 ms. Not yet timed on the iPhone.
- **Signs** are buttons (`SkiSession.GoTo`), by a quick tap; a thumb held there still steers. **The beacon** is a sign with crossed skis (`BeaconPaint`).
- **Starts**: chosen where the ground falls away; Canyon from above its mouth.
- The trees that turn see-through and Brown Bear, asked for in the same breath, are the entry above: the desktop made them.
- Tests: `PlaytestFifteenTests`. The older tests of linked turns now steer by the real camera, as a player does. Capture: `looks`.

![the beacon, a kicker, a course and the rock](captures/playtest15.jpg)

## The game has sound (2026-12-25, Mac)

**Latest.** 46 recordings (`Game/Resources/Sounds`), generated with OpenAI's sound model through Codex, then trimmed, levelled and, for the
eight loops, joined end to start. Beyond the web game, which is silent; it never touches the ride.

- **What is heard** (`RideSounds`, engine-free, beside `RideTaps`): the snow by its kind (groomed, powder, ice) and the speed, the air, each
  turn once, scuffs and stops, rock, branches, gates hit and passed, pole plants, the charge and the launch, spins, landings light to hard
  with snow thrown up where it is deep, crashes and the yardsale, a race's start and finish. Lifts, the parked snowcat and the woods are heard near them.
- **Not twice the same**: another take than the last, and a little up or down in pitch.
- **Settings has SOUND: Off, Low, Full** (`ski-sound`); M on a keyboard. In the menu only the wind and the woods are left. The buttons click.
- `SoundView` plays it: 16 voices and a source for each loop, stopped when it cannot be heard. The phone's silent switch and the player's own
  music are respected (`muteOtherAudioSources` is off).
- `tools/dev capture sound` skis half a minute and writes what was heard to `sound.wav`, the speakers silent. Other captures have no sound
  unless `-ski-sound`.
- SETTINGS has six rows when tracks can be shared: they stand closer then, so that they fit an iPhone SE.
- Tests: `RideSoundsTests`.

**Tested.** `check fast` 346, all EditMode tests, `build`, `verify startup`. On the iPhone 18 Pro Max simulator: 29 s recorded in the app (peak
-2.4 dB, as on the Mac), the settings looked at, a run skied with a clean log. Not yet heard on a phone.

**Needs you.** Your ears: the mix on the phone's speaker and with headphones. The low thump of a middling landing may be lost on a phone.
