using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Mountain;
using Unity.Profiling;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// stream.mjs: the outer tiles around the core, generated on worker threads (worker.mjs: Winter, the wild lift,
    /// rim normals from the lifted height function), finished like stream.mjs (the frozen core border copied verbatim,
    /// vertex normals, rim normals, two smoothing passes), uploaded on the main thread, and put away once out of reach.
    /// Distances are in mountain units.
    ///
    /// Made to stream all day without garbage: each worker keeps its own generator and buffers (worker.mjs makes a fresh
    /// generator per tile to bound its caches; here they are trimmed instead, which samples the same), tiles leaving
    /// reach go back to a pool of GameObjects and meshes, and the wanted set is only worked out again once the focus
    /// has moved.
    /// </summary>
    public sealed class TileStreamer : MonoBehaviour
    {
        static readonly ProfilerMarker WantMarker = new("Ski.Tiles.Want");
        static readonly ProfilerMarker PlanMarker = new("Ski.Tiles.Plan");
        static readonly ProfilerMarker UploadMarker = new("Ski.Tiles.Upload");

        /// <summary>Memo entries a worker's generator keeps between tiles: neighbouring tiles share knots, and a small
        /// cache stays fast (measured: 18 ms a tile at 20k against 34 ms at 250k and 64 ms starting fresh).</summary>
        const int KitCache = 20_000;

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
            public List<int> RampIdx;
        }

        /// <summary>The mountain's groves: each tile's trees go in under its key while it is live.</summary>
        public Ski.Sim.World.Groves Groves;
        static Material rampMaterial;

        CoreTerrain core;
        readonly Dictionary<long, LiveTile> live = new();
        readonly Dictionary<long, Task<Built>> pending = new();
        readonly Stack<LiveTile> spare = new();
        readonly HashSet<long> wantedIds = new();
        readonly List<long> scratch = new();
        readonly List<Tiles.Near> wanted = new();
        double planX = double.NaN, planZ, planRadius;
        public int Live => live.Count;

        /// <summary>One worker's kit: a generator for the seed and every buffer a tile needs, reused tile after tile.</summary>
        sealed class Kit
        {
            public readonly Winter H;
            public readonly Wild Wild;
            public readonly Func<double, double, double> Lifted;
            public Tiles.Tile Tile;
            public float[] Rim, Normals, Sum;
            public bool[] Pinned;

            public Kit(double seed)
            {
                H = new Winter(seed);
                Wild = new Wild(H);
                Lifted = (x, z) => { var l = H.LayersAt(x, z); return l.Bed + Wild.Lift(x, z) + l.Depth; };
            }

            public static float[] Buffer(ref float[] a, int length)
            {
                if (a == null || a.Length != length) a = new float[length];
                return a;
            }
        }

        readonly ConcurrentBag<Kit> kits = new();

        public static TileStreamer Create(CoreTerrain core)
        {
            var streamer = new GameObject("Tiles").AddComponent<TileStreamer>();
            streamer.core = core;
            streamer.Workers = Math.Clamp(SystemInfo.processorCount - 2, 2, 4);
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
            }
        }

        void Update()
        {
            using var _ = UploadMarker.Auto();
            scratch.Clear();
            foreach (var pair in pending)
                if (pair.Value.IsCompleted && scratch.Count < UploadsPerFrame) scratch.Add(pair.Key);
            foreach (var id in scratch)
            {
                var task = pending[id];
                pending.Remove(id);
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
                    if (rampMaterial == null)
                    {
                        var paint = Resources.Load<Texture2D>("Textures/RampPaint");
                        paint.wrapMode = TextureWrapMode.Clamp;
                        rampMaterial = new Material(Resources.Load<Shader>("Shaders/Ramp")) { name = "Ramp" };
                        rampMaterial.SetTexture("_Paint", paint);
                    }
                    tile.Ramps = MountainMesh.Spawn(tile.Go.transform.parent, MountainMesh.Build("Tile kicker", built.RampPos, built.RampIdx, built.RampUv, built.RampWeight), rampMaterial);
                }
                live[id] = tile;
                Groves?.Set(GroveKey(id), built.Trees);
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
                var grid = core.Grid;
                var seed = core.Seed;
                var (i, j) = (t.I, t.J);
                pending[t.Id] = Task.Run(() => Build(grid, axis, seed, i, j));
            }
        }

        static string GroveKey(long id) => "tile " + (id >> 32) + ":" + (int)id;

        Built Build(CoreGrid grid, float[] axis, double seed, int i, int j)
        {
            if (!kits.TryTake(out var kit) || kit.H.WorldSeed != seed) kit = new Kit(seed);
            try
            {
                var xs = Tiles.AxisStrip(axis, i);
                var zs = Tiles.AxisStrip(axis, j);
                var tile = kit.Tile = Tiles.Generate(kit.H, kit.Wild, xs, zs, kit.Tile);
                var p = tile.Positions;
                int n = tile.Nx, m = tile.Nz, count = n * m;
                // worker.mjs: the districts' runs cut into the tile (groom.mjs gradeTile).
                var groom = Ski.Sim.World.Groom.GradeTile(p, tile.Snow, kit.H.Surface, seed);
                var rim = Kit.Buffer(ref kit.Rim, p.Length);
                Array.Clear(rim, 0, rim.Length);
                for (var b = 0; b < m; b++)
                    for (var a = 0; a < n; a++)
                    {
                        if (a > 0 && b > 0 && a < n - 1 && b < m - 1) continue;
                        GroundNormals.Rim(kit.Lifted, p[3 * (b * n + a)], p[3 * (b * n + a) + 2], rim, 3 * (b * n + a));
                    }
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
                kit.H.TrimCaches(KitCache);
                kit.Wild.TrimCaches();
                // stream.mjs: the tile's stands (none on the line of a knoll, a drop or a kicker), then its kicker, clear of
                // them and of anything packed.
                var stands = new List<Ski.Sim.World.Tree>();
                Ski.Sim.World.Trees.Stands(p, normals, tile.Snow, groom, stands);
                stands.RemoveAll(t => kit.Wild.Clear(t.X, t.Z));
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
                var g = new Ski.Sim.World.GroundMesh { Position = p, Snow = tile.Snow, Index = tile.Indices };
                var ramps = Ski.Sim.World.Ramps.TileSites(g, treeSpots, (x, z) => (z < -30 && z > -39 && Math.Abs(x - 4.5) < 4) || Packed(x, z));
                if (ramps.Count > 0)
                {
                    built.RampPos = new List<float>(); built.RampUv = new List<float>(); built.RampWeight = new List<float>(); built.RampIdx = new List<int>();
                    Ski.Sim.World.Ramps.Geometry(g, ramps, false, built.RampPos, built.RampUv, built.RampWeight, built.RampIdx);
                }
                built.Part = GroundMeshes.Convert("Tile", p, normals, tile.Snow, null, count, tile.Indices, tile.Indices.Length, groom);
                return built;
            }
            finally
            {
                kits.Add(kit);
            }
        }

        void OnDestroy()
        {
            foreach (var tile in live.Values)
                if (tile.Mesh != null) Destroy(tile.Mesh);
            foreach (var tile in spare)
                if (tile.Mesh != null) Destroy(tile.Mesh);
            foreach (var task in pending.Values)
                task.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Part.Release(); });
        }
    }
}
