using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Mountain;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// stream.mjs: the outer tiles around the core. Each tile's ground (worker.mjs: Winter, the wild lift, rim normals
    /// from the lifted height function) is a Burst job over its vertices on the job threads (<see cref="TileGroundJob"/>,
    /// the <see cref="Ski.BurstTerrain.WinterB"/> port of Winter, one memo cache per job thread); a worker task then
    /// finishes it like stream.mjs (groom, the frozen core border copied verbatim, vertex normals, rim normals, two
    /// smoothing passes, stands, kickers), and it is uploaded on the main thread and put away once out of reach.
    /// Distances are in mountain units.
    ///
    /// Made to stream all day with little garbage: the jobs' caches are fixed blocks (worker.mjs makes a fresh generator
    /// per tile to bound its caches; here they are trimmed instead, which samples the same), each in-flight tile keeps
    /// its native and managed buffers in a pooled slot, tiles leaving reach go back to a pool of GameObjects and meshes,
    /// and the wanted set is only worked out again once the focus has moved.
    /// </summary>
    public sealed class TileStreamer : MonoBehaviour
    {
        static readonly ProfilerMarker WantMarker = new("Ski.Tiles.Want");
        static readonly ProfilerMarker PlanMarker = new("Ski.Tiles.Plan");
        static readonly ProfilerMarker UploadMarker = new("Ski.Tiles.Upload");

        /// <summary>Tiles generated at once.</summary>
        public int Workers = 2;
        /// <summary>Most tiles uploaded in one frame, so a burst of finished tiles is spread out.</summary>
        public int UploadsPerFrame = 4;
        /// <summary>How far the focus moves (units) before the wanted tiles are worked out again.</summary>
        public double Replan = 1;

        struct LiveTile { public GameObject Go; public Mesh Mesh; public GameObject Ramps; }

        /// <summary>What a worker hands back: the ground, the tile's stands of trees and its kicker, if it has one.</summary>
        sealed class Built
        {
            public GroundMeshes.Part Part;
            public Ski.Sim.World.Tree[] Trees;
            public List<float> RampPos, RampUv, RampWeight;
            public List<Ski.Sim.World.RampSite> Kickers;
            public List<int> RampIdx;
        }

        /// <summary>The mountain's groves: each tile's trees go in under its key while it is live.</summary>
        public Ski.Sim.World.Groves Groves;
        static Material rampMaterial;
        /// <summary>Packed snow, drawn as the ground draws it (playtest 2: no painted face).</summary>
        public static Material RampMaterial => rampMaterial != null ? rampMaterial : rampMaterial = new Material(Resources.Load<Shader>("Shaders/Ramp")) { name = "Ramp" };

        /// <summary>
        /// A tile in flight and the buffers it reuses: its axis strips and the job's outputs (native), then the ground
        /// arrays the worker task finishes (managed).
        /// </summary>
        sealed class Slot
        {
            public long Id;
            public float[] Xs, Zs;
            public readonly TileGroundBuffers Ground = new();
            public JobHandle Job;
            public bool Running;
            public long Scheduled;
            public Tiles.Tile Tile = new();
            public float[] RimCopy = Array.Empty<float>();
            public Task<Built> Task;

            public void Dispose()
            {
                if (Running) Job.Complete();
                Running = false;
                Ground.Dispose();
            }
        }

        CoreTerrain core;
        readonly Dictionary<long, LiveTile> live = new();
        readonly Dictionary<long, Slot> pending = new();
        readonly Stack<Slot> slots = new();
        TerrainCaches caches;
        Ski.BurstTerrain.WinterB winter;
        readonly Stack<LiveTile> spare = new();
        readonly HashSet<long> wantedIds = new();
        readonly List<long> scratch = new();
        readonly List<Tiles.Near> wanted = new();
        double planX = double.NaN, planZ, planRadius;
        public int Live => live.Count;

        // What tiles cost, for the log when the streamer goes: the ground jobs from scheduled to seen done (to the
        // frame), and the workers' finishing (groom, normals, stands, kickers).
        long groundTicks, finishTicks;
        int groundCount, finishCount;

        /// <summary>
        /// One worker's kit: a Burst sampler of its own for the groom survey and the wild field's tree checks, and the
        /// buffers the finishing needs, reused tile after tile.
        /// </summary>
        sealed class Kit : IDisposable
        {
            public readonly BurstSampler H;
            public readonly Wild Wild;
            public float[] Normals, Sum, Own;
            public bool[] Pinned;

            public Kit(double seed)
            {
                H = new BurstSampler(seed);
                Wild = new Wild(H.Surface, H.LayersAt);
            }

            public void Dispose() => H.Dispose();

            public static float[] Buffer(ref float[] a, int length)
            {
                if (a == null || a.Length != length) a = new float[length];
                return a;
            }
        }

        readonly Stack<Kit> kits = new();
        bool closed;

        public static TileStreamer Create(CoreTerrain core)
        {
            var streamer = new GameObject("Tiles").AddComponent<TileStreamer>();
            streamer.core = core;
            streamer.Workers = Ski.Sim.Play.MobileBudget.TileWorkers(SystemInfo.processorCount, MobileTier.Active);
            return streamer;
        }

        /// <summary>stream()'s returned function: want the tiles within radius + 6 of (x, z); true when every tile
        /// nearer than radius is in.</summary>
        public bool Want(double x, double z, double radius)
        {
            if (!core.Ready) return false;
            using (WantMarker.Auto())
            {
                if (double.IsNaN(planX) || JsMath.Hypot(x - planX, z - planZ) > Replan || Math.Abs(radius - planRadius) > Replan / 2)
                    Plan(x, z, radius);
                Pump();
                foreach (var t in wanted)
                {
                    if (t.Distance >= radius) break; // nearest first
                    if (!live.ContainsKey(t.Id)) return false;
                }
                return true;
            }
        }

        void Plan(double x, double z, double radius)
        {
            using var _ = PlanMarker.Auto();
            planX = x;
            planZ = z;
            planRadius = radius;
            // Further than asked by the replan distance, so everything stream.mjs would want stays in the set until
            // the next plan.
            Tiles.TilesNear(core.Axis, x, z, radius + 6 + Replan, wanted);
            wantedIds.Clear();
            foreach (var t in wanted) wantedIds.Add(t.Id);
            scratch.Clear();
            foreach (var id in live.Keys)
                if (!wantedIds.Contains(id)) scratch.Add(id);
            foreach (var id in scratch)
            {
                var tile = live[id];
                tile.Go.SetActive(false);
                if (tile.Ramps != null) { Destroy(tile.Ramps.GetComponent<MeshFilter>().sharedMesh); Destroy(tile.Ramps); tile.Ramps = null; }
                spare.Push(tile);
                live.Remove(id);
                Groves?.Remove(GroveKey(id));
                Groves?.SetKickers(GroveKey(id), null);
            }
        }

        void Update()
        {
            using var _ = UploadMarker.Auto();
            foreach (var slot in pending.Values)
                if (slot.Running && slot.Job.IsCompleted) Finish(slot);
            scratch.Clear();
            foreach (var pair in pending)
                if (pair.Value.Task != null && pair.Value.Task.IsCompleted && scratch.Count < UploadsPerFrame) scratch.Add(pair.Key);
            foreach (var id in scratch)
            {
                var slot = pending[id];
                var task = slot.Task;
                pending.Remove(id);
                slot.Task = null;
                slots.Push(slot);
                if (task.IsFaulted)
                {
                    Debug.LogError($"[Ski] Tile {id >> 32}:{(int)id} failed: {task.Exception?.GetBaseException()}");
                    continue;
                }
                var built = task.Result;
                var part = built.Part;
                if (!wantedIds.Contains(id)) { part.Release(); continue; }
                LiveTile tile;
                if (spare.Count > 0)
                {
                    tile = spare.Pop();
                    GroundMeshes.Upload(part, tile.Mesh);
                    tile.Go.SetActive(true);
                }
                else
                {
                    var mesh = GroundMeshes.Upload(part);
                    tile = new LiveTile { Mesh = mesh, Go = GroundMeshes.Spawn(transform, mesh, "Tile") };
                }
                if (built.RampIdx != null && built.RampIdx.Count > 0)
                {
                    tile.Ramps = MountainMesh.Spawn(tile.Go.transform.parent, MountainMesh.Build("Tile kicker", built.RampPos, built.RampIdx, built.RampUv, built.RampWeight), RampMaterial);
                }
                live[id] = tile;
                Groves?.Set(GroveKey(id), built.Trees);
                Groves?.SetKickers(GroveKey(id), built.Kickers);
            }
            Pump();
        }

        void Pump()
        {
            foreach (var t in wanted)
            {
                if (pending.Count >= Workers) return;
                if (live.ContainsKey(t.Id) || pending.ContainsKey(t.Id)) continue;
                var axis = core.Axis;
                var seed = core.Seed;
                var (i, j) = (t.I, t.J);
                var slot = slots.Count > 0 ? slots.Pop() : new Slot();
                slot.Id = t.Id;
                slot.Xs = Tiles.AxisStrip(axis, i);
                slot.Zs = Tiles.AxisStrip(axis, j);
                if (!caches.IsCreated)
                {
                    caches = TerrainCaches.Create();
                    winter = Ski.BurstTerrain.WinterB.Create(seed, ridges: true);
                    Debug.Log($"[Ski] Tiles: ground jobs (WinterB, Burst {(Unity.Burst.BurstCompiler.IsEnabled ? "on" : "OFF")}) on {Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount} job workers, {Workers} tiles in flight.");
                }
                slot.Scheduled = System.Diagnostics.Stopwatch.GetTimestamp();
                slot.Job = slot.Ground.Schedule(winter, caches, slot.Xs, slot.Zs);
                slot.Running = true;
                slot.Task = null;
                pending[t.Id] = slot;
            }
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>A tile's ground job is done: copy it out and hand the rest to a worker task.</summary>
        void Finish(Slot slot)
        {
            slot.Job.Complete();
            slot.Running = false;
            groundTicks += System.Diagnostics.Stopwatch.GetTimestamp() - slot.Scheduled;
            groundCount++;
            int n = slot.Ground.Nx, m = slot.Ground.Nz, size = n * m;
            var tile = slot.Tile;
            if (tile.Positions == null || tile.Positions.Length != size * 3)
            {
                tile.Positions = new float[size * 3];
                tile.Snow = new float[size];
                tile.Indices = new int[6 * (n - 1) * (m - 1)];
                slot.RimCopy = new float[size * 3];
            }
            tile.Nx = n;
            tile.Nz = m;
            NativeArray<float>.Copy(slot.Ground.Snow, tile.Snow, size);
            NativeArray<float>.Copy(slot.Ground.Rim, slot.RimCopy, size * 3);
            var height = slot.Ground.Height;
            var p = tile.Positions;
            var k = 0;
            for (var j = 0; j < m; j++)
                for (var i = 0; i < n; i++)
                {
                    var a = j * n + i;
                    p[a * 3] = slot.Xs[i];
                    p[a * 3 + 1] = height[a];
                    p[a * 3 + 2] = slot.Zs[j];
                    if (i != 0 && j != 0)
                    {
                        tile.Indices[k++] = a - n - 1; tile.Indices[k++] = a - 1; tile.Indices[k++] = a - n;
                        tile.Indices[k++] = a - 1; tile.Indices[k++] = a; tile.Indices[k++] = a - n;
                    }
                }
            var grid = core.Grid;
            var axis = core.Axis;
            var seed = core.Seed;
            slot.Task = Task.Run(() => Build(grid, axis, seed, slot));
        }

        static string GroveKey(long id) => "tile " + (id >> 32) + ":" + (int)id;

        Kit TakeKit(double seed)
        {
            lock (kits)
                while (kits.Count > 0)
                {
                    var kit = kits.Pop();
                    if (kit.H.Seed == seed) return kit;
                    kit.Dispose();
                }
            return new Kit(seed);
        }

        void ReturnKit(Kit kit)
        {
            lock (kits)
            {
                if (closed) kit.Dispose();
                else kits.Push(kit);
            }
        }

        Built Build(CoreGrid grid, float[] axis, double seed, Slot slot)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var kit = TakeKit(seed);
            try
            {
                var tile = slot.Tile;
                var p = tile.Positions;
                int n = tile.Nx, m = tile.Nz, count = n * m;
                // worker.mjs cuts its districts' runs into the tile here (groom.mjs gradeTile); on the ridges the resort's trails are the runs.
                var groom = core.World.Country != null ? new float[4 * count] : Ski.Sim.World.Groom.GradeTile(p, tile.Snow, kit.H.Surface, seed);
                var rim = slot.RimCopy;
                // Beyond the web game: the place this tile is in, if any (Country), over everything the web puts there.
                var country = core.World.Country;
                double Before(double x, double z) => kit.H.Surface(x, z) + kit.Wild.Lift(x, z);
                // Its snow is its own, not the cover map's, wherever a place has shaped it.
                var own = country != null ? Kit.Buffer(ref kit.Own, count) : null;
                if (country != null && !country.ShapeTile(p, tile.Snow, groom, rim, own, Before)) { country = null; own = null; }
                // stream.mjs: copy the frozen border verbatim, including its Float32 rounding.
                float lo = axis[0], hi = axis[axis.Length - 1];
                for (var v = 0; v < count; v++)
                {
                    float x = p[v * 3], z = p[v * 3 + 2];
                    if (x < lo || z < lo || x > hi || z > hi) continue;
                    var index = Array.IndexOf(axis, x) + axis.Length * Array.IndexOf(axis, z);
                    p[v * 3 + 1] = grid.Height(index);
                    tile.Snow[v] = grid.Snow(index);
                }
                var normals = GroundNormals.Compute(p, tile.Indices, Kit.Buffer(ref kit.Normals, p.Length));
                for (var v = 0; v < rim.Length; v += 3)
                    if (rim[v] != 0 || rim[v + 1] != 0 || rim[v + 2] != 0)
                    {
                        normals[v] = rim[v]; normals[v + 1] = rim[v + 1]; normals[v + 2] = rim[v + 2];
                    }
                if (kit.Pinned == null || kit.Pinned.Length != count) kit.Pinned = new bool[count];
                GroundNormals.Smooth(p, tile.Indices, normals, 2, kit.Pinned, Kit.Buffer(ref kit.Sum, p.Length), groom);
                kit.Wild.TrimCaches();
                // stream.mjs: the tile's stands (none on the line of a knoll, a drop or a kicker), then its kicker, clear of
                // them and of anything packed.
                var stands = new List<Ski.Sim.World.Tree>();
                if (core.World.Country != null) Ski.Sim.World.Woods.Stands(p, normals, tile.Snow, groom, stands, core.World.Country.Roadside);
                else Ski.Sim.World.Trees.Stands(p, normals, tile.Snow, groom, stands);
                stands.RemoveAll(t => kit.Wild.Clear(t.X, t.Z) || core.World.Country != null && core.World.Country.Clear(t.X, t.Z));
                country?.Plant(p, normals, tile.Snow, n, m, stands);
                var built = new Built { Trees = stands.ToArray() };
                var packed = new Dictionary<long, List<(double x, double z)>>();
                for (var v = 0; v < count; v++)
                    if (groom[4 * v + 2] > 0)
                    {
                        double x = p[3 * v], z = p[3 * v + 2];
                        var key = ((long)Math.Floor(x / .3) << 32) ^ ((long)Math.Floor(z / .3) & 0xffffffffL);
                        if (!packed.TryGetValue(key, out var list)) packed[key] = list = new List<(double, double)>();
                        list.Add((x, z));
                    }
                bool Packed(double x, double z)
                {
                    long ci = (long)Math.Floor(x / .3), cj = (long)Math.Floor(z / .3);
                    for (var dj = -1; dj <= 1; dj++)
                        for (var di = -1; di <= 1; di++)
                            if (packed.TryGetValue(((ci + di) << 32) ^ ((cj + dj) & 0xffffffffL), out var list))
                                foreach (var (u, w) in list)
                                    if ((u - x) * (u - x) + (w - z) * (w - z) < .09) return true;
                    return false;
                }
                var treeSpots = new List<(double, double, double, double)>();
                foreach (var t in stands) treeSpots.Add((t.X, t.Y, t.Z, t.H));
                var g = new Ski.Sim.World.GroundMesh { Position = p, Snow = tile.Snow, Index = tile.Indices, Groom = groom };
                var ramps = Ski.Sim.World.Ramps.TileSites(g, treeSpots, (x, z) => (z < -30 && z > -39 && Math.Abs(x - 4.5) < 4) || Packed(x, z) || core.World.Country != null && (core.World.Country.Touches(x, z) || kit.H.Surface(x, z) < Ski.Sim.World.Country.Bottom + 1));
                foreach (var r in ramps) Ski.Sim.World.Ramps.Built(r);
                built.Kickers = ramps;
                if (ramps.Count > 0)
                {
                    built.RampPos = new List<float>(); built.RampUv = new List<float>(); built.RampWeight = new List<float>(); built.RampIdx = new List<int>();
                    Ski.Sim.World.Ramps.Geometry(g, ramps, false, built.RampPos, built.RampUv, built.RampWeight, built.RampIdx, groomedRunIn: true);
                }
                built.Part = GroundMeshes.Convert("Tile", p, normals, tile.Snow, null, count, tile.Indices, tile.Indices.Length, groom, ownCover: own);
                System.Threading.Interlocked.Add(ref finishTicks, System.Diagnostics.Stopwatch.GetTimestamp() - started);
                System.Threading.Interlocked.Increment(ref finishCount);
                return built;
            }
            finally
            {
                ReturnKit(kit);
            }
        }

        void OnDestroy()
        {
            if (groundCount > 0)
            {
                var ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"[Ski] Tiles: {groundCount} grounds, {groundTicks * ms / groundCount:0.0} ms a tile scheduled to done; " +
                          $"{finishCount} finished, {finishTicks * ms / Math.Max(1, finishCount):0.0} ms a tile on the workers.");
            }
            foreach (var tile in live.Values)
                if (tile.Mesh != null) Destroy(tile.Mesh);
            foreach (var tile in spare)
                if (tile.Mesh != null) Destroy(tile.Mesh);
            foreach (var slot in pending.Values)
            {
                if (slot.Running) slot.Job.Complete();
                slot.Running = false;
                // A worker may still be finishing from the slot's managed arrays; the native ones are free now.
                slot.Task?.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Part.Release(); });
                slot.Dispose();
            }
            pending.Clear();
            foreach (var slot in slots) slot.Dispose();
            slots.Clear();
            if (caches.IsCreated) caches.Dispose();
            lock (kits)
            {
                closed = true;
                foreach (var kit in kits) kit.Dispose();
                kits.Clear();
            }
        }
    }
}
