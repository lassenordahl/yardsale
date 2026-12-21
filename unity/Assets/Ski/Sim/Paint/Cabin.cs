using System;
using System.Collections.Generic;

namespace Ski.Sim.Paint
{
    /// <summary>pigment.mjs: the painted timber huts and their snow roofs.</summary>
    public static class Cabin
    {
        public static readonly uint[] Ember = { 0xd37943, 0xde8148, 0xd98b50, 0xca6940, 0xda7943 };
        public static readonly uint[] Ink = { 0x441f32, 0x5a2424, 0x632220, 0x381b2e };
        static readonly double[] X = { 1, 0, 0 }, Y = { 0, 1, 0 }, Z = { 0, 0, 1 };

        public delegate void MarkFn(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18);

        public static void PaintRoof(MarkFn mark, Func<double> rand, double r, double l, double ridge, double h, double pitch, double sun, Action finishInk = null)
        {
            double Jitter(double a) => (2 * rand() - 1) * a;
            uint Choose(uint[] a) => a[(int)Math.Floor(rand() * a.Length)];
            foreach (var k in new[] { -1, 1 })
            {
                for (var i = 0; i < 5; i++)
                {
                    double u = k * r * (i + .5) / 5, t = ridge - Math.Abs(u) * pitch;
                    mark(new[] { u, t, -l }, new[] { u, t, l }, new[] { k, -pitch, 0 }, .173, .074, Choose(Ink));
                }
                mark(new[] { k * r, h - .1, -l }, new[] { k * r, h - .1, l }, Y, .095, .069, 0x411d2b);
                foreach (var j in new[] { -1, 1 })
                {
                    mark(new[] { 0, ridge, j * l }, new[] { k * (r + .045), h - .12, j * l }, Y, .092, .071, Choose(Ink));
                    mark(new[] { 0, ridge - .06, j * (l + .035) }, new[] { k * r, h - .15, j * (l + .035) }, Y, .038, .04, 0x892f1c, .78);
                }
            }
            finishInk?.Invoke();
            foreach (var k in new[] { -1, 1 })
            {
                var lit = k * sun > 0;
                var palette = lit ? new uint[] { 0xfff7d9, 0xfffbea, 0xf5f0d9, 0xfff9df } : new uint[] { 0x91aedc, 0xadc4e4, 0x8ba8d9, 0xb7cce7 };
                double[] Bank(double u, double v, double p) => new[] { k * u, ridge - u * pitch + p, v };
                for (var i = 0; i < 7; i++)
                {
                    var u = r * (i + .42) / 7;
                    mark(Bank(u, -l - .02, .096), Bank(u, l + .02, .096), new[] { k, -pitch, 0 }, .138, .089, Choose(palette), .09);
                }
                foreach (var j in new[] { -1, 1 })
                {
                    mark(Bank(-.035, j * (l - .037), .091), Bank(r + .045, j * (l - .06), .098), Z, .117, .077, Choose(palette), .39);
                    mark(Bank(.12, j * (l + .025), .065), Bank(r + .01, j * (l + .012), .055), Z, .049, .051, lit ? 0xe0e3e9u : 0x8ca9d5u, .5);
                }
                for (var i = 0; i < 27; i++)
                {
                    double v = Jitter(l * .93), u = .08 + rand() * .56;
                    var a = Bank(u - .115, v, .16);
                    var b = Bank(u + .17, v + Jitter(.09), .158);
                    mark(a, b, Z, .048 + rand() * .078, .036, Choose(palette), .74);
                }
                for (var i = 0; i < 10; i++)
                {
                    var v = l * (i / 5.0 - .92);
                    mark(Bank(r - .09, v - .17, .09), Bank(r + .012, v + .21, .077), new[] { k, -pitch, 0 }, .076, .061, lit ? 0xd5deeau : 0x7696cau, .67);
                }
            }
            mark(new[] { 0, ridge + .12, -l }, new[] { 0, ridge + .12, l }, X, .093, .081, 0xfff8e5, .48);
        }

        static readonly double[][] Types =
        {
            new double[] { 1, 1, 1, 1, 0xffffff }, new double[] { .86, .68, 1.06, 1.83, 0xf4b189 }, new double[] { .79, 1.03, .9, .74, 0xf1cfaa },
            new double[] { .9, .83, 1.25, 1.26, 0xe9a28a }, new double[] { 1.17, .72, .93, 1.1, 0xffe49d }, new double[] { .77, .82, 1.02, 1.38, 0xbda6ad },
            new double[] { .76, .8, 1.24, 1.76, 0xe6c6a0 }, new double[] { .77, .77, 1.12, 1.13, 0xe9bc96 }, new double[] { .92, .84, 1.34, 1.14, 0xedb597 },
        };

        /// <summary>One hut: its layers (each a mesh in the group), placed at (x, ground, z), turned by yaw, at a tenth scale.</summary>
        public static List<Painted> Build(Func<double, double, double> heightAt, double x, double z, double yaw, double seedIn = 178)
        {
            var group = new List<Painted>();
            var seed = JsMath.ToInt32(seedIn);
            double Rand() => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            double Jitter(double a) => (2 * Rand() - 1) * a;
            uint Choose(uint[] a) => a[(int)Math.Floor(Rand() * a.Length)];
            var roofSeed = seed;
            double w = .61 + Jitter(.04), d = .93 + Jitter(.06), h = .78 + Jitter(.04);
            var pitch = .55 + Jitter(.04);
            var ridge = h + w * pitch;
            var type = ((roofSeed - 178) % 9 + 9) % 9;
            var spec = Types[type];
            double sx = spec[0], sz = spec[1], sy = spec[2], rise = spec[3];
            var wash = (uint)spec[4];
            var y = heightAt(x, z);
            var current = new Painted();
            Brush brush = null;
            var shift = type == 7 ? w : 0;
            Brush MakeBrush() => new(Jitter, current.Pos, current.Rgb, current.Idx, point =>
            {
                var top = Math.Max(0, point.Y - h);
                current.Pos.Add((float)((point.X + shift) * sx));
                current.Pos.Add((float)((point.Y - top) * sy + top * rise));
                current.Pos.Add((float)(point.Z * sz));
            });
            brush = MakeBrush();
            void Mark(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) => brush.Mark(a, b, across, width, depth, ink, taper);
            void Layer(string name)
            {
                current.Name = name;
                current.X = x; current.Y = y; current.Z = z; current.Yaw = yaw; current.Scale = .1;
                group.Add(current);
                current = new Painted();
                brush = MakeBrush();
            }
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            double Foot(double[] p) => 10 * (heightAt(x + .1 * (c * (p[0] + shift) * sx + s * p[2] * sz), z + .1 * (c * p[2] * sz - s * (p[0] + shift) * sx)) - y) / sy;
            foreach (var k in new[] { -1, 1 })
                foreach (var front in new[] { false, true })
                {
                    double[] At(double u, double t, double p = 0) => front ? new[] { u, t, k * (d + p) } : new[] { k * (w + p), t, u };
                    var span = front ? w : d;
                    var across = front ? X : Z;
                    double Top(double u) => front ? ridge - Math.Abs(u) * pitch : h;
                    for (var i = 0; i < 6; i++)
                    {
                        var t = -.18 + i * (type == 0 ? .18 : .14);
                        double a = -span - .05, b = span + .05;
                        var pa = At(a, t);
                        var pb = At(b, t + Jitter(.04));
                        Mark(pa, pb, Y, .22, .076, Choose(new uint[] { 0xb85933, 0xc06537, 0xb25532 }), .03);
                    }
                    if (front)
                        for (var i = 0; i < 4; i++)
                        {
                            var a = span * (1 - i * .22) * (type == 0 ? 1 : .82);
                            Mark(At(-a, h + i * .081), At(a, h + i * .081), Y, .115, .055, 0x893e30);
                        }
                    var center = Jitter(span * .25);
                    foreach (var j in new[] { -1, 1 })
                    {
                        double a = center + Jitter(.12), b = j * (span - .025);
                        var p1 = At(a, .23, .068);
                        var p2 = At(b, .28 + Jitter(.09), .067);
                        Mark(p1, p2, Y, .29, .064, Choose(Ember), .48);
                        p1 = At(a, .36, .108);
                        p2 = At(b, .35 + Jitter(.08), .098);
                        Mark(p1, p2, Y, .145, .028, Choose(Ember), .76);
                        Mark(At(b, .105, .106), At(a, .2, .12), Y, .084, .017, Choose(Ember), .73);
                    }
                    Mark(At(-span, h - .11, .064), At(span, h - .13, .07), Y, .15, .085, 0x79352a, .16);
                    var posts = front ? new[] { center } : new[] { -span, center, span };
                    foreach (var u in posts)
                    {
                        var p1 = At(u, Foot(At(u, 0)) - .18, .095);
                        var p2 = At(u + Jitter(.034), Top(u), .088);
                        Mark(p1, p2, across, .079, .084, Choose(Ink), .14);
                    }
                }
            var veranda = type == 2 || type == 4 || type == 6;
            var overhang = type == 4 ? .55 : .36;
            if (veranda)
            {
                foreach (var k in new[] { -1, 1 })
                {
                    double u = k * (w - .06), v = d + overhang;
                    Mark(new[] { u, Foot(new[] { u, 0, v }) - .15, v }, new[] { u, h + .04, v }, X, .063, .077, 0x52212a);
                    Mark(new[] { u, .05, d }, new[] { u, .05, v + .07 }, X, .1, .08, 0x914226);
                }
                for (var i = 0; i < 4; i++)
                {
                    var v = d + .09 + overhang * i / 3;
                    Mark(new[] { -w, .05, v }, new[] { w, .05, v }, Z, .114, .045, Choose(Ember));
                }
                Mark(new[] { 0, -.08, d + .1 }, new[] { 0, h - .1, d + .1 }, X, .164, .08, 0x552530);
            }
            if (type != 0)
            {
                var (r, g, b) = ThreeColor.Hex(wash);
                for (var i = 0; i < current.Rgb.Count; i += 3)
                {
                    current.Rgb[i] = (float)(current.Rgb[i] * r); current.Rgb[i + 1] = (float)(current.Rgb[i + 1] * g); current.Rgb[i + 2] = (float)(current.Rgb[i + 2] * b);
                }
            }
            Layer("Cedar");
            seed = roofSeed;
            double rr = w + .18, l = d + .16;
            var roofFirst = group.Count;
            PaintRoof((a, b, across, width, depth, ink, taper) => Mark(a, b, across, width, depth, ink, taper), Rand, rr, l, ridge, h, pitch, .9 * c + .44 * s, () => Layer("Eave ink"));
            Layer("Snow");
            if (veranda)
                for (var m = roofFirst; m < group.Count; m++)
                {
                    var p = group[m].Pos;
                    for (var i = 2; i < p.Count; i += 3)
                    {
                        double v = p[i];
                        p[i] = (float)(v + overhang * .5 * (sz + v / l));
                    }
                }
            if (type == 3 || type == 5)
            {
                var end = type == 3 ? -1.47 : -1.83;
                var center = type == 3 ? .24 : -.31;
                var half = type == 3 ? .39 : .56;
                var peak = type == 3 ? .92 : 1.04;
                foreach (var k in new[] { -1, 1 })
                {
                    var v = center + k * (half - .1);
                    for (var i = 0; i < 5; i++)
                    {
                        var t = -.11 + .166 * i;
                        Mark(new[] { end + .13, t, v }, new[] { -w + .1, t, v }, Y, .17, .079, Choose(Ember));
                    }
                    Mark(new[] { end + .12, -.19, v }, new[] { end + .12, .66, v }, Z, .068, .08, Choose(Ink));
                    for (var i = 0; i < 6; i++)
                    {
                        double u = i / 5.0, a = center + k * half * u, b = peak - u * .32;
                        Mark(new[] { end, b, a }, new[] { -.24, b, a }, Y, .081, .096, Choose(Ink));
                        Mark(new[] { end - .02, b + .096, a }, new[] { -.14, b + .096, a }, new[] { 0, -.32, k * half }, .103, .075,
                            Choose(k > 0 ? new uint[] { 0x87a7d4, 0xabc3e3, 0x96b3dc } : new uint[] { 0xfffce8, 0xfff6da, 0xf5eed8 }));
                    }
                    Mark(new[] { end, peak, center }, new[] { end, peak - .34, center + k * half }, Y, .054, .063, 0x492131);
                }
                for (var i = 0; i < 7; i++)
                {
                    double t = -.13 + i * .144, a = (half - .064) * Math.Min(1, (peak - t) / .31);
                    Mark(new[] { end + .13, t, center - a }, new[] { end + .13, t, center + a }, Y, .14, .08, Choose(new uint[] { 0xb95c38, 0xcf7746 }));
                }
                Mark(new[] { end + .066, -.09, center }, new[] { end + .066, .53, center }, Z, .126, .083, 0x622633);
                Layer("Cross gable");
            }
            if (type == 1 || type == 2 || type == 6)
            {
                double u = type == 6 ? .32 : -.24, v = type == 1 ? .31 : -.54;
                var top = ridge + (type == 6 ? .21 : .31);
                foreach (var offset in new[] { -.052, .052 }) Mark(new[] { u + offset, h, v }, new[] { u + offset, top, v }, Z, .118, .078, Choose(Ink));
                Mark(new[] { u - .17, top - .05, v }, new[] { u + .17, top - .05, v }, Z, .156, .059, 0x4d2c38);
                Mark(new[] { u - .15, top + .012, v }, new[] { u + .14, top + .012, v }, Z, .136, .05, 0xf5f4e9);
                Layer("Flue");
            }
            if (type == 7)
            {
                double offset = -2 * w, depth = d * .68, wall = h - .12;
                foreach (var k in new[] { -1, 1 })
                {
                    for (var i = 0; i < 6; i++)
                    {
                        var t = -.19 + i * .14;
                        Mark(new[] { offset - w, t, k * depth }, new[] { offset + w, t, k * depth }, Y, .17, .09, Choose(Ember));
                        if (k < 0) Mark(new[] { offset - w, t, -depth }, new[] { offset - w, t, depth }, Y, .17, .09, 0xad5430);
                    }
                    for (var i = 0; i < 4; i++)
                    {
                        var a = w * (1 - i * .23);
                        Mark(new[] { offset - a, wall + i * .08, k * depth }, new[] { offset + a, wall + i * .08, k * depth }, Y, .12, .08, 0x843628);
                    }
                    foreach (var u in new[] { offset - w, offset + w })
                    {
                        var b = new[] { u, 0, k * depth };
                        Mark(new[] { u, Foot(b) - .16, k * depth }, new[] { u, wall, k * depth }, X, .076, .09, Choose(Ink));
                    }
                }
                Mark(new[] { offset, -.12, depth + .075 }, new[] { offset, wall - .06, depth + .075 }, X, .17, .064, 0x6b2c21);
                Layer("Log bay");
                double[] Translate(double[] p) => new[] { offset + p[0], p[1], p[2] };
                PaintRoof((a, b, across, width, dd, ink, taper) => Mark(Translate(a), Translate(b), across, width, dd, ink, taper), Rand, rr, depth + .14, ridge - .12, wall, pitch, .9 * c + .44 * s);
                Layer("Second ridge");
            }
            if (type == 8)
            {
                double outer = w + .51, end = d + .43;
                foreach (var (u, v) in new[] { (-outer, -d), (-outer, 0.0), (-outer, end), (0.0, end), (w, end) })
                {
                    const double t = .51;
                    Mark(new[] { u, Foot(new[] { u, 0, v }) - .16, v }, new[] { u, t, v }, X, .067, .074, Choose(Ink));
                    Mark(new[] { u, t - .24, v }, new[] { u + (u < 0 ? .22 : -.22), t, v }, Y, .045, .05, 0x8e4227);
                }
                var sideSnow = .9 * c + .44 * s < 0 ? new uint[] { 0xfff8de, 0xfffcea } : new uint[] { 0x94b2dc, 0xa9c3e9 };
                var frontSnow = .9 * s - .44 * c > 0 ? new uint[] { 0xfff8de, 0xfffcea } : new uint[] { 0x94b2dc, 0xa9c3e9 };
                double[] Cap(double[] p) => new[] { p[0], p[1] + .067, p[2] };
                for (var i = 0; i < 6; i++)
                {
                    double t = i / 5.0, u = w - .07 + t * .64, v = d - .07 + t * .58, yy = .61 - .17 * t;
                    var a = new[] { -u, yy, -d - .13 };
                    var b = new[] { -u, yy, v };
                    var e = new[] { w + .12, yy, v };
                    Mark(a, b, X, .112, .058, Choose(Ink));
                    Mark(b, e, Z, .108, .058, Choose(Ink));
                    Mark(Cap(a), Cap(b), X, .113, .059, Choose(sideSnow));
                    Mark(Cap(b), Cap(e), Z, .116, .056, Choose(frontSnow));
                }
                Mark(new[] { -w + .06, .69, d - .07 }, new[] { -outer - .11, .51, end + .12 }, new double[] { 1, 0, 1 }, .125, .077, 0xe3ebf7);
                for (var i = 0; i < 18; i++)
                {
                    double t = Rand(), v = Jitter(d), u = Jitter(w);
                    Mark(new[] { -w, .7, v }, new[] { -w - .48 * t, .72 - .15 * t, v + .11 }, Z, .109, .05, Choose(sideSnow), .7);
                    Mark(new[] { u, .7, d }, new[] { u + .06, .72 - .15 * t, d + .48 * t }, X, .101, .05, Choose(frontSnow), .72);
                }
                Layer("Covered arcade");
            }
            return group;
        }
    }
}
