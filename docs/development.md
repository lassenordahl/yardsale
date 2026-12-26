# Development

## Keep rules in Sim, MonoBehaviours as adapters

A gameplay rule that is math or state (how the rider edges, where a lift goes, how deep powder is) is a plain class in
`unity/Assets/Ski/Sim/`, tested by engine-free tests that `tools/dev check fast` runs in seconds. The MonoBehaviour that
owns the feature is a thin adapter: it holds the rule's state, feeds it what the scene knows (input, time), and applies
the answer (transforms, meshes).

- When the rule needs the scene, give it a small interface or the values it reads, not the component.
- `Ski.Sim` references no other assembly; `Ski.Game` references it, never the other way.
- The simulation keeps mountain units and doubles; `Units` converts to metres at the boundary.

## The baseline

The first mountain (seed 178) and the first tuning of the rider are kept as the **baseline**: `RideTuning.Baseline`, and
the numbers in `tests/goldens`. The game rides `RideTuning.Owner` on its own range (`Massif`). A change to the feel is a
number laid over the baseline, with a test against it, so what changed can always be measured.

## Hot paths

No per-frame GC allocations in the game loop: reuse buffers, avoid LINQ, closures and boxing in `Update`.

## Sound

`RideSounds` (Sim, beside `RideTaps`) decides what is heard: the snow by its kind and the speed, the air, turns, landings, crashes, gates,
and the lifts, snowcat and woods nearby. `SoundView` plays the 46 recordings in `Game/Resources/Sounds` (generated with OpenAI's sound
model, then trimmed, levelled and looped). It respects the phone's silent switch and leaves the player's own music on.
`tools/dev capture sound` skis half a minute and writes what was heard to `sound.wav`; other captures are silent unless `-ski-sound`.
