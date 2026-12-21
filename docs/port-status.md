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
