using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>A lamp: where its head is, and the spot on the snow it lights. Dim ones (cabins) get no head glow.</summary>
    public struct Lamp
    {
        public double X, Y, Z, Tx, Ty, Tz;
        public bool Dim;
    }

    /// <summary>lights.mjs: floodlight masts, and the light through a day.</summary>
    public static class Lights
    {
        const uint Steel = 0x27304f, SteelLit = 0x8fa2c2, Housing = 0x171c33, LampColor = 0xffecae, Snow = 0xfdf8ea;

        /// <summary>Paint one mast at (x, z) with its bank of lamps looking at (tx, tz); returns its lamp.</summary>
        public static Lamp Mast(Painter P, Func<double, double, double> surface, double x, double z, double tx, double tz, double height = .46)
        {
            double y = surface(x, z), ty = surface(tx, tz);
            double ax = tx - x, az = tz - z, al = JsMath.Hypot(ax, az);
            if (al == 0) al = 1;
            double fx = ax / al, fz = az / al;
            var across = new[] { -fz, 0.0, fx };
            var top = y + height;
            P.Mark(new[] { x, y - .02, z }, new[] { x + fx * .004, top, z + fz * .004 }, across, .0058, .0058, Steel, .06);
            P.Mark(new[] { x + .003, y + .03, z - .002 }, new[] { x + .004, top - .03, z - .002 }, across, .0018, .0016, SteelLit, .5);
            P.Mark(new[] { x - fx * .07, y - .01, z - fz * .07 }, new[] { x, y + height * .42, z }, across, .003, .003, Steel, .1);
            P.Mark(new[] { x - .03, y + .004, z - .01 }, new[] { x + .035, y + .006, z + .012 }, new double[] { 0, 0, 1 }, .02, .012, Snow, .4);
            const double bar = .058;
            P.Mark(new[] { x - across[0] * bar, top - .012, z - across[2] * bar }, new[] { x + across[0] * bar, top - .012, z + across[2] * bar }, new double[] { 0, 1, 0 }, .004, .004, Steel, .08);
            for (var k = 0; k < 4; k++)
            {
                double o = (k - 1.5) * bar * .62, bx = x + across[0] * o, bz = z + across[2] * o;
                var front = new[] { bx + fx * .022, top - .026, bz + fz * .022 };
                P.Mark(new[] { bx - fx * .004, top - .006, bz - fz * .004 }, front, across, .0105, .0095, Housing, .04);
                P.Mark(new[] { front[0] - fx * .003, front[1] + .002, front[2] - fz * .003 }, new[] { front[0] + fx * .0025, front[1] - .0015, front[2] + fz * .0025 }, across, .0078, .007, LampColor, .02);
            }
            return new Lamp { X = x + fx * .02, Y = top - .024, Z = z + fz * .02, Tx = tx, Ty = ty, Tz = tz };
        }

        /// <summary>Paint masts along the outside of each run; returns their lamps.</summary>
        public static List<Lamp> LightMasts(Painter P, Func<double, double, double> surface, IEnumerable<Run> runs, double spacing = 1.9, double height = .46,
            Placements.Blocked blocked = null)
        {
            var lamps = new List<Lamp>();
            foreach (var run in runs)
            {
                var side = run.Id % 2 != 0 ? 1 : -1;
                for (var s = 1.1; s < run.Length - 1.3; s += spacing, side = -side)
                {
                    var p = run.At(s);
                    if (p.Weight < .9) continue;
                    var u = side * (p.HalfWidth + .15);
                    double x = p.X + p.Dz * u, z = p.Z - p.Dx * u;
                    if (blocked != null && blocked(x, z, .12)) continue;
                    lamps.Add(Mast(P, surface, x, z, p.X - p.Dz * side * .12, p.Z + p.Dx * side * .12, height));
                }
            }
            return lamps;
        }

        static readonly double[][] Day =
        {
            new[] { 0, .25, .32, .55, 1 }, new[] { 5, .25, .32, .55, 1 }, new[] { 6, .58, .5, .64, .7 }, new[] { 6.75, 1, .85, .74, .1 },
            new[] { 8, 1, .94, .88, 0 }, new[] { 9.5, 1, 1, 1, 0 }, new[] { 16.0, 1, 1, 1, 0 }, new[] { 17.5, 1, .85, .66, .08 },
            new[] { 18.5, .86, .55, .54, .7 }, new[] { 19.5, .42, .42, .67, 1 }, new[] { 21, .25, .32, .55, 1 }, new[] { 24, .25, .32, .55, 1 },
        };

        /// <summary>The wash the frame is multiplied by, and how far up the lamps are, at an hour (0 to 24).</summary>
        public static (double r, double g, double b, double lamps) LightAt(double hour)
        {
            hour = (hour % 24 + 24) % 24;
            var k = 1;
            while (k < Day.Length - 1 && Day[k][0] < hour) k++;
            var a = Day[k - 1];
            var b = Day[k];
            var t = (hour - a[0]) / JsMath.Max(1e-6, b[0] - a[0]);
            var u = t * t * (3 - 2 * t);
            return (a[1] + (b[1] - a[1]) * u, a[2] + (b[2] - a[2]) * u, a[3] + (b[3] - a[3]) * u, a[4] + (b[4] - a[4]) * u);
        }

        public static string HourName(double hour) =>
            hour < 5 || hour >= 21 ? "night" : hour < 6.25 ? "dawn" : hour < 7.5 ? "sunrise" : hour < 10 ? "morning" : hour < 15.5 ? "day" :
            hour < 17 ? "afternoon" : hour < 18 ? "golden hour" : hour < 19 ? "sunset" : "dusk";
    }
}
