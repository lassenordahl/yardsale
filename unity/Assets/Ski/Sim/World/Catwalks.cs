using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>catwalks.mjs: graded traverses joining neighbouring runs.</summary>
    public sealed class Catwalk
    {
        public double Score, Grade, Y, Length;
        public int Id = 3, From, To;
        public string Kind = "catwalk";
        internal double Ax, Az, Dx, Dz, Chord, Bend, Radius;
        const double HalfWidth = .13;

        public RunAt At(double s)
        {
            var angle = Bend != 0 ? s / Radius - Bend : 0;
            double sin = Math.Sin(angle), cos = Math.Cos(angle);
            var u = Bend != 0 ? Chord / 2 + Radius * sin : s;
            var v = Bend != 0 ? Radius * (Math.Cos(Bend) - cos) : 0;
            return new RunAt
            {
                X = Ax + Dx * u - Dz * v, Z = Az + Dz * u + Dx * v, Dx = Dx * cos - Dz * sin, Dz = Dz * cos + Dx * sin,
                HalfWidth = HalfWidth, Weight = Catwalks.Ease(JsMath.Min(s, Length - s) / .34),
            };
        }

        RunAt[] stations;

        /// <summary>groom.mjs stations(): the catwalk every .08 of its length.</summary>
        public RunAt[] Stations()
        {
            if (stations != null) return stations;
            var n = (int)Math.Ceiling(Length / .08);
            var a = new RunAt[n + 1];
            for (var i = 0; i <= n; i++)
            {
                var s = i * Length / n;
                a[i] = At(s);
                a[i].S = s;
            }
            return stations = a;
        }

        public double Distance(double x, double z)
        {
            var u = Dx * (x - Ax) + Dz * (z - Az);
            var v = Dx * (z - Az) - Dz * (x - Ax);
            if (Bend == 0) return u;
            return Radius * (Bend + Math.Atan2((u - Chord / 2) / Radius, Math.Cos(Bend) - v / Radius));
        }
    }

    public static class Catwalks
    {
        internal static double Ease(double t)
        {
            t = JsMath.Max(0, JsMath.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        struct Entry { public double X, Z, Nx, Nz, Y; public int Id; }

        static List<Entry> Entries(Run run, Func<double, double, double> h)
        {
            var points = new List<Entry>();
            for (var s = .4; s < run.Length - .4; s += .14)
            {
                var p = run.At(s);
                if (p.Weight < .95) continue;
                // Start inside the groomed shoulder, clear of the race line.
                foreach (var side in new[] { -1, 1 })
                {
                    double nx = -side * p.Dz, nz = side * p.Dx;
                    var x = p.X + .48 * p.HalfWidth * nx;
                    var z = p.Z + .48 * p.HalfWidth * nz;
                    points.Add(new Entry { X = x, Z = z, Nx = nx, Nz = nz, Y = h(x, z), Id = run.Id });
                }
            }
            return points;
        }

        static readonly double[] Across = { -.13, 0, .13 };

        static Catwalk Traverse(Entry a, Entry b, Func<double, double, double> h, double bend, double reach)
        {
            var chord = JsMath.Hypot(b.X - a.X, b.Z - a.Z);
            if (chord < 1.2 || chord > reach) return null;
            double dx = (b.X - a.X) / chord, dz = (b.Z - a.Z) / chord;
            if (dx * a.Nx + dz * a.Nz < .7 || dx * b.Nx + dz * b.Nz > -.7) return null;
            var radius = bend != 0 ? chord / (2 * Math.Sin(bend)) : 0;
            var length = bend != 0 ? 2 * bend * radius : chord;
            var grade = (a.Y - b.Y) / length;
            if (grade < .045 || grade > .19) return null;
            var walk = new Catwalk { Ax = a.X, Az = a.Z, Dx = dx, Dz = dz, Chord = chord, Bend = bend, Radius = radius, Length = length };
            // Prefer a short contour crossing with little cut or fill on either bank.
            double peak = 0, total = 0, previous = a.Y;
            var steps = (int)Math.Ceiling(length / .07);
            for (var i = 1; i < steps; i++)
            {
                var s = i * length / steps;
                var p = walk.At(s);
                foreach (var q in Across)
                {
                    var y = h(p.X - p.Dz * q, p.Z + p.Dx * q);
                    var change = Math.Abs(y - (a.Y - grade * s));
                    // A long traverse is allowed a deeper cut into the bank than the short one between the race pistes.
                    if (!(change < (q != 0 ? .32 : .19) * (reach > 5 ? 1.9 : 1))) return null;
                    if (q == 0)
                    {
                        var center = y + p.Weight * (a.Y - grade * s - y);
                        if (center > previous) return null;
                        previous = center;
                    }
                    peak = JsMath.Max(peak, change);
                    total += change;
                }
            }
            if (b.Y > previous) return null;
            walk.Score = peak + total / steps + .06 * length + Math.Abs(grade - .1);
            walk.Grade = grade;
            walk.Y = a.Y;
            walk.From = a.Id;
            walk.To = b.Id;
            return walk;
        }

        static readonly double[] Bends = { 0, -.2, .2, -.4, .4 };

        static Catwalk Between(Run first, Run second, Func<double, double, double> h, int coarse, double reach)
        {
            List<Entry> Thin(List<Entry> list)
            {
                if (coarse <= 1) return list;
                var output = new List<Entry>();
                for (var i = 0; i < list.Count; i++) if ((i >> 1) % coarse == 0) output.Add(list[i]);
                return output;
            }
            var right = Thin(Entries(second, h));
            Catwalk best = null;
            foreach (var a in Thin(Entries(first, h)))
                foreach (var b in right)
                {
                    if (Math.Abs(a.X - b.X) > reach || Math.Abs(a.Z - b.Z) > reach) continue;
                    foreach (var bend in Bends)
                    {
                        var candidate = a.Y > b.Y ? Traverse(a, b, h, bend, reach) : Traverse(b, a, h, bend, reach);
                        if (candidate != null && (best == null || candidate.Score < best.Score)) best = candidate;
                    }
                }
            return best;
        }

        static void Cut(GroundMesh g, Catwalk best)
        {
            var p = g.Position;
            var snow = g.Snow;
            var groom = g.Groom;
            var start = best.At(0);
            for (var i = 0; i < g.Count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2];
                if (Math.Abs(x - start.X) > best.Length + .4 || Math.Abs(z - start.Z) > best.Length + .4) continue;
                var s = best.Distance(x, z);
                if (s <= 0 || s >= best.Length) continue;
                var a = best.At(s);
                var q = a.Dz * (x - a.X) - a.Dx * (z - a.Z);
                if (Math.Abs(q) >= a.HalfWidth + .23) continue;
                var blend = a.Weight * Ease((a.HalfWidth + .23 - Math.Abs(q)) / .23);
                double old = p[3 * i + 1];
                p[3 * i + 1] = (float)(old + blend * (best.Y - best.Grade * s - old));
                snow[i] = (float)JsMath.Max(snow[i], .05 * blend);
                var compact = a.Weight * Ease((a.HalfWidth + .05 - Math.Abs(q)) / .09);
                if (compact > groom[4 * i + 2] || groom[4 * i + 2] == 0)
                {
                    groom[4 * i] = (float)q;
                    groom[4 * i + 1] = (float)s;
                    groom[4 * i + 2] = (float)compact;
                    groom[4 * i + 3] = best.Id;
                }
            }
        }

        /// <summary>The connection between the two race pistes first, then traverses between other neighbours.</summary>
        public static List<Catwalk> Grade(GroundMesh g, Func<double, double, double> h, List<Run> runs, int most = 4)
        {
            var links = new List<Catwalk>();
            var open = runs.FindAll(run => run.Id != 2 && run.Id != 6);
            var pairs = new List<(Run, Run)>();
            for (var i = 0; i < open.Count; i++)
                for (var j = i + 1; j < open.Count; j++) pairs.Add((open[i], open[j]));
            // The two race pistes lead.
            JsArray.Sort(pairs, (a, b) => (a.Item1.Id + a.Item2.Id == 1 ? -1 : 0) - (b.Item1.Id + b.Item2.Id == 1 ? -1 : 0));
            static RunAt Middle(Catwalk link) => link.At(link.Length / 2);
            foreach (var (first, second) in pairs)
            {
                if (links.Count >= most) break;
                var lead = first.Id + second.Id == 1 && Math.Min(first.Id, second.Id) == 0;
                var best = Between(first, second, h, lead ? 1 : 3, lead ? 4.1 : 9);
                if (best == null) continue;
                var m = Middle(best);
                if (links.Exists(link => { var o = Middle(link); return JsMath.Hypot(o.X - m.X, o.Z - m.Z) < 5; })) continue;
                Cut(g, best);
                links.Add(best);
            }
            if (links.Count > 0) g.ComputeVertexNormals();
            return links;
        }

        /// <summary>A catwalk's turning arc where it meets a run (turnArcs), for the ground shader.</summary>
        public struct Arc
        {
            public double Cx, Cz, Radius, Ax, Az, Turn, Sweep;
        }

        public static List<Arc> TurnArcs(List<Catwalk> links, List<Run> runs)
        {
            var arcs = new List<Arc>();
            foreach (var link in links)
                foreach (var (s, id, back) in new[] { (0.0, link.From, 1), (link.Length, link.To, -1) })
                {
                    var run = runs.Find(r => r.Id == id);
                    if (run == null) continue;
                    var p = link.At(s);
                    double r1x = back * p.Dx, r1z = back * p.Dz;
                    var best = double.PositiveInfinity;
                    double tx = 0, tz = 0;
                    for (var t = 0.0; t <= run.Length; t += .02)
                    {
                        var q = run.At(t);
                        var d = JsMath.Pow(q.X - p.X, 2) + JsMath.Pow(q.Z - p.Z, 2);
                        if (d < best) { best = d; tx = q.Dx; tz = q.Dz; }
                    }
                    foreach (var sign in new[] { 1, -1 })
                    {
                        double r2x = sign * tx, r2z = sign * tz;
                        var theta = Math.Acos(JsMath.Max(-1, JsMath.Min(1, r1x * r2x + r1z * r2z)));
                        if (theta < .35 || theta > Math.PI - .2) continue;
                        var radius = JsMath.Min(.34, .46 * Math.Tan(theta / 2));
                        double reach = radius / Math.Tan(theta / 2), offset = radius / Math.Sin(theta / 2);
                        double bx = r1x + r2x, bz = r1z + r2z, bl = JsMath.Hypot(bx, bz);
                        double cx = p.X + bx / bl * offset, cz = p.Z + bz / bl * offset;
                        double t1x = p.X + r1x * reach - cx, t1z = p.Z + r1z * reach - cz;
                        double t2x = p.X + r2x * reach - cx, t2z = p.Z + r2z * reach - cz;
                        var turn = JsMath.Sign(t1x * t2z - t1z * t2x);
                        if (turn == 0 || double.IsNaN(turn)) turn = 1;
                        arcs.Add(new Arc { Cx = cx, Cz = cz, Radius = radius, Ax = t1x / radius, Az = t1z / radius, Turn = turn, Sweep = Math.PI - theta });
                    }
                }
            return arcs;
        }
    }
}
