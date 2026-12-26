# Yardsale

A ski game for iPhone (then desktop) in Unity 6 (6000.3.25f1, URP, Linear, Input System): one seeded mountain, skied
with two thumbs. What it is and how it plays: `README.md`.

## Layout
- `unity/Assets/Ski/Sim` — `Ski.Sim`, engine-free (`noEngineReferences`): terrain, placement, rider, feel, poses,
  snowfield. All game rules live here, in mountain units (`METRE = 0.075`) and doubles.
  `Units` is the only place units become metres.
- `unity/Assets/Ski/Game` — `Ski.Game`, thin MonoBehaviour adapters: meshes, instancing, camera, input adapter, HUD.
- `unity/Assets/Ski/Editor`, `Tests/{Sim,EditMode,Support}` — editor tools, engine-free tests, Unity tests.
- `unity/Assets/Ski/Scenes/Boot.unity` — the only scene; `BootFlow` reads flags (`-ski-capture <shot>`, ...).
- `art/icons` — the game's icons as SVG, written with their pictures by `tools/assets/icons.py`: edit there, not the SVG.
- `services/tracks` — the Rust service that makes everyone's tracks into one file and gives it out (docs/shared-tracks.md).
- `tools/` — the dev tooling (`tools/dev help`). `tests/goldens` — recorded numbers the tests hold the game to.

## Commands (`tools/dev <command>`, `--brief` for long ones)
| Command | What |
| --- | --- |
| `doctor` | Editor, CLI, licence, no Editor holding the project |
| `check fast [filter]` | Compile Ski.Sim + engine-free tests with Unity's bundled .NET, run NUnit on most cores (a filter: seconds; all: 1–2 min) |
| `warm <filter>` / `warm --stop` | EditMode tests in a kept-open batch Editor (2–6 s a rerun) |
| `test [filter]` / `test rerun --from M` | Cold EditMode run with evidence in `artifacts/tests/`; no filter: the tests that need the engine |
| `gate` | All a slice must pass, side by side: `lint`, `check fast`, `test`, `build`, `verify startup` (`--no-player`: no build) |
| `build` | The host's player (macOS, or Windows 64-bit) in a cache clone; skipped when nothing changed |
| `build ios` | Export the iPhone's Xcode project (needs the iOS module; on the Mac, see docs/ios.md) |
| `release ios` | App Store preflight (`--check`), archive, sign, `--upload` (docs/app-store.md) |
| `verify startup` | Launch the build, require `[Ski] Booted:` and a clean log |
| `capture <shot>` | Player screenshot-and-quit into `artifacts/runs/Ski-captures/` (`perf --size 2560x1440`: trace.json) |
| `relief` | Hillshade of the engine-free terrain (`--compare <rev>`) |
| `look compare A B` | Side-by-side sheets of two capture runs |
| `lint` | Repo rules (also the pre-commit hook: `tools/lint.py --install-hook`) |

## Rules
- **The goldens are frozen.** They hold the baseline mountain and ride; the game's own numbers are laid over it (`RideTuning`).
  Never change a hash to dodge an ulp between maths libraries: tolerate it in the test, and say why.
- **Rules in Sim, MonoBehaviours as adapters** (docs/development.md). `Ski.Sim` never uses UnityEngine.
- **No per-frame GC allocations** in the game loop; input goes through the adapter (keyboard and touch: `DeviceSkiInput`).
- **Test progressively** (docs/testing.md): `check fast`, then one `warm <filter>`; once per slice, `test` with no filter
  (`check fast` has run the rest). `tools/dev --limit 900 test Ski` runs Tests/Sim on Mono as well, over eight
  minutes more: before a release, or after changing `Maths` or anything where Mono and .NET may differ.
  Run long commands with `--brief` in the background and act on the `RESULT:` line. The harness says when one is done:
  no sleep loops, no reading its log while it runs.
- **No testing loop runs past two minutes.** `tools/dev` stops one that does, with everything it started. Do not raise
  the limit to get past it, and do not chain long runs in a script: find out what is slow.
- **Read narrowly.** `rg -n` for the place, then those lines: a big file (`SkiHud.cs`, `SkiSession.cs`) printed whole is
  paid for again on every later turn.
- **A slice is done** when `tools/dev gate` passes (`--no-player` if nothing playable changed), and a capture was
  looked at for anything visible. Then commit (what now works) and push to `main`.
- **One Editor per project.** Close every Editor and player you launch; never kill a process you did not start.
- **Tests own time** (GameClock / SimClock), randomness is seeded, a flake is deleted, not quarantined.
- **Three failed attempts at one problem:** tell the owner what was tried, and move on.
- Licensing failure in batch mode: ask the owner to open Unity Hub and sign in.
- The game loop makes no garbage: `AllocationTests` (fast lane) and `capture perf --args=-ski-perf-phases` check it.
- How it feels and looks is the owner's call: show a capture.
- Public repo: no secrets, tokens or personal data, ever.
