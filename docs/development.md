# Development

## Keep rules in Sim, MonoBehaviours as adapters

A gameplay rule that is math or state (how the rider edges, where a lift goes, how deep powder is) is a plain class in
`unity/Assets/Ski/Sim/`, tested by engine-free tests that `tools/dev check fast` runs in seconds. The MonoBehaviour that
owns the feature is a thin adapter: it holds the rule's state, feeds it what the scene knows (input, time), and applies
the answer (transforms, meshes).

- When the rule needs the scene, give it a small interface or the values it reads, not the component.
- `Ski.Sim` references no other assembly; `Ski.Game` references it, never the other way.
- The simulation keeps the web game's mountain units and doubles; `Units` converts to metres at the boundary.

## Porting a JS module

1. Read the JS module at the pinned commit (`reference/web/src/...`).
2. Add or extend a `reference/scripts/golden-*.mjs` that dumps what the module computes; `tools/dev golden <name>`.
3. Write the C# test against the golden; watch it fail in `tools/dev check fast`.
4. Port the module to `Sim/<Area>/<Module>.cs`, names traceable: `winter.mjs surface` → `Winter.Surface`.
5. Make it pass; only then make it idiomatic (no allocation in per-frame paths, structs where it helps).

## Hot paths

No per-frame GC allocations in the game loop: reuse buffers, avoid LINQ, closures and boxing in `Update`. The game
should be able to move to iPhone later (URP settings that suit mobile, input behind `IInputAdapter`).
