using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>seed-runs.mjs: three surveyed runs for a mountain other than 178.</summary>
    public static class SeedRuns
    {
        sealed class Lane
        {
            public (double, double)[] Points;
            public Run Run;
            public double Cost, Longest, Angle;
        }

        // Compare complete corridors before altering the shared height field. The middle can be graded; at both
        // ends the natural fall line must carry through.
        static Lane Survey((double, double)[] points, Func<double, double, double> h, Placements.Blocked blocked)
        {
            var run = new Run(0, points);
            var heights = new List<double>();
            double cost = 0, quiet = 0, longest = 0;
            var n = (int)Math.Ceiling(run.Length / .12);
            var step = run.Length / n;
            for (var i = 0; i <= n; i++)
            {
                var s = i * step;
                var a = run.At(s);
                double x = a.X, z = a.Z, dx = a.Dx, dz = a.Dz, weight = a.Weight;
                if (blocked(x, z, 1.17)) return null;
                var y = h(x, z);
                heights.Add(y);
                var cross = JsMath.Max(Math.Abs(h(x + .45 * dz, z - .45 * dx) - y), Math.Abs(h(x - .45 * dz, z + .45 * dx) - y));
                cost += JsMath.Pow(cross, 2) + 5 * JsMath.Pow(JsMath.Max(0, cross - .35), 2);
                if (i == 0) continue;
                var grade = (heights[i - 1] - y) / step;
                if (weight < .75 && (grade < .1 || grade > 1.6)) cost += 80;
                cost += JsMath.Pow(grade - .57, 2) * (1 + 6 * (1 - weight));
                if (grade < .05 || grade > 1.1) cost += 3 * (1 - weight);
                if (weight == 1 && grade > .16 && grade < .9) quiet += step;
                else quiet = 0;
                longest = JsMath.Max(longest, quiet);
                if (Math.Abs(s - 3) < .3) cost += 2 * JsMath.Pow(grade - .45, 2);
            }
            if (heights[0] - heights[n] < 3) return null;
            return new Lane { Points = points, Run = run, Cost = cost, Longest = longest };
        }

        // Test for a short, nearly level contour before committing to a pair.
        static double Crossing(Run a, Run b, Func<double, double, double> h, Placements.Blocked blocked)
        {
            var best = double.PositiveInfinity;
            for (var s = 1.4; s < a.Length - 2.4; s += .38)
            {
                var p = a.At(s);
                var y = h(p.X, p.Z);
                foreach (var d in new[] { -.8, -.4, 0, .4, .8 })
                {
                    var q = b.At(s + d);
                    var drop = y - h(q.X, q.Z);
                    if (Math.Abs(drop) < .13 || Math.Abs(drop) > .46) continue;
                    double error = 0;
                    for (var i = 1; i < 8; i++)
                    {
                        double t = i / 8.0, x = p.X + t * (q.X - p.X), z = p.Z + t * (q.Z - p.Z);
                        if (blocked(x, z, .6)) { error = double.PositiveInfinity; break; }
                        error = JsMath.Max(error, Math.Abs(h(x, z) - y + t * drop));
                    }
                    best = JsMath.Min(best, error);
                }
            }
            return best;
        }

        public static List<Run> Plan(Func<double, double, double> h, double seedIn, Placements.Blocked blocked)
        {
            var seed = JsMath.ToInt32(seedIn);
            double Random() => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            var pairs = new List<(double angle, Lane[] lanes, double cost)>();
            var fields = new List<Lane>();
            var rotation = Random() * 2 * Math.PI;
            for (var i = 0; i < 96; i++)
            {
                var angle = rotation + i * Math.PI / 48;
                double dx = Math.Sin(angle), dz = Math.Cos(angle);
                double start = 4.8 + Random() * 1.6, phase = Random() * 2 * Math.PI;
                // Offset siblings share a winding contour, leaving room for a short bench.
                var lanes = new Lane[2];
                var sides = new[] { -1, 1 };
                for (var l = 0; l < 2; l++)
                {
                    var side = sides[l];
                    var points = new (double, double)[6];
                    for (var k = 0; k < 6; k++)
                    {
                        var r = start + k * 2.08;
                        var u = side * 1.28 + .62 * Math.Sin(phase + 1.56 * k + .18 * side);
                        points[k] = (r * dx + u * dz, r * dz - u * dx);
                    }
                    lanes[l] = Survey(points, h, blocked);
                }
                foreach (var lane in lanes)
                    if (lane != null) fields.Add(new Lane { Points = lane.Points, Run = lane.Run, Cost = lane.Cost, Longest = lane.Longest, Angle = angle });
                if (lanes[0] != null && lanes[1] != null)
                {
                    var sorted = new List<Lane>(lanes);
                    JsArray.Sort(sorted, (a, b) => a.Cost - b.Cost);
                    var contour = Crossing(sorted[0].Run, sorted[1].Run, h, blocked);
                    pairs.Add((angle, sorted.ToArray(), sorted[0].Cost + sorted[1].Cost + 200 * JsMath.Min(.6, contour)));
                }
            }
            double Score(Lane f) => f.Cost + 8 * JsMath.Max(0, 3 - f.Longest);
            JsArray.Sort(fields, (a, b) => Score(a) - Score(b));
            JsArray.Sort(pairs, (a, b) => a.cost - b.cost);
            foreach (var (angle, lanes, _) in pairs)
            {
                var field = fields.Find(f => Math.Cos(f.Angle - angle) < .3);
                if (field != null)
                    return new List<Run> { new(0, lanes[0].Points), new(1, lanes[1].Points), new(2, field.Points) };
            }
            throw new InvalidOperationException("No clear downhill district on this mountain");
        }
    }
}
