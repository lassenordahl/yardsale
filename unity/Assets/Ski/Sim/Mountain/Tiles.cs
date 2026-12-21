using System;
using System.Collections.Generic;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// tiles.mjs: the outer tiles around the core. Within the original patch use its nonuniform vertex spacing on both
    /// axes; beyond it, strips 4 units wide with 24 subdivisions. Tile (i, j) for i, j in [0, 15) is the core itself.
    /// </summary>
    public static class Tiles
    {
        public const int Strips = 15, Width = 4, Subdivisions = 24;

        public static float[] AxisStrip(float[] axis, int k)
        {
            if (k >= 0 && k < Strips)
            {
                int Start(int i) => (int)JsMath.Round((axis.Length - 1) * (double)i / Strips);
                int a = Start(k), b = Start(k + 1) + 1;
                var slice = new float[b - a];
                Array.Copy(axis, a, slice, 0, slice.Length);
                return slice;
            }
            var low = k < 0;
            double edge = low ? axis[0] : axis[axis.Length - 1];
            var strip = new float[Subdivisions + 1];
            for (var i = 0; i <= Subdivisions; i++)
                strip[i] = (float)(edge + Width * ((low ? k : k - Strips) + (double)i / Subdivisions));
            return strip;
        }

        public struct Near
        {
            public int I, J;
            public double Distance;
            public string Key => I + ":" + J;
            /// <summary>The tile as one number, for lookups that should not build strings.</summary>
            public long Id => ((long)I << 32) | (uint)J;
        }

        /// <summary>The first and last values of <see cref="AxisStrip"/>(axis, k), without building it.</summary>
        static void StripEnds(float[] axis, int k, out float first, out float last)
        {
            if (k >= 0 && k < Strips)
            {
                first = axis[(int)JsMath.Round((axis.Length - 1) * (double)k / Strips)];
                last = axis[(int)JsMath.Round((axis.Length - 1) * (double)(k + 1) / Strips)];
                return;
            }
            var low = k < 0;
            double edge = low ? axis[0] : axis[axis.Length - 1];
            var kk = low ? k : k - Strips;
            first = (float)(edge + Width * (kk + 0.0 / Subdivisions));
            last = (float)(edge + Width * (kk + (double)Subdivisions / Subdivisions));
        }

        static void StripsNear(float[] axis, double value, double radius, List<(int, double)> result)
        {
            result.Clear();
            double first = axis[0], last = axis[axis.Length - 1];
            var lo = (int)Math.Min(0, Math.Floor((value - radius - first) / Width));
            var hi = (int)Math.Max(Strips - 1, Strips + Math.Floor((value + radius - last) / Width));
            if (value - radius < first)
                for (var i = lo; i <= Math.Min(-1, Math.Floor((value + radius - first) / Width)); i++) Test(axis, value, radius, i, result);
            for (var i = 0; i < Strips; i++) Test(axis, value, radius, i, result);
            if (value + radius > last)
                for (var i = (int)Math.Max(Strips, Strips + Math.Floor((value - radius - last) / Width)); i <= hi; i++) Test(axis, value, radius, i, result);
        }

        static void Test(float[] axis, double value, double radius, int i, List<(int, double)> result)
        {
            StripEnds(axis, i, out var a0, out var a1);
            var d = JsMath.Max(JsMath.Max(0, a0 - value), value - a1);
            if (d < radius) result.Add((i, d));
        }

        sealed class ByDistance : IComparer<Near>
        {
            public static readonly ByDistance Instance = new();
            public int Compare(Near a, Near b) => a.Distance.CompareTo(b.Distance);
        }

        [ThreadStatic] static List<(int, double)> xsNear, zsNear;

        /// <summary>The outer tiles within radius of (x, z), nearest first.</summary>
        public static List<Near> TilesNear(float[] axis, double x, double z, double radius) =>
            TilesNear(axis, x, z, radius, new List<Near>());

        /// <summary><see cref="TilesNear(float[], double, double, double)"/> into a list the caller keeps.</summary>
        public static List<Near> TilesNear(float[] axis, double x, double z, double radius, List<Near> result)
        {
            result.Clear();
            var xs = xsNear ??= new List<(int, double)>();
            var zs = zsNear ??= new List<(int, double)>();
            StripsNear(axis, z, radius, zs);
            StripsNear(axis, x, radius, xs);
            foreach (var (i, dx) in xs)
                foreach (var (j, dz) in zs)
                {
                    if (i >= 0 && i < Strips && j >= 0 && j < Strips) continue;
                    var distance = JsMath.Hypot(dx, dz);
                    if (distance < radius) result.Add(new Near { I = i, J = j, Distance = distance });
                }
            result.Sort(ByDistance.Instance);
            return result;
        }

        public sealed class Tile
        {
            public float[] Positions, Snow;
            public int[] Indices;
            public int Nx, Nz;
        }

        /// <summary>generate(H, xs, zs) plus the worker's wild lift: heights from H.layers raised by the wild field.</summary>
        /// <param name="into">A tile to reuse when it has the same size (workers keep one), or null.</param>
        public static Tile Generate(Winter H, Wild wild, float[] xs, float[] zs, Tile into = null)
        {
            int n = xs.Length, m = zs.Length, size = n * m;
            var tile = into != null && into.Positions.Length == size * 3 && into.Indices.Length == 6 * (n - 1) * (m - 1)
                ? into
                : new Tile { Positions = new float[size * 3], Snow = new float[size], Indices = new int[6 * (n - 1) * (m - 1)] };
            tile.Nx = n;
            tile.Nz = m;
            var k = 0;
            for (var j = 0; j < m; j++)
                for (var i = 0; i < n; i++)
                {
                    double x = xs[i], z = zs[j];
                    var a = j * n + i;
                    var l = H.LayersAt(x, z);
                    tile.Positions[a * 3] = (float)x;
                    tile.Positions[a * 3 + 1] = (float)(l.Bed + l.Depth);
                    tile.Positions[a * 3 + 2] = (float)z;
                    tile.Snow[a] = (float)l.Depth;
                    if (i != 0 && j != 0)
                    {
                        tile.Indices[k++] = a - n - 1; tile.Indices[k++] = a - 1; tile.Indices[k++] = a - n;
                        tile.Indices[k++] = a - 1; tile.Indices[k++] = a; tile.Indices[k++] = a - n;
                    }
                }
            if (wild != null)
                for (var v = 0; v < tile.Positions.Length; v += 3)
                    tile.Positions[v + 1] = (float)(tile.Positions[v + 1] + wild.Lift(tile.Positions[v], tile.Positions[v + 2]));
            return tile;
        }
    }
}
