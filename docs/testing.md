# Testing

How the port's tests are laid out, and where a new one goes. Adapted from derailed's docs/testing.md.

## The pyramid

| Tier | What it boots | Use it for |
| --- | --- | --- |
| **sim** | Nothing: `Ski.Sim` plus `Tests/Sim`, compiled by `tools/dev check fast` with Unity's bundled .NET. | Almost everything: terrain, placement, the rider, poses, snowfield, every parity golden. |
| **editmode** | A batch Editor (`tools/dev warm` / `test`). | What needs engine types: mesh building, the input adapter, capture registration. |
| **player** | The built player (`verify startup`, `capture`, scripted runs). | What only real frames show: the look, frame time, a scripted run end to end. |

Most tests are sim tests and stay that way. A test above sim is slower and can fail for reasons other than the
behaviour it names; ask what it needs from the tier before writing it.

## Parity with the web game

The JS in `reference/web/` is the spec. `reference/scripts/golden-*.mjs` write JSON or binary goldens into
`reference/goldens/` (`tools/dev golden <name>` regenerates one; they are committed). A C# port lands with its
golden test first, failing, then the port. Tolerances live in the test, with a comment saying why (float32 storage,
an ulp of `Math.sin` between V8 and .NET). A flip from such an ulp is reported in the message, never "fixed" by
changing the hash.

## Rigs

| Rig | Gives you |
| --- | --- |
| `Goldens` (`Tests/Sim`) | Paths into `reference/` from either test lane, JSON and binary readers. |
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
