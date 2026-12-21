using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>lifts.mjs planning: where chairlifts go, how high their towers stand, and the haul-rope circuit.</summary>
    public static class Lifts
    {
        public const double Gauge = 0.088; // half spacing; one metre is about .03 scene units

        public static double Top(List<LiftPoint> route, int i) =>
            route[i].Y + route[i].Extension + (i == 0 || i == route.Count - 1 ? 0.215 : 0.47);

        public static double Cable(List<LiftPoint> route, int i, double t) =>
            Top(route, i) * (1 - t) + Top(route, i + 1) * t - 0.028 * 4 * t * (1 - t);

        /// <summary>Search only two separated sectors of the visible face, not every spine.</summary>
        public static List<List<LiftPoint>> PlanRoutes(Func<double, double, double> heightAt, double seedIn, Func<double, double, double, bool> blocked)
        {
            var seed = JsMath.ToInt32(seedIn);
            double Random() => (uint)(seed = JsMath.Imul(1664525, seed) + 1013904223) / 4294967296.0;
            var routes = new List<List<LiftPoint>>();
            foreach (var side in new[] { -1, 1 })
            {
                var best = double.NegativeInfinity;
                List<LiftPoint> winner = null;
                for (var trial = 0; trial < 5000; trial++)
                {
                    var angle = (247 + side * (24 + Random() * 51)) * Math.PI / 180;
                    var bearing = angle + (Random() - 0.5) * 0.64;
                    double u = Math.Sin(bearing), v = Math.Cos(bearing);
                    var radius = 7 + Random() * 3.7;
                    double x0 = radius * Math.Sin(angle), z0 = radius * Math.Cos(angle);
                    var spans = 4 + (int)Math.Floor(3 * Random());
                    var step = JsMath.Min(1.5, (radius - 2) / spans);
                    double H(double s, double w = 0) => heightAt(x0 - s * u - w * v, z0 - s * v + w * u);
                    var route = new List<LiftPoint>();
                    for (var i = 0; i <= spans; i++) route.Add(new LiftPoint(x0 - i * step * u, H(i * step), z0 - i * step * v));
                    var rise = route[spans].Y - route[0].Y;
                    if (!(rise > 1.55 && route[0].Y > -6.5)) continue;
                    var score = step * spans * 0.035;
                    for (var i = 0; i <= spans; i++)
                    {
                        double y = route[i].Y, s = i * step;
                        var flank = JsMath.Max(H(s, -0.85), H(s, 0.85));
                        score += JsMath.Min(0.45, y - flank) / (spans + 1);
                        if (i == 0 || i == spans)
                        {
                            double uneven = 0;
                            foreach (var w in new[] { -0.13, 0.13 })
                                foreach (var d in new[] { -0.18, 0.18 }) uneven = JsMath.Max(uneven, Math.Abs(H(s + d, w) - y));
                            score -= uneven;
                            if (uneven > 0.19) score = double.NegativeInfinity;
                        }
                        if (i > 0)
                        {
                            var grade = (Top(route, i) - Top(route, i - 1)) / step;
                            if (grade < 0.02 || grade > 1.1) score = double.NegativeInfinity;
                            score -= Math.Abs(grade - 0.45) * 0.045;
                        }
                    }
                    if (!(score > best)) continue;
                    var hit = false;
                    foreach (var p in route) if (blocked(p.X, p.Z, step / 2 + 0.3)) { hit = true; break; }
                    if (hit) continue;
                    var extension = RequiredExtension(route, heightAt);
                    score -= 3 * extension;
                    if (extension < 0.15 && score > best)
                    {
                        best = score;
                        winner = route;
                    }
                }
                if (winner != null) routes.Add(winner);
            }
            return routes;
        }

        /// <summary>More chairs for the lower mountain, clear of what is closed and apart from what stands.</summary>
        public static List<List<LiftPoint>> ExtraRoutes(Func<double, double, double> heightAt, double seed, Func<double, double, double, bool> closed,
            List<List<LiftPoint>> standing, int most = 3, double reach = 26.5)
        {
            var s = (uint)(JsMath.ToInt32(seed) ^ 0x11f7);
            double Random() => (s = (uint)(JsMath.Imul(1664525, (int)s) + 1013904223)) / 4294967296.0;
            var found = new List<(List<LiftPoint> route, double score)>();
            for (var trial = 0; trial < 6000; trial++)
            {
                double angle = Random() * 2 * Math.PI, bearing = angle + (Random() - 0.5) * 0.5;
                double u = Math.Sin(bearing), v = Math.Cos(bearing);
                var radius = 17 + Random() * (reach - 17);
                double x0 = radius * Math.Sin(angle), z0 = radius * Math.Cos(angle);
                int spans = 6 + (int)Math.Floor(4 * Random());
                const double step = 1.5;
                double H(double d, double w = 0) => heightAt(x0 - d * u - w * v, z0 - d * v + w * u);
                var route = new List<LiftPoint>();
                for (var i = 0; i <= spans; i++) route.Add(new LiftPoint(x0 - i * step * u, H(i * step), z0 - i * step * v));
                var outside = false;
                foreach (var p in route)
                    if (JsMath.Max(Math.Abs(p.X), Math.Abs(p.Z)) > reach || JsMath.Hypot(p.X, p.Z) < 5) { outside = true; break; }
                if (outside) continue;
                if (!(route[spans].Y - route[0].Y > 3)) continue;
                double score = 0;
                var ok = true;
                for (var i = 0; i <= spans && ok; i++)
                {
                    var d = i * step;
                    if (i == 0 || i == spans)
                    {
                        double uneven = 0;
                        foreach (var w in new[] { -0.13, 0.13 })
                            foreach (var e in new[] { -0.18, 0.18 }) uneven = JsMath.Max(uneven, Math.Abs(H(d + e, w) - route[i].Y));
                        if (uneven > 0.19) ok = false;
                        score -= uneven;
                    }
                    if (i > 0)
                    {
                        var grade = (Top(route, i) - Top(route, i - 1)) / step;
                        if (grade < 0.02 || grade > 1.1) ok = false;
                        score -= Math.Abs(grade - 0.45) * 0.045;
                    }
                    // Clear all along, not only at the towers.
                    foreach (var e in i < spans ? new[] { 0, 0.5 } : new[] { 0.0 })
                        if (closed(x0 - (d + e * step) * u, z0 - (d + e * step) * v, 0.9)) ok = false;
                }
                if (!ok || RequiredExtension(route, heightAt) > 0.3) continue;
                found.Add((route, score + 0.02 * spans));
            }
            JsArray.Sort(found, (a, b) => b.score - a.score);
            static bool Apart(List<LiftPoint> a, List<LiftPoint> b, double gap)
            {
                foreach (var p in a)
                    foreach (var q in b)
                        if (!(JsMath.Hypot(p.X - q.X, p.Z - q.Z) > gap)) return false;
                return true;
            }
            var routes = new List<List<LiftPoint>>();
            foreach (var (route, _) in found)
            {
                if (routes.Count >= most) break;
                if (standing.TrueForAll(line => Apart(route, line, 4)) && routes.TrueForAll(line => Apart(route, line, 8))) routes.Add(route);
            }
            return routes;
        }

        /// <summary>A point of the haul-rope circuit in route-local coordinates, with yaw and distance along it.</summary>
        public struct CircuitPoint
        {
            public double X, Y, Z, Yaw, D;
        }

        // Arc length, not horizontal distance, sets the speed of the haul rope.
        // The last point is the first grip again, with one complete turn of yaw.
        public static List<CircuitPoint> Circuit(List<LiftPoint> route, double length)
        {
            var points = new List<CircuitPoint>();
            void Add(double x, double y, double z, double yaw)
            {
                var d = points.Count > 0 ? points[points.Count - 1].D + JsMath.Hypot(x - points[points.Count - 1].X, y - points[points.Count - 1].Y, z - points[points.Count - 1].Z) : 0;
                points.Add(new CircuitPoint { X = x, Y = y, Z = z, Yaw = yaw, D = d });
            }
            var step = length / (route.Count - 1);
            var line = new List<(double z, double y)> { (0, Top(route, 0)) };
            for (var i = 0; i < route.Count - 1; i++)
            {
                // Hold the rope level through the opening, then climb outside the eave.
                var a = i * step + (i == 0 ? 0.215 : 0);
                var b = (i + 1) * step - (i == route.Count - 2 ? 0.215 : 0);
                if (i == 0) line.Add((a, Top(route, 0)));
                for (var j = 1; j <= 8; j++) line.Add((a + (b - a) * j / 8, Cable(route, i, j / 8.0)));
            }
            line.Add((length, Top(route, route.Count - 1)));
            foreach (var sign in new[] { 1, -1 })
            {
                var yaw = sign == 1 ? 0 : -Math.PI;
                foreach (var (z, y) in line) Add(sign * Gauge, y, z, yaw);
                var end = line[line.Count - 1];
                for (var j = 1; j < 24; j++)
                {
                    var turn = Math.PI * j / 24;
                    Add(sign * Gauge * Math.Cos(turn), end.y, end.z + sign * Gauge * Math.Sin(turn), yaw - turn);
                }
                line.Reverse();
            }
            Add(Gauge, line[0].y, 0, -2 * Math.PI);
            return points;
        }

        public static double RequiredExtension(List<LiftPoint> route, Func<double, double, double> heightAt)
        {
            var first = route[0];
            var last = route[route.Count - 1];
            var length = JsMath.Hypot(last.X - first.X, last.Z - first.Z);
            double u = (last.X - first.X) / length, v = (last.Z - first.Z) / length;
            var path = Circuit(route, length);
            double extension = 0;
            for (var i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                var count = (int)Math.Ceiling((b.D - a.D) / 0.02);
                for (var j = 0; j < count; j++)
                {
                    var t = (double)j / count;
                    var y = a.Y + t * (b.Y - a.Y);
                    foreach (var offset in Offsets)
                    {
                        var x = a.X + t * (b.X - a.X) + offset;
                        var z = a.Z + t * (b.Z - a.Z);
                        var ground = heightAt(first.X + z * u + x * v, first.Z + z * v - x * u);
                        extension = JsMath.Max(extension, ground + 0.15 - y);
                    }
                }
            }
            return extension;
        }

        static readonly double[] Offsets = { -0.055, 0, 0.055 };

        public static void FitSupports(IEnumerable<List<LiftPoint>> routes, Func<double, double, double> heightAt)
        {
            foreach (var route in routes)
            {
                var extension = RequiredExtension(route, heightAt);
                foreach (var p in route) p.Extension = extension;
            }
        }
    }
}
