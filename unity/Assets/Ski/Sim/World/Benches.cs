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
    
        /// <summary>benches.mjs outcrops: rock shelves either side of each lift station, as flat-shaded triangles with
        /// their snow depth (positions, depth per vertex; not indexed).</summary>
        public static (float[] pos, float[] depth) Outcrops(Func<double, double, double> h, List<List<LiftPoint>> routes)
        {
            var vertices = new List<float>();
            var depth = new List<float>();
            void Face(double[] a, double[] b, double[] c)
            {
                foreach (var p in new[] { a, b, c })
                {
                    vertices.Add((float)p[0]); vertices.Add((float)p[1]); vertices.Add((float)p[2]);
                    depth.Add((float)p[3]);
                }
            }
            foreach (var path in routes)
                foreach (var center in new[] { path[0], path[path.Count - 1] })
                {
                    double x = center.X, z = center.Z;
                    double dx = h(x + .21, z) - h(x - .21, z), dz = h(x, z + .21) - h(x, z - .21);
                    var len = JsMath.Hypot(dx, dz);
                    if (len == 0) len = 1;
                    double u = dx / len, v = dz / len;
                    double[] Point(double a, double b, double y, double d) => new[] { x + a * u + b * v, y, z + a * v - b * u, d };
                    var state = (uint)JsMath.ToInt32(JsMath.Round(1e6 * x));
                    double Rand() => (state = 1664525u * state + 1013904223u) / 4294967296.0;
                    foreach (var side in new[] { -1, 1 })
                    {
                        var count = 2 + (int)Math.Floor(Rand() * 3);
                        for (var k = 0; k < count; k++)
                        {
                            double a = -.157 - .062 * k - .044 * Rand(), b = side * (.153 + .155 * Rand());
                            var cp = Point(a, b, 0, 0);
                            double cx = cp[0], cz = cp[2];
                            double along = path[1].X - path[0].X, forward = path[1].Z - path[0].Z;
                            var reach = JsMath.Hypot(along, forward);
                            var cross = ((cx - x) * forward - (cz - z) * along) / reach;
                            if (Math.Abs(cross) < .17) continue;
                            var y = Math.Min(h(x, z) - .02, h(cx, cz) + .012 + .024 * Rand());
                            double w = .059 + .061 * Rand(), l = .049 + .032 * Rand();
                            var ring = new double[8][][];
                            for (var i = 0; i < 8; i++)
                            {
                                var angle = i * Math.PI / 4;
                                double da = l * Math.Sin(angle) * (.7 + .52 * Rand()), db = w * Math.Cos(angle) * (.74 + .44 * Rand());
                                var cap = y + .51 * da + .013 * Rand();
                                var pp = Point(a + da, b + db, 0, 0);
                                var r1 = Point(a + da * .66, b + db * .75, cap + .012, .05);
                                var r2 = Point(a + da, b + db, cap, .025);
                                var r3 = Point(a + da - .007, b + db, cap - .009, .002);
                                var r4 = Point(a + da * 1.14 - .015, b + db * 1.17, cap - .036 - .023 * Rand(), .001);
                                var r5 = Point(a + da * 1.34 - .034, b + db * 1.4, Math.Min(cap - .112, h(pp[0], pp[2]) - .134), .001);
                                ring[i] = new[] { r1, r2, r3, r4, r5 };
                            }
                            for (var i = 0; i < 8; i++)
                            {
                                var A = ring[i];
                                var B = ring[(i + 1) % 8];
                                Face(Point(a, b, y + .026, .07), B[0], A[0]);
                                for (var j = 0; j < 4; j++)
                                {
                                    Face(A[j], B[j], B[j + 1]);
                                    Face(A[j], B[j + 1], A[j + 1]);
                                }
                            }
                        }
                    }
                }
            return (vertices.ToArray(), depth.ToArray());
        }
    }
}
