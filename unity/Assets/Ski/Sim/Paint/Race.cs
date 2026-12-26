using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>A gate pole's foot (race.mjs feet): what folds when it is hit.</summary>
    public sealed class GateFoot
    {
        public double X, Y, Z, H;
        public string Kind;
        public int Gate, Panel, Side, Index;
        public bool Turning;
        public int[] Mates;
    }

    public sealed class Gate
    {
        public double S;
        public int Side;
        public string Kind, Color;
        public List<GateFoot> Poles = new();
        public List<List<GateFoot>> Panels = new();
        /// <summary>Per panel: each pole's foot and shadow tip on the snow, and the cloth's four shadow corners.</summary>
        public List<(List<((double, double) foot, (double, double) tip)> poles, List<(double, double)> cloth)> Shadows = new();
    }

    /// <summary>race.mjs raceCourse: a giant slalom or slalom course down a race piste, its gates and their fold data.</summary>
    public sealed class RaceCourse
    {
        public const double Start = 1.24;
        public Painted Mesh = new();
        public List<Gate> Gates = new();
        public List<GateFoot> Feet = new();
        public List<short> BindA = new(), BindB = new();
        public List<float> BindT = new();
        public float[] Rest;
        public string Kind;
        public double Spacing, Swing, Ladder;
        public int RunId;

        static readonly uint[] Red = { 0x861f39, 0xe62e36, 0xff6946, 0xffb583 }, Blue = { 0x162b66, 0x164ec3, 0x2588ef, 0x94d6ff };
        const double PanelWidth = .05;
        static readonly double[] Cloth = { .054, .097 };

        public static string CourseKind(Run run) => run.Race != null ? run.Race.Kind : run.Id == 1 ? "slalom" : "gs";
        static (double spacing, double pole, double turn, double gate) Course(string kind) => kind == "gs" ? (.88, .104, 0, 0) : (.7, .125, .064, .3);
        public static int Count(Run run) => run.Race != null ? run.Race.Gates : Math.Max(0, 1 + (int)Math.Floor((run.Length - 2.15 - Start) / Course(CourseKind(run)).spacing));

        public static (string kind, double spacing, double ladder, double swing, double inset) Layout(Run run)
        {
            var kind = CourseKind(run);
            if (run.Race is { } set) return (kind, set.Spacing, set.Ladder, set.Swing, .02);
            var (spacing, _, turn, gate) = Course(kind);
            var narrow = double.PositiveInfinity;
            for (var s = Start; s <= Start + Math.Max(0, Count(run) - 1) * spacing + .01; s += .04) narrow = JsMath.Min(narrow, run.At(s).HalfWidth);
            if (kind == "slalom")
            {
                var l = JsMath.Min(gate, narrow - .03 - turn) / 2;
                return (kind, spacing, l, turn + l, 0);
            }
            var ladder = narrow / 2;
            return (kind, spacing, ladder, narrow - ladder - .045, .02);
        }

        static readonly (double x, double y, double z) Sun = Norm(.9, .81, -.44);
        static (double, double, double) Norm(double x, double y, double z) { var l = Math.Sqrt(x * x + y * y + z * z); return (x / l, y / l, z / l); }

        static (double, double) CastOnSnow(Func<double, double, double> heightAt, double x, double y, double z)
        {
            double t = 0;
            for (var i = 0; i < 400; i++)
            {
                double px = x - Sun.x * t, py = y - Sun.y * t, pz = z - Sun.z * t;
                if (py <= heightAt(px, pz)) return (px, pz);
                t += .004;
            }
            return (x - Sun.x * t, z - Sun.z * t);
        }

        public static RaceCourse Build(Func<double, double, double> heightAt, Run run)
        {
            var c = new RaceCourse { RunId = run.Id };
            var pos = c.Mesh.Pos;
            var rgb = c.Mesh.Rgb;
            var indices = c.Mesh.Idx;
            void Bound(int a, int? bb = null, double t = 0)
            {
                var b = bb ?? a;
                while (c.BindA.Count < pos.Count / 3) { c.BindA.Add((short)a); c.BindB.Add((short)b); c.BindT.Add((float)t); }
            }
            var seed = JsMath.ToInt32(178 + run.Id);
            double Jitter(double a) => a * ((uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 2147483648.0 - 1);
            var brush = new Brush(Jitter, pos, rgb, indices);
            var (kind, spacing, ladder, swing, inset) = Layout(run);
            c.Kind = kind; c.Spacing = spacing; c.Swing = swing; c.Ladder = ladder;
            var pole = Course(kind == "downhill" ? "gs" : kind).pole;
            var count = Count(run);
            for (var i = 0; i < count; i++)
            {
                var s = Start + i * spacing;
                var side = i % 2 != 0 ? 1 : -1;
                var at = run.At(s);
                double x = at.X, z = at.Z, dx = at.Dx, dz = at.Dz;
                var palette = side > 0 ? Blue : Red;
                GateFoot Foot(double u)
                {
                    double px = x + dz * u, pz = z - dx * u;
                    return new GateFoot { X = px, Y = heightAt(px, pz), Z = pz };
                }
                double inner = swing - ladder + inset, outer = swing + ladder - inset;
                var pairs = kind == "slalom" ? new[] { new[] { inner }, new[] { outer } } : new[] { new[] { inner, inner - PanelWidth }, new[] { outer - PanelWidth, outer } };
                var gate = new Gate { S = s, Side = side, Kind = kind, Color = side > 0 ? "blue" : "red" };
                foreach (var pair in pairs) gate.Panels.Add(Array.ConvertAll(pair, u => Foot(side * u)).ToList2());
                foreach (var panel in gate.Panels) gate.Poles.AddRange(panel);
                // The shadows are painted on the resort's own snow only.
                if (run.Race == null) foreach (var panel in gate.Panels)
                {
                    var poles = panel.ConvertAll(p => ((p.X, p.Z), CastOnSnow(heightAt, p.X, p.Y + pole, p.Z)));
                    var cloth = new List<(double, double)>();
                    if (panel.Count > 1) foreach (var p in panel) foreach (var h in Cloth) cloth.Add(CastOnSnow(heightAt, p.X, p.Y + h, p.Z));
                    gate.Shadows.Add((poles, cloth));
                }
                c.Gates.Add(gate);
                var across = new[] { dz, 0, -dx };
                for (var k = 0; k < gate.Panels.Count; k++)
                    foreach (var p in gate.Panels[k])
                    {
                        p.Index = c.Feet.Count;
                        p.H = pole; p.Kind = kind == "downhill" ? "gs" : kind; p.Gate = i; p.Panel = k; p.Turning = k == 0; p.Side = side;
                        c.Feet.Add(p);
                    }
                foreach (var p in gate.Poles)
                {
                    double[] At(double y, double d = 0) => new[] { p.X + dx * d, p.Y + y, p.Z + dz * d };
                    brush.Mark(At(-.014), At(pole), across, .0024, .0023, palette[0], .05);
                    brush.Mark(At(-.008, -.0007), At(pole - .001, -.0007), across, .0019, .0019, palette[1], .04);
                    brush.Mark(At(pole - .024, -.002), At(pole - .002, -.002), across, .0011, .001, palette[3], .4);
                    Bound(p.Index);
                    brush.Mark(At(-.006), At(.006), across, .0034, .0034, 0x22233f);
                    Bound(-1);
                }
                if (kind == "slalom") continue;
                foreach (var panel in gate.Panels)
                {
                    var a = panel[0];
                    var b = panel[1];
                    int[] folds = { 0, 2, 1, 1, 2, 1, 0, 1, 2, 1, 0 };
                    double[] rows = { 0, .07, .86, .94, 1 };
                    var bow = .005 + Jitter(.0015);
                    for (var j = 0; j < folds.Length; j++)
                    {
                        double t = (double)j / (folds.Length - 1), arch = 4 * t * (1 - t);
                        var billow = arch * (bow + Jitter(.002));
                        for (var k = 0; k < rows.Length; k++)
                        {
                            var v = rows[k];
                            var d = billow * (1 - .45 * v);
                            var n = pos.Count / 3;
                            pos.Add((float)(a.X + (b.X - a.X) * t + dx * d));
                            pos.Add((float)(a.Y + (b.Y - a.Y) * t + Cloth[0] + (Cloth[1] - Cloth[0]) * v - arch * .0025 + Jitter(.0005)));
                            pos.Add((float)(a.Z + (b.Z - a.Z) * t + dz * d));
                            var (r, g, bl) = ThreeColor.Hex(palette[k == 0 ? 0 : k == 4 ? 2 : folds[j]]);
                            var m = 1 + Jitter(.14);
                            rgb.Add((float)(r * m)); rgb.Add((float)(g * m)); rgb.Add((float)(bl * m));
                            Bound(a.Index, b.Index, t);
                            if (j > 0 && k > 0)
                            {
                                var q = n - rows.Length;
                                indices.Add(q - 1); indices.Add(q); indices.Add(n); indices.Add(q - 1); indices.Add(n); indices.Add(n - 1);
                            }
                        }
                    }
                }
            }
            foreach (var g in c.Gates)
                foreach (var panel in g.Panels)
                    foreach (var f in panel) f.Mates = panel.ConvertAll(p => p.Index).ToArray();
            c.Rest = pos.ToArray();
            c.Mesh.Name = "Race gates " + run.Id;
            return c;
        }

        /// <summary>race.mjs rolls: the two strongest separated convex rolls, for the dye's transverse marks.</summary>
        public static (double first, double second) Rolls(Run run, Func<double, double, double> heightAt, double end)
        {
            double Elevation(double s) { var p = run.At(s); return heightAt(p.X, p.Z); }
            var candidates = new List<(double s, double drop)>();
            for (var s = Start; s < end; s += .08)
            {
                var drop = 2 * Elevation(s) - Elevation(s - .18) - Elevation(s + .18);
                if (drop > .006) candidates.Add((s, drop));
            }
            JsArray.Sort(candidates, (a, b) => b.drop - a.drop);
            var first = candidates.Count > 0 ? candidates[0].s : -1;
            var second = candidates.Find(p => Math.Abs(p.s - first) > 1.3);
            return (first, second == default ? -1 : second.s);
        }

        /// <summary>gateShadows: gate shadows and drilled collars rasterised onto the snow (bytes, and the frame x0, z0, w, h).</summary>
        public static (byte[] pixels, int w, int h, double x0, double z0, double width, double height) Shadows(List<RaceCourse> courses)
        {
            var gates = new List<Gate>();
            foreach (var c in courses) gates.AddRange(c.Gates);
            const double res = 200;
            var corners = new List<(double x, double z)>();
            foreach (var g in gates)
                foreach (var s in g.Shadows)
                {
                    foreach (var (foot, tip) in s.poles) { corners.Add(foot); corners.Add(tip); }
                    corners.AddRange(s.cloth);
                }
            if (corners.Count == 0) return (new byte[1], 1, 1, 0, 0, 0, 0);
            double minX = double.PositiveInfinity, minZ = double.PositiveInfinity, maxX = double.NegativeInfinity, maxZ = double.NegativeInfinity;
            foreach (var (x, z) in corners) { minX = Math.Min(minX, x); minZ = Math.Min(minZ, z); maxX = Math.Max(maxX, x); maxZ = Math.Max(maxZ, z); }
            double x0 = minX - .05, z0 = minZ - .05;
            var w = (int)Math.Ceiling((maxX + .05 - x0) * res);
            var h = (int)Math.Ceiling((maxZ + .05 - z0) * res);
            var pixels = new byte[w * h];
            void Put(int i, int j, double v)
            {
                if (i < 0 || j < 0 || i >= w || j >= h || v <= 0) return;
                var k = j * w + i;
                pixels[k] = (byte)Math.Max(pixels[k], JsMath.Round(255 * Math.Min(1, v)));
            }
            static double Smooth(double e0, double e1, double v) { var t = Math.Max(0, Math.Min(1, (v - e0) / (e1 - e0))); return t * t * (3 - 2 * t); }
            void Box(double xa, double xb, double za, double zb, double pad, Func<double, double, double> fn)
            {
                int i0 = (int)Math.Floor((Math.Min(xa, xb) - pad - x0) * res), i1 = (int)Math.Ceiling((Math.Max(xa, xb) + pad - x0) * res);
                int j0 = (int)Math.Floor((Math.Min(za, zb) - pad - z0) * res), j1 = (int)Math.Ceiling((Math.Max(za, zb) + pad - z0) * res);
                for (var j = j0; j <= j1; j++)
                    for (var i = i0; i <= i1; i++) Put(i, j, fn(x0 + (i + .5) / res, z0 + (j + .5) / res));
            }
            void Segment((double, double) a, (double, double) b, double width, double strength)
            {
                var (ax, az) = a;
                var (bx, bz) = b;
                double ex = bx - ax, ez = bz - az, len = ex * ex + ez * ez;
                if (len == 0) len = 1;
                Box(ax, bx, az, bz, width + .008, (px, pz) =>
                {
                    var t = Math.Max(0, Math.Min(1, ((px - ax) * ex + (pz - az) * ez) / len));
                    var d = JsMath.Hypot(px - ax - t * ex, pz - az - t * ez);
                    var soft = .0015 + .004 * t;
                    return strength * (1 - Smooth(width - soft, width + soft, d)) * (1 - .3 * t);
                });
            }
            void Quad((double x, double z)[] q, double strength)
            {
                double area = 0;
                for (var k = 0; k < 4; k++) { var n = q[(k + 1) % 4]; area += q[k].x * n.z - n.x * q[k].z; }
                var wind = Math.Sign(area);
                if (wind == 0) wind = 1;
                double xa = Math.Min(Math.Min(q[0].x, q[1].x), Math.Min(q[2].x, q[3].x)), xb = Math.Max(Math.Max(q[0].x, q[1].x), Math.Max(q[2].x, q[3].x));
                double za = Math.Min(Math.Min(q[0].z, q[1].z), Math.Min(q[2].z, q[3].z)), zb = Math.Max(Math.Max(q[0].z, q[1].z), Math.Max(q[2].z, q[3].z));
                Box(xa, xb, za, zb, .01, (px, pz) =>
                {
                    var d = double.NegativeInfinity;
                    for (var k = 0; k < 4; k++)
                    {
                        var (ax, az) = q[k];
                        var (bx, bz) = q[(k + 1) % 4];
                        double ex = bx - ax, ez = bz - az, l = JsMath.Hypot(ex, ez);
                        if (l == 0) l = 1;
                        d = Math.Max(d, wind * ((px - ax) * ez - (pz - az) * ex) / l);
                    }
                    return strength * (1 - Smooth(-.003, .004, d));
                });
            }
            foreach (var g in gates)
                foreach (var s in g.Shadows)
                {
                    foreach (var (foot, tip) in s.poles)
                    {
                        Segment(foot, tip, .0022, .6);
                        Segment(foot, foot, .0062, .7);
                    }
                    if (s.cloth.Count < 4) continue;
                    Quad(new[] { s.cloth[0], s.cloth[1], s.cloth[3], s.cloth[2] }, .48);
                }
            return (pixels, w, h, x0, z0, w / res, h / res);
        }
    }

    static class ListExtensions
    {
        public static List<T> ToList2<T>(this T[] a) => new(a);
    }
}
