using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>A cliff drop: where its edge is, which way is down the hill, how steep, how high the step.</summary>
    public sealed class CliffSite
    {
        public double X, Z, Dx, Dz, Grade, Drop, Rough;
    }

    /// <summary>cliffs.mjs: bands of rock to ski off, built as a bench above an even pitch.</summary>
    public static class Cliffs
    {
        public const double Bench = 3.2, Face = .2, Half = 1.25, Landing = 4;

        static double Clamp(double v, double a = 0, double b = 1) => JsMath.Max(a, JsMath.Min(b, v));
        static double Ease(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }

        /// <summary>Where (x, z) sits on a cliff: s down the hill from its edge, q across.</summary>
        public static (double s, double q) Frame(CliffSite site, double x, double z)
        {
            double rx = x - site.X, rz = z - site.Z;
            return (rx * site.Dx + rz * site.Dz, rx * site.Dz - rz * site.Dx);
        }

        /// <summary>Is (x, z) on a cliff, its bench or its landing?</summary>
        public static bool OnCliff(List<CliffSite> sites, double x, double z, double pad = 0)
        {
            foreach (var site in sites)
            {
                var (s, q) = Frame(site, x, z);
                if (s > -Bench - pad && s < Landing + pad && Math.Abs(q) < Half + pad) return true;
            }
            return false;
        }

        public static List<CliffSite> Sites(Func<double, double, double> h, double seed, Placements.Blocked closed, int most = 7, double reach = 26)
        {
            var s = (uint)(JsMath.ToInt32(seed) ^ 0xc11ff);
            double Rand() => (s = (uint)(JsMath.Imul((int)s, 1664525) + 1013904223)) / 4294967296.0;
            var found = new List<CliffSite>();
            for (var k = 0; k < 9000; k++)
            {
                double a = Rand() * 2 * Math.PI, r = 7 + Rand() * (reach - 7 - Landing);
                double x = r * Math.Sin(a), z = r * Math.Cos(a);
                const double e = .6;
                double gx = h(x - e, z) - h(x + e, z), gz = h(x, z - e) - h(x, z + e), d = JsMath.Hypot(gx, gz), grade = d / (2 * e);
                if (grade < .24 || grade > .7) continue;
                var site = new CliffSite { X = x, Z = z, Dx = gx / d, Dz = gz / d, Grade = grade, Drop = .3 + .16 * Rand() };
                // The pitch has to hold its line from the top of the bench to the foot of the landing, right across.
                double rough = 0;
                var ok = true;
                for (var t = -Bench; t <= Landing && ok; t += .4)
                    foreach (var q in new[] { -Half, 0, Half })
                    {
                        double u = x + t * site.Dx + q * site.Dz, v = z + t * site.Dz - q * site.Dx;
                        if (JsMath.Max(Math.Abs(u), Math.Abs(v)) > reach + 1.5 || closed(u, v, .7)) { ok = false; break; }
                        rough = JsMath.Max(rough, Math.Abs(h(u, v) - (h(x, z) - grade * t)));
                    }
                if (ok && rough < 1) { site.Rough = rough; found.Add(site); }
            }
            JsArray.Sort(found, (p, q) => p.Rough - q.Rough);
            var sites = new List<CliffSite>();
            foreach (var c in found)
            {
                if (sites.Count >= most) break;
                if (sites.TrueForAll(p => JsMath.Hypot(p.X - c.X, p.Z - c.Z) > 6.5)) sites.Add(c);
            }
            return sites;
        }

        /// <summary>Build the benches into the mesh and strip the snow from the faces.</summary>
        public static void Shape(GroundMesh g, List<CliffSite> sites)
        {
            if (sites.Count == 0) return;
            var p = g.Position;
            var snow = g.Snow;
            for (var i = 0; i < snow.Length; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2];
                foreach (var site in sites)
                {
                    if (Math.Abs(x - site.X) > Bench + 2 || Math.Abs(z - site.Z) > Bench + 2) continue;
                    var (s, q) = Frame(site, x, z);
                    if (s < -Bench || s > Face) continue;
                    // Full height across the middle, falling away to nothing at the ends, so it can be skied round.
                    var across = 1 - Ease((Math.Abs(q) - Half + .55) / .55);
                    if (across == 0) continue;
                    var rise = s < 0 ? Ease(1 + s / Bench) : 1 - s / Face;
                    p[3 * i + 1] = (float)(p[3 * i + 1] + site.Drop * rise * across);
                    // Rock on the face: too steep to hold snow.
                    if (s > -.04 && across > .5) snow[i] = (float)JsMath.Min(snow[i], .002);
                }
            }
        }
    }
}
