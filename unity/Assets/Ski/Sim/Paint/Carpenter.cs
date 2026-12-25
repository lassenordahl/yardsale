using System;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// Builds painted things in metres in a frame of their own: s ahead, q to the right, up from its floor. The same
    /// brush strokes as the cabins, over plain faces so nothing shows through.
    /// </summary>
    public sealed class Carpenter
    {
        const double M = Units.Metre;
        public readonly Painter P;
        readonly double x, y, z, dx, dz;

        public static readonly uint[] Snow = { 0xfff8e5, 0xfffdf1, 0xf3f3ee }, SnowShade = { 0xaec3e2, 0xbccde6, 0xa3badd }, Timber = { 0x8a4a2c, 0x9a5531, 0x7c4129 },
            DarkTimber = { 0x4a2a2a, 0x57312c, 0x41242a }, Stone = { 0x77727c, 0x8a838a, 0x66636f };

        /// <param name="y">The floor's height (units).</param>
        public Carpenter(Painter p, double x, double y, double z, double dx, double dz) { P = p; this.x = x; this.y = y; this.z = z; this.dx = dx; this.dz = dz; }

        /// <summary>Another frame at (s, q, up) of this one, turned right by <paramref name="turn"/> radians.</summary>
        public Carpenter At(double s, double q, double up = 0, double turn = 0)
        {
            double c = Math.Cos(turn), n = Math.Sin(turn);
            return new Carpenter(P, x + (s * dx + q * dz) * M, y + up * M, z + (s * dz - q * dx) * M, dx * c + dz * n, dz * c - dx * n);
        }

        public double[] Point(double s, double q, double up) => new[] { x + (s * dx + q * dz) * M, y + up * M, z + (s * dz - q * dx) * M };
        double[] Way(double s, double q, double up) => new[] { s * dx + q * dz, up, s * dz - q * dx };
        public double R() => P.Rand.Next();
        public double J(double a) => P.Jitter(a);
        public uint Pick(uint[] list) => P.Pick(list);

        /// <summary>A stroke from a to b, <paramref name="wide"/> metres each way across (given as a direction) and <paramref name="deep"/> thick.</summary>
        public void Stroke((double s, double q, double up) a, (double s, double q, double up) b, (double s, double q, double up) across, double wide, double deep, uint ink, double taper = .1) =>
            P.Mark(Point(a.s, a.q, a.up), Point(b.s, b.q, b.up), Way(across.s, across.q, across.up), wide * M, deep * M, ink, taper);

        public void Post(double s, double q, double from, double to, double wide, uint ink) => Stroke((s, q, from), (s, q, to), (0, 1, 0), wide, wide, ink, .04);

        public void Face((double s, double q, double up) a, (double s, double q, double up) b, (double s, double q, double up) c, (double s, double q, double up) d, uint ink) =>
            P.Quad(Point(a.s, a.q, a.up), Point(b.s, b.q, b.up), Point(c.s, c.q, c.up), Point(d.s, d.q, d.up), ink);

        /// <summary>A block: five faces, the top its own colour.</summary>
        public void Box(double s0, double s1, double q0, double q1, double low, double high, uint side, uint top)
        {
            Face((s0, q0, low), (s0, q1, low), (s0, q1, high), (s0, q0, high), side);
            Face((s1, q0, low), (s1, q1, low), (s1, q1, high), (s1, q0, high), side);
            Face((s0, q0, low), (s1, q0, low), (s1, q0, high), (s0, q0, high), side);
            Face((s0, q1, low), (s1, q1, low), (s1, q1, high), (s0, q1, high), side);
            Face((s0, q0, high), (s1, q0, high), (s1, q1, high), (s0, q1, high), top);
        }

        /// <summary>Rings of points round the middle, closed at the top: domes, drums, balls, cones.</summary>
        public void Turned(double s, double q, (double r, double up)[] rings, int sides, Func<int, int, uint> ink, double squash = 1)
        {
            for (var k = 0; k + 1 < rings.Length; k++)
                for (var j = 0; j < sides; j++)
                {
                    (double, double, double) On(int ring, int side)
                    {
                        var a = 2 * Math.PI * side / sides;
                        return (s + squash * rings[ring].r * Math.Cos(a), q + rings[ring].r * Math.Sin(a), rings[ring].up);
                    }
                    Face(On(k, j), On(k, j + 1), On(k + 1, j + 1), On(k + 1, j), ink(k, j));
                }
        }

        /// <summary>A ball of snow, or anything round.</summary>
        public void Ball(double s, double q, double up, double r, uint[] lit, uint[] shade, int sides = 9)
        {
            var rings = new (double, double)[6];
            for (var k = 0; k < rings.Length; k++) { var a = Math.PI * (k / 5.0 - .5); rings[k] = (r * Math.Cos(a) + .001, up + r * Math.Sin(a)); }
            Turned(s, q, rings, sides, (k, _) => Pick(k > 1 ? lit : shade));
        }

        /// <summary>A gable roof along q: thick snow over dark boards, hanging over the walls by <paramref name="over"/>.</summary>
        public void Roof(double depth, double width, double eaves, double rise, double over, uint board)
        {
            double hs = depth / 2 + over, hq = width / 2 + over, drop = rise * over / (depth / 2);
            foreach (var k in new[] { -1, 1 })
            {
                double low = eaves - drop, high = eaves + rise;
                // The boards, and the snow lying on them.
                Face((k * hs, -hq, low), (k * hs, hq, low), (0, hq, high), (0, -hq, high), board);
                var snow = k * (dx * .9 + dz * .1) > -.1 ? Snow : SnowShade; // the painted light comes from one side, as on the cabins
                const double thick = .55;
                Face((k * (hs - .15), -hq + .1, low + thick), (k * (hs - .15), hq - .1, low + thick), (0, hq - .1, high + thick), (0, -hq + .1, high + thick), Pick(snow));
                Face((k * (hs - .15), -hq + .1, low), (k * (hs - .15), hq - .1, low), (k * (hs - .15), hq - .1, low + thick), (k * (hs - .15), -hq + .1, low + thick), Pick(SnowShade));
                foreach (var e in new[] { -1, 1 })
                {
                    Face((k * (hs - .15), e * (hq - .1), low), (k * (hs - .15), e * (hq - .1), low + thick), (0, e * (hq - .1), high + thick), (0, e * (hq - .1), high), Pick(SnowShade));
                    Stroke((k * hs, e * hq, low), (0, e * hq, high), (0, 0, 1), .26, .12, Pick(DarkTimber), .05);
                }
                // Brushed down the slope.
                var n = (int)(width / 2.1) + 2;
                for (var i = 0; i < n; i++)
                {
                    double q = -hq + .5 + (2 * hq - 1) * (i + .5 + J(.3)) / n, t0 = .06 + .3 * R(), t1 = .62 + .36 * R();
                    (double, double, double) On(double t) => (k * hs * (1 - t), q + J(.3), low + (high - low) * t + thick + .06);
                    Stroke(On(t0), On(t1), (0, 1, 0), .5 + .5 * R(), .12, Pick(snow), .5);
                }
                // Fat along the eaves.
                for (var i = 0; i < n; i++) { var q = -hq + (2 * hq) * (i + .1) / n; Stroke((k * (hs - .1), q, low + .3), (k * (hs - .1), Math.Min(hq, q + 2 * hq / n * 1.1), low + .26 + J(.08)), (0, 0, 1), .34, .28, Pick(SnowShade), .4); }
            }
            Stroke((0, -hq, eaves + rise + .5), (0, hq, eaves + rise + .5), (1, 0, 0), .5, .3, 0xfffdf1, .3);
        }

        /// <summary>
        /// A house with its ridge along q, <paramref name="floors"/> high: stone foot, boarded walls, rows of lit windows,
        /// a balcony to a floor on the front (+s), and its roof. Returns nothing: it is all in the painter.
        /// </summary>
        public void House(double depth, double width, int floors, uint[] boards, uint trim, double pitch = .62, bool balconies = true)
        {
            const double storey = 3.1, plinth = 1.1;
            double hs = depth / 2, hq = width / 2, top = plinth + floors * storey, rise = pitch * hs;
            Box(-hs - .25, hs + .25, -hq - .25, hq + .25, -2, plinth, Pick(Stone), Pick(Stone));
            for (var k = 0; k < (int)(width / 1.6); k++) Stroke((hs + .3, -hq + 1.6 * k, .3 + .5 * R()), (hs + .3, -hq + 1.6 * k + 1.2, .3 + .5 * R()), (0, 0, 1), .3, .1, Pick(Stone), .3);
            Box(-hs, hs, -hq, hq, plinth, top, boards[0], boards[0]);
            foreach (var e in new[] { -1, 1 })
            {
                // The gable ends.
                var i = P.Vertex(Point(-hs, e * hq, top)[0], Point(-hs, e * hq, top)[1], Point(-hs, e * hq, top)[2], boards[0]);
                var b = Point(hs, e * hq, top); var c = Point(0, e * hq, top + rise);
                P.Vertex(b[0], b[1], b[2], boards[0]); P.Vertex(c[0], c[1], c[2], boards[0]);
                P.Idx.Add(i); P.Idx.Add(i + 1); P.Idx.Add(i + 2);
            }
            for (var up = plinth + .4; up < top + rise - .5; up += .78)
            {
                var wide = up < top ? hs : hs * (1 - (up - top) / rise);
                foreach (var e in new[] { -1, 1 })
                {
                    Stroke((-wide, e * (hq + .03), up), (wide, e * (hq + .03), up + J(.06)), (0, 0, 1), .37, .07, Pick(boards), .03);
                    if (up < top) Stroke((e * (hs + .03), -hq, up), (e * (hs + .03), hq, up + J(.06)), (0, 0, 1), .37, .07, Pick(boards), .02);
                }
            }
            foreach (var a in new[] { -1, 1 })
                foreach (var e in new[] { -1, 1 }) Post(a * (hs + .05), e * (hq + .05), 0, top, .22, trim);
            void Window(bool side, int e, double at, double up, bool lit)
            {
                (double, double, double) On(double u, double v, double off) => side ? (at + u, e * (hq + off), up + v) : (e * (hs + off), at + u, up + v);
                Face(On(-.72, -.1, .13), On(.72, -.1, .13), On(.72, 1.62, .13), On(-.72, 1.62, .13), trim);
                Face(On(-.55, .06, .17), On(.55, .06, .17), On(.55, 1.46, .17), On(-.55, 1.46, .17), lit ? R() < .5 ? 0xffd98au : 0xffc566u : 0x35506eu);
                Face(On(-.05, .06, .19), On(.05, .06, .19), On(.05, 1.46, .19), On(-.05, 1.46, .19), trim);
                Face(On(-.85, -.26, .3), On(.85, -.26, .3), On(.85, -.08, .3), On(-.85, -.08, .3), 0xfff8e5);
            }
            for (var f = 0; f < floors; f++)
            {
                var up = plinth + f * storey + .95;
                var n = Math.Max(1, (int)(width / 3.1));
                for (var i = 0; i < n; i++)
                {
                    var q = -hq + width * (i + .5) / n;
                    foreach (var e in new[] { -1, 1 })
                        if (!(f == 0 && e == 1 && i == n / 2)) Window(false, e, q, up, R() < .62);
                }
                var m = Math.Max(1, (int)(depth / 3.6));
                for (var i = 0; i < m; i++) foreach (var e in new[] { -1, 1 }) Window(true, e, -hs + depth * (i + .5) / m, up, R() < .62);
                if (f == 0 || !balconies) continue;
                // A balcony along the front with snow on its rail.
                double deck = up - .95;
                Box(hs, hs + 1.5, -hq + .4, hq - .4, deck - .16, deck, trim, Pick(Timber));
                foreach (var rail in new[] { .5, .95 }) Stroke((hs + 1.45, -hq + .4, deck + rail), (hs + 1.45, hq - .4, deck + rail), (0, 0, 1), .1, .08, Pick(DarkTimber), .02);
                Stroke((hs + 1.45, -hq + .5, deck + 1.1), (hs + 1.45, hq - .5, deck + 1.08), (1, 0, 0), .16, .1, 0xfffdf1, .3);
                for (var q = -hq + .4; q <= hq - .3; q += 1.9) Post(hs + 1.45, q, deck - .1, deck + 1, .08, Pick(DarkTimber));
            }
            // The way in, with a light over it.
            Face((hs + .16, -1, plinth - .9), (hs + .16, 1, plinth - .9), (hs + .16, 1, plinth + 2), (hs + .16, -1, plinth + 2), 0x3a2230);
            Face((hs + .2, -.8, plinth - .85), (hs + .2, .8, plinth - .85), (hs + .2, .8, plinth + 1.8), (hs + .2, -.8, plinth + 1.8), 0xffcf7a);
            At(0, 0).Roof(depth, width, top, rise, 1.25, Pick(DarkTimber));
            // A chimney.
            double cq = hq * (.35 + .3 * R()) * (R() < .5 ? -1 : 1), cs = -hs * .35;
            Box(cs - .55, cs + .55, cq - .55, cq + .55, top, top + rise + 1.6, Pick(Stone), 0xfff8e5);
        }

        /// <summary>A parked car facing +s, or a bus with <paramref name="length"/> over 8.</summary>
        public void Car(uint paint, double length, double high, double snowed)
        {
            double hl = length / 2, hw = length > 8 ? 1.3 : .95, sill = .38, belt = length > 8 ? 1.2 : high * .58;
            const uint glass = 0x2b415c, tyre = 0x1f2030;
            Box(-hl, hl, -hw, hw, sill, belt, paint, paint);
            double front = length > 8 ? hl - .1 : hl - length * .30, back = length > 8 ? -hl + .1 : -hl + length * (high > 1.75 ? .05 : .2), inset = length > 8 ? .02 : .13;
            Box(back, front, -hw + inset, hw - inset, belt, high, glass, paint);
            foreach (var s in new[] { back, (back + front) / 2, front }) foreach (var e in new[] { -1, 1 }) Face((s - .08, e * (hw - inset + .02), belt), (s + .08, e * (hw - inset + .02), belt), (s + .08, e * (hw - inset + .02), high), (s - .08, e * (hw - inset + .02), high), paint);
            foreach (var s in new[] { -hl * .62, hl * .62 }) foreach (var e in new[] { -1, 1 }) Face((s - .38, e * (hw + .03), .02), (s + .38, e * (hw + .03), .02), (s + .32, e * (hw + .03), .72), (s - .32, e * (hw + .03), .72), tyre);
            foreach (var e in new[] { -1, 1 })
            {
                Face((hl + .02, e * hw * .55, .62), (hl + .02, e * hw * .9, .62), (hl + .02, e * hw * .9, .84), (hl + .02, e * hw * .55, .84), 0xfff2c4);
                Face((-hl - .02, e * hw * .55, .62), (-hl - .02, e * hw * .9, .62), (-hl - .02, e * hw * .9, .84), (-hl - .02, e * hw * .55, .84), 0xc8321f);
            }
            if (snowed > 0) Box(back + .1, front - .1, -hw + inset + .05, hw - inset - .05, high, high + snowed, Pick(SnowShade), Pick(Snow));
            if (length < 8 && R() < .55)
            {
                // Skis on the roof.
                foreach (var e in new[] { -.4, -.2, .25 }) Stroke((back - .1, e, high + snowed + .1), (front + .3, e, high + snowed + .12), (0, 1, 0), .07, .04, Pick(new uint[] { 0xd23c2a, 0x1f8a8f, 0xf2b632, 0x2c3557 }), .1);
            }
        }
    }
}
