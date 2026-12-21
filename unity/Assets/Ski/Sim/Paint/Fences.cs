using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>fences.mjs: orange netting, rope lines on bamboo poles, crossed closure poles.</summary>
    public static class Fences
    {
        static readonly uint[] Orange = { 0xff6a22, 0xff7a2c, 0xf8591d }, Deep = { 0xe2481a, 0xd84317, 0xec5420 }, Bamboo = { 0xd8a13a, 0xcf9432, 0xe0ad4a };
        const uint Hem = 0xb53616, Post = 0x232c52;

        /// <summary>Points every step along a polyline.</summary>
        public static List<(double x, double z)> Resample(IReadOnlyList<(double x, double z)> pts, double step)
        {
            var output = new List<(double, double)> { pts[0] };
            double carry = 0;
            for (var i = 1; i < pts.Count; i++)
            {
                var (ax, az) = pts[i - 1];
                var (bx, bz) = pts[i];
                var len = JsMath.Hypot(bx - ax, bz - az);
                var t = step - carry;
                for (; t <= len; t += step) output.Add((ax + (bx - ax) * t / len, az + (bz - az) * t / len));
                carry = len - (t - step);
            }
            var last = pts[pts.Count - 1];
            var end = output[output.Count - 1];
            if (JsMath.Hypot(last.x - end.Item1, last.z - end.Item2) > step * .35) output.Add(last);
            return output;
        }

        /// <summary>A line with openings to ski through: the pieces that are left.</summary>
        public static List<List<(double x, double z)>> WithOpenings(IReadOnlyList<(double x, double z)> pts, double every = 1.6, double width = .4, double? firstAt = null)
        {
            var first = firstAt ?? every / 2;
            var fine = Resample(pts, .03);
            var output = new List<List<(double, double)>>();
            double d = 0;
            var piece = new List<(double, double)>();
            for (var i = 0; i < fine.Count; i++)
            {
                if (i > 0) d += JsMath.Hypot(fine[i].x - fine[i - 1].x, fine[i].z - fine[i - 1].z);
                var k = ((d - first + width / 2) % every + every) % every;
                if (d >= first - width / 2 && k < width)
                {
                    if (piece.Count > 5) output.Add(piece);
                    piece = new List<(double, double)>();
                }
                else piece.Add(fine[i]);
            }
            if (piece.Count > 5) output.Add(piece);
            return output;
        }

        /// <summary>A closed ring opened for width about its highest point.</summary>
        public static (List<(double x, double z)> line, (double x, double z) gap) OpenRing(IReadOnlyList<(double x, double z)> ring, Func<double, double, double> surface, double width = .45)
        {
            var fine = Resample(ring, .03);
            var top = 0;
            for (var i = 1; i < fine.Count; i++) if (surface(fine[i].x, fine[i].z) > surface(fine[top].x, fine[top].z)) top = i;
            var turned = fine.GetRange(top, fine.Count - top);
            turned.AddRange(fine.GetRange(0, top));
            var output = new List<(double, double)>();
            double d = 0, total = 0;
            for (var i = 1; i < turned.Count; i++) total += JsMath.Hypot(turned[i].x - turned[i - 1].x, turned[i].z - turned[i - 1].z);
            for (var i = 0; i < turned.Count; i++)
            {
                if (i > 0) d += JsMath.Hypot(turned[i].x - turned[i - 1].x, turned[i].z - turned[i - 1].z);
                if (d >= width / 2 && d <= total - width / 2) output.Add(turned[i]);
            }
            return (output, turned[0]);
        }

        /// <summary>The edge of a run from s0 to s1, offset outside its groomed width on side (+1 or -1).</summary>
        public static List<(double x, double z)> RunEdge(Func<double, RunAt> at, double s0, double s1, int side, double offset = .04, double step = .1)
        {
            var pts = new List<(double, double)>();
            for (var s = s0; s <= s1 + 1e-6; s += step)
            {
                var p = at(s);
                var u = side * (p.HalfWidth + offset);
                pts.Add((p.X + p.Dz * u, p.Z - p.Dx * u));
            }
            return pts;
        }

        static readonly (double v, uint? hem)[] Rows = { (.1, Hem), (.2, null), (.58, null), (.96, null) };

        /// <summary>Orange netting on dark posts, about 1.1 m tall, sagging a little between them.</summary>
        public static void NetFence(Painter P, Func<double, double, double> surface, IReadOnlyList<(double x, double z)> pts, double height = .082, double spacing = .12)
        {
            var posts = Resample(pts, spacing).ConvertAll(p => (x: p.x, z: p.z, y: surface(p.x, p.z)));
            for (var i = 0; i < posts.Count; i++)
            {
                var p = posts[i];
                var q = i + 1 < posts.Count ? posts[i + 1] : posts[i - 1];
                var across = new[] { q.x - p.x, 0, q.z - p.z };
                P.Mark(new[] { p.x, p.y - .012, p.z }, new[] { p.x + P.Jitter(.002), p.y + height + .01, p.z + P.Jitter(.002) }, across, .0026, .0026, Post, .1);
                if (i == posts.Count - 1) break;
                const int cols = 5;
                int[] prev = null;
                for (var c = 0; c <= cols; c++)
                {
                    var t = (double)c / cols;
                    double x = p.x + (q.x - p.x) * t, z = p.z + (q.z - p.z) * t;
                    double b = surface(x, z), sag = .007 * 4 * t * (1 - t);
                    var wash = 1 + P.Jitter(.09) - (c % 2 != 0 ? .05 : 0);
                    var column = new int[Rows.Length];
                    for (var k = 0; k < Rows.Length; k++)
                    {
                        var y = b + height * Rows[k].v - (k == 3 ? sag : k == 0 ? -sag * .3 : 0);
                        var color = k == 0 ? Hem : k < 2 ? P.Pick(Deep) : P.Pick(Orange);
                        column[k] = P.Vertex(x, y, z, color, wash);
                    }
                    if (prev != null)
                        for (var k = 1; k < Rows.Length; k++)
                        {
                            P.Idx.Add(prev[k - 1]); P.Idx.Add(column[k - 1]); P.Idx.Add(column[k]);
                            P.Idx.Add(prev[k - 1]); P.Idx.Add(column[k]); P.Idx.Add(prev[k]);
                        }
                    prev = column;
                }
            }
        }

        /// <summary>A rope on bamboo poles with small orange flags: a boundary, not a barrier.</summary>
        public static void RopeLine(Painter P, Func<double, double, double> surface, IReadOnlyList<(double x, double z)> pts, double height = .088, double spacing = .26, bool flags = true)
        {
            var poles = Resample(pts, spacing).ConvertAll(p => (x: p.x, y: surface(p.x, p.z), z: p.z));
            if (poles.Count < 2) return;
            P.Ropes.Add(new Rope { Poles = poles, Height = height });
            for (var i = 0; i < poles.Count; i++)
            {
                var p = poles[i];
                var q = i + 1 < poles.Count ? poles[i + 1] : poles[i - 1];
                var along = new[] { q.x - p.x, 0, q.z - p.z };
                var lean = P.Jitter(.006);
                var top = new[] { p.x + lean, p.y + height + .014, p.z + P.Jitter(.006) };
                P.Mark(new[] { p.x, p.y - .012, p.z }, top, along, .0018, .0018, P.Pick(Bamboo), .1);
                P.Mark(new[] { top[0], top[1] - .02, top[2] }, new[] { top[0], top[1] + .001, top[2] }, along, .0022, .0022, P.Pick(Orange), .1);
                if (i == poles.Count - 1) break;
                var a = new[] { p.x, p.y + height, p.z };
                var b = new[] { q.x, q.y + height, q.z };
                var mid = new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2 - .012, (a[2] + b[2]) / 2 };
                P.Mark(a, mid, new double[] { 0, 1, 0 }, .0011, .0011, 0xf0b428, .05);
                P.Mark(mid, b, new double[] { 0, 1, 0 }, .0011, .0011, 0xe9a81f, .05);
                if (!flags) continue;
                foreach (var t in new[] { .3, .7 })
                {
                    double k = 1 - Math.Abs(2 * t - 1), x = a[0] + (b[0] - a[0]) * t, z = a[2] + (b[2] - a[2]) * t, y = a[1] + (b[1] - a[1]) * t - .012 * k;
                    double dx = (b[0] - a[0]) * .05, dz = (b[2] - a[2]) * .05;
                    var color = P.Pick(Orange);
                    var v = P.Vertex(x - dx, y, z - dz, color);
                    P.Vertex(x + dx, y, z + dz, color);
                    P.Vertex(x + P.Jitter(.002), y - .016, z + P.Jitter(.002), Hem);
                    P.Idx.Add(v); P.Idx.Add(v + 1); P.Idx.Add(v + 2);
                }
            }
        }

        /// <summary>Two bamboo poles crossed in the snow: closed beyond here.</summary>
        public static void CrossedPoles(Painter P, Func<double, double, double> surface, double x, double z, double yaw)
        {
            double y = surface(x, z), ux = Math.Cos(yaw), uz = Math.Sin(yaw);
            const double w = .038, h = .1;
            foreach (var k in new[] { -1, 1 })
            {
                var a = new[] { x - k * ux * w, y - .01, z - k * uz * w };
                var b = new[] { x + k * ux * w, y + h, z + k * uz * w };
                P.Mark(a, b, new[] { -uz, 0, ux }, .0019, .0019, P.Pick(Bamboo), .1);
                P.Mark(new[] { b[0] - k * ux * .008, b[1] - .02, b[2] - k * uz * .008 }, b, new[] { -uz, 0, ux }, .0023, .0023, P.Pick(Orange), .1);
            }
        }
    }
}
