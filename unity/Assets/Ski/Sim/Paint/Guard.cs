using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>guard.mjs: rows of timber or steel avalanche defences on a steep face.</summary>
    public static class Guard
    {
        static readonly double[] X = { 1, 0, 0 }, Y = { 0, 1, 0 };

        public static List<Painted> Groups(Func<double, double, double> heightAt, Placements.Blocked onRun, List<GuardSite> sites)
        {
            var meshes = new List<Painted>();
            foreach (var g in sites)
            {
                double x = g.X, z = g.Z;
                if (onRun(x, z, .65)) continue;
                var dx = heightAt(x - .25, z) - heightAt(x + .25, z);
                var dz = heightAt(x, z - .25) - heightAt(x, z + .25);
                var yaw = Math.Atan2(dx, dz);
                for (var row = -1; row <= 1; row++)
                {
                    var offset = row * .255;
                    meshes.Add(SnowGuard(heightAt, x + offset * Math.Sin(yaw), z + offset * Math.Cos(yaw), yaw * 180 / Math.PI, 5 - Math.Abs(row), g.Seed + row, g.Material));
                }
            }
            return meshes;
        }

        // Local metres: X follows the contour, positive Z points downhill.
        public static Painted SnowGuard(Func<double, double, double> heightAt, double x, double z, double bearing, int bays, double seedIn, string material)
        {
            var steel = material == "steel";
            const double scale = .03;
            double yaw = bearing * Math.PI / 180, c = Math.Cos(yaw), s = Math.Sin(yaw);
            var y = heightAt(x, z);
            double Foot(double u, double v) => (heightAt(x + scale * (u * c + v * s), z + scale * (v * c - u * s)) - y) / scale;
            var seed = JsMath.ToInt32(seedIn);
            double Random() => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            double Jitter(double a) => a * (2 * Random() - 1);
            uint Pick(uint[] palette) => palette[(int)Math.Floor(Random() * palette.Length)];
            var mesh = new Painted { Name = steel ? "Steel snow guard" : "Timber snow guard", X = x, Y = y, Z = z, Yaw = yaw, Scale = scale };
            var brush = new Brush(Jitter, mesh.Pos, mesh.Rgb, mesh.Idx);
            void Paint(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) => brush.Mark(a, b, across, width, depth, ink, taper);
            const uint slate = 0x24253c;
            uint[] snow = { 0xfff8e5, 0xfffdf1, 0xecf1f5 };
            const double height = 3.6, span = 5.1;
            void SteelPanel(Func<double, double, double, double[]> rail)
            {
                for (var j = 0; j < 9; j++)
                {
                    var l = .29 + j * .405;
                    Paint(rail(-.06, l, 0), rail(1.06, l, 0), Y, .133, .115, slate, .03);
                    Paint(rail(-.04, l + .033, .074), rail(1.05, l + .03, .074), Y, .082, .075, Pick(new uint[] { 0x65799a, 0x7c8da8, 0x586b90 }), .08);
                    var t = Random() * .4;
                    Paint(rail(t, l + .088, .125), rail(t + .62, l + .074, .124), Y, .035, .04, 0xcbddea, .64);
                }
                foreach (var t in new[] { 0, 1 })
                {
                    var edge = t == 0 ? -.039 : 1.039;
                    Paint(rail(edge, .01, 0), rail(edge, 3.88, 0), X, .113, .147, slate, .05);
                    Paint(rail(edge, .22, .109), rail(edge, 3.69, .109), X, .052, .068, 0x8297b3, .24);
                    Paint(rail(t, .29, .18), rail(1 - t, 3.45, .18), Y, .096, .065, 0x283653, .06);
                    Paint(rail(t, .28, .23), rail(1 - t, 3.46, .23), Y, .035, .032, 0x8699b3, .32);
                }
                Paint(rail(-.07, 3.68, 0), rail(1.07, 3.68, 0), Y, .164, .225, 0x91afd6, .05);
                Paint(rail(-.06, 3.76, 0), rail(1.06, 3.76, 0), Y, .133, .234, Pick(snow), .1);
                var tt = Random() * .45;
                Paint(rail(tt, 3.84, .09), rail(tt + .56, 3.78, .15), Y, .124, .16, Pick(snow), .61);
            }
            void SteelSupport(Func<double, double, double[]> post, Func<double, double, double[]> strut, double ground)
            {
                Paint(post(ground - .51, 0), post(3.98, 0), X, .178, .175, slate, .04);
                Paint(post(ground - .26, .13), post(3.89, .13), X, .113, .084, 0x556784, .11);
                Paint(post(.3, .202), post(3.55, .202), X, .04, .034, 0xa6c0d9, .51);
                Paint(strut(-.09, 0), strut(1.1, 0), X, .168, .18, slate, .03);
                Paint(strut(-.05, .126), strut(1.06, .126), X, .118, .097, 0x607695, .11);
                Paint(strut(.13, .21), strut(.98, .21), X, .046, .042, 0xb6cadc, .53);
                Paint(strut(.11, .12), strut(.26, .12), X, .163, .145, 0xd96728, .05);
                Paint(strut(.14, .25), strut(.24, .25), X, .093, .055, 0xffb041, .22);
                Paint(post(.56, 0), strut(.41, 0), X, .083, .088, slate);
            }
            var contour = new double[bays + 1];
            for (var i = 0; i <= bays; i++)
            {
                var u = span * (i - bays / 2.0);
                double lo = -2.4, hi = 2.4;
                for (var j = 0; j < 10; j++)
                {
                    var v = (lo + hi) / 2;
                    if (Foot(u, v) > 0) lo = v; else hi = v;
                }
                contour[i] = (lo + hi) / 2;
            }
            var posts = new (double u, double v)[bays + 1];
            for (var i = 0; i <= bays; i++)
            {
                var offset = contour[i];
                var u = span * (i - bays / 2.0);
                var v = ((i > 0 ? contour[i - 1] : offset) + 2 * offset + (i < bays ? contour[i + 1] : offset)) / 4;
                posts[i] = (u, v);
            }
            for (var i = 1; i < posts.Length; i++)
            {
                var a = posts[i - 1];
                var b = posts[i];
                double[] Rail(double t, double l, double d) => new[] { a.u + span * t, l, a.v + (b.v - a.v) * t + l * .24 + d };
                if (steel)
                {
                    SteelPanel(Rail);
                    continue;
                }
                for (var j = 0; j < 6; j++)
                {
                    var l = .38 + j * .6;
                    double[] At(double t, double dy = 0, double d = 0) => Rail(t, l + dy, d);
                    Paint(At(-.065), At(1.065), Y, .238, .15, Pick(Cabin.Ink), .04);
                    foreach (var t in new[] { 0, 1 })
                        if ((t == 0 && i == 1) || (t == 1 && i == bays))
                        {
                            var end = t == 0 ? -.036 : 1.036;
                            Paint(At(end, -.235), At(end, .235), X, .117, .16, 0x532638, .12);
                        }
                    Paint(At(-.075, .025, .105), At(1.075, .018, .105), Y, .183, .084, Pick(new uint[] { 0x99432c, 0xa34c30, 0xb85a33 }), .07);
                    var reverse = Random() < .5;
                    var p1 = At(reverse ? .98 : .02, .1, .18);
                    var p2 = At(reverse ? .16 : .9, .06 + Jitter(.05), .18);
                    Paint(p1, p2, Y, .077, .034, Pick(Cabin.Ember), .76);
                    Paint(At(.04, .09, -.13), At(.97, .05, -.14), Y, .115, .056, 0xb45c38, .54);
                    if (j == 5)
                    {
                        Paint(At(-.1, .29), At(1.1, .29), Y, .185, .32, 0x9ebae0, .08);
                        Paint(At(-.08, .39), At(1.08, .39), Y, .172, .32, Pick(snow), .12);
                        for (var k = 0; k < 6; k++)
                        {
                            var t = k / 6.0;
                            var q1 = At(t - .04, .41, .14);
                            var q2 = At(t + .23, .37 + Jitter(.1), .2);
                            Paint(q1, q2, Y, .14, .19, Pick(snow), .62);
                        }
                    }
                    else if (Random() < .55)
                    {
                        var t = Random() * .52;
                        Paint(At(t, .218, .08), At(t + .44, .235, .09), Y, .052, .11, 0xd5e3f5, .72);
                    }
                }
            }
            foreach (var (u, v) in posts)
            {
                var ground = Foot(u, v + .28);
                var toe = v + 3.25 + Jitter(.14);
                var b = Foot(u, toe);
                double[] Post(double l, double d) => new[] { u, l, v + .24 * l + .28 + d };
                double[] Strut(double t, double d) => new[] { u, b + (3.02 - b) * t, toe + (v + .99 - toe) * t + d };
                if (steel) SteelSupport(Post, Strut, ground);
                else
                {
                    Paint(Post(ground - .48, 0), Post(height + .31, 0), X, .226, .214, slate, .05);
                    Paint(Post(ground - .23, .12), Post(height + .25, .12), X, .184, .155, 0x70332a, .09);
                    Paint(Post(.04, .256), Post(3.55, .255), X, .104, .059, 0xc06033, .38);
                    Paint(Strut(-.09, 0), Strut(1.09, 0), X, .226, .22, slate, .06);
                    Paint(Strut(-.04, .14), Strut(1.06, .14), X, .183, .185, 0x79332a, .12);
                    Paint(Strut(.05, .31), Strut(1.01, .29), X, .123, .071, 0xc26537, .3);
                    Paint(Strut(.13, .37), Strut(.79, .365), X, .048, .036, Pick(Cabin.Ember), .68);
                }
                Paint(Strut(-.1, .06), Strut(.17, .06), X, .285, .33, slate);
                foreach (var side in new[] { -1, 1 })
                {
                    double[] Drift(double ddx, double ddz) => new[] { u + ddx, Foot(u + ddx, toe + ddz) + .03, toe + ddz };
                    Paint(Drift(side * .47, -.12), Drift(side * .19, .34), Y, .14, .19, 0xb0c9e5, .45);
                    Paint(Drift(side * .4, -.17), Drift(side * .15, .37), Y, .165, .139, Pick(snow), .62);
                }
                Paint(Strut(.88, .11), Strut(1.04, .11), X, .264, .32, slate);
                Paint(Strut(.937, .47), Strut(.971, .47), X, .077, .056, 0xa5bad4);
                Paint(new[] { u - .31, 3.76, v + 1.11 }, new[] { u + .33, 3.83, v + 1.11 }, Y, .156, .35, 0xa4bee0);
                Paint(new[] { u - .33, 3.88, v + 1.13 }, new[] { u + .32, 3.92, v + 1.13 }, Y, .136, .32, Pick(snow));
            }
            return mesh;
        }
    }
}
