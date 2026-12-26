using System;
using Ski.Sim.Mountain;

namespace Ski.BurstTerrain
{
    /// <summary>A wild feature, by value (<see cref="Wild.Feature"/>); <see cref="Kind"/> -1 is an empty cell.</summary>
    public struct Feature
    {
        public const int Knoll = 0, Kicker = 1, Drop = 2, Rollers = 3, Pillows = 4;
        public int Kind, I, J;
        public double X, Z, Dx, Dz, Grade, Size;
    }

    /// <summary><see cref="Wild"/> over this generator's own snow height, for the tile workers.</summary>
    public unsafe partial struct WinterB
    {
        const double CELL = Wild.CELL, WildCore = Wild.CORE, REACH = Wild.REACH;
        static readonly int[] kinds = { Feature.Knoll, Feature.Kicker, Feature.Drop, Feature.Rollers, Feature.Pillows, Feature.Knoll, Feature.Kicker, Feature.Drop };

        static readonly double[] even = { -1.5, 1.5 }, along = { -1.2, 0, 1.2, 2.4 }, across = { -.8, .8 };

        /// <summary><see cref="Wild.Hash"/>, here so Burst never touches the managed Wild class.</summary>
        public static double WildHash(int i, int j, int k)
        {
            unchecked
            {
                var a = i * 374761393 + j * 668265263 + (k + 1) * (int)2246822519u;
                a = (a ^ (int)((uint)a >> 13)) * 1274126177;
                return (uint)(a ^ (int)((uint)a >> 16)) / 4294967296.0;
            }
        }

        static double Clamp01(double v) => MathsB.Max(0, MathsB.Min(1, v));
        static double WildEase(double t) { t = Clamp01(t); return t * t * (3 - 2 * t); }

        static double Shape(in Feature f, double s, double q)
        {
            double k = f.Size, g = f.Grade;
            switch (f.Kind)
            {
                case Feature.Knoll:
                {
                    double L = 1.1 * k, H = MathsB.Min(.42, L * (g + .22) / 1.5);
                    return H * WildEase(1 - MathsB.Hypot(s / (s < 0 ? L : 1.25 * k), q / (1.2 * k)));
                }
                case Feature.Kicker:
                {
                    double L = 1.3 * k, H = MathsB.Min(.4, L * (g + .25) * .5), W = .62 * k;
                    var side = WildEase((W - Math.Abs(q)) / .3);
                    if (s <= -L || s >= .5) return 0;
                    return side * H * (s < 0 ? MathsB.Square(1 + s / L) : 1 - WildEase(s / .5));
                }
                case Feature.Drop:
                {
                    double L = 2.2 * k, H = MathsB.Min(.36, .6 * g * L), W = 1.3 * k;
                    var side = WildEase((W - Math.Abs(q)) / .5);
                    if (s <= -L || s >= .55) return 0;
                    return side * H * (s < 0 ? WildEase(1 + s / L) : 1 - WildEase(s / .55));
                }
                case Feature.Rollers:
                {
                    double L = 3.3, e = (s + L / 2) / L;
                    if (e <= 0 || e >= 1) return 0;
                    return .11 * k * .5 * (1 - MathsB.Cos(6 * Math.PI * e)) * WildEase((1.05 - Math.Abs(q)) / .4);
                }
            }
            double y = 0;
            for (var n = 0; n < 6; n++)
            {
                double a = 6.2832 * WildHash(f.I, f.J, 10 + n), r = .35 + 1.2 * WildHash(f.I, f.J, 20 + n);
                y = MathsB.Max(y, (.1 + .06 * WildHash(f.I, f.J, 30 + n)) * WildEase(1 - MathsB.Hypot(s - r * MathsB.Cos(a), q - r * MathsB.Sin(a)) / .5));
            }
            return y;
        }

        /// <summary>The feature in a cell, Kind -1 if none.</summary>
        public Feature Cell(int i, int j, ref WinterCache cache)
        {
            if (cache.Window != null && cache.Window->Cell(i, j, out var known)) return known;
            var key = ((long)i << 32) | (uint)j;
            if (cache.Cells.TryGet(key, out var cached)) return cached;
            var f = BuildCell(i, j, ref cache);
            cache.Cells.Set(key, f);
            return f;
        }

        Feature BuildCell(int i, int j, ref WinterCache cache)
        {
            var none = new Feature { Kind = -1, I = i, J = j };
            if (WildHash(i, j, 0) > .9) return none;
            double x = (i + .25 + .5 * WildHash(i, j, 1)) * CELL, z = (j + .25 + .5 * WildHash(i, j, 2)) * CELL;
            if (MathsB.Max(Math.Abs(x), Math.Abs(z)) < WildCore) return none;
            if (z < -27 && z > -42 && x > -2.5 && x < 11.5) return none;
            const double e = .8;
            double gx = Surface(x - e, z, ref cache) - Surface(x + e, z, ref cache), gz = Surface(x, z - e, ref cache) - Surface(x, z + e, ref cache);
            double d = MathsB.Hypot(gx, gz), grade = d / (2 * e);
            if (grade < .16 || grade > 1.15) return none;
            double dx = gx / d, dz = gz / d, y0 = Surface(x, z, ref cache);
            for (var k = 0; k < even.Length; k++)
            {
                var s = even[k];
                if (Math.Abs(Surface(x + dx * s, z + dz * s, ref cache) - (y0 - grade * s)) > .3 + .3 * grade) return none;
            }
            for (var k = 0; k < along.Length; k++)
            {
                var s = along[k];
                if (LayersAt(x + dx * s, z + dz * s, ref cache).Depth < .06) return none;
            }
            for (var k = 0; k < across.Length; k++)
            {
                var q = across[k];
                if (LayersAt(x + dz * q, z - dx * q, ref cache).Depth < .05) return none;
            }
            return new Feature
            {
                Kind = kinds[(int)Math.Floor(WildHash(i, j, 3) * kinds.Length)], X = x, Z = z, Dx = dx, Dz = dz, Grade = grade,
                Size = .8 + .45 * WildHash(i, j, 4), I = i, J = j,
            };
        }

        static bool InsideWildCore(double x, double z) => MathsB.Max(Math.Abs(x), Math.Abs(z)) < WildCore - REACH;

        /// <summary>How far a wild feature lifts the snow at (x, z).</summary>
        public double Lift(double x, double z, ref WinterCache cache)
        {
            if (InsideWildCore(x, z)) return 0;
            double y = 0;
            int i0 = (int)Math.Floor((x - REACH) / CELL), i1 = (int)Math.Floor((x + REACH) / CELL);
            int j0 = (int)Math.Floor((z - REACH) / CELL), j1 = (int)Math.Floor((z + REACH) / CELL);
            for (var i = i0; i <= i1; i++)
                for (var j = j0; j <= j1; j++)
                {
                    var f = Cell(i, j, ref cache);
                    if (f.Kind < 0) continue;
                    double rx = x - f.X, rz = z - f.Z;
                    if (rx * rx + rz * rz < REACH * REACH) y += Shape(f, rx * f.Dx + rz * f.Dz, rx * f.Dz - rz * f.Dx);
                }
            return y;
        }

        /// <summary>The worker's lifted height (TileStreamer's Kit.Lifted): bed, then the lift, then the snow.</summary>
        public double Lifted(double x, double z, ref WinterCache cache)
        {
            var l = LayersAt(x, z, ref cache);
            return l.Bed + Lift(x, z, ref cache) + l.Depth;
        }

        // ---- the tile worker's samples ----

        /// <summary>
        /// One vertex of <see cref="Tiles.Generate"/> with the wild lift: the height (Float32, then lifted and rounded
        /// again, as the worker does) and the snow depth.
        /// </summary>
        public void TileVertex(float x, float z, ref WinterCache cache, out float height, out float snow)
        {
            var l = LayersAt(x, z, ref cache);
            var y = (float)(l.Bed + l.Depth);
            snow = (float)l.Depth;
            height = (float)(y + Lift(x, z, ref cache));
        }

        /// <summary><see cref="GroundNormals.Rim"/> over <see cref="Lifted"/>: the rim normal at (x, z).</summary>
        public void RimNormal(double x, double z, ref WinterCache cache, out float nx, out float ny, out float nz)
        {
            double sx = 0, sz = 0;
            for (var k = 0; k < 2; k++)
            {
                var e = k == 0 ? .17 : .34;
                sx += (Lifted(x - e, z, ref cache) - Lifted(x + e, z, ref cache)) / (2 * e);
                sz += (Lifted(x, z - e, ref cache) - Lifted(x, z + e, ref cache)) / (2 * e);
            }
            sx /= 2; sz /= 2;
            var l = MathsB.Hypot(sx, 1, sz);
            nx = (float)(sx / l); ny = (float)(1 / l); nz = (float)(sz / l);
        }

        // ---- regenerate ----

        static double Coord(double x)
        {
            const double step = 9.0 / 105;
            var i = MathsB.Round((x + 4.5) / step);
            return i >= 0 && i <= 105 ? x : i * step - 4.5;
        }

        bool PowderEligible(double x, double z, ref WinterCache cache)
        {
            var locals = stackalloc LocalB[MostLocals];
            var n = Nearby(x, z, locals, ref cache);
            for (var k = 0; k < n; k++)
                if (locals[k].Site.Seed == Powder.Seed && PowderWeight(locals[k].T, locals[k].Q) > 0) return true;
            return false;
        }

        /// <summary>
        /// One row of <see cref="Terrain.Regenerate"/>: <paramref name="data"/> is the winter.bin layout (axis, heights,
        /// snow) of a grid <paramref name="n"/> wide; row j's corners and the cell centres below them.
        /// </summary>
        public void RegenerateRow(float* data, int n, int j, ref WinterCache cache)
        {
            var count = n * n + (n - 1) * (n - 1);
            for (var i = 0; i < n; i++)
            {
                double x = data[i], z = data[j];
                var a = RawLayers(Coord(x), Coord(z), ref cache);
                if (HasPowder != 0 && MathsB.Hypot(x - Powder.X, z - Powder.Z) < 5 && (double)(float)a.Depth >= .025 && PowderEligible(x, z, ref cache))
                {
                    var b = LayersAt(x, z, ref cache);
                    if ((float)b.Depth != (float)a.Depth) a = b;
                }
                var at = j * n + i;
                data[n + at] = (float)(a.Bed + a.Depth);
                data[n + count + at] = (float)a.Depth;
                if (i < n - 1 && j < n - 1)
                {
                    var c = LayersAt(MathsB.Fround((x + data[i + 1]) / 2), MathsB.Fround((z + data[j + 1]) / 2), ref cache);
                    var mid = n * n + j * (n - 1) + i;
                    data[n + mid] = (float)(c.Bed + c.Depth);
                    data[n + count + mid] = (float)c.Depth;
                }
            }
        }
    }
}
