using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>snowcat.mjs: the groomer parked on the first race piste's runout.</summary>
    public static class Snowcat
    {
        const double Metre = .03;
        static readonly double[] X = { 1, 0, 0 }, Y = { 0, 1, 0 }, Z = { 0, 0, 1 };

        public static Painted Build(Func<double, double, double> heightAt, List<Run> runs)
        {
            var at = runs[0].At(runs[0].Length - 1.1);
            var offset = at.HalfWidth - .14;
            var origin = new V(at.X + at.Dz * offset, 0, at.Z - at.Dx * offset);
            origin.Y = heightAt(origin.X, origin.Z);
            V Tangent(double u, double v)
            {
                double a = Metre * u, b = Metre * v;
                var rise = heightAt(origin.X + a, origin.Z + b) - heightAt(origin.X - a, origin.Z - b);
                return new V(2 * a, rise, 2 * b).Normalize();
            }
            var forward = Tangent(2 * at.Dx, 2 * at.Dz);
            var up = forward.Cross(Tangent(1.4 * at.Dz, -1.4 * at.Dx)).Normalize();
            var right = up.Cross(forward);
            double Foot(double u, double v)
            {
                // (u, 0, v) through the basis, scaled to the scene, from the origin.
                var p = new V((right.X * u + forward.X * v) * Metre + origin.X, (right.Y * u + forward.Y * v) * Metre + origin.Y, (right.Z * u + forward.Z * v) * Metre + origin.Z);
                return (heightAt(p.X, p.Z) - p.Y) * up.Y / Metre;
            }
            var mesh = new Painted { Name = "Snowcat", X = origin.X, Y = origin.Y, Z = origin.Z, Scale = Metre, Right = right, Up = up, Forward = forward };
            var pos = mesh.Pos;
            var rgb = mesh.Rgb;
            var idx = mesh.Idx;
            var seed = 178;
            double Jitter(double a) => a * ((uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 2147483648.0 - 1);
            var brush = new Brush(Jitter, pos, rgb, idx);
            void Mark(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) => brush.Mark(a, b, across, width, depth, ink, taper);
            const uint ink = 0x202138, steel = 0x495675, ice = 0xabcbe0, white = 0xfff9e7, red = 0xda3025, sun = 0xff693a, shade = 0x872337;
            void Panel(double[] a, double[] b, double[] c, double[] d, uint color)
            {
                var i = pos.Count / 3;
                var (pr, pg, pb) = ThreeColor.Hex(color);
                foreach (var p in new[] { a, b, c, d })
                {
                    pos.Add((float)p[0]); pos.Add((float)p[1]); pos.Add((float)p[2]);
                    var wash = 1 + Jitter(.15);
                    rgb.Add((float)(pr * wash)); rgb.Add((float)(pg * wash)); rgb.Add((float)(pb * wash));
                }
                idx.Add(i); idx.Add(i + 1); idx.Add(i + 2); idx.Add(i); idx.Add(i + 2); idx.Add(i + 3);
            }
            foreach (var k in new[] { -1, 1 })
            {
                double[][] Section(double v, double lift)
                {
                    double[] Edge(double u) => new[] { k * u, Foot(k * u, v) + lift, v };
                    return new[] { Edge(.79), Edge(2.09) };
                }
                var prev = Section(-2.34, .56);
                for (var i = -8; i <= 9; i++)
                {
                    var v = i * .26;
                    var next = Section(v, i == 9 ? .56 : Math.Abs(i) == 8 ? .12 : -.065);
                    Panel(prev[0], prev[1], next[1], next[0], ink);
                    foreach (var j in new[] { 0, 1 })
                    {
                        double[] Cap(double[] p) => new[] { p[0], .77, p[2] };
                        Panel(prev[j], next[j], Cap(next[j]), Cap(prev[j]), ink);
                    }
                    prev = next;
                    if (i == 9) break;
                    Mark(new[] { k * .7, .82, v }, new[] { k * 2.2, .82, v }, Z, .145, .085, i % 3 != 0 ? steel : 0x647699u, .06);
                    Mark(new[] { k * 2.1, next[1][1], v }, new[] { k * 2.1, .8, v }, Z, .048, .035, steel);
                }
                foreach (var v in new[] { -2.34, 2.34 })
                {
                    var sct = Section(v, .56);
                    Panel(sct[0], sct[1], new[] { k * 2.09, .77, v }, new[] { k * .79, .77, v }, ink);
                }
                Panel(new[] { k * .79, .76, -2.34 }, new[] { k * 2.09, .76, -2.34 }, new[] { k * 2.09, .76, 2.34 }, new[] { k * .79, .76, 2.34 }, ink);
                Mark(new[] { k * 2.02, .89, -2.2 }, new[] { k * 2.04, .9, 1.95 }, X, .074, .06, ice, .56);
                Mark(new[] { k * .7, .8, -2.65 }, new[] { k * .7, .79, 2.64 }, Y, .36, .31, ink);
                foreach (var j in new[] { -1, 1 })
                {
                    Mark(new[] { k * .6, .64, j * 1.9 }, new[] { k * 1.23, .48, j * 3.56 }, Y, .12, .103, steel);
                    Mark(new[] { k * .52, .99, j * 2 }, new[] { k * .92, .72, j * 3.13 }, Y, .067, .075, ice);
                }
                double[] Comb(double u) => new[] { k * u, Foot(k * u, -3.82) + .19, -3.82 };
                Mark(Comb(-.32), Comb(3.2), Z, .57, .25, ink, .07);
                Mark(new[] { -k * .36, .46, -3.66 }, new[] { k * 3.21, .46, -3.66 }, Z, .4, .19, red, .09);
                Mark(new[] { 0, .6, -3.61 }, new[] { k * 2.99, .62, -3.69 }, Z, .13, .06, sun, .5);
                for (var i = 0; i < 11; i++)
                {
                    var u = k * (i + .5) * .26;
                    Mark(new[] { u, .29, -3.99 }, new[] { u, Foot(u, -4.41), -4.41 }, X, .097, .065, steel);
                }
                foreach (var (a, b) in new[] { (0, 1.94), (1.94, 2.88) })
                {
                    double[] Lip(double u, double hh, double d) => new[] { k * u, Foot(k * u, 3.5) + hh, 3.5 + Math.Max(0, u - 1.94) * .51 + d };
                    Panel(Lip(a, -.04, .22), Lip(b, -.04, .22), Lip(b, .63, 0), Lip(a, .63, 0), 0x394d6d);
                    Panel(Lip(a, .63, 0), Lip(b, .63, 0), Lip(b, 1.26, .19), Lip(a, 1.26, .19), 0x526e90);
                    Mark(Lip(a - .12, .07, .23), Lip(b + .12, .07, .23), Y, .122, .096, ink);
                    Mark(Lip(a - .12, 1.24, .19), Lip(b + .12, 1.24, .19), Y, .107, .12, red);
                    Mark(Lip(a, .16, .26), Lip(b, .22, .2), Y, .093, .088, white, .71);
                    Mark(Lip(b, 0, .18), Lip(b, 1.29, .17), X, .063, .087, ink);
                    Mark(Lip(a, .85, .08), Lip(b, 1.05, .15), Y, .058, .038, 0x799abb, .86);
                }
            }
            double[][] Ring(double w, double y, double back, double front) => new[] { new[] { -w, y, back }, new[] { w, y, back }, new[] { w, y, front }, new[] { -w, y, front } };
            var sill = Ring(1.13, .84, -.48, 2.31);
            var belt = Ring(1.27, 1.52, -.44, 2.38);
            var roof = Ring(1.13, 2.73, -.23, 1.98);
            for (var i = 0; i < 4; i++)
            {
                var j = (i + 1) % 4;
                Panel(sill[i], sill[j], belt[j], belt[i], i == 3 ? shade : red);
                Panel(belt[i], belt[j], roof[j], roof[i], i == 1 ? 0x315375u : 0x23354eu);
                Mark(belt[i], roof[i], X, .097, .085, ink);
                Mark(belt[i], belt[j], Y, .08, .08, shade);
                Mark(roof[i], roof[j], Y, .15, .145, ink);
            }
            Panel(roof[0], roof[1], roof[2], roof[3], red);
            foreach (var k in new[] { -1, 1 })
            {
                Mark(new[] { -k * .21, 2.76, .81 }, new[] { k * 1.38, 2.79, .81 }, Z, 1.29, .11, red, .04);
                Mark(new[] { k * .11, 2.88, .19 }, new[] { k * 1.2, 2.89, .33 }, Z, .23, .057, sun, .55);
                Mark(new[] { k * 1.27, 1.57, .71 }, new[] { k * 1.14, 2.72, .7 }, Z, .054, .07, ink);
                Mark(new[] { k * 1.26, 1.92, .92 }, new[] { k * 1.16, 2.59, 1.88 }, Y, .123, .05, ice, .69);
                Mark(new[] { k * .19, 1.82, 2.3 }, new[] { k * 1.08, 2.49, 2.09 }, Y, .163, .038, 0x6294ab, .72);
                Mark(new[] { k * .65, 1.23, 2.39 }, new[] { k * 1.13, 1.29, 2.39 }, Y, .105, .086, 0xffefae);
                Mark(new[] { k * .79, 2.75, 1.54 }, new[] { k * .79, 3.08, 1.54 }, X, .104, .1, 0xffb029);
                Mark(new[] { k * 1.24, 1.24, -.39 }, new[] { k * 1.29, 1.32, 2.29 }, Y, .066, .066, sun, .64);
                Mark(new[] { k * .67, 1.03, .04 }, new[] { k * .67, 1.03, -2.53 }, X, .63, .25, shade);
                Mark(new[] { k * .59, 1.21, .1 }, new[] { k * .59, 1.17, -2.45 }, X, .63, .17, red);
            }
            Mark(new[] { 0, 1.46, 2.42 }, new[] { 0, 2.71, 2 }, X, .055, .047, ink);
            for (var i = 0; i < 6; i++) Mark(new[] { -.71, 1.4, -.71 - i * .22 }, new[] { .71, 1.4, -.71 - i * .22 }, Z, .081, .073, ink);
            return mesh;
        }
    }
}
