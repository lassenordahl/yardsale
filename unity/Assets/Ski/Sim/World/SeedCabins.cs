using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>seed-cabins.mjs: huts near the lift stations of a mountain other than 178, as [x, z, yaw, seed].</summary>
    public static class SeedCabins
    {
        // Survey the whole foundation: a level centre can sit on a sharp cornice.
        static (double relief, double yaw)? Survey(Func<double, double, double> surface, double x, double z)
        {
            var y = surface(x, z);
            double dx = 0, dz = 0, relief = 0;
            for (var i = 0; i < 8; i++)
            {
                double u = Math.Sin(i * Math.PI / 4), v = Math.Cos(i * Math.PI / 4);
                var rise = surface(x + .12 * u, z + .12 * v) - y;
                relief = JsMath.Max(relief, Math.Abs(rise));
                if (!(relief < .043)) return null;
                dx -= rise * u;
                dz -= rise * v;
            }
            return (relief, Math.Atan2(dx, dz) + Math.PI / 2);
        }

        public static List<double[]> Plan(Func<double, double, double> surface, List<List<LiftPoint>> routes, double seedIn, Placements.Blocked blocked)
        {
            var seed = JsMath.ToInt32(seedIn);
            double Random() => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            var sites = new List<(double x, double z, double yaw, double score)>();
            foreach (var route in routes)
                foreach (var pole in route)
                {
                    var terminal = pole == route[0] || pole == route[route.Count - 1];
                    for (var i = 0; i < (terminal ? 1500 : 800); i++)
                    {
                        double angle = Random() * Math.PI * 2, d = .65 + Random() * 2.75;
                        double x = pole.X + d * Math.Sin(angle), z = pole.Z + d * Math.Cos(angle);
                        var ground = Survey(surface, x, z);
                        if (ground == null || blocked(x, z, .24)) continue;
                        var score = ground.Value.relief + .004 * d + .005 * Random();
                        sites.Add((x, z, ground.Value.relief < .004 ? angle + Math.PI : ground.Value.yaw, score));
                    }
                }
            JsArray.Sort(sites, (a, b) => a.score - b.score);
            var cabins = new List<double[]>();
            foreach (var (x, z, yaw, _) in sites)
            {
                if (cabins.Exists(c => JsMath.Hypot(c[0] - x, c[1] - z) < .55)) continue;
                cabins.Add(new[] { x, z, yaw, 178 + cabins.Count });
                if (cabins.Count == 9) break;
            }
            return cabins;
        }
    }
}
