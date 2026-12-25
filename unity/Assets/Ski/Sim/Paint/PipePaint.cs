using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// The superpipe's drawing (beyond the web game): its packed snow from bank to bank, drawn as the ground
    /// it is part of; a blue line along each coping; the sponsor's banners along the decks and an arch over
    /// the drop-in. Mountain units, world space.
    /// </summary>
    public sealed class PipePaint
    {
        public readonly Painter Trim = new(712);

        /// <summary>The pipe's snow as ground: the arrays the ground's own mesh is made of, so the one shader draws both and
        /// there is no line where they meet (playtest 5).</summary>
        public sealed class Snow
        {
            public readonly float[] Position, Normal, Cover, Own, Groom;
            public readonly int[] Index;
            public Snow(int count, int index)
            {
                Position = new float[3 * count]; Normal = new float[3 * count]; Cover = new float[count]; Own = new float[count];
                Groom = new float[4 * count]; Index = new int[index];
            }
        }
        public Snow Ground;

        /// <summary>Banner quads (mountain units), uv 0..1 as <see cref="ParkPaint.Banner"/>.</summary>
        public readonly List<double[]> Banners = new();

        const double M = Units.Metre;
        const int BankSteps = 20;

        /// <summary>Across the pipe (metres from the middle, one side): close on the transition, wider on the flat, deck and banks.</summary>
        static List<double> Across()
        {
            var half = new List<double>();
            for (var w = 0.0; w < Superpipe.FlatHalf - .01; w += .5) half.Add(w);
            var t = Superpipe.TransitionM;
            for (var k = 0; k <= 24; k++) half.Add(Superpipe.FlatHalf + t * k / 24.0);
            for (var w = Superpipe.LipHalf + .5; w < Superpipe.Edge; w += .5) half.Add(w);
            half.Add(Superpipe.Edge);
            // Past the edge: how far out over the bank, as a share of its width there (added to the edge).
            for (var k = 1; k <= BankSteps; k++) half.Add(Superpipe.Edge + k / (double)BankSteps);
            var all = new List<double>();
            for (var i = half.Count - 1; i > 0; i--) all.Add(-half[i]);
            all.AddRange(half);
            return all;
        }

        public static PipePaint Paint(Superpipe pipe, IReadOnlyList<Lamp> lamps = null)
        {
            var p = new PipePaint();
            var across = Across();
            var along = new List<double>();
            for (var v = -pipe.Behind + .01; v < Superpipe.LengthM + pipe.RunOut; v += 1.5) along.Add(v);
            along.Add(Superpipe.LengthM + pipe.RunOut - .01);
            var n = across.Count;
            var g = p.Ground = new Snow(n * along.Count, (n - 1) * (along.Count - 1) * 6);
            var k = 0;
            foreach (var v in along)
                foreach (var c in across)
                {
                    var w = Math.Abs(c) - Superpipe.Edge;
                    var u = w <= 0 ? c : Math.Sign(c) * (Superpipe.Edge + Math.Min(w, .9995) * (pipe.HalfWidth(c, v) - Superpipe.Edge));
                    var (x, z) = pipe.World(u, v);
                    pipe.Surface(x, z, out var y, out var gx, out var gz);
                    var l = Math.Sqrt(gx * gx + 1 + gz * gz);
                    (g.Position[3 * k], g.Position[3 * k + 1], g.Position[3 * k + 2]) = ((float)x, (float)y, (float)z);
                    (g.Normal[3 * k], g.Normal[3 * k + 1], g.Normal[3 * k + 2]) = ((float)(-gx / l), (float)(1 / l), (float)(-gz / l));
                    // Groomed down its length by the cats, fading to the snow as it fell; covered wherever it was dug or built.
                    var pack = pipe.Pack(u, v, out var own);
                    g.Cover[k] = .08f;
                    g.Own[k] = (float)own;
                    (g.Groom[4 * k], g.Groom[4 * k + 1], g.Groom[4 * k + 2], g.Groom[4 * k + 3]) = ((float)(u * M), (float)(v * M), (float)pack, 7);
                    k++;
                }
            var at = 0;
            for (var j = 0; j + 1 < along.Count; j++)
                for (var i = 0; i + 1 < n; i++)
                {
                    int a = j * n + i, b = a + 1, c = a + n + 1, d = a + n;
                    foreach (var q in new[] { a, c, b, a, d, c }) g.Index[at++] = q;
                }

            // The floodlights whose snow was dug away: their masts carried down to where it is now.
            if (lamps != null)
                foreach (var lamp in lamps)
                {
                    if (lamp.Dim || !pipe.Surface(lamp.X, lamp.Z, out var foot, out _, out _)) continue;
                    pipe.Local(lamp.X, lamp.Z, out var lu, out var lv);
                    var was = pipe.SnowBefore(lu, lv);
                    if (foot < was) Post(p.Trim, new[] { lamp.X, foot, lamp.Z }, (was - foot) / M + .5);
                }

            // The copings: a blue band on each deck's lip, where the walls stand full.
            double Y(double u, double v) { var (x, z) = pipe.World(u, v); pipe.Surface(x, z, out var y, out _, out _); return y; }
            double[] At(double u, double v, double lift) { var (x, z) = pipe.World(u, v); return new[] { x, Y(u, v) + lift * M, z }; }
            foreach (var side in new[] { -1, 1 })
                for (var v = Superpipe.EntryM; v < Superpipe.LengthM - Superpipe.ExitM; v += 4)
                {
                    var v1 = Math.Min(v + 4, Superpipe.LengthM - Superpipe.ExitM);
                    p.Trim.Quad(At(side * (Superpipe.LipHalf + .02), v, .03), At(side * (Superpipe.LipHalf + .32), v, .03),
                        At(side * (Superpipe.LipHalf + .32), v1, .03), At(side * (Superpipe.LipHalf + .02), v1, .03), 0x2a5fc8);
                }

            // The sponsor's banners on posts along each deck's outer edge, facing into the pipe.
            foreach (var side in new[] { -1, 1 })
                for (var v = 26.0; v + 7 <= Superpipe.LengthM - 20; v += 24)
                {
                    var u = side * (Superpipe.Edge - .4);
                    var deck = Math.Max(Y(u, v), Y(u, v + 7));
                    var a = At(u, v, 0); var b = At(u, v + 7, 0);
                    a[1] = b[1] = deck;
                    Post(p.Trim, a, 2.1);
                    Post(p.Trim, b, 2.1);
                    // Read from inside the pipe: facing the right wall (+u) down the pipe is on the right, facing the left on the left.
                    double[] lo = side > 0 ? a : b, hi = side > 0 ? b : a;
                    p.Banners.Add(new[] { lo[0], deck + .5 * M, lo[2], hi[0], deck + .5 * M, hi[2], hi[0], deck + 2.0 * M, hi[2], lo[0], deck + 2.0 * M, lo[2] });
                }

            // An arch over the drop-in: two posts on the decks, the banner lip to lip high above the floor.
            {
                var v = 2.0;
                var top = Y(0, v) + (Superpipe.WallM + 4.2) * M;
                var l = At(-Superpipe.LipHalf - 1, v, 0);
                var r = At(Superpipe.LipHalf + 1, v, 0);
                Post(p.Trim, l, (top - l[1]) / M + .3);
                Post(p.Trim, r, (top - r[1]) / M + .3);
                // Two pictures side by side, each as wide as four of its heights.
                var m = new[] { (l[0] + r[0]) / 2, 0, (l[2] + r[2]) / 2 };
                var tall = JsMath.Hypot(r[0] - l[0], r[2] - l[2]) / 8;
                // Read from the drop-in, looking down the pipe: right to left in u.
                foreach (var (from, to) in new[] { (r, m), (m, l) })
                    p.Banners.Add(new[] { from[0], top - tall, from[2], to[0], top - tall, to[2], to[0], top, to[2], from[0], top, from[2] });
            }
            return p;
        }

        static void Post(Painter p, double[] foot, double metres) =>
            p.Mark(new[] { foot[0], foot[1] - .2 * M, foot[2] }, new[] { foot[0], foot[1] + metres * M, foot[2] }, new[] { 1.0, 0, 0 }, .09 * M, .09 * M, 0x1b2142, .05);
    }
}
