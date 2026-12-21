using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    /// <summary>A lit spot for a guard rail or tree: placements.mjs's arrays, named.</summary>
    public sealed class GuardSite
    {
        public double X, Z;
        public string Material;
        public double Seed;
    }

    /// <summary>A candidate tree site (forestSites / clear.json): [x, y, z, scale, yaw, light].</summary>
    public struct TreeSite
    {
        public double X, Y, Z, Scale, Yaw, Light;
    }

    /// <summary>placements.mjs: lift plans, guard rails and forest sites for seeds other than 178.</summary>
    public static class Placements
    {
        static Func<double> RandomSource(int seed) => () => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;

        public delegate bool Blocked(double x, double z, double pad);

        public static (List<List<LiftPoint>> routes, Blocked blocked) LiftPlan(Func<double, double, double> h, double seed, Site lip, Site chute)
        {
            bool Natural(double x, double z, double pad) =>
                JsMath.Hypot(x - lip.X, z - lip.Z) < 1.75 + pad || JsMath.Hypot(x - chute.X, z - chute.Z) < 1.75 + pad;
            var routes = Lifts.PlanRoutes(h, seed, Natural);
            bool IsBlocked(double x, double z, double pad)
            {
                if (Natural(x, z, pad)) return true;
                foreach (var line in routes)
                {
                    var a = line[0];
                    var b = line[line.Count - 1];
                    double dx = b.X - a.X, dz = b.Z - a.Z;
                    var t = JsMath.Max(0, JsMath.Min(1, ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz)));
                    if (JsMath.Hypot(x - a.X - t * dx, z - a.Z - t * dz) < pad + .23 || JsMath.Hypot(x - a.X, z - a.Z) < pad + .42 ||
                        JsMath.Hypot(x - b.X, z - b.Z) < pad + .42) return true;
                }
                return false;
            }
            return (routes, IsBlocked);
        }

        /// <summary>Prefer a steep, locally planar face where all three rows track the contour.</summary>
        public static List<GuardSite> GuardSites(Func<double, double, double> h, double seed, Blocked blocked)
        {
            var rand = RandomSource(JsMath.ToInt32(seed) ^ 0x71ad);
            var sites = new List<GuardSite>();
            foreach (var material in new[] { "timber", "steel" })
            {
                var best = double.PositiveInfinity;
                GuardSite winner = null;
                for (var i = 0; i < 280; i++)
                {
                    double a = rand() * 2 * Math.PI, r = 2.8 + rand() * 4;
                    double x = r * Math.Cos(a), z = r * Math.Sin(a);
                    if (blocked(x, z, .7) || sites.Exists(s => JsMath.Hypot(s.X - x, s.Z - z) < 1.8)) continue;
                    double dx = (h(x + .25, z) - h(x - .25, z)) * 2, dz = (h(x, z + .25) - h(x, z - .25)) * 2;
                    var grade = JsMath.Hypot(dx, dz);
                    if (grade < .52 || grade > 1.12) continue;
                    var score = Math.Abs(grade - .73) * .07;
                    foreach (var u in new[] { -.32, 0, .32 })
                        foreach (var v in new[] { -.32, 0, .32 })
                            score += Math.Abs(h(x + u, z + v) - h(x, z) - u * dx - v * dz);
                    if (score < best) { best = score; winner = new GuardSite { X = x, Z = z, Material = material, Seed = seed + sites.Count * 3 }; }
                }
                if (winner != null) sites.Add(winner);
            }
            return sites;
        }

        public static List<TreeSite> ForestSites(GroundMesh g, double seed, Blocked blocked)
        {
            var rand = RandomSource(JsMath.ToInt32(seed) ^ 0x973b);
            var sites = new List<TreeSite>();
            var p = g.Position;
            var n = g.Normal;
            var phase = rand() * 2 * Math.PI;
            for (var i = 0; i < g.Count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2], r = JsMath.Hypot(x, z);
                if (r < 4 || r > 22 || g.Snow[i] < .055 || n[3 * i + 1] < .71) continue;
                var patch = Math.Sin(1.3 * x + .5 * z + phase) + Math.Cos(.95 * z - .4 * x - phase);
                if (patch < .2 || rand() > .083 || blocked(x, z, .16)) continue;
                var light = .4 + .55 * JsMath.Max(0, .9 * n[3 * i] + .81 * n[3 * i + 1] - .44 * n[3 * i + 2]);
                sites.Add(new TreeSite { X = x, Y = p[3 * i + 1], Z = z, Scale = .31 + .16 * rand(), Yaw = rand() * Math.PI * 2, Light = JsMath.Min(1, light) });
            }
            return sites;
        }
    }
}
