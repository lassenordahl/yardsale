using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>lower-runs.mjs: the surveyed runs carried on down the mountain, and more cut between them.</summary>
    public static class LowerRuns
    {
        const double Reach = 27.2, Step = 2.25;

        static (double, double, double) Downhill(Func<double, double, double> h, double x, double z)
        {
            const double e = .7;
            double dx = h(x - e, z) - h(x + e, z), dz = h(x, z - e) - h(x, z + e), d = JsMath.Hypot(dx, dz);
            if (d == 0) d = 1;
            return (dx / d, dz / d, d / (2 * e));
        }

        static List<(double, double)> Trace(Func<double, double, double> h, double x, double z, (double, double) dir, Placements.Blocked closed)
        {
            var points = new List<(double, double)>();
            var y = h(x, z);
            for (var k = 0; k < 14; k++)
            {
                var (gx, gz, _) = Downhill(h, x, z);
                double dx = .6 * gx + .4 * dir.Item1, dz = .6 * gz + .4 * dir.Item2;
                var d = JsMath.Hypot(dx, dz);
                if (d == 0) d = 1;
                dx /= d; dz /= d;
                double u = x + dx * Step, v = z + dz * Step;
                if (JsMath.Max(Math.Abs(u), Math.Abs(v)) > Reach || closed(u, v, .75)) break;
                var drop = y - h(u, v);
                if (drop < .25 || drop > 2.5) break;
                var bank = JsMath.Max(Math.Abs(h(u + .48 * dz, v - .48 * dx) - h(u, v)), Math.Abs(h(u - .48 * dz, v + .48 * dx) - h(u, v)));
                if (bank > .62) break;
                points.Add((u, v));
                x = u; z = v; y -= drop; dir = (dx, dz);
            }
            return points;
        }

        sealed class Out
        {
            public int Id;
            public Run Run;
            public List<RunAt> Near;
        }

        static List<RunAt> Sample(Run run)
        {
            var list = new List<RunAt>();
            var n = (int)Math.Ceiling(run.Length / .5) + 1;
            for (var i = 0; i < n; i++) list.Add(run.At(JsMath.Min(run.Length, i * .5)));
            return list;
        }

        static bool Taken(List<Out> list, double x, double z, double gap)
        {
            foreach (var o in list)
            {
                o.Near ??= Sample(o.Run);
                foreach (var p in o.Near)
                    if (JsMath.Pow(p.X - x, 2) + JsMath.Pow(p.Z - z, 2) < gap * gap) return true;
            }
            return false;
        }

        public static List<Run> Plan(Func<double, double, double> h, List<Run> runs, Placements.Blocked closed, int most = 7)
        {
            var output = new List<Out>();
            foreach (var surveyed in runs)
            {
                var points = surveyed.Points;
                var (ax, az) = points[points.Length - 2];
                var (bx, bz) = points[points.Length - 1];
                var d = JsMath.Hypot(bx - ax, bz - az);
                if (d == 0) d = 1;
                // Straight on if the ground allows, else bearing off to whichever side goes furthest.
                bool Shut(double x, double z, double pad) => closed(x, z, pad) || Taken(output, x, z, 1.5);
                var more = new List<(double, double)>();
                foreach (var turn in new[] { 0, -.45, .45, -.9, .9 })
                {
                    double c = Math.Cos(turn), s = Math.Sin(turn), ux = (bx - ax) / d, uz = (bz - az) / d;
                    var tried = Trace(h, bx, bz, (ux * c - uz * s, ux * s + uz * c), Shut);
                    if (tried.Count > more.Count) more = tried;
                    if (more.Count >= 4) break;
                }
                var all = new List<(double, double)>(points);
                all.AddRange(more);
                output.Add(new Out { Id = surveyed.Id, Run = new Run(surveyed.Id, all.ToArray(), surveyed.Width) });
            }
            // New runs: tried from a ring of starts round the mountain, the longest first, each clear of the others.
            var found = new List<List<(double, double)>>();
            for (var i = 0; i < 40; i++)
            {
                var a = i * Math.PI / 20 + .13;
                foreach (var r in new[] { 9.5, 12.5, 15.5 })
                {
                    double x = r * Math.Sin(a), z = r * Math.Cos(a);
                    bool Shut(double u, double v, double pad) => closed(u, v, pad) || Taken(output, u, v, 2.1);
                    if (Shut(x, z, .75)) continue;
                    var rest = Trace(h, x, z, (Math.Sin(a), Math.Cos(a)), Shut);
                    if (rest.Count >= 4)
                    {
                        var line = new List<(double, double)> { (x, z) };
                        line.AddRange(rest);
                        found.Add(line);
                    }
                }
            }
            JsArray.Sort(found, (p, q) => q.Count - p.Count);
            var id = 7;
            foreach (var points in found)
            {
                if (output.Count >= runs.Count + most) break;
                var taken = false;
                foreach (var (x, z) in points) if (Taken(output, x, z, 2.6)) { taken = true; break; }
                if (taken) continue;
                // A gentle weave, so it does not look ruled onto the hill.
                var woven = new (double, double)[points.Count];
                for (var k = 0; k < points.Count; k++)
                {
                    var (x, z) = points[k];
                    if (k == 0 || k == points.Count - 1) { woven[k] = (x, z); continue; }
                    var (px, pz) = points[k - 1];
                    var (qx, qz) = points[k + 1];
                    var dd = JsMath.Hypot(qx - px, qz - pz);
                    if (dd == 0) dd = 1;
                    var w = .34 * Math.Sin(1.4 * k + id);
                    woven[k] = (x + w * (qz - pz) / dd, z - w * (qx - px) / dd);
                }
                output.Add(new Out { Id = id, Run = new Run(id, woven, .48) });
                id++;
            }
            var result = new List<Run>();
            foreach (var o in output) result.Add(o.Run);
            return result;
        }
    }
}
