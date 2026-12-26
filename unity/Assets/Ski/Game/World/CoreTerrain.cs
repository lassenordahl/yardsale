using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Ski.Sim.Mountain;
using Ski.Sim.World;
using Unity.Collections;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The 512² core, loaded from StreamingAssets/ski/range.bin (tools/world-relief.py --core)
    /// for seed 178 or regenerated for other seeds (a Burst job over the grid's rows, <see cref="RegenerateJob"/>),
    /// normals worked out once over the whole grid on a worker thread, then cut into chunks of <see cref="Chunk"/>²
    /// cells so each can be culled.
    /// </summary>
    public sealed class CoreTerrain : MonoBehaviour
    {
        public const int Chunk = 64;

        public CoreGrid Grid { get; private set; }
        public float[] Axis { get; private set; }
        public bool Ready { get; private set; }
        public double Seed { get; private set; }
        public string Failure { get; private set; }

        public static CoreTerrain Create(double seed)
        {
            var terrain = new GameObject("Core").AddComponent<CoreTerrain>();
            terrain.Seed = seed;
            return terrain;
        }

        /// <summary>The prepared world, once <see cref="Ready"/>.</summary>
        public WorldResult World { get; private set; }
        /// <summary>The resort's painted structures, batched in scene space, waiting for <see cref="Resort"/>.</summary>
        public ResortBuild Resort { get; private set; }
        public double PrepareMs { get; private set; }
        /// <summary>How long regenerating the grid for a seed other than 178 took (0 for 178).</summary>
        public double RegenerateMs { get; private set; }
        /// <summary>Buried spruce tops and what lies in the open snow.</summary>
        public Ski.Sim.World.Tree[] Tips { get; private set; }
        public List<Ski.Sim.World.Debris.Item> Litter { get; private set; }
        /// <summary>The loose snow depth over the core, shared with the skier's ground.</summary>
        public Ski.Sim.Mountain.Powder Powder { get; private set; }

        /// <summary>The finished ground, for building things on off the main thread: one worker at a time (it keeps memos).</summary>
        public SkierGround Survey { get; private set; }

        IEnumerator Start()
        {
            var seed = Seed;
            var dir = Path.Combine(Application.streamingAssetsPath, "ski");
            var read = Task.Run(() => File.ReadAllBytes(Path.Combine(dir, "range.bin")));
            while (!read.IsCompleted) yield return null;
            if (read.IsFaulted)
            {
                Failure = read.Exception?.GetBaseException().ToString();
                Debug.LogError("[Ski] Core terrain failed: " + Failure);
                yield break;
            }
            CoreGrid regenerated = null;
            if (seed != 178)
            {
                // Rows in parallel, one memo cache per thread.
                var started = DateTime.UtcNow;
                var data = new NativeArray<float>(CoreGrid.Blank(CoreGrid.FromBytes(read.Result).AxisCopy()), Allocator.Persistent);
                var caches = TerrainCaches.Create(Ski.BurstTerrain.WinterCache.RowKnotCapacity);
                var job = RegenerateJob.Schedule(seed, data, caches, ridges: true);
                while (!job.IsCompleted) yield return null;
                job.Complete();
                regenerated = new CoreGrid(data.ToArray());
                data.Dispose();
                caches.Dispose();
                RegenerateMs = (DateTime.UtcNow - started).TotalMilliseconds;
            }
            var bytes = read.Result;
            var work = Task.Run(() => Prepare(seed, dir, bytes, regenerated));
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted)
            {
                Failure = work.Exception?.GetBaseException().ToString();
                Debug.LogError("[Ski] Core terrain failed: " + Failure);
                yield break;
            }
            var (grid, world, parts, resort) = work.Result;
            Grid = grid;
            World = world;
            Resort = resort;
            Axis = grid.AxisCopy();
            foreach (var part in parts) GroundMeshes.Spawn(transform, GroundMeshes.Upload(part, keepReadable: false));
            Ready = true;
        }

        (CoreGrid, WorldResult, List<GroundMeshes.Part>, ResortBuild) Prepare(double seed, string dir, byte[] bytes, CoreGrid regenerated)
        {
            var started = DateTime.UtcNow;
            // The places and lifts of the mountain below the resort, planned over the same generator as
            // the tiles while the resort is laid out (it does not depend on it).
            var land = new Massif(seed);
            List<List<LiftPoint>> express;
            using (var first = new BurstSampler(seed)) express = Country.SummitLines(first.Surface, land, seed);
            var planning = Task.Run(() =>
            {
                using var outer = new BurstSampler(seed);
                return Country.Plan(outer.Surface, seed, land, express);
            });
            var winter = new Winter(seed, ridges: true);
            using var sampler = new BurstSampler(seed);
            var grid = regenerated ?? CoreGrid.FromBytes(bytes);
            var generated = DateTime.UtcNow;
            // Every capture waits for this, so the log says which stages took it.
            var stages = new List<(double ms, string name)>();
            var lap = generated;
            void Mark(string name)
            {
                var now = DateTime.UtcNow;
                stages.Add(((now - lap).TotalMilliseconds, name));
                lap = now;
            }
            var world = Ski.Sim.World.World.Prepare(GroundMesh.FromGrid(grid), seed, file => File.ReadAllText(Path.Combine(dir, file)), ridges: true, express: express, mark: Mark);
            Ski.Sim.World.World.Furnish(world, Mark);
            var prepared = DateTime.UtcNow;
            // Rim normals from the height function, then two smoothing passes (the moguls kept sharp).
            var mesh = world.Mesh;
            var p = mesh.Position;
            var normals = mesh.Normal;
            GroundNormals.RimAll(p, normals, sampler.Surface);
            GroundNormals.Smooth(p, mesh.Index, normals, 2, mesh.Groom);
            var normalsDone = DateTime.UtcNow;
            var parts = Chunks(mesh, grid.AxisCopy());
            // Rock at the lift stations, drawn with the ground's own material (no cover map).
            var (stone, stoneSnow) = Benches.Outcrops(world.H, world.Routes);
            if (stone.Length > 0)
            {
                var order = new int[stone.Length / 3];
                for (var i = 0; i < order.Length; i++) order[i] = i;
                parts.Add(GroundMeshes.Convert("Outcrops", stone, GroundNormals.Compute(stone, order), stoneSnow, null, order.Length, order, order.Length));
            }
            var chunked = DateTime.UtcNow;
            lap = chunked;
            var coreAxis = grid.AxisCopy();
            // Rock outcrops where the ground shows rock (before the litter, which keeps off them).
            Ski.Sim.World.World.PlaceCrags(world, (x, z) => SkierGround.CoverAt(coreAxis, mesh.Snow, winter, x, z));
            Mark("crags");
            var (tips, litter) = Ski.Sim.World.World.Litter(world, (x, z) => SkierGround.CoverAt(coreAxis, mesh.Snow, winter, x, z), coreAxis);
            Tips = tips.ToArray();
            // The skier's powder map, baked here once: the fine litter is buried in deep powder, and the skier's ground reuses it.
            double lo = coreAxis[0], hi = coreAxis[coreAxis.Length - 1];
            Powder = new Ski.Sim.Mountain.Powder((x, z) => x >= lo && x < hi && z >= lo && z < hi ? world.Surface(x, z) : winter.Surface(x, z), lo, hi, (int)seed);
            litter.AddRange(Ski.Sim.World.World.FineLitter(world, (x, z) => SkierGround.CoverAt(coreAxis, mesh.Snow, winter, x, z), coreAxis, Powder.DepthAt));
            // The superpipe is cut and kept clear by hand: none of it lies there (it would hang where the snow was dug).
            if (world.Pipe != null) litter.RemoveAll(it => world.Pipe.Covers(it.X, it.Z));
            Litter = litter;
            Mark("litter");
            world.Country = planning.Result;
            Mark("country");
            world.Country.Starts(world);
            Survey = new SkierGround(world, coreAxis, new Ski.Sim.World.Groves(), Powder);
            world.Country.SetCourses(Survey.Bare, () => new SkierGround(world, coreAxis, new Ski.Sim.World.Groves(), Powder).Bare);
            Debug.Log($"[Ski] Country: {world.Country.Places.Count} places, {world.Country.Trails.List.Count - 1} trails, {world.Country.Courses.Count} race courses and {world.Country.Lifts.Count} lifts.");
            Mark("courses below");
            var resort = ResortBuild.Build(world);
            Mark("resort");
            PrepareMs = (DateTime.UtcNow - started).TotalMilliseconds;
            Debug.Log($"[Ski] Core seed {seed}: terrain {RegenerateMs + (generated - started).TotalMilliseconds:0} ms, world {(prepared - generated).TotalMilliseconds:0} ms, " +
                      $"normals {(normalsDone - prepared).TotalMilliseconds:0} ms, chunks {(chunked - normalsDone).TotalMilliseconds:0} ms, " +
                      $"resort {(DateTime.UtcNow - chunked).TotalMilliseconds:0} ms; {parts.Count} chunks, {world.Trees.Count} trees, {litter.Count} pieces of litter.");
            stages.Sort((a, b) => b.ms.CompareTo(a.ms));
            Debug.Log("[Ski] World stages: " + string.Join(", ", stages.GetRange(0, Math.Min(8, stages.Count)).ConvertAll(s => $"{s.name} {s.ms:0} ms")) + ".");
            return (grid, world, parts, resort);
        }

        /// <summary>
        /// The shaped core cut into chunks of about <see cref="Chunk"/>² cells for culling: each triangle goes to the
        /// chunk under its centroid (the chute and the moguls add vertices off the grid, so this is by place, not index).
        /// </summary>
        static List<GroundMeshes.Part> Chunks(GroundMesh mesh, float[] axis)
        {
            const int per = (CoreGrid.N - 1 + Chunk - 1) / Chunk;
            var p = mesh.Position;
            var idx = mesh.Index;
            int Cell(double v)
            {
                var i = Array.BinarySearch(axis, (float)v);
                if (i < 0) i = ~i - 1;
                return Math.Min(per - 1, Math.Max(0, i / Chunk));
            }
            var buckets = new List<int>[per * per];
            for (var t = 0; t < idx.Length; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                var cx = Cell((p[3 * a] + p[3 * b] + p[3 * c]) / 3);
                var cz = Cell((p[3 * a + 2] + p[3 * b + 2] + p[3 * c + 2]) / 3);
                (buckets[cz * per + cx] ??= new List<int>()).Add(t);
            }
            var parts = new List<GroundMeshes.Part>();
            var remap = new int[mesh.Count];
            for (var k = 0; k < buckets.Length; k++)
            {
                var list = buckets[k];
                if (list == null) continue;
                Array.Fill(remap, -1);
                var map = new List<int>();
                var tris = new int[list.Count * 3];
                var n = 0;
                foreach (var t in list)
                    for (var e = 0; e < 3; e++)
                    {
                        var v = idx[t + e];
                        if (remap[v] < 0) { remap[v] = map.Count; map.Add(v); }
                        tris[n++] = remap[v];
                    }
                parts.Add(GroundMeshes.Convert($"Core {k % per},{k / per}", p, mesh.Normal, mesh.Snow, map.ToArray(), map.Count, tris, tris.Length,
                    mesh.Groom, mesh.Glacier, mesh.Shelter));
            }
            return parts;
        }

        /// <summary>The core's corner height at grid index (i, j), for tiles that copy the frozen border.</summary>
        public float CornerHeight(int i, int j) => Grid.Height(j * CoreGrid.N + i);
        public float CornerSnow(int i, int j) => Grid.Snow(j * CoreGrid.N + i);
    }
}
