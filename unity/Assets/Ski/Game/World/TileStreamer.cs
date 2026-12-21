using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Mountain;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// stream.mjs: the outer tiles around the core, generated on worker threads (worker.mjs: a fresh Winter per tile,
    /// the wild lift, rim normals from the lifted height function), finished like stream.mjs (the frozen core border
    /// copied verbatim, vertex normals, rim normals, two smoothing passes), uploaded on the main thread, and dropped
    /// once out of reach. Distances are in mountain units.
    /// </summary>
    public sealed class TileStreamer : MonoBehaviour
    {
        /// <summary>Tiles generated at once; the web game runs one worker.</summary>
        public int Workers = 2;

        CoreTerrain core;
        readonly Dictionary<string, GameObject> live = new();
        readonly Dictionary<string, Task<GroundMeshes.Part>> pending = new();
        readonly List<string> scratch = new();
        List<Tiles.Near> wanted = new();
        public int Live => live.Count;

        public static TileStreamer Create(CoreTerrain core)
        {
            var streamer = new GameObject("Tiles").AddComponent<TileStreamer>();
            streamer.core = core;
            return streamer;
        }

        /// <summary>stream()'s returned function: want the tiles within radius + 6 of (x, z); true when every tile
        /// nearer than radius is in.</summary>
        public bool Want(double x, double z, double radius)
        {
            if (!core.Ready) return false;
            wanted = Tiles.TilesNear(core.Axis, x, z, radius + 6);
            scratch.Clear();
            foreach (var key in live.Keys)
                if (!wanted.Exists(t => t.Key == key)) scratch.Add(key);
            foreach (var key in scratch)
            {
                var go = live[key];
                Destroy(go.GetComponent<MeshFilter>().sharedMesh);
                Destroy(go);
                live.Remove(key);
            }
            Pump();
            foreach (var t in wanted)
                if (t.Distance < radius && !live.ContainsKey(t.Key)) return false;
            return true;
        }

        void Update()
        {
            scratch.Clear();
            foreach (var (key, task) in pending)
                if (task.IsCompleted) scratch.Add(key);
            foreach (var key in scratch)
            {
                var task = pending[key];
                pending.Remove(key);
                if (task.IsFaulted)
                {
                    Debug.LogError($"[Ski] Tile {key} failed: {task.Exception?.GetBaseException()}");
                    continue;
                }
                if (!wanted.Exists(t => t.Key == key)) continue;
                live[key] = GroundMeshes.Spawn(transform, GroundMeshes.Upload(task.Result));
            }
            Pump();
        }

        void Pump()
        {
            foreach (var t in wanted)
            {
                if (pending.Count >= Workers) return;
                if (live.ContainsKey(t.Key) || pending.ContainsKey(t.Key)) continue;
                var axis = core.Axis;
                var grid = core.Grid;
                var seed = core.Seed;
                var (i, j, key) = (t.I, t.J, t.Key);
                pending[key] = Task.Run(() => Build(grid, axis, seed, i, j, key));
            }
        }

        static GroundMeshes.Part Build(CoreGrid grid, float[] axis, double seed, int i, int j, string key)
        {
            var xs = Tiles.AxisStrip(axis, i);
            var zs = Tiles.AxisStrip(axis, j);
            // worker.mjs: a fresh generator bounds the lifetime of all procedural snow caches.
            var h = new Winter(seed);
            var wild = new Wild(h);
            var tile = Tiles.Generate(h, wild, xs, zs);
            var p = tile.Positions;
            int n = tile.Nx, m = tile.Nz;
            var rim = new float[p.Length];
            double Lifted(double x, double z) { var l = h.LayersAt(x, z); return l.Bed + wild.Lift(x, z) + l.Depth; }
            for (var b = 0; b < m; b++)
                for (var a = 0; a < n; a++)
                {
                    if (a > 0 && b > 0 && a < n - 1 && b < m - 1) continue;
                    GroundNormals.Rim(Lifted, p[3 * (b * n + a)], p[3 * (b * n + a) + 2], rim, 3 * (b * n + a));
                }
            // stream.mjs: copy the frozen border verbatim, including its Float32 rounding.
            float lo = axis[0], hi = axis[axis.Length - 1];
            for (var v = 0; v < tile.Snow.Length; v++)
            {
                float x = p[v * 3], z = p[v * 3 + 2];
                if (x < lo || z < lo || x > hi || z > hi) continue;
                var index = Array.IndexOf(axis, x) + axis.Length * Array.IndexOf(axis, z);
                p[v * 3 + 1] = grid.Height(index);
                tile.Snow[v] = grid.Snow(index);
            }
            var normals = GroundNormals.Compute(p, tile.Indices);
            for (var v = 0; v < rim.Length; v += 3)
                if (rim[v] != 0 || rim[v + 1] != 0 || rim[v + 2] != 0)
                {
                    normals[v] = rim[v]; normals[v + 1] = rim[v + 1]; normals[v + 2] = rim[v + 2];
                }
            GroundNormals.Smooth(p, tile.Indices, normals, 2);
            var map = new int[tile.Snow.Length];
            for (var v = 0; v < map.Length; v++) map[v] = v;
            return GroundMeshes.Convert("Tile " + key, p, normals, tile.Snow, map, tile.Indices);
        }

        void OnDestroy()
        {
            foreach (var go in live.Values)
                if (go != null) Destroy(go.GetComponent<MeshFilter>().sharedMesh);
        }
    }
}
