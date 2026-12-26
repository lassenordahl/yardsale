# Testing

How the tests are laid out, and where a new one goes.

## The pyramid

| Tier | What it boots | Use it for |
| --- | --- | --- |
| **sim** | Nothing: `Ski.Sim` plus `Tests/Sim`, compiled by `tools/dev check fast` with Unity's bundled .NET. | Almost everything: terrain, placement, the rider, poses, snowfield, every golden. |
| **editmode** | A batch Editor (`tools/dev warm` / `test`). | What needs engine types: mesh building, the input adapter, capture registration. |
| **player** | The built player (`verify startup`, `capture`, scripted runs). | What only real frames show: the look, frame time, a scripted run end to end. |

`test` and `warm` without a filter run the editmode tier alone, since `check fast` has run the sim tier. `tools/dev --limit 900 test Ski` runs the
sim tier on the Editor's Mono too. That is the runtime the desktop player has, so it is worth its eight minutes before a
release and after a change to `Maths`.

The mountain's height function takes a third of a millisecond a point and is pure, so `check fast` keeps its answers in a file
the test processes share (`tools/fast-tests/LayerBook.cs`), named after the terrain's source: change the terrain and the first run works
them out again. The terrain's own goldens never read it (`Winter.Fresh`).

Most tests are sim tests and stay that way. A test above sim is slower and can fail for reasons other than the
behaviour it names; ask what it needs from the tier before writing it.

## Goldens

`tests/goldens` holds recorded numbers: the baseline mountain, its trees and tiles, the rider's runs, the poses, the
spray. They are committed and frozen, so a refactor that moves the mountain or the ride by accident fails. Tolerances
live in the test, with a comment saying why (float32 storage, an ulp of `Math.sin` between maths libraries). A flip from
such an ulp is reported in the message, never "fixed" by changing the hash.

## Rigs

| Rig | Gives you |
| --- | --- |
| `Goldens` (`Tests/Sim`) | Paths into `tests/goldens` and the shipped data from either test lane, JSON and binary readers. |
| `GameClock`, `ManualInput`, `PlayModeTest` (`Tests/Support`) | Stepped time, scripted input, Play Mode entry. |
| `SimClock` (`Sim/`) | A fixed-step clock for engine-free stepping. |

## What a test states

- **A rule, over everything it covers**, not one item at one number.
- **Measures that do not depend on the machine.** Step time from the test (the rider's fixed 1/120 s, `GameClock`).
- **A failure that says where**: the seed, the strip, the time, the coordinate.
- **Nothing that cannot fail.**

## A failing or flaky test

A failing test is fixed before anything else lands. A flake is deleted and replaced by a deterministic test of the
primitive, not quarantined (`no-ignore` lint rule).
