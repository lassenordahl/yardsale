using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>A kicker: its lip, which way down, the pitch, and the surveyed packed bed of its in-run.</summary>
    public sealed class RampSite
    {
        public double X, Z, Dx, Dz, Grade, Y;
        public double? LipGrade;
        public float[] Bed;
        public bool Park;
        /// <summary>How many times the baseline kicker this one is, every way (<see cref="Ramps.Bigger"/> in the game; 1: the baseline's).</summary>
        public double Size = 1;
        /// <summary>Playtest 15 ("they don't have as much of a swing up as I want"): the deck sweeps up to a lip that points at the sky, <see cref="Ramps.Up"/>.</summary>
        public bool Swing;
    }

    /// <summary>Park-sized kickers built into the slope, and the deck the skier rides.</summary>
    public static class Ramps
    {
        public const double K = 3;
        public const double Width = .19 * K;
        const double Length = .21 * K;
        public const int Rows = 90, Cols = 20, LipRow = 80;
        /// <summary>Playtest 11: "all terrain objects need to be a bit larger". The same shape, so the same angle off
        /// the lip, from a taller and longer deck.</summary>
        public const double Bigger = 1.3;
        const double RunIn = .8 * K, Apron = .1 * K, BedStep = .05 * K;

        static double Ease(double t)
        {
            // THREE.MathUtils.smoothstep(t, 0, 1)
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            return t * t * (3 - 2 * t);
        }

        public static double Kick(double grade) => grade + .22 - .25 * Maths.Max(0, grade - .4);

        /// <summary>How much longer a swinging deck is: room to bend you round.</summary>
        const double Sweep = 1.25;
        /// <summary>How steeply the lip of a swinging deck points up, over level (rise by run): some 24 degrees, less where the hill is too steep for a deck that tall.</summary>
        public static double Up(double grade) => .48 - .35 * Maths.Max(0, grade - .5);
        /// <summary>The site as the game builds it: bigger, and swinging.</summary>
        public static RampSite Built(RampSite site) { site.Size = Bigger; site.Swing = true; return site; }

        public struct Deck { public double Y, Blend, Lane; }

        /// <summary>The deck at s down the fall line from the lip, q across, over ground.</summary>
        public static Deck DeckOf(RampSite site, double s, double q, double ground)
        {
            var size = site.Size;
            double grade = site.LipGrade ?? site.Grade, length = Length * size * (site.Swing ? Sweep : 1);
            var t = Maths.Min(1, Maths.Max(0, 1 + s / length));
            var rise = length * (site.Swing ? grade + Up(grade) : Kick(grade)) * .5 * t * t;
            var face = Bed(site, s) + rise;
            var back = Ease(1 - s / (Apron * size));
            var margin = Width * size / 2 - .024 * K * (1 - back) - .01 * K * (1 - t) + .002 * K * Math.Sin(58 / K * s + 60 / K * q);
            var blend = Ease(t * 2) * back * Ease((margin - Math.Abs(q)) / (.046 * K));
            var lane = Ease((s + RunIn) / (.22 * K)) * back * Ease((Width * size * .46 - Math.Abs(q)) / (.05 * K));
            var packed = Maths.Max(ground, Bed(site, s));
            var b = ground + lane * (packed - ground);
            return new Deck { Y = b - .002 * (1 - lane) + blend * (Maths.Max(b + .001, face) - b + .002 * (1 - lane)), Blend = blend, Lane = lane };
        }

        static double Bed(RampSite site, double s)
        {
            var b = site.Bed;
            if (b == null || s >= 0) return site.Y - site.Grade * s;
            var u = Maths.Min(b.Length - 1.001, -s / BedStep);
            var i = (int)u;
            return b[i] + ((double)b[i + 1] - b[i]) * (u - i);
        }

        static double Pack(RampSite site, Grid grid)
        {
            var n = (int)Math.Ceiling(RunIn / BedStep) + 2;
            var top = new float[n];
            for (var i = 0; i < n; i++)
            {
                var y = double.NegativeInfinity;
                foreach (var q in new[] { -.4, -.2, 0, .2, .4 })
                {
                    var (u, v) = Point(site, -i * BedStep, q * Width);
                    y = Maths.Max(y, grid.Sample(u, v).y);
                }
                top[i] = (float)y;
            }
            var b = (float[])top.Clone();
            for (var i = 1; i < n; i++) b[i] = (float)Maths.Max(b[i], b[i - 1] + .14 * BedStep);
            for (var pass = 0; pass < 6; pass++)
                for (var i = 1; i < n - 1; i++) b[i] = (float)Maths.Max(top[i], Maths.Max(b[i], ((double)b[i - 1] + b[i + 1]) / 2));
            site.Bed = b;
            site.Y = b[0];
            site.LipGrade = ((double)b[4] - b[0]) / (4 * BedStep);
            double fill = 0;
            for (var i = 0; i < n; i++) fill = Maths.Max(fill, (double)b[i] - top[i]);
            return fill;
        }

        /// <summary>The deck from world coordinates; null when the point is nowhere near the ramp.</summary>
        public static Deck? DeckAt(RampSite site, double x, double z, double ground)
        {
            double rx = x - site.X, rz = z - site.Z;
            var s = rx * site.Dx + rz * site.Dz;
            if (s < -RunIn || s > Apron * site.Size) return null;
            var q = rx * site.Dz - rz * site.Dx;
            if (Math.Abs(q) > Width * site.Size * .52) return null;
            return DeckOf(site, s, q, ground);
        }

        /// <summary>The core grid, bilinear-with-centre interpolation of y and snow.</summary>
        public sealed class Grid
        {
            readonly float[] p, snow, groom;
            readonly int nx, nz;
            readonly bool core;
            public readonly double X0, X1, Z0, Z1;

            public Grid(GroundMesh g, bool core)
            {
                p = g.Position;
                snow = g.Snow;
                groom = g.Groom;
                this.core = core;
                nx = 1;
                while (p[3 * nx + 2] == p[2]) nx++;
                nz = core ? nx : g.Count / nx;
                X0 = p[0]; X1 = p[3 * (nx - 1)]; Z0 = p[2]; Z1 = p[3 * (nz - 1) * nx + 2];
            }

            (int, double) Lower(double value, int n, bool alongX)
            {
                double At(int k) => alongX ? p[3 * k] : p[3 * k * nx + 2];
                int i = 0, j = n - 1;
                while (i + 1 < j)
                {
                    var mid = (i + j) >> 1;
                    if (At(mid) <= value) i = mid; else j = mid;
                }
                return (i, (value - At(i)) / (At(i + 1) - At(i)));
            }

            public (double y, double snow) Sample(double x, double z)
            {
                var (i, u) = Lower(x, nx, true);
                var (j, v) = Lower(z, nz, false);
                return (Interpolate(p, 3, 1, i, j, u, v), Interpolate(snow, 1, 0, i, j, u, v));
            }

            double Interpolate(float[] arr, int stride, int offset, int i, int j, double u, double v)
            {
                var a = j * nx + i;
                double Get(int k) => arr[stride * k + offset];
                var m = core ? Maths.Min(Maths.Min(u, v), Maths.Min(1 - u, 1 - v)) : 0;
                var b = u + v < 1 ? (1 - u - v) * Get(a) : (u + v - 1) * Get(a + nx + 1);
                return b + (Maths.Min(u, 1 - v) - m) * Get(a + 1) + (Maths.Min(v, 1 - u) - m) * Get(a + nx) +
                       (core ? 2 * m * Get(nx * nz + j * (nx - 1) + i) : 0);
            }

            /// <summary>How groomed the ground is there (0 to 1, as the ground shader reads the groom pack), 0 with no groom.</summary>
            public double Groomed(double x, double z)
            {
                if (groom == null) return 0;
                var (i, u) = Lower(x, nx, true);
                var (j, v) = Lower(z, nz, false);
                var t = Maths.Min(1, Maths.Max(0, (Interpolate(groom, 4, 2, i, j, u, v) - .02) / .94));
                return t * t * (3 - 2 * t);
            }
        }

        public static (double, double) Point(RampSite site, double s, double q) => (site.X + s * site.Dx + q * site.Dz, site.Z + s * site.Dz - q * site.Dx);

        static RampSite FitCore(Grid grid, double x, double z, List<TreeSite> trees, Func<double, double, bool> blocked, Func<double, double, bool> piste)
        {
            const double e = .3 * K;
            var dx = grid.Sample(x - e, z).y - grid.Sample(x + e, z).y;
            var dz = grid.Sample(x, z - e).y - grid.Sample(x, z + e).y;
            double d = Maths.Hypot(dx, dz), grade = d / (2 * e);
            if (grade < .3 || grade > .9) return null;
            var site = new RampSite { X = x, Z = z, Dx = dx / d, Dz = dz / d, Grade = grade, Y = grid.Sample(x, z).y };
            foreach (var q in new[] { 0, -.09 * K, .09 * K })
            {
                double? prev = null;
                for (var s = -RunIn; s <= .9 * K; s += .05 * K)
                {
                    var (u, v) = Point(site, s, q);
                    var (y, snow) = grid.Sample(u, v);
                    if (snow < .018 || blocked(u, v) || (s > -Length - .1 * K && piste(u, v))) return null;
                    if (prev != null && s > -Length && (prev - y > .075 * K || (s > 0 && prev - y < -.004))) return null;
                    prev = y;
                }
            }
            foreach (var t in trees)
            {
                double a = t.X - x, b = t.Z - z, along = a * site.Dx + b * site.Dz;
                if (Math.Abs(a * site.Dz - b * site.Dx) < .19 * K * .5 + .12 + .2 * t.Scale && along > -RunIn - .2 && along < .9 * K) return null;
            }
            if (Pack(site, grid) > .05 * K) return null;
            return site;
        }

        static RampSite Fit(Grid grid, double x, double z, List<(double x, double y, double z, double h)> trees, Func<double, double, bool> blocked)
        {
            var dx = grid.Sample(x - .16, z).y - grid.Sample(x + .16, z).y;
            var dz = grid.Sample(x, z - .16).y - grid.Sample(x, z + .16).y;
            double d = Maths.Hypot(dx, dz), grade = d / .32;
            if (grade < .14 || grade > .66) return null;
            var site = new RampSite { X = x, Z = z, Dx = dx / d, Dz = dz / d, Grade = grade, Y = grid.Sample(x, z).y };
            foreach (var q in new[] { 0, -.09 * K, .09 * K })
            {
                double? prev = null;
                for (var i = -9; i <= 10; i++)
                {
                    var s = .05 * K * i;
                    var (u, v) = Point(site, s, q);
                    var (y, snow) = grid.Sample(u, v);
                    if (snow < .018 || blocked(u, v)) return null;
                    if (prev != null && (prev - y < 0 || prev - y > .048 * K)) return null;
                    if (s >= -.3 * K && s <= .15 * K && Math.Abs(y - site.Y + grade * s) > .022 * K) return null;
                    prev = y;
                }
            }
            foreach (var (tx, _, tz, h) in trees)
            {
                double a = tx - x, b = tz - z;
                if (Math.Abs(a * site.Dz - b * site.Dx) < .19 * K + .2 * h && Math.Abs(a * site.Dx + b * site.Dz) < .81 * K) return null;
            }
            return site;
        }

        /// <summary>At most one kicker, seeded by the tile's corner.</summary>
        public static List<RampSite> TileSites(GroundMesh g, List<(double x, double y, double z, double h)> trees, Func<double, double, bool> blocked)
        {
            var grid = new Grid(g, false);
            var sites = new List<RampSite>();
            double w = grid.X1 - grid.X0, h = grid.Z1 - grid.Z0, left = grid.X0, top = grid.Z0;
            if (Math.Min(w, h) < 1.8 * K) return sites;
            var seed = Maths.Imul(Maths.ToInt32(Maths.Round(left * 100)), 374761393) ^ Maths.Imul(Maths.ToInt32(Maths.Round(top * 100)), 668265263);
            double Next() => (uint)(seed = Maths.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            if (Next() > .65) return sites;
            for (var k = 0; k < 95; k++)
            {
                double x = left + .9 * K + Next() * (w - 1.8 * K), z = top + .9 * K + Next() * (h - 1.8 * K);
                var site = Fit(grid, x, z, trees, blocked);
                if (site != null) { sites.Add(site); break; }
            }
            return sites;
        }

        /// <summary>Seeded tries, first beside the runs, then over the whole core; each well clear of the ones before.</summary>
        public static List<RampSite> CoreRamps(GroundMesh g, List<TreeSite> trees, List<List<LiftPoint>> routes, List<double[]> cabins,
            Func<double, double, bool> blocked, (double x, double z) lip, Chute.Site chute, List<GuardSite> guards, List<RunAt> beside,
            Func<double, double, bool> piste, int most = 44)
        {
            var obstacles = new List<(double x, double z)>();
            foreach (var route in routes) foreach (var p in route) obstacles.Add((p.X, p.Z));
            foreach (var c in cabins) obstacles.Add((c[0], c[1]));
            obstacles.Add(lip);
            foreach (var gd in guards) obstacles.Add((gd.X, gd.Z));
            bool Closed(double x, double z)
            {
                if (Chute.InIce(x, z, chute) || blocked(x, z)) return true;
                foreach (var (ox, oz) in obstacles)
                    if (Maths.Pow(x - ox, 2) + Maths.Pow(z - oz, 2) < Maths.Pow(.8 + .1 * K, 2)) return true;
                return false;
            }
            var grid = new Grid(g, true);
            var seed = Maths.ToInt32((uint)(178L * 2654435761L % 4294967296L));
            double Next() => (uint)(seed = Maths.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            // Drawn in order, then tried on every core: a try draws nothing and moves nothing.
            var tries = new (double x, double z)[9000];
            for (var k = 0; k < tries.Length; k++)
            {
                var x = grid.X0 + 1.2 * K + Next() * (grid.X1 - grid.X0 - 2.4 * K);
                tries[k] = (x, grid.Z0 + 1.2 * K + Next() * (grid.Z1 - grid.Z0 - 2.4 * K));
            }
            var fits = new RampSite[tries.Length];
            const int Batch = 100;
            System.Threading.Tasks.Parallel.For(0, tries.Length / Batch, batch =>
            {
                for (var k = batch * Batch; k < (batch + 1) * Batch; k++)
                    if (!(Maths.Hypot(tries[k].x, tries[k].z) < 2.2)) fits[k] = FitCore(grid, tries[k].x, tries[k].z, trees, Closed, piste);
            });
            var found = new List<RampSite>();
            foreach (var fit in fits) if (fit != null) found.Add(fit);
            var sites = new List<RampSite>();
            // A kicker has to kick: on ground too steep for it the deck's last metre still runs downhill.
            bool Crest(RampSite site)
            {
                double? At(double t)
                {
                    var (u, v) = Point(site, t, 0);
                    return DeckAt(site, u, v, grid.Sample(u, v).y)?.Y;
                }
                double? l = At(0), before = At(-.03 * K), after = At(.03 * K);
                return l > before + .002 && l > after;
            }
            void Take(RampSite site, double gap)
            {
                if (sites.Count < most && sites.TrueForAll(p => Maths.Pow(p.X - site.X, 2) + Maths.Pow(p.Z - site.Z, 2) > gap * gap) && Crest(site)) sites.Add(site);
            }
            for (var k = 0; k < 6000 && beside.Count > 0; k++)
            {
                var p = beside[(int)Math.Floor(Next() * beside.Count)];
                double a = Next() * 2 * Math.PI, r = .9 + 2.2 * Next();
                double x = p.X + r * Math.Cos(a), z = p.Z + r * Math.Sin(a);
                if (x < grid.X0 + 1.2 * K || x > grid.X1 - 1.2 * K || z < grid.Z0 + 1.2 * K || z > grid.Z1 - 1.2 * K) continue;
                var site = FitCore(grid, x, z, trees, Closed, piste);
                if (site != null) Take(site, 1.15 * K);
            }
            foreach (var site in found) Take(site, 1.6 * K);
            return sites;
        }

        /// <summary>rampGeometry: the deck mesh rows for every site (positions, uv, weight (alpha, q), indices).
        /// <paramref name="groomedRunIn"/> (playtest 2): where the in-run is on a groomed run its packed
        /// lane is not drawn, so the run's own corduroy leads up to the lip.</summary>
        public static void Geometry(GroundMesh g, List<RampSite> sites, bool core, List<float> pos, List<float> uv, List<float> weights, List<int> indices,
            bool groomedRunIn = false)
        {
            var grid = new Grid(g, core);
            Geometry(sites, (x, z) => grid.Sample(x, z).y, groomedRunIn ? grid.Groomed : null, pos, uv, weights, indices);
        }

        /// <summary>The decks over any ground: its height, and how groomed it is (or null, where the in-runs are drawn).</summary>
        public static void Geometry(List<RampSite> sites, Func<double, double, double> groundAt, Func<double, double, double> groomed, List<float> pos, List<float> uv,
            List<float> weights, List<int> indices)
        {
            foreach (var site in sites)
                for (var j = 0; j <= Rows; j++)
                    for (var i = 0; i <= Cols; i++)
                    {
                        double s = (j - LipRow) * .01 * K * site.Size, q = (i - Cols / 2.0) * Width * site.Size / Cols;
                        var (x, z) = Point(site, s, q);
                        var ground = groundAt(x, z);
                        var d = DeckOf(site, s, q, ground);
                        var lane = groomed != null ? d.Lane * (1 - groomed(x, z)) : d.Lane;
                        var alpha = Maths.Max(d.Blend, .42 * lane);
                        weights.Add((float)alpha); weights.Add((float)q);
                        var a = pos.Count / 3;
                        pos.Add((float)x); pos.Add((float)d.Y); pos.Add((float)z);
                        uv.Add((float)((double)i / Cols)); uv.Add((float)(1 - (j - LipRow + 24) / 36.0));
                        if (i > 0 && j > 0)
                        {
                            indices.Add(a - Cols - 2); indices.Add(a - 1); indices.Add(a - Cols - 1);
                            indices.Add(a - 1); indices.Add(a); indices.Add(a - Cols - 1);
                        }
                    }
        }
    }
}
