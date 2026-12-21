using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Ski.Sim.Mountain;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The 512² core (view.js unpack + world.mjs rimNormals/smoothNormals), loaded from StreamingAssets/ski/winter.bin
    /// for seed 178 or regenerated for other seeds, normals worked out once over the whole grid on a worker thread,
    /// then cut into chunks of <see cref="Chunk"/>² cells so each can be culled.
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

        IEnumerator Start()
        {
            var seed = Seed;
            var path = Path.Combine(Application.streamingAssetsPath, "ski", "winter.bin");
            var work = Task.Run(() => Prepare(seed, path));
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted)
            {
                Failure = work.Exception?.GetBaseException().ToString();
                Debug.LogError("[Ski] Core terrain failed: " + Failure);
                yield break;
            }
            var (grid, parts) = work.Result;
            Grid = grid;
            Axis = grid.AxisCopy();
            foreach (var part in parts) GroundMeshes.Spawn(transform, GroundMeshes.Upload(part, keepReadable: false));
            Ready = true;
        }

        static (CoreGrid, List<GroundMeshes.Part>) Prepare(double seed, string path)
        {
            var started = DateTime.UtcNow;
            CoreGrid grid;
            var winter = new Winter(seed);
            if (seed == 178) grid = CoreGrid.FromBytes(File.ReadAllBytes(path));
            else
            {
                var axis = CoreGrid.FromBytes(File.ReadAllBytes(path)).AxisCopy();
                var data = CoreGrid.Blank(axis);
                Ski.Sim.Mountain.Terrain.Regenerate(data, seed, winter);
                grid = new CoreGrid(data);
            }
            grid.Unpack(out var p, out var idx);
            var normals = GroundNormals.Compute(p, idx);
            GroundNormals.RimAll(p, normals, (x, z) => { var l = winter.LayersAt(x, z); return l.Bed + l.Depth; });
            GroundNormals.Smooth(p, idx, normals, 2);
            var snow = new float[CoreGrid.Vertices];
            Array.Copy(grid.Data, CoreGrid.N + CoreGrid.Vertices, snow, 0, snow.Length);
            var parts = new List<GroundMeshes.Part>();
            const int n = CoreGrid.N, cells = n - 1;
            for (var cz = 0; cz < cells; cz += Chunk)
                for (var cx = 0; cx < cells; cx += Chunk)
                    parts.Add(Cut(p, normals, snow, cx, cz, Math.Min(Chunk, cells - cx), Math.Min(Chunk, cells - cz)));
            Debug.Log($"[Ski] Core seed {seed}: {parts.Count} chunks in {(DateTime.UtcNow - started).TotalMilliseconds:0} ms.");
            return (grid, parts);
        }

        /// <summary>Cells [cx, cx+w) × [cz, cz+h): their corner and centre vertices and four faces each, as core.mjs.</summary>
        static GroundMeshes.Part Cut(float[] p, float[] normals, float[] snow, int cx, int cz, int w, int h)
        {
            const int n = CoreGrid.N;
            int corners = (w + 1) * (h + 1);
            var map = new int[corners + w * h];
            for (var z = 0; z <= h; z++)
                for (var x = 0; x <= w; x++) map[z * (w + 1) + x] = (cz + z) * n + cx + x;
            for (var z = 0; z < h; z++)
                for (var x = 0; x < w; x++) map[corners + z * w + x] = CoreGrid.Centre(cx + x, cz + z);
            var tris = new int[w * h * 12];
            for (var z = 0; z < h; z++)
                for (var x = 0; x < w; x++)
                {
                    int a = z * (w + 1) + x, b = a + w + 1, m = corners + z * w + x, k = (z * w + x) * 12;
                    tris[k] = a; tris[k + 1] = b; tris[k + 2] = m;
                    tris[k + 3] = b; tris[k + 4] = b + 1; tris[k + 5] = m;
                    tris[k + 6] = b + 1; tris[k + 7] = a + 1; tris[k + 8] = m;
                    tris[k + 9] = a + 1; tris[k + 10] = a; tris[k + 11] = m;
                }
            return GroundMeshes.Convert($"Core {cx / Chunk},{cz / Chunk}", p, normals, snow, map, map.Length, tris, tris.Length);
        }

        /// <summary>The core's corner height at grid index (i, j), for tiles that copy the frozen border.</summary>
        public float CornerHeight(int i, int j) => Grid.Height(j * CoreGrid.N + i);
        public float CornerSnow(int i, int j) => Grid.Snow(j * CoreGrid.N + i);
    }
}
