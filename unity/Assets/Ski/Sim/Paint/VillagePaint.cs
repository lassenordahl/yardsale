using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// The villages at the foot of the mountain, laid out as Palisades and Kirkwood are: the snow front where every run
    /// and lift ends, a row of lodges and shops behind it round a square with a clock tower, then the car parks, and the
    /// road. In the place's own metres: s out from the mountain, q along it.
    /// </summary>
    public sealed class VillagePaint
    {
        const double M = Units.Metre;
        public readonly Painter Solid, Soft;
        public readonly List<Lamp> Lamps = new();
        public readonly List<(double x, double y, double z)> Windows = new();
        /// <summary>What was put up, for the tests.</summary>
        public int Buildings, Cars;

        static readonly uint[][] Walls =
        {
            new uint[] { 0xa85a34, 0xb4633a, 0x9b5130 }, new uint[] { 0x7a3f30, 0x874736, 0x6d372c }, new uint[] { 0xd8b98a, 0xe2c596, 0xccac7e },
            new uint[] { 0x2f5a63, 0x376670, 0x284f59 }, new uint[] { 0x8f2f2a, 0x9d3730, 0x812824 }, new uint[] { 0x4b5b46, 0x55674f, 0x42513e },
        };
        static readonly uint[] Trims = { 0x3c2326, 0xf4ead2, 0x2c2f45, 0xf4ead2, 0xf4ead2, 0x2c2523 };
        static readonly uint[] Paints = { 0xc83a2b, 0x2a6f97, 0xf1efe6, 0x2b2f3d, 0x8c98a4, 0xe0a52c, 0x3c7a57, 0xb9c3ca, 0x6d2f3f, 0xd8d2c0, 0x1f4d63 };

        VillagePaint(int seed) { Solid = new Painter(seed); Soft = new Painter(seed + 1); }

        public static VillagePaint Paint(Place p, Func<double, double, double> ground)
        {
            var v = new VillagePaint((int)(p.Seed & 0xffff) + 31);
            var main = p.Rank == 2;
            var solid = new Carpenter(v.Solid, p.X, p.Y, p.Z, p.Dx, p.Dz);
            var soft = new Carpenter(v.Soft, p.X, p.Y, p.Z, p.Dx, p.Dz);
            void Lamp(double s, double q, double ts, double tq) { var (x, z) = p.At(s, q); var (tx, tz) = p.At(ts, tq); v.Lamps.Add(Lights.Mast(v.Solid, ground, x, z, tx, tz, .5)); }
            void House(double s, double q, double depth, double width, int floors, int look, double turn = Math.PI)
            {
                // Its front to the mountain, unless it is turned.
                var h = solid.At(s, q, 0, turn);
                h.House(depth, width, floors, Walls[look % Walls.Length], Trims[look % Trims.Length], .55 + .2 * h.R());
                v.Buildings++;
                for (var k = -1; k <= 1; k++) { var at = h.Point(depth / 2 + .4, k * width * .3, 3); v.Windows.Add((at[0], at[1], at[2])); }
            }

            // The lodges: the big ones look up the runs, the rest stand round the square behind them.
            var look = (int)(p.Seed % 6);
            var row = main ? new[] { (-84.0, 22.0, 3), (-52, 30, 4), (52, 30, 4), (84, 22, 3) } : new[] { (-50.0, 24.0, 3), (50, 26, 3) };
            foreach (var (q, width, floors) in row) House(2 + solid.J(2), q, 14, width, floors, look++);
            if (main) { House(4, -20, 11, 13, 2, look++); House(4, 20, 11, 13, 2, look++); }
            else House(5, 14, 11, 15, 2, look++);
            var back = main ? new[] { -96.0, -76, -58, -40, 40, 58, 76, 96 } : new[] { -66.0, -46, -28, 30, 50, 68 };
            foreach (var q in back) House(28 + solid.J(1.5), q, 10, 12 + 3 * solid.R(), 2, look++, q < 0 ? Math.PI + .06 : Math.PI - .06);
            // Sheds and chalets up either side of the snow front.
            foreach (var hand in new[] { -1, 1 })
                for (var k = 0; k < (main ? 4 : 2); k++)
                    House(-24 - 19 * k + solid.J(2), hand * ((main ? 116 : 92) + 4 * solid.R()), 8, 9.5, 1 + k % 2, look++, hand * Math.PI / 2 + Math.PI + solid.J(.2));

            // The clock tower, in the middle of the square.
            if (main)
            {
                var t = solid.At(20, 0);
                t.Box(-2, 2, -2, 2, -1, 13, 0x8a838a, 0x8a838a);
                for (var up = .6; up < 13; up += 1.05) foreach (var e in new[] { -1, 1 })
                {
                    t.Stroke((e * 2.03, -2, up), (e * 2.03, 2, up + t.J(.1)), (0, 0, 1), .44, .08, t.Pick(Carpenter.Stone), .05);
                    t.Stroke((-2, e * 2.03, up), (2, e * 2.03, up + t.J(.1)), (0, 0, 1), .44, .08, t.Pick(Carpenter.Stone), .05);
                }
                foreach (var turn in new[] { 0, Math.PI / 2, Math.PI, 3 * Math.PI / 2 })
                {
                    var f = t.At(0, 0, 10.8, turn);
                    void Disc(double r, double off, uint ink) { for (var j = 0; j < 12; j++) { double a = j * Math.PI / 6, b = a + Math.PI / 6; f.Face((off, 0, 0), (off, r * Math.Sin(a), r * Math.Cos(a)), (off, r * Math.Sin(b), r * Math.Cos(b)), (off, 0, 0), ink); } }
                    Disc(1.7, 2.12, 0x2c2f45); Disc(1.42, 2.16, 0xfff4d6);
                    f.Stroke((2.24, 0, 0), (2.24, .62, .62), (0, 1, -1), .1, .04, 0x2c2f45); f.Stroke((2.24, 0, 0), (2.24, -.5, 1.05), (0, 1, .5), .08, .04, 0x2c2f45);
                }
                t.Turned(0, 0, new[] { (3.2, 12.7), (2.9, 13.5), (.9, 17.2), (.05, 19.5) }, 4, (k, j) => k == 0 ? 0x4a2a2au : t.Pick(j % 4 < 2 ? Carpenter.Snow : Carpenter.SnowShade));
                t.Post(0, 0, 19, 21.4, .08, 0x2c2f45);
            }

            // The snow front: the finish banner, ski racks, tables under parasols, and people's skis stuck in the snow.
            var half = main ? 17.0 : 12;
            foreach (var e in new[] { -1, 1 }) solid.At(-46, e * half).Box(-.35, .35, -.35, .35, -.5, 8, 0xc83a2b, 0xfff8e5);
            for (var k = 0; k < 10; k++)
                soft.Face((-46, -half + 2 * half * k / 10, 5.6), (-46, -half + 2 * half * (k + 1) / 10, 5.6), (-46, -half + 2 * half * (k + 1) / 10, 8), (-46, -half + 2 * half * k / 10, 8), k % 2 == 0 ? 0xc83a2bu : 0xfff4d6u);
            for (var k = 0; k < (main ? 9 : 4); k++)
            {
                var q = (k % 2 == 0 ? 1 : -1) * (24 + 9 * (k / 2)) + soft.J(2);
                var r = solid.At(-13 - 5 * (k % 3), q);
                r.Post(0, 0, -.3, 2.4, .05, 0x3c2326);
                r.Turned(0, 0, new[] { (1.9, 2.1), (.05, 2.95) }, 8, (_, j) => j % 2 == 0 ? new uint[] { 0xc83a2b, 0x1f8a8f, 0xf2b632 }[k % 3] : 0xfff4d6);
                r.Turned(0, 0, new[] { (.9, .72), (.9, .8), (.01, .8) }, 8, (_, _) => 0x9a5531);
                foreach (var a in new[] { 0.0, 2.1, 4.2 }) r.At(1.5 * Math.Cos(a), 1.5 * Math.Sin(a)).Box(-.25, .25, -.25, .25, -.1, .48, 0x7c4129, 0x9a5531);
            }
            for (var k = 0; k < (main ? 8 : 4); k++)
            {
                var r = solid.At(-20 + soft.J(3), (k % 2 == 0 ? 1 : -1) * (12 + 11 * (k / 2)), 0, soft.J(.2));
                foreach (var e in new[] { -1.7, 1.7 }) r.Post(0, e, -.2, 1.1, .07, 0x4a2a2a);
                r.Stroke((0, -1.8, 1.05), (0, 1.8, 1.05), (0, 0, 1), .07, .07, 0x4a2a2a);
                for (var i = 0; i < 9; i++) r.Stroke((.3, -1.6 + .4 * i, 0), (-.05, -1.6 + .4 * i + r.J(.06), 1.75 + r.J(.12)), (0, 1, 0), .055, .03, r.Pick(new uint[] { 0xd23c2a, 0x1f8a8f, 0xf2b632, 0x2c3557, 0xf1efe6, 0x7c3a78 }), .3);
            }
            // Strings of flags from lodge to lodge.
            for (var line = 0; line < (main ? 3 : 1); line++)
            {
                double s = 13 + 4.5 * line, reach = main ? 36 : 26;
                foreach (var e in new[] { -1, 1 }) solid.At(s, e * reach).Post(0, 0, -.2, 6.4, .09, 0x3c2326);
                for (var k = 0; k < 34; k++)
                {
                    double a = -1 + k / 17.0, b = a + 1 / 17.0;
                    double Up(double t) => 6.2 - 1.7 * (1 - t * t);
                    if (Math.Abs(a) < .09 && main && line > 0) continue;
                    soft.Face((s, a * reach, Up(a)), (s, b * reach, Up(b)), (s, (a + b) / 2 * reach + .1, Up((a + b) / 2) - .85), (s, (a + b) / 2 * reach - .1, Up((a + b) / 2) - .85), soft.Pick(new uint[] { 0xc83a2b, 0xf2b632, 0x1f8a8f, 0xfff4d6, 0x2a6f97 }));
                }
            }

            // The car parks: ploughed down to the asphalt, a bank of snow round each, rows of cars, a bus stop, and lamps.
            var lots = main ? new[] { (-92.0, -12.0), (12, 92) } : new[] { (-58.0, -10.0), (10, 58) };
            foreach (var (q0, q1) in lots)
            {
                const double s0 = 44, s1 = 98;
                Asphalt(soft, s0, s1, q0, q1);
                Bank(solid, s0, q0, s0, q1); Bank(solid, s0, q0, s1, q0); Bank(solid, s0, q1, s1, q1); Bank(solid, s1, q0, s1, q1);
                for (var lane = 0; lane < 4; lane++)
                    for (var q = q0 + 4.2; q < q1 - 3; q += 2.9)
                    {
                        var s = s0 + 6 + 13.6 * lane + (lane % 2 == 1 ? -1.6 : 1.6);
                        soft.Face((s - 2.8, q - 1.52, .16), (s - 2.8, q - 1.38, .16), (s + 2.8, q - 1.38, .16), (s + 2.8, q - 1.52, .16), 0xdfe3e6);
                        if (solid.R() > (main ? .84 : .62)) continue;
                        var pick = solid.R();
                        solid.At(s + solid.J(.35), q + solid.J(.12), .12, (solid.R() < .7 ? 0 : Math.PI) + solid.J(.04)).Car(solid.Pick(Paints), pick < .5 ? 4.4 : pick < .85 ? 4.8 : 5.3, pick < .5 ? 1.5 : pick < .85 ? 1.85 : 1.95, solid.R() < .7 ? .1 + .3 * solid.R() : 0);
                        v.Cars++;
                    }
                foreach (var s in new[] { 58.0, 85 }) for (var q = q0 + 14; q < q1; q += 27) Lamp(s, q, s + 5, q + 3);
            }
            // The street between them, up to the square, and the bus stop on it.
            Asphalt(soft, 40, ToEdge, -5.5, 5.5);
            for (var s = 46.0; s < ToEdge - 6; s += 7) soft.Face((s, -.12, .17), (s, .12, .17), (s + 3, .12, .17), (s + 3, -.12, .17), 0xe8b83c);
            solid.At(66, 3, .1, Math.PI).Car(0x1f6f6a, 11.5, 3.1, .25);
            if (main) solid.At(84, 3, .1, Math.PI).Car(0xc83a2b, 11.5, 3.1, .3);
            foreach (var q in new[] { -8.5, 8.5 }) Lamp(44, q, 50, 0);
            Lamp(-30, main ? 24 : 18, -45, 0); Lamp(-30, main ? -24 : -18, -45, 0); Lamp(16, 9, 12, 0); Lamp(16, -9, 12, 0);
            // The board at the road with the map of the mountain.
            var sign = solid.At(ToEdge - 5, -11, 0, 0);
            foreach (var e in new[] { -3.0, 3 }) sign.Post(0, e, -.3, 5.4, .22, 0x4a2a2a);
            sign.Box(-.12, .12, -3.4, 3.4, 1.9, 5, 0x1c5a3c, 0xfff8e5);
            sign.Face((.2, -2.6, 2.3), (.2, 2.6, 2.3), (.2, .5, 4.6), (.2, -.5, 4.6), 0xfff4d6);
            sign.Roof(1.6, 7, 5.1, .7, .3, 0x4a2a2a);
            return v;
        }

        const double ToEdge = Country.ToRoad - 6;

        /// <summary>Asphalt, patched and streaked with snow, a hand over the ground.</summary>
        static void Asphalt(Carpenter c, double s0, double s1, double q0, double q1)
        {
            int n = Math.Max(1, (int)((s1 - s0) / 9)), m = Math.Max(1, (int)((q1 - q0) / 9));
            for (var i = 0; i < n; i++)
                for (var j = 0; j < m; j++)
                    c.Face((s0 + (s1 - s0) * i / n, q0 + (q1 - q0) * j / m, .12), (s0 + (s1 - s0) * i / n, q0 + (q1 - q0) * (j + 1) / m, .12), (s0 + (s1 - s0) * (i + 1) / n, q0 + (q1 - q0) * (j + 1) / m, .12),
                        (s0 + (s1 - s0) * (i + 1) / n, q0 + (q1 - q0) * j / m, .12), 0x59627a);
            for (var k = 0; k < (s1 - s0) * (q1 - q0) / 90; k++)
            {
                double s = s0 + 2 + (s1 - s0 - 4) * c.R(), q = q0 + 1 + (q1 - q0 - 2) * c.R(), l = 1 + 2.5 * c.R();
                c.Stroke((Math.Max(s0, s - l), q, .14), (Math.Min(s1, s + l), q + c.J(.5), .14), (0, 1, 0), .16 + .3 * c.R(), .03, c.R() < .45 ? 0xd8e2eeu : c.R() < .5 ? 0x4b546cu : 0x687188u, .5);
            }
        }

        /// <summary>A ploughed bank of snow.</summary>
        static void Bank(Carpenter c, double s0, double q0, double s1, double q1)
        {
            double l = JsMath.Hypot(s1 - s0, q1 - q0), us = (s1 - s0) / l, uq = (q1 - q0) / l;
            for (var t = 0.0; t < l; t += 3.4)
            {
                double a = t - .8, b = Math.Min(l + .8, t + 4.4), up = .35 + .3 * c.R();
                c.Stroke((s0 + us * a, q0 + uq * a, up), (s0 + us * b, q0 + uq * b, up + c.J(.12)), (-uq, us, 0), 1.0 + .3 * c.R(), .55 + .35 * c.R(), c.Pick(c.R() < .6 ? Carpenter.Snow : Carpenter.SnowShade), .4);
            }
        }

        // --- the road, and the resort's signs ---

        /// <summary>The road round the mountain: asphalt with snow blown over its edges, a broken line down its middle, and banks where it is ploughed to.</summary>
        public static Painted Road(Trail road, int from, int to, Func<double, double, bool> open)
        {
            var p = new Painter(77 + from);
            var line = road.Line;
            var half = road.Half - .6 * M;
            double[] At(int k, double q, double up) { var a = line[k]; return new[] { a.X + a.Dz * q, a.Y + up * M, a.Z - a.Dx * q }; }
            for (var k = from; k < to && k + 1 < line.Length; k++)
            {
                foreach (var e in new[] { -1, 1 })
                {
                    p.Quad(At(k, 0, .12), At(k + 1, 0, .12), At(k + 1, e * half, .12), At(k, e * half, .12), 0x59627a);
                    if (open(line[k].X + e * half * line[k].Dz, line[k].Z - e * half * line[k].Dx)) continue; // where a street or another road comes in
                    p.Mark(At(k, e * (half + .7 * M), .25), At(k + 1, e * (half + (.7 + p.Jitter(.3)) * M), .3 + p.Jitter(.15)), new[] { line[k].Dz, 0, -line[k].Dx }, (1.1 + p.Jitter(.3)) * M, .6 * M, p.Pick(e > 0 ? Carpenter.Snow : Carpenter.SnowShade), .1);
                }
                if (k % 2 == 0) p.Quad(At(k, -.12 * M, .17), At(k, .12 * M, .17), Lerp(At(k, .12 * M, .17), At(k + 1, .12 * M, .17), .55), Lerp(At(k, -.12 * M, .17), At(k + 1, -.12 * M, .17), .55), 0xe8b83c);
                if (k % 3 == 0) { var q = p.Jitter(half); p.Mark(At(k, q, .14), At(k + 1, q + p.Jitter(.3 * half), .14), new[] { line[k].Dz, 0, -line[k].Dx }, .3 * M, .03 * M, 0xd8e2ee, .5); }
            }
            return p.Named("Mountain road");
        }

        /// <summary>The cars that drive (<see cref="Traffic"/>), in their own frame: ahead is +z.</summary>
        public static Painted DrivenCar(int model)
        {
            var p = new Painter(1200 + 17 * model);
            var c = new Carpenter(p, 0, 0, 0, 0, 1);
            if (model == Traffic.Models - 1) c.Car(0x1f6f6a, 11.5, 3.1, .2);
            else c.Car(new uint[] { 0xc83a2b, 0x2a6f97, 0xe0a52c, 0xf1efe6, 0x3c7a57 }[model], model % 2 == 0 ? 4.5 : 4.9, model % 2 == 0 ? 1.5 : 1.88, .14);
            return p.Named("Car " + model);
        }

        static double[] Lerp(double[] a, double[] b, double t) => new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };

        /// <summary>
        /// The resort's marks on what it grooms: a post either side at the top of each trail, and one every 150 m down it,
        /// with its grade on (a green circle, a blue square, a black diamond). Off-piste stays bare, for the players to mark.
        /// </summary>
        public static Painted Signs(IEnumerable<Trail> trails, Func<double, double, double> ground)
        {
            var p = new Painter(88);
            foreach (var t in trails)
            {
                if (t.Road || t.By != TrailMarker.Resort) continue;
                for (var k = 2; k < t.Line.Length - 6; k += k < 3 ? 9 : 11)
                    foreach (var e in new[] { -1, 1 })
                    {
                        if (k > 3 && (k / 11 % 2 == 0) != (e > 0)) continue; // both at its top, then to alternate sides
                        var a = t.Line[k];
                        double q = e * (t.Half + 1.4 * M), x = a.X + a.Dz * q, z = a.Z - a.Dx * q;
                        // It faces up the hill, to who is coming.
                        var c = new Carpenter(p, x, ground(x, z), z, -a.Dx, -a.Dz);
                        c.Post(0, 0, -.5, 3.1, .09, 0x4a2a2a);
                        var size = k < 3 ? .95 : .7;
                        double mid = 2.7;
                        c.Box(-.06, .06, -size, size, mid - size, mid + size, 0xf6f1e2, 0xfff8e5);
                        var ink = t.Grade == TrailGrade.Green ? 0x2f8a4au : t.Grade == TrailGrade.Blue ? 0x1f62b0u : 0x15151du;
                        var r = size * .72;
                        if (t.Grade == TrailGrade.Blue) c.Face((.1, -r, mid - r), (.1, r, mid - r), (.1, r, mid + r), (.1, -r, mid + r), ink);
                        else if (t.Grade == TrailGrade.Black) c.Face((.1, 0, mid - 1.25 * r), (.1, 1.0 * r, mid), (.1, 0, mid + 1.25 * r), (.1, -1.0 * r, mid), ink);
                        else for (var j = 0; j < 10; j++) { double u = j * Math.PI / 5, w = u + Math.PI / 5; c.Face((.1, 0, mid), (.1, r * Math.Sin(u), mid + r * Math.Cos(u)), (.1, r * Math.Sin(w), mid + r * Math.Cos(w)), (.1, 0, mid), ink); }
                        c.Stroke((0, -size, mid + size + .1), (0, size, mid + size + .1), (1, 0, 0), .16, .14, 0xfffdf1, .3);
                    }
            }
            return p.Named("Trail signs");
        }
    }

    /// <summary>The small things between the places: yurts, igloos, a patrol hut, campfires, snowmen, trunks to jump.</summary>
    public static class PropPaint
    {
        public static (Painted solid, Painted soft, List<Lamp> lamps) Paint(Place p, Func<double, double, double> ground)
        {
            var hard = new Painter((int)(p.Seed & 0xffff));
            var loose = new Painter((int)(p.Seed & 0xffff) + 1);
            var lamps = new List<Lamp>();
            Carpenter On(Painter with, double s, double q, double turn = 0)
            {
                var (x, z) = p.At(s, q);
                return new Carpenter(with, x, ground(x, z), z, p.Dx, p.Dz).At(0, 0, 0, turn);
            }
            void Glow(double s, double q, double up)
            {
                var (x, z) = p.At(s, q);
                var y = ground(x, z);
                lamps.Add(new Lamp { Dim = true, X = x, Y = y + up * Units.Metre, Z = z, Tx = x + .2, Ty = y, Tz = z + .2 });
            }
            var turn = p.Phase;
            switch (p.Kind)
            {
                case PlaceKind.Yurts:
                    for (var k = 0; k < 3; k++)
                    {
                        double a = turn + k * 2.1, s = 6 * Math.Cos(a), q = 6 * Math.Sin(a);
                        var c = On(hard, s, q, Math.Atan2(-q, -s));
                        var cloth = new uint[] { 0xe9dcc0, 0xc9573a, 0x2f7f84 }[(k + (int)(p.Seed % 3)) % 3];
                        c.Turned(0, 0, new[] { (2.6, -.6), (2.6, 2.1), (2.85, 2.05), (1.5, 3.2), (.55, 3.7), (.5, 4.0), (.01, 4.1) }, 14, (r, j) => r == 0 ? j % 2 == 0 ? cloth : 0xf4ead2u : r > 2 && j % 14 < 9 ? c.Pick(Carpenter.Snow) : c.Pick(Carpenter.SnowShade));
                        c.Turned(0, 0, new[] { (2.66, 1.55), (2.66, 1.85) }, 14, (_, j) => j % 2 == 0 ? 0xf2b632u : 0xc83a2bu);
                        c.Face((2.62, -.6, -.2), (2.62, .6, -.2), (2.62, .6, 1.75), (2.62, -.6, 1.75), 0x4a2a2a);
                        c.Face((2.66, -.45, -.1), (2.66, .45, -.1), (2.66, .45, 1.6), (2.66, -.45, 1.6), 0xffcf7a);
                        c.Post(-1.2, 1.2, 2.5, 4.9, .12, 0x2b2f3d);
                        Glow(s * .4, q * .4, 1.2);
                    }
                    break;
                case PlaceKind.Patrol:
                {
                    var c = On(hard, 0, -2, .2 * Math.Sin(turn));
                    c.House(5.5, 8, 1, new uint[] { 0xc83a2b, 0xb93426, 0xd04534 }, 0xf6f1e2, .7, false);
                    // The cross on its gable, both ends.
                    foreach (var e in new[] { -1, 1 })
                    {
                        c.Box(-1, 1, Math.Min(e * 4.1, e * 4.25), Math.Max(e * 4.1, e * 4.25), 2.3, 4.3, 0xf6f1e2, 0xf6f1e2);
                        c.Face((-.22, e * 4.3, 2.55), (.22, e * 4.3, 2.55), (.22, e * 4.3, 4.05), (-.22, e * 4.3, 4.05), 0xc8221a);
                        c.Face((-.75, e * 4.3, 3.08), (.75, e * 4.3, 3.08), (.75, e * 4.3, 3.52), (-.75, e * 4.3, 3.52), 0xc8221a);
                    }
                    var f = On(hard, 5, 6);
                    f.Post(0, 0, -.5, 7, .08, 0x2b2f3d);
                    On(loose, 5, 6).Face((0, 0, 5.2), (0, 2.4, 5.3), (0, 2.4, 6.8), (0, 0, 6.9), 0xc83a2b);
                    // Two toboggans.
                    foreach (var e in new[] { 0, 1 }) { var b = On(hard, 5.5 + 1.3 * e, -5, .3); b.Box(-1.2, 1.2, -.4, .4, .05, .4, 0xe0701f, 0x2b2f3d); b.Stroke((-1.2, 0, .3), (-2.4, 0, .9), (0, 1, 0), .05, .05, 0x2b2f3d); }
                    Glow(2, 1, 1.4);
                    break;
                }
                case PlaceKind.Igloos:
                    for (var k = 0; k < 2 + p.Seed % 2; k++)
                    {
                        double a = turn + k * 2.2, s = 5 * Math.Cos(a), q = 5 * Math.Sin(a), size = k == 0 ? 2.5 : 1.8;
                        var c = On(hard, s, q, Math.Atan2(-q, -s));
                        var rings = new (double, double)[7];
                        for (var r = 0; r < 7; r++) { var b = Math.PI / 2 * r / 6; rings[r] = (size * Math.Cos(b) + .01, size * Math.Sin(b) - .15); }
                        // Blocks: every other a little bluer.
                        c.Turned(0, 0, rings, 12, (r, j) => (r + j) % 2 == 0 ? c.Pick(Carpenter.Snow) : 0xdbe6f3u);
                        for (var r = 1; r < 6; r++) for (var j = 0; j < 12; j += 1) { var u = 2 * Math.PI * (j + .5 * r) / 12; var (rr, up) = rings[r]; var (r2, up2) = rings[Math.Min(6, r + 1)]; c.Stroke((rr * 1.01 * Math.Cos(u), rr * 1.01 * Math.Sin(u), up), (r2 * 1.01 * Math.Cos(u), r2 * 1.01 * Math.Sin(u), up2), (-Math.Sin(u), Math.Cos(u), 0), .03, .02, 0x8fabd2, .1); }
                        c.Box(size * .8, size + 1.1, -.75, .75, -.2, 1.05, c.Pick(Carpenter.SnowShade), 0xfffdf1);
                        c.Face((size + 1.12, -.48, -.1), (size + 1.12, .48, -.1), (size + 1.12, .4, .8), (size + 1.12, -.4, .8), 0xffcf7a);
                        Glow(s * .3, q * .3, .6);
                    }
                    break;
                case PlaceKind.Snowmen:
                    for (var k = 0; k < 3 + p.Seed % 3; k++)
                    {
                        double a = turn + k * 1.5, r = 2.2 + 1.5 * (k % 2), size = .75 + .35 * ((p.Seed >> k) % 7) / 7.0;
                        // Skied through: they are only snow. They look up the hill.
                        var c = On(loose, r * Math.Cos(a), r * Math.Sin(a), Math.PI + .5 * Math.Sin(3 * a));
                        c.Ball(0, 0, .6 * size, .85 * size, Carpenter.Snow, Carpenter.SnowShade);
                        c.Ball(0, 0, 1.65 * size, .6 * size, Carpenter.Snow, Carpenter.SnowShade);
                        c.Ball(0, 0, 2.45 * size, .42 * size, Carpenter.Snow, Carpenter.SnowShade);
                        c.Stroke((.38 * size, 0, 2.45 * size), (.95 * size, 0, 2.4 * size), (0, 1, 0), .08 * size, .08 * size, 0xe8782a, .9);
                        foreach (var e in new[] { -1, 1 })
                        {
                            c.Box(.36 * size, .43 * size, e * .17 * size - .05, e * .17 * size + .05, 2.55 * size, 2.66 * size, 0x15151d, 0x15151d);
                            c.Stroke((0, e * .5 * size, 1.75 * size), (.2, e * 1.35 * size, (2.1 + .3 * e) * size), (1, 0, 0), .04, .04, 0x4a2a2a, .3);
                        }
                        var ink = new uint[] { 0xc83a2b, 0x1f8a8f, 0xf2b632, 0x7c3a78 }[(k + p.Seed) % 4];
                        c.Turned(0, 0, new[] { (.47 * size, 2.0 * size), (.5 * size, 2.18 * size), (.4 * size, 2.2 * size) }, 9, (_, _) => ink);
                        if (k % 2 == 0) c.Turned(0, 0, new[] { (.62 * size, 2.72 * size), (.62 * size, 2.78 * size), (.36 * size, 2.79 * size), (.34 * size, 3.3 * size), (.01, 3.31 * size) }, 9, (_, _) => 0x1c1c26);
                        else c.Turned(0, 0, new[] { (.46 * size, 2.6 * size), (.36 * size, 2.98 * size), (.01, 3.2 * size) }, 9, (_, _) => ink);
                    }
                    break;
                case PlaceKind.Camp:
                {
                    var c = On(hard, 0, 0);
                    for (var k = 0; k < 7; k++) { var a = 2 * Math.PI * k / 7; c.At(1.1 * Math.Cos(a), 1.1 * Math.Sin(a)).Box(-.3, .3, -.3, .3, -.2, .3 + c.J(.08), c.Pick(Carpenter.Stone), c.Pick(Carpenter.Stone)); }
                    for (var k = 0; k < 5; k++) { var a = 1.26 * k; c.Stroke((.7 * Math.Cos(a), .7 * Math.Sin(a), .05), (0, 0, .95), (-Math.Sin(a), Math.Cos(a), 0), .12, .12, 0x4a2a2a); }
                    var fire = On(loose, 0, 0);
                    for (var k = 0; k < 9; k++) { var a = .7 * k; fire.Stroke((.3 * Math.Cos(a), .3 * Math.Sin(a), .3), (.1 * Math.Cos(a + 1), .1 * Math.Sin(a + 1), 1.1 + .6 * fire.R()), (-Math.Sin(a), Math.Cos(a), 0), .16, .1, fire.Pick(new uint[] { 0xff8a1f, 0xffc23a, 0xf0521c, 0xffe08a }), .95); }
                    for (var k = 0; k < 4; k++)
                    {
                        var a = turn + k * Math.PI / 2;
                        var b = On(hard, 3.6 * Math.Cos(a), 3.6 * Math.Sin(a), a + Math.PI / 2);
                        b.Stroke((-1.3, 0, .28), (1.3, 0, .28), (0, 1, 0), .32, .3, b.Pick(Carpenter.Timber), .03);
                        b.Stroke((-1.0, 0, .56), (1.0, 0, .56), (0, 1, 0), .24, .07, 0xfffdf1, .4);
                        if (k % 2 == 0) b.At(1.9, 0).Stroke((0, 0, -.1), (.1, .1, 1.8), (0, 1, 0), .07, .04, b.Pick(new uint[] { 0xd23c2a, 0x1f8a8f, 0xf2b632 }), .3);
                    }
                    Glow(0, 0, .9);
                    break;
                }
                case PlaceKind.Log:
                {
                    var c = On(loose, 1.2, 0, .1 * Math.Sin(turn));
                    c.Stroke((0, -9.5, .15), (0, 9.5, .3), (0, 0, 1), .62, .55, 0x7c4129, .06);
                    for (var k = 0; k < 16; k++) c.Stroke((.5, -9 + 1.15 * k, .1 + c.J(.4)), (.5, -7.6 + 1.15 * k, .1 + c.J(.4)), (0, 0, 1), .11, .08, c.Pick(Carpenter.DarkTimber), .5);
                    for (var k = 0; k < 9; k++) c.Stroke((-.1, -9 + 2 * k, .78), (-.1, -7 + 2 * k, .8 + c.J(.06)), (1, 0, 0), .42, .14, c.Pick(Carpenter.Snow), .4);
                    foreach (var e in new[] { -1, 1 }) for (var k = 0; k < 2; k++) c.Stroke((.2, e * (6 + 2 * k), .5), (.9, e * (6.4 + 2 * k), 1.5), (0, 1, 0), .1, .1, 0x4a2a2a, .7);
                    break;
                }
            }
            return (hard.Named("Prop"), loose.Named("Prop, soft"), lamps);
        }
    }
}
