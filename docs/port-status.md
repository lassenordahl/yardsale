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
