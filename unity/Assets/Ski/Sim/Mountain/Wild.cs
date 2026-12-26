using System;
using System.Collections.Generic;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// wild.mjs: things to ski in the open snow of the outer mountain (knolls, wind-lip drops, natural kickers, rollers
    /// and pillow fields), one per hashed 4.6-unit cell where the pitch is even. Each is a smooth lift added to the
    /// height function, so tiles, the skier and the signposts all get the same ground. Nothing here touches the core.
    /// </summary>
    public sealed class Wild
    {
        public const double CELL = 4.6, CORE = 33.5, REACH = 3.4;
        static readonly string[] KINDS = { "Knoll", "Kicker", "Drop", "Rollers", "Pillows", "Knoll", "Kicker", "Drop" };

        public sealed class Feature
        {
            public string Kind;
            public double X, Z, Dx, Dz, Grade, Size;
            public int I, J;
            /// <summary>The snow's height there where a <see cref="WildScout"/> has worked it out; else NaN.</summary>
            public double Y = double.NaN;
        }

        readonly Func<double, double, double> h;
        readonly Func<double, double, Layers> layers;
        readonly Dictionary<long, Feature> cells = new();

        static double Clamp(double v, double a = 0, double b = 1) => JsMath.Max(a, JsMath.Min(b, v));
        static double Ease(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }

        public static double Hash(int i, int j, int k)
        {
            unchecked
            {
                var a = i * 374761393 + j * 668265263 + (k + 1) * (int)2246822519u;
                a = (a ^ (int)((uint)a >> 13)) * 1274126177;
                return (uint)(a ^ (int)((uint)a >> 16)) / 4294967296.0;
            }
        }

        /// <summary>wildField(h): h is the ungroomed snow height; layers (h.layers) rejects features on rock.</summary>
        public Wild(Func<double, double, double> height, Func<double, double, Layers> layersAt = null)
        {
            h = height;
            layers = layersAt;
        }

        public Wild(Winter winter) : this(winter.Surface, winter.LayersAt) { }

        /// <summary>Empty the feature memo past <paramref name="max"/> cells (see <see cref="Winter.TrimCaches"/>).</summary>
        public void TrimCaches(int max = 20_000)
        {
            if (cells.Count > max) cells.Clear();
        }

        // The lift of one feature at s down the fall line from its centre and q across it.
        static double Shape(Feature f, double s, double q)
        {
            double k = f.Size, g = f.Grade;
            switch (f.Kind)
            {
                case "Knoll":
                {
                    // A real hill in the hill: its uphill face climbs, its far side falls away under the skis.
                    double L = 1.1 * k, H = JsMath.Min(.42, L * (g + .22) / 1.5);
                    return H * Ease(1 - JsMath.Hypot(s / (s < 0 ? L : 1.25 * k), q / (1.2 * k)));
                }
                case "Kicker":
                {
                    double L = 1.3 * k, H = JsMath.Min(.4, L * (g + .25) * .5), W = .62 * k;
                    var side = Ease((W - Math.Abs(q)) / .3);
                    if (s <= -L || s >= .5) return 0;
                    return side * H * (s < 0 ? JsMath.Pow(1 + s / L, 2) : 1 - Ease(s / .5));
                }
                case "Drop":
                {
                    // Snow built out level over the slope, ending in a step.
                    double L = 2.2 * k, H = JsMath.Min(.36, .6 * g * L), W = 1.3 * k;
                    var side = Ease((W - Math.Abs(q)) / .5);
                    if (s <= -L || s >= .55) return 0;
                    return side * H * (s < 0 ? Ease(1 + s / L) : 1 - Ease(s / .55));
                }
                case "Rollers":
                {
                    double L = 3.3, e = (s + L / 2) / L;
                    if (e <= 0 || e >= 1) return 0;
                    return .11 * k * .5 * (1 - JsMath.Cos(6 * Math.PI * e)) * Ease((1.05 - Math.Abs(q)) / .4);
                }
            }
            // Pillows: a handful of small rounded drifts.
            double y = 0;
            for (var n = 0; n < 6; n++)
            {
                double a = 6.2832 * Hash(f.I, f.J, 10 + n), r = .35 + 1.2 * Hash(f.I, f.J, 20 + n);
                y = JsMath.Max(y, (.1 + .06 * Hash(f.I, f.J, 30 + n)) * Ease(1 - JsMath.Hypot(s - r * JsMath.Cos(a), q - r * JsMath.Sin(a)) / .5));
            }
            return y;
        }

        static readonly double[] even = { -1.5, 1.5 }, along = { -1.2, 0, 1.2, 2.4 }, across = { -.8, .8 };

        public Feature Cell(int i, int j)
        {
            var key = (long)i * 8192 + j;
            if (cells.TryGetValue(key, out var cached)) return cached;
            // The whole mountain is some 1,200 cells. At 900 they were all thrown away and those in sight worked out again: 1.5 s.
            if (cells.Count > 4000) cells.Clear();
            var f = Build(i, j);
            cells[key] = f;
            return f;
        }

        /// <summary>A cell worked out on another thread by a field of the same ground.</summary>
        internal void Adopt(int i, int j, Feature f) => cells[(long)i * 8192 + j] = f;

        Feature Build(int i, int j)
        {
            if (Hash(i, j, 0) > .9) return null;
            double x = (i + .25 + .5 * Hash(i, j, 1)) * CELL, z = (j + .25 + .5 * Hash(i, j, 2)) * CELL;
            if (JsMath.Max(Math.Abs(x), Math.Abs(z)) < CORE) return null;
            // The refined ledge on the north face keeps its own ground.
            if (z < -27 && z > -42 && x > -2.5 && x < 11.5) return null;
            const double e = .8;
            double gx = h(x - e, z) - h(x + e, z), gz = h(x, z - e) - h(x, z + e), d = JsMath.Hypot(gx, gz), grade = d / (2 * e);
            if (grade < .16 || grade > 1.15) return null;
            double dx = gx / d, dz = gz / d, y0 = h(x, z);
            // An even pitch above and below, or it is half buried in one place and hung in the air in another.
            foreach (var s in even)
                if (Math.Abs(h(x + dx * s, z + dz * s) - (y0 - grade * s)) > .3 + .3 * grade) return null;
            // And snow on it, the landing included: none of these is built on rock.
            if (layers != null)
            {
                foreach (var s in along) if (layers(x + dx * s, z + dz * s).Depth < .06) return null;
                foreach (var q in across) if (layers(x + dz * q, z - dx * q).Depth < .05) return null;
            }
            return new Feature
            {
                Kind = KINDS[(int)Math.Floor(Hash(i, j, 3) * KINDS.Length)], X = x, Z = z, Dx = dx, Dz = dz, Grade = grade,
                Size = .8 + .45 * Hash(i, j, 4), I = i, J = j,
            };
        }

        static bool Inside(double x, double z) => JsMath.Max(Math.Abs(x), Math.Abs(z)) < CORE - REACH;

        /// <summary>How far the ground is raised at (x, z).</summary>
        public double Lift(double x, double z)
        {
            if (Inside(x, z)) return 0;
            double y = 0;
            int i0 = (int)Math.Floor((x - REACH) / CELL), i1 = (int)Math.Floor((x + REACH) / CELL);
            int j0 = (int)Math.Floor((z - REACH) / CELL), j1 = (int)Math.Floor((z + REACH) / CELL);
            for (var i = i0; i <= i1; i++)
                for (var j = j0; j <= j1; j++)
                {
                    var f = Cell(i, j);
                    if (f == null) continue;
                    double rx = x - f.X, rz = z - f.Z;
                    if (rx * rx + rz * rz < REACH * REACH) y += Shape(f, rx * f.Dx + rz * f.Dz, rx * f.Dz - rz * f.Dx);
                }
            return y;
        }

        /// <summary>
        /// The lift as the tile meshes draw it: sampled at their grid points (every 4/24 of a unit beyond the core, on the
        /// core's own axis within its span) with flat triangles between, so the skis stay on the drawn snow.
        /// </summary>
        public Func<double, double, double> Drawn(float[] axis)
        {
            double lo = axis[0], hi = axis[axis.Length - 1];
            const double step = 4.0 / 24;
            (double, double) Span(double v)
            {
                if (v >= hi) { var a = hi + Math.Floor((v - hi) / step) * step; return (a, a + step); }
                if (v < lo) { var b = lo - Math.Floor((lo - v) / step) * step; return (b - step, b); }
                int i = 0, j = axis.Length - 1;
                while (j - i > 1) { var m = (i + j) >> 1; if (axis[m] <= v) i = m; else j = m; }
                return (axis[i], axis[j]);
            }
            return (x, z) =>
            {
                if (Inside(x, z)) return 0;
                var (x0, x1) = Span(x);
                var (z0, z1) = Span(z);
                double u = (x - x0) / (x1 - x0), v = (z - z0) / (z1 - z0);
                double b = Lift(x1, z0), c = Lift(x0, z1);
                if (u + v < 1) { var a = Lift(x0, z0); return a + (b - a) * u + (c - a) * v; }
                var d = Lift(x1, z1);
                return d + (c - d) * (1 - u) + (b - d) * (1 - v);
            };
        }

        /// <summary>The features within r of (x, z).</summary>
        public List<Feature> Near(double x, double z, double r) => Near(x, z, r, new List<Feature>());

        /// <summary>Near, into a list the caller keeps (the signposts look every 250 ms). M9 shell.</summary>
        public List<Feature> Near(double x, double z, double r, List<Feature> output)
        {
            output.Clear();
            for (var i = (int)Math.Floor((x - r) / CELL); i <= Math.Floor((x + r) / CELL); i++)
                for (var j = (int)Math.Floor((z - r) / CELL); j <= Math.Floor((z + r) / CELL); j++)
                {
                    var f = Cell(i, j);
                    if (f != null && JsMath.Pow(f.X - x, 2) + JsMath.Pow(f.Z - z, 2) < r * r) output.Add(f);
                }
            return output;
        }

        /// <summary>Is (x, z) on a feature's line: its run-in, the feature, or the landing below it? No trees there.</summary>
        public bool Clear(double x, double z)
        {
            if (Inside(x, z)) return false;
            const double r = REACH + 2;
            for (var i = (int)Math.Floor((x - r) / CELL); i <= Math.Floor((x + r) / CELL); i++)
                for (var j = (int)Math.Floor((z - r) / CELL); j <= Math.Floor((z + r) / CELL); j++)
                {
                    var f = Cell(i, j);
                    if (f == null) continue;
                    double rx = x - f.X, rz = z - f.Z, s = rx * f.Dx + rz * f.Dz, q = rx * f.Dz - rz * f.Dx;
                    if (s > -3.6 && s < 4.2 && Math.Abs(q) < (f.Kind == "Kicker" ? .75 : 1.3) * f.Size) return true;
                }
            return false;
        }
    }
}
