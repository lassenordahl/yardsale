using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>A lift station or tower: where it stands (y is filled in once the ground is final).</summary>
    public sealed class LiftPoint
    {
        public double X, Y, Z;
        /// <summary>How much taller the towers stand than standard (fitSupports), units.</summary>
        public double Extension;
        public LiftPoint(double x, double y, double z) { X = x; Y = y; Z = z; }
    }

    /// <summary>benches.mjs settle: level benches for the lift stations, in the existing mountain grid.</summary>
    public static class Benches
    {
        public static void Settle(GroundMesh g, Func<double, double, double> h, IReadOnlyList<List<LiftPoint>> routes)
        {
            var p = g.Position;
            var snow = g.Snow;
            var ends = new List<(double x, double z, double y)>();
            foreach (var line in routes)
            {
                ends.Add((line[0].X, line[0].Z, h(line[0].X, line[0].Z)));
                var last = line[line.Count - 1];
                ends.Add((last.X, last.Z, h(last.X, last.Z)));
            }
            foreach (var (x, z, y) in ends)
            {
                double dx = h(x + 0.22, z) - h(x - 0.22, z), dz = h(x, z + 0.22) - h(x, z - 0.22);
                var len = JsMath.Hypot(dx, dz);
                if (len == 0) len = 1;
                for (var i = 0; i < p.Length; i += 3)
                {
                    double a = p[i] - x, b = p[i + 2] - z;
                    if (Math.Abs(a) > 0.56 || Math.Abs(b) > 0.56) continue;
                    double uphill = (a * dx + b * dz) / len, across = (b * dx - a * dz) / len;
                    var seam = Math.Sin(28 * across + 5 * uphill) + 0.35 * Math.Sin(61 * across - 11 * uphill);
                    var d = JsMath.Hypot(uphill, across * 0.82);
                    var t = JsMath.Min(1, JsMath.Max(0, (d - 0.16) / (0.25 + 0.035 * seam)));
                    var weight = 1 - t * t * (3 - 2 * t);
                    if (weight == 0) continue;
                    var bed = y + 0.105 * uphill + 0.009 * seam + 0.005 * Math.Sin(48 * uphill);
                    var change = weight * (bed - p[i + 1]);
                    p[i + 1] = (float)(p[i + 1] + JsMath.Max(-0.092, JsMath.Min(0.105, change)));
                    var exposed = uphill < -0.138 + 0.035 * seam && change > 0.02;
                    var depth = exposed ? 0.003 : 0.04 + 0.009 * seam;
                    var k = i / 3;
                    snow[k] = (float)(snow[k] + JsMath.Min(1, weight * 1.8) * (depth - snow[k]));
                }
            }
            g.ComputeVertexNormals();
        }
    }
}
