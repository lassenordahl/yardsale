# Ski

A Unity port of the browser ski game prototyped on [lassenordahl.com/tools/ski](https://lassenordahl.com/tools/ski/):
a seeded mountain with lifts, runs, parks, ponds and powder, and a kinematic skier who carves, slides, tucks, skates,
pops off kickers and tumbles into a ragdoll.

- `reference/web/` is a frozen copy of the browser game (commit `be4e7b3` of the website repo), which serves as the
  spec. `cd reference/web && npm install && npm test` runs its tests; `reference/goldens/` holds numbers it produced.
- `unity/` is the Unity 6 project (6000.3.25f1, URP). `tools/dev help` lists the development commands.
- `docs/port-status.md` says how far the port has come.
