using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    public sealed class PondSite
    {
        public double X, Z, R, Phase, L;
        public string Kind;
        internal double Range;
    }

    /// <summary>ponds.mjs: tarns cut into benches of the mountain, and what the skier asks of them.</summary>
    public sealed class Ponds
    {
        static readonly string[] Kinds = { "frozen", "half", "open" };
        public static int KindIndex(string kind) => Array.IndexOf(Kinds, kind);
        static double Clamp(double v, double a = 0, double b = 1) => JsMath.Max(a, JsMath.Min(b, v));
        static double Ease(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }
        static double Mix(double a, double b, double t) => a + (b - a) * t;
        const double Band = 1.0, Rim = .045;

        public static double ShoreDistance(PondSite site, double x, double z)
        {
            double ax = x - site.X, az = z - site.Z, r = JsMath.Hypot(ax, az);
            if (r < 1e-6) return 0;
            var a = Math.Atan2(az, ax);
            return r / (site.R * (1 + .16 * Math.Sin(2 * a + site.Phase) + .09 * Math.Sin(3 * a + 2.1 * site.Phase) + .04 * Math.Sin(5 * a - site.Phase)));
        }

        public static (double x, double z) Hole(PondSite site) =>
            (site.X + .26 * site.R * Math.Cos(site.Phase * 1.7), site.Z + .26 * site.R * Math.Sin(site.Phase * 1.7));

        static double HoleDistance(PondSite site, double x, double z)
        {
            var (ox, oz) = Hole(site);
            double ax = x - ox, az = z - oz, a = Math.Atan2(az, ax);
            return JsMath.Hypot(ax, az) / (site.R * .5 * (1 + .2 * Math.Sin(3 * a + site.Phase) + .1 * Math.Sin(5 * a - 2 * site.Phase)));
        }

        /// <summary>Points round a lake at shore distance d (1 is the water's edge).</summary>
        public static (double x, double z)[] ShoreRing(PondSite site, double d = 1.2, int n = 28)
        {
            var ring = new (double, double)[n + 1];
            for (var k = 0; k <= n; k++)
            {
                var a = 2 * Math.PI * k / n;
                var r = site.R * d;
                for (var it = 0; it < 6; it++) r *= d / JsMath.Max(.2, ShoreDistance(site, site.X + r * Math.Cos(a), site.Z + r * Math.Sin(a)));
                ring[k] = (site.X + r * Math.Cos(a), site.Z + r * Math.Sin(a));
            }
            return ring;
        }

        public static List<PondSite> Sites(Func<double, double, double> h, double seed, Placements.Blocked blocked, List<(double x, double z)> keepOut)
        {
            var s = (uint)(JsMath.ToInt32(seed) ^ 0x51ed);
            double Rand() => (s = (uint)(JsMath.Imul((int)s, 1664525) + 1013904223)) / 4294967296.0;
            var found = new List<PondSite>();
            for (var x = -26.0; x <= 26; x += .5)
                for (var z = -26.0; z <= 26; z += .5)
                {
                    var r = JsMath.Hypot(x, z);
                    if (r < 4.5 || r > 26.5 || blocked(x, z, 1.7)) continue;
                    var kept = false;
                    foreach (var (u, v) in keepOut) if (JsMath.Hypot(u - x, v - z) < 2) { kept = true; break; }
                    if (kept) continue;
                    double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                    for (var a = 0; a < 12; a++)
                        foreach (var rr in new[] { .5, 1 })
                        {
                            var y = h(x + rr * Math.Cos(a * Math.PI / 6), z + rr * Math.Sin(a * Math.PI / 6));
                            if (y < lo) lo = y;
                            if (y > hi) hi = y;
                        }
                    if (hi - lo < 1.05) found.Add(new PondSite { X = x, Z = z, Range = hi - lo });
                }
            JsArray.Sort(found, (a, b) => a.Range - b.Range);
            var sites = new List<PondSite>();
            foreach (var c in found)
            {
                if (sites.Count >= 11) break;
                if (sites.Exists(p => JsMath.Hypot(p.X - c.X, p.Z - c.Z) < 5.5)) continue;
                // As big as the room allows: the bent ground must stop short of anything built or groomed.
                var clear = 1.7;
                while (clear < 3.2 && !blocked(c.X, c.Z, clear + .25)) clear += .25;
                var R = Clamp((clear - .15) / (1.2 + Band), .72, 1.25);
                var site = new PondSite { X = c.X, Z = c.Z, R = R, Phase = Rand() * 6.283, Kind = Kinds[sites.Count % Kinds.Length] };
                // The lake's level: a little under the middle of its shore, so it is cut in more than built up.
                double sum = 0, min = double.PositiveInfinity, max = double.NegativeInfinity;
                for (var a = 0; a < 24; a++)
                {
                    var y = h(c.X + R * Math.Cos(a * Math.PI / 12), c.Z + R * Math.Sin(a * Math.PI / 12));
                    sum += y; min = JsMath.Min(min, y); max = JsMath.Max(max, y);
                }
                site.L = sum / 24 - .12 * (max - min);
                sites.Add(site);
            }
            return sites;
        }

        /// <summary>Bend the mountain grid into each tarn: floor, shore, moraine lip, headwall.</summary>
        public static void Shape(GroundMesh g, List<PondSite> sites)
        {
            if (sites.Count == 0) return;
            var p = g.Position;
            var snow = g.Snow;
            foreach (var site in sites)
            {
                var reach = site.R * 1.3 * (1 + Band) + .2;
                for (var i = 0; i < g.Count; i++)
                {
                    double x = p[3 * i], z = p[3 * i + 2];
                    if (Math.Abs(x - site.X) > reach || Math.Abs(z - site.Z) > reach) continue;
                    var d = ShoreDistance(site, x, z);
                    if (d > 1 + Band) continue;
                    var target = d < 1 ? site.L - .006 - .13 * site.R * (1 - d * d) : site.L + Rim * Math.Sin(Math.PI * Clamp((d - 1) / .5)) + .03 * (d - 1);
                    var w = 1 - Ease((d - 1) / Band);
                    p[3 * i + 1] = (float)Mix(p[3 * i + 1], target, w);
                    snow[i] = (float)JsMath.Max(snow[i], .06 * Ease(w * 2));
                }
            }
            g.ComputeVertexNormals();
        }

        // --- pondField ---

        public readonly List<PondSite> List;
        public Ponds(List<PondSite> sites) { List = sites; }

        PondSite Near(double x, double z)
        {
            foreach (var site in List)
                if (Math.Abs(x - site.X) < site.R * 1.4 && Math.Abs(z - site.Z) < site.R * 1.4) return site;
            return null;
        }

        /// <summary>The surface to stand on: the lake's level where the ground is under it.</summary>
        public double Cap(double y, double x, double z)
        {
            var site = Near(x, z);
            return site != null && y < site.L && ShoreDistance(site, x, z) < 1.12 ? site.L : y;
        }

        public enum Water { None, Ice, Open }

        public Water At(double x, double z)
        {
            var site = Near(x, z);
            if (site == null) return Water.None;
            var d = ShoreDistance(site, x, z);
            if (d >= 1) return Water.None;
            if (site.Kind == "frozen") return Water.Ice;
            if (site.Kind == "half") return HoleDistance(site, x, z) < .96 ? Water.Open : Water.Ice;
            return d < .86 ? Water.Open : Water.Ice;
        }

        public bool Inside(double x, double z, double pad = 0)
        {
            foreach (var site in List)
                if (JsMath.Hypot(x - site.X, z - site.Z) < site.R * 1.35 + pad && ShoreDistance(site, x, z) < 1.1 + pad / site.R) return true;
            return false;
        }

        /// <summary>The nearest dry ground to a point in a lake.</summary>
        public (double x, double z) Exit(double x, double z)
        {
            var site = Near(x, z);
            if (site == null) return (x, z);
            double ax = x - site.X, az = z - site.Z, r = JsMath.Hypot(ax, az);
            if (r == 0) r = 1;
            var k = site.R * 1.38 / r;
            return (site.X + ax * k, site.Z + az * k);
        }
    }
}
