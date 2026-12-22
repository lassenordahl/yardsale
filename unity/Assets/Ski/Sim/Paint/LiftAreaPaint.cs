using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// The lift areas drawn in the painted look (<see cref="LiftAreas"/>): packed-snow strokes, the rope maze, the load
    /// line, the operator's shack, the unload ramp, galvanised railings with dark caps and a yellow sign, and slatted snow fences.
    /// Solid (the shack, the railings), soft (the maze ropes), the snow fences (skied through: lath gives, and a solid
    /// one out in the powder caught skiers coming down past a station) and flat (the pad, the line, the ramp's snow),
    /// as four painters.
    /// </summary>
    public sealed class LiftAreaPaint
    {
        public readonly Painter Solid = new(611), Soft = new(612), Flat = new(613), Fence = new(614);

        // Galvanised steel, lit and shaded; dark caps (Kirkwood's terminals are dark green steel); weathered snow-fence lath.
        static readonly uint[] Steel = { 0xa9b3bd, 0x98a3ae, 0xb8c0c8 };
        static readonly uint[] SteelShade = { 0x6d7a8c, 0x5f6c80 };
        static readonly uint[] Cap = { 0x2f3b38, 0x34423e };
        static readonly uint[] Lath = { 0x6b5141, 0x5a4438, 0x7a5d48, 0x4e3c33 };
        static readonly uint[] Packed = { 0xf3efe6, 0xe9e8e4, 0xf7f3ea };
        static readonly uint[] PackedShade = { 0xc5d3e8, 0xbccce4 };
        static readonly uint[] Shack = { 0xc4472c, 0xb53f29, 0xcf5431 };
        static readonly double[] Up = { 0, 1, 0 };

        public static LiftAreaPaint Paint(List<LiftAreas.Area> areas, Func<double, double, double> surface)
        {
            var paint = new LiftAreaPaint();
            foreach (var area in areas)
                foreach (var piece in area.Pieces)
                    switch (piece.Kind)
                    {
                        case LiftAreas.Kind.Pad: paint.Pad(area, piece.Line, surface); break;
                        case LiftAreas.Kind.Maze: Fences.RopeLine(paint.Soft, surface, piece.Line, .07, .11, flags: false); break;
                        case LiftAreas.Kind.LoadLine: paint.LoadLine(area, piece.Line, surface); break;
                        case LiftAreas.Kind.Shack: paint.OperatorShack(area, piece.Line, surface); break;
                        case LiftAreas.Kind.Ramp: paint.Ramp(area, piece.Line, surface); break;
                        case LiftAreas.Kind.Rail: paint.Rail(piece.Line, surface); break;
                        case LiftAreas.Kind.SnowFence: paint.SnowFence(piece.Line, surface); break;
                    }
            return paint;
        }

        static double[] P(double x, double y, double z) => new[] { x, y, z };

        /// <summary>
        /// Across a stroke from (ax, az) to (bx, bz), level. A brush's width runs perpendicular to its across direction
        /// in the stroke's plane, so a stroke laid flat takes the level perpendicular, never straight up (with up, the
        /// pad's corduroy stood on edge as white slabs).
        /// </summary>
        static double[] Level(double ax, double az, double bx, double bz)
        {
            var l = JsMath.Hypot(bx - ax, bz - az);
            return l < 1e-12 ? P(1, 0, 0) : P(-(bz - az) / l, 0, (bx - ax) / l);
        }

        /// <summary>
        /// A band laid on the snow from (x0, z0) to (x1, z1), half wide, lift over it: quads whose every corner is on the
        /// ground, so it follows the graded pad and its banks and never stands up out of them.
        /// </summary>
        void Band(Func<double, double, double> surface, double x0, double z0, double x1, double z1, double half, double lift, int steps, uint[] colors)
        {
            var across = Level(x0, z0, x1, z1);
            double nx = across[0] * half, nz = across[2] * half;
            double[] At(double x, double z) => P(x, surface(x, z) + lift, z);
            var color = Flat.Pick(colors); // one tone a band, so lanes read as lanes, not a checkerboard
            for (var k = 0; k < steps; k++)
            {
                double u0 = (double)k / steps, u1 = (k + 1.0) / steps;
                double px = x0 + (x1 - x0) * u0, pz = z0 + (z1 - z0) * u0, qx = x0 + (x1 - x0) * u1, qz = z0 + (z1 - z0) * u1;
                Flat.Quad(At(px - nx, pz - nz), At(px + nx, pz + nz), At(qx + nx, qz + nz), At(qx - nx, qz - nz), color);
            }
        }

        /// <summary>Corduroy laid by a snowcat over the pad: lanes along the line, lit and shaded in turn, wall to wall.</summary>
        void Pad(LiftAreas.Area area, List<(double x, double z)> outline, Func<double, double, double> surface)
        {
            var (ax, az) = outline[0];
            var (bx, bz) = outline[1];
            var (dx, dz) = outline[3];
            double cxl = dx - ax, czl = dz - az;
            const int lanes = 9;
            var half = .5 * JsMath.Hypot(cxl, czl) / lanes;
            for (var i = 0; i < lanes; i++)
            {
                var t = (i + .5) / lanes;
                double x0 = ax + cxl * t, z0 = az + czl * t, x1 = bx + cxl * t, z1 = bz + czl * t;
                // About 0.9 m a quad, so the corduroy follows the graded snow.
                Band(surface, x0, z0, x1, z1, half * .96, .003, 14, i % 2 == 0 ? Corduroy : CorduroyShade);
            }
        }

        static readonly uint[] Blue = { 0x2459c4 }, White = { 0xf2f5fa };
        // Groomed lanes: barely apart, the second a touch cooler, as a snowcat leaves a pad.
        static readonly uint[] Corduroy = { 0xf3f0e8, 0xf0eee8 }, CorduroyShade = { 0xe2e6ee, 0xdde3ec };

        /// <summary>The load line: a blue board laid in the snow across the up-going chairs' path, and a LOAD sign on two posts.</summary>
        void LoadLine(LiftAreas.Area area, List<(double x, double z)> line, Func<double, double, double> surface)
        {
            var (ax, az) = line[0];
            var (bx, bz) = line[1];
            Band(surface, ax, az, bx, bz, .011, .005, 4, Blue);
            Band(surface, ax, az, bx, bz, .003, .007, 4, White);
            // The sign beside it, facing the queue (down the line).
            var (sx, sz) = area.At(.27, Lifts.Gauge + .11);
            var y = surface(sx, sz);
            double ux = area.Cx * .03, uz = area.Cz * .03;
            foreach (var k in new[] { -1, 1 })
                Solid.Mark(P(sx + k * ux, y - .01, sz + k * uz), P(sx + k * ux, y + .1, sz + k * uz), P(area.Ux, 0, area.Uz), .0025, .0025, 0x3b4252, .1);
            var face = P(area.Ux, 0, area.Uz);
            Solid.Mark(P(sx - ux * 1.3, y + .085, sz - uz * 1.3), P(sx + ux * 1.3, y + .085, sz + uz * 1.3), face, .018, .004, 0x2459c4, .05);
            // Three white "letters" across the board.
            for (var i = -1; i <= 1; i++)
            {
                double lx = sx + ux * .7 * i, lz = sz + uz * .7 * i;
                Solid.Mark(P(lx - area.Ux * .005, y + .077, lz - area.Uz * .005), P(lx - area.Ux * .005, y + .093, lz - area.Uz * .005), P(area.Cx, 0, area.Cz), .003, .002, 0xf4f6fa, .2);
            }
        }

        /// <summary>A small red operator's shack with a band of windows all round and a snowy roof.</summary>
        void OperatorShack(LiftAreas.Area area, List<(double x, double z)> outline, Func<double, double, double> surface)
        {
            double cx = 0, cz = 0;
            foreach (var (x, z) in outline) { cx += x / 4; cz += z / 4; }
            var y = surface(cx, cz);
            foreach (var (x, z) in outline) y = Math.Min(y, surface(x, z));
            const double hs = .045, hc = .04, wall = .17;
            double Ux = area.Ux, Uz = area.Uz, Cx = area.Cx, Cz = area.Cz;
            double[] At(double s, double c, double h) => P(cx + s * Ux + c * Cx, y + h, cz + s * Uz + c * Cz);
            var across = P(Ux, 0, Uz);
            var side = P(Cx, 0, Cz);
            // Walls: horizontal boards, front/back then the ends.
            foreach (var k in new[] { -1, 1 })
            {
                for (var i = 0; i < 6; i++)
                {
                    var h = -.01 + i * .03;
                    if (h > .07 && h < .14) continue; // the window band
                    Solid.Mark(At(-hs - .004, k * hc, h), At(hs + .004, k * hc, h), Up, .02, .008, Solid.Pick(Shack));
                    Solid.Mark(At(k * hs, -hc - .004, h), At(k * hs, hc + .004, h), Up, .02, .008, Solid.Pick(Shack));
                }
                // The window band: dark glass with the sky caught in it, and white frames.
                Solid.Mark(At(-hs, k * hc, .105), At(hs, k * hc, .105), Up, .028, .006, 0x263852, .05);
                Solid.Mark(At(k * hs, -hc, .105), At(k * hs, hc, .105), Up, .028, .006, 0x263852, .05);
                Solid.Mark(At(-hs * .7, k * (hc + .004), .112), At(hs * .4, k * (hc + .004), .118), Up, .006, .002, 0x9fc0e2, .4);
                Solid.Mark(At(-hs, k * hc, .074), At(hs, k * hc, .074), Up, .005, .009, 0xf1efe8, .05);
                Solid.Mark(At(-hs, k * hc, .136), At(hs, k * hc, .136), Up, .005, .009, 0xf1efe8, .05);
            }
            foreach (var (s, c) in new[] { (-hs, -hc), (hs, -hc), (hs, hc), (-hs, hc) })
                Solid.Mark(At(s, c, -.02), At(s, c, wall), side, .006, .006, 0xf1efe8, .1);
            // The door on the side facing the line, and a step.
            Solid.Mark(At(-.012, -hc - .004, -.005), At(-.012, -hc - .004, .12), across, .014, .004, 0x5a2420, .1);
            // A flat-ish roof with snow, slightly overhanging.
            var roof = new Brush(Solid.Jitter, Solid.Mesh.Pos, Solid.Mesh.Rgb, Solid.Mesh.Idx, p =>
            {
                var w = At(p.Z * .06, p.X * .058, wall + .012 + .04 * (p.Y - 1));
                Solid.Mesh.Pos.Add((float)w[0]); Solid.Mesh.Pos.Add((float)w[1]); Solid.Mesh.Pos.Add((float)w[2]);
            });
            Cabin.PaintRoof((a, b, ac, width, depth, ink, taper) => roof.Mark(a, b, ac, width, depth, ink, taper), Solid.Rand.Next, .79, 1.06, 1, .655, .3, .9 * Cx + .44 * Cz);
            // A stovepipe.
            Solid.Mark(At(.02, .02, wall), At(.02, .02, wall + .07), across, .005, .005, 0x2b2f3a, .1);
        }

        /// <summary>The unload ramp: a packed-snow wedge from chair height at the line, falling away from it.</summary>
        void Ramp(LiftAreas.Area area, List<(double x, double z)> line, Func<double, double, double> surface)
        {
            var (ax, az) = line[0];
            var (bx, bz) = line[1];
            double len = JsMath.Hypot(bx - ax, bz - az), nx = -(bz - az) / len, nz = (bx - ax) / len;
            const double half = .07, lift = .035;
            const int steps = 8;
            for (var i = 0; i < steps; i++)
            {
                double t0 = (double)i / steps, t1 = (i + 1.0) / steps;
                double h0 = lift * (1 - t0) * (1 - t0 * .4), h1 = lift * (1 - t1) * (1 - t1 * .4);
                double x0 = ax + (bx - ax) * t0, z0 = az + (bz - az) * t0, x1 = ax + (bx - ax) * t1, z1 = az + (bz - az) * t1;
                double[] Top(double x, double z, double k, double h) => P(x + k * half * nx, surface(x + k * half * nx, z + k * half * nz) + h, z + k * half * nz);
                double[] Foot(double x, double z, double k) => P(x + k * (half + .03) * nx, surface(x + k * (half + .03) * nx, z + k * (half + .03) * nz) - .01, z + k * (half + .03) * nz);
                Flat.Quad(Top(x0, z0, -1, h0), Top(x1, z1, -1, h1), Top(x1, z1, 1, h1), Top(x0, z0, 1, h0), Flat.Pick(Packed));
                Flat.Quad(Foot(x0, z0, -1), Foot(x1, z1, -1), Top(x1, z1, -1, h1), Top(x0, z0, -1, h0), Flat.Pick(PackedShade));
                Flat.Quad(Top(x0, z0, 1, h0), Top(x1, z1, 1, h1), Foot(x1, z1, 1), Foot(x0, z0, 1), Flat.Pick(Packed));
            }
            // The head of the ramp, where the skis touch down.
            Flat.Quad(P(ax - half * nx, surface(ax, az) - .01, az - half * nz), P(ax - half * nx, surface(ax, az) + lift, az - half * nz),
                P(ax + half * nx, surface(ax, az) + lift, az + half * nz), P(ax + half * nx, surface(ax, az) - .01, az + half * nz), Flat.Pick(PackedShade));
        }

        /// <summary>A galvanised railing: posts every 1.6 m with dark caps, a top rail and a mid rail, about 1.1 m, and a yellow sign.</summary>
        void Rail(List<(double x, double z)> line, Func<double, double, double> surface)
        {
            const double height = .082;
            var posts = Fences.Resample(line, .12).ConvertAll(p => (x: p.x, z: p.z, y: surface(p.x, p.z)));
            for (var i = 0; i < posts.Count; i++)
            {
                var p = posts[i];
                var q = i + 1 < posts.Count ? posts[i + 1] : posts[i - 1];
                var along = P(q.x - p.x, 0, q.z - p.z);
                Solid.Mark(P(p.x, p.y - .015, p.z), P(p.x, p.y + height, p.z), along, .0034, .0034, Solid.Pick(Steel), .05);
                Solid.Mark(P(p.x, p.y + height - .002, p.z), P(p.x, p.y + height + .009, p.z), along, .0048, .0048, Solid.Pick(Cap), .3);
                if (i == posts.Count - 1) break;
                if (i == 1)
                {
                    // A yellow sign on the second bay (SLOW, UNLOAD...), as the resort hangs them on its railings.
                    double mx = (p.x + q.x) / 2, mz = (p.z + q.z) / 2, my = (p.y + q.y) / 2;
                    double ax = (q.x - p.x) * .22, az = (q.z - p.z) * .22;
                    Solid.Mark(P(mx - ax, my + height * .62, mz - az), P(mx + ax, my + height * .62, mz + az), Up, .016, .002, 0xf2c41b, .05);
                    Solid.Mark(P(mx - ax * .6, my + height * .64, mz - az * .6), P(mx + ax * .6, my + height * .64, mz + az * .6), Up, .003, .0026, 0x1d1d1d, .3);
                }
                foreach (var (h, w) in new[] { (height - .004, .0026), (height * .5, .0021) })
                {
                    Solid.Mark(P(p.x, p.y + h, p.z), P(q.x, q.y + h, q.z), Up, w, w, Solid.Pick(Steel), .02);
                    // The shaded underside of each rail, a touch lower: it reads as a tube.
                    Solid.Mark(P(p.x, p.y + h - .0018, p.z), P(q.x, q.y + h - .0018, q.z), Up, w * .7, w * .6, Solid.Pick(SteelShade), .02);
                }
            }
        }

        /// <summary>A wooden snow fence: posts and vertical laths with gaps, about 1.5 m, a drift banked on its lee foot.</summary>
        void SnowFence(List<(double x, double z)> line, Func<double, double, double> surface)
        {
            const double height = .11;
            var posts = Fences.Resample(line, .16).ConvertAll(p => (x: p.x, z: p.z, y: surface(p.x, p.z)));
            for (var i = 0; i < posts.Count; i++)
            {
                var p = posts[i];
                var q = i + 1 < posts.Count ? posts[i + 1] : posts[i - 1];
                var along = P(q.x - p.x, 0, q.z - p.z);
                Fence.Mark(P(p.x, p.y - .02, p.z), P(p.x + Fence.Jitter(.004), p.y + height + .012, p.z + Fence.Jitter(.004)), along, .0045, .0045, 0x4f3322, .1);
                if (i == posts.Count - 1) break;
                double len = JsMath.Hypot(q.x - p.x, q.z - p.z);
                var slats = (int)Math.Max(3, Math.Round(len / .014));
                for (var k = 1; k < slats; k++)
                {
                    var t = (double)k / slats;
                    double x = p.x + (q.x - p.x) * t, z = p.z + (q.z - p.z) * t, y = surface(x, z);
                    var lean = Fence.Jitter(.004);
                    Fence.Mark(P(x, y - .008, z), P(x + lean, y + height + Fence.Jitter(.006), z), along, .0032, .0012, Fence.Pick(Lath), .1);
                }
                foreach (var h in new[] { .03, .085 })
                    Fence.Mark(P(p.x, p.y + h, p.z), P(q.x, q.y + h, q.z), Up, .002, .0025, 0x3e2a1e, .05);
                // Snow caught along its foot.
                double mx = (p.x + q.x) / 2, mz = (p.z + q.z) / 2;
                Flat.Mark(P(p.x, p.y + .004, p.z), P(q.x, q.y + .004, q.z), Level(p.x, p.z, q.x, q.z), .02, .006, Flat.Pick(Packed), .5);
                Flat.Mark(P(p.x + .004, p.y + .008, p.z), P(mx, surface(mx, mz) + .01, mz), Level(p.x, p.z, mx, mz), .012, .006, Flat.Pick(PackedShade), .6);
            }
        }
    }
}
