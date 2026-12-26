# Ski (Unity port)

A Unity 6 (6000.3.25f1, URP, Linear, Input System) port of the browser ski game prototyped at
`lassenordahl.com/tools/ski/`. The JS in `reference/web/` (frozen at lassenordahl.com `be4e7b3`) is the spec:
`reference/scripts/` writes numeric goldens into `reference/goldens/`, and the C# must match them.
Progress, captures and what needs the owner: `docs/port-status.md`.

## Layout
- `unity/Assets/Ski/Sim` — `Ski.Sim`, engine-free (`noEngineReferences`): terrain, placement, rider, feel, poses,
  snowfield. All game rules live here, in mountain units (`METRE = 0.075`) and doubles, like the JS.
  `Units` is the only place units become metres.
- `unity/Assets/Ski/Game` — `Ski.Game`, thin MonoBehaviour adapters: meshes, instancing, camera, input adapter, HUD.
- `unity/Assets/Ski/Editor`, `Tests/{Sim,EditMode,Support}` — editor tools, engine-free tests, Unity tests.
- `unity/Assets/Ski/Scenes/Boot.unity` — the only scene; `BootFlow` reads flags (`-ski-capture <shot>`, ...).
- `art/icons` — the game's icons as SVG, written with their pictures by `tools/assets/icons.py`: edit there, not the SVG.
- `services/tracks` — the Rust service that makes everyone's tracks into one file and gives it out (docs/shared-tracks.md).
- `tools/` — the dev tooling (`tools/dev help`). `reference/` — the JS spec and goldens.

## Commands (`tools/dev <command>`, `--brief` for long ones)
| Command | What |
| --- | --- |
| `doctor` | Editor, CLI, licence, no Editor holding the project |
| `check fast [filter]` | Compile Ski.Sim + engine-free tests with Unity's bundled .NET, run NUnit (seconds) |
| `warm <filter>` / `warm --stop` | EditMode tests in a kept-open batch Editor (2–6 s a rerun) |
| `test <filter>` / `test rerun --from M` | Cold EditMode run with evidence in `artifacts/tests/` |
| `build` | The host's player (macOS, or Windows 64-bit) in a cache clone; skipped when nothing changed |
| `build ios` | Export the iPhone's Xcode project (needs the iOS module; on the Mac, see docs/ios.md) |
| `release ios` | App Store preflight (`--check`), archive, sign, `--upload` (docs/app-store.md) |
| `verify startup` | Launch the build, require `[Ski] Booted:` and a clean log |
| `capture <shot> [<shot> ...]` | Player screenshot-and-quit into `artifacts/runs/Ski-captures/` (`perf --size 2560x1440`: trace.json). Several shots, or `--each="-ski-index 2" --each=...`, run three players at once: one command, not a loop |
| `relief` | Hillshade of the engine-free terrain (`--compare <rev>`) |
| `golden <name>` | Regenerate a golden from the JS reference (node) |
| `look compare A B` | Side-by-side sheets of two capture runs |
| `lint` | Repo rules (also the pre-commit hook: `tools/lint.py --install-hook`) |

## Rules
- **Port faithfully first.** Keep JS file and function names traceable (`Winter.Surface` ↔ `winter.mjs surface`).
  Write the failing parity test before the port. Never change a hash to dodge a V8/.NET ulp flip; tolerate it.
- **Rules in Sim, MonoBehaviours as adapters** (docs/development.md). `Ski.Sim` never uses UnityEngine.
- **No per-frame GC allocations** in the game loop; input goes through the adapter (keyboard and touch: `DeviceSkiInput`).
- **Test progressively** (docs/testing.md): `check fast`, then one `warm <filter>`, the full set once per slice.
  Run long commands with `--brief` in the background and act on the `RESULT:` line.
- **A slice is done** when the fast lane and EditMode tests pass, `build` + `verify startup` pass for anything
  playable, a capture was looked at for anything visible, and `docs/port-status.md` is updated. Then commit
  (what now works) and push to `main`.
- **One Editor per project.** Close every Editor and player you launch; never kill a process you did not start.
- **Tests own time** (GameClock / SimClock), randomness is seeded, a flake is deleted, not quarantined.
- **Three failed attempts at one problem:** write it under "Needs you" in the status doc and move on.
- Licensing failure in batch mode: "open Unity Hub and sign in" goes under Needs you.
- The game loop makes no garbage: `AllocationTests` (fast lane) and `capture perf --args=-ski-perf-phases` check it.
- Feel or look departures from the web version are the owner's call: record them with a capture.
- Public repo: no secrets, tokens or personal data, ever.
