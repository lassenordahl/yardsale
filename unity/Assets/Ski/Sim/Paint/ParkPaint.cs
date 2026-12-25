using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>park.mjs buildPark's drawing: start netting and gate, rope lines with openings, crossed poles, the boxes.</summary>
    public sealed class ParkPaint
    {
        public Painter Solid = new(611), Soft = new(612), Deck = new(613);
        /// <summary>The banner quad between the gate posts (mountain units), uv 0..1.</summary>
        public double[] Banner;
        /// <summary>The arch's banner is a quarter as tall as it is wide, so its picture is not stretched (.075 in park.mjs).</summary>
        const double ParkBannerTall = .3;

        static double Clamp(double v) => Math.Min(1, Math.Max(0, v));
        static double Ease(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }

        public static ParkPaint Paint(Park park, Func<double, double, double> surface)
        {
            var p = new ParkPaint();
            var run = park.Run;
            foreach (var side in new[] { -1, 1 }) Fences.NetFence(p.Solid, surface, Fences.RunEdge(run.At, .12, 1.5, side, .03));
            var gate = run.At(.5);
            var top = park.GateTop;
            foreach (var (x, y, z) in park.Posts)
            {
                p.Solid.Mark(new[] { x, y - .02, z }, new[] { x, top + .02, z }, new[] { gate.Dx, 0, gate.Dz }, .014, .014, 0x27304f, .05);
                p.Solid.Mark(new[] { x + .003, y + .03, z }, new[] { x + .003, top - .02, z }, new[] { gate.Dx, 0, gate.Dz }, .002, .002, 0x8fa2c2, .5);
                p.Solid.Mark(new[] { x - .03, y + .004, z }, new[] { x + .03, y + .006, z }, new[] { 0.0, 0, 1 }, .02, .012, 0xfdf8ea, .4);
            }
            var (ax, _, az) = park.Posts[0];
            var (bx, _, bz) = park.Posts[1];
            p.Banner = new[] { ax, top - ParkBannerTall, az, bx, top - ParkBannerTall, bz, bx, top, bz, ax, top, az };
            foreach (var side in new[] { -1, 1 })
                foreach (var piece in Fences.WithOpenings(Fences.RunEdge(run.At, 1.7, run.Length - 1.2, side, .07, .13), 1.5, .4, .8))
                    Fences.RopeLine(p.Soft, surface, piece);
            foreach (var side in new[] { -1, 1 })
            {
                var (ex, ez, edx, edz) = park.Spot(run.Length - 1.1, side * (Park.Half + .08));
                Fences.CrossedPoles(p.Soft, surface, ex, ez, Math.Atan2(edx, -edz));
            }
            foreach (var b in park.Boxes)
            {
                double[] At(double s, double q, double y) => new[] { b.X + b.Dx * s + b.Dz * q, y, b.Z + b.Dz * s - b.Dx * q };
                double Base(double s) => b.Y0 + (b.Y1 - b.Y0) * s / b.Len;
                double DeckY(double s) => Base(s) + b.H + b.Arch * 4 * Clamp(s / b.Len) * (1 - Clamp(s / b.Len));
                const int n = 12;
                var w = b.Half;
                for (var k = 0; k < n; k++)
                {
                    double s0 = b.Len * k / n, s1 = b.Len * (k + 1) / n;
                    p.Deck.Quad(At(s0, -w, DeckY(s0)), At(s0, w, DeckY(s0)), At(s1, w, DeckY(s1)), At(s1, -w, DeckY(s1)), k % 2 != 0 ? 0xe6edf5u : 0xd4dfecu);
                    foreach (var side in new[] { -1, 1 })
                    {
                        p.Deck.Quad(At(s0, side * w, DeckY(s0) + .0008), At(s0, side * (w - .007), DeckY(s0) + .0008), At(s1, side * (w - .007), DeckY(s1) + .0008),
                            At(s1, side * w, DeckY(s1) + .0008), 0x27304f);
                        p.Deck.Quad(At(s0, side * w, Base(s0) - .012), At(s1, side * w, Base(s1) - .012), At(s1, side * w, DeckY(s1)), At(s0, side * w, DeckY(s0)),
                            k % 3 != 0 ? b.Side : b.Trim);
                    }
                }
                p.Deck.Quad(At(b.Len, -w, Base(b.Len) - .012), At(b.Len, w, Base(b.Len) - .012), At(b.Len, w, DeckY(b.Len)), At(b.Len, -w, DeckY(b.Len)), b.Trim);
                for (var k = 0; k < 6; k++)
                {
                    double s0 = -b.Lip + b.Lip * k / 6, s1 = -b.Lip + b.Lip * (k + 1) / 6;
                    double r0 = Base(s0) + b.H * Ease(1 + s0 / b.Lip), r1 = Base(s1) + b.H * Ease(1 + s1 / b.Lip);
                    double w0 = w * 1.5, w1 = w * 1.5;
                    p.Deck.Quad(At(s0, -w0, r0), At(s0, w0, r0), At(s1, w1, r1), At(s1, -w1, r1), 0xeef2f8);
                    foreach (var side in new[] { -1, 1 })
                        p.Deck.Quad(At(s0, side * w0, r0), At(s1, side * w1, r1), At(s1, side * (w1 + .03), Base(s1) - .004), At(s0, side * (w0 + .03), Base(s0) - .004), 0xa9c3e3);
                }
            }
            return p;
        }
    }
}
