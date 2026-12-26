using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// BROWN BEAR, the parks' made-up energy drink (playtest 11: "fake red bull (parody) logos"; the pictures are drawn by
    /// tools/assets/sponsor.py): its emblem dyed into the snow of every take-off and along the boxes, a flag either side
    /// of every lip, and blown-up cans by the parks. Mountain units, world space.
    /// </summary>
    public sealed class SponsorPaint
    {
        const double M = Units.Metre;

        /// <summary>Triangles with a picture on them.</summary>
        public sealed class Sheet
        {
            public readonly List<float> Pos = new(), Uv = new();
            public readonly List<int> Idx = new();

            /// <summary>A grid of (across + 1) by (along + 1) points; at gives each its place, u and v from 0 to 1.</summary>
            public void Grid(int across, int along, Func<double, double, (double x, double y, double z)> at, double wide = 1)
            {
                var first = Pos.Count / 3;
                for (var j = 0; j <= along; j++)
                    for (var i = 0; i <= across; i++)
                    {
                        double u = (double)i / across, v = (double)j / along;
                        var (x, y, z) = at(u, v);
                        Pos.Add((float)x); Pos.Add((float)y); Pos.Add((float)z);
                        Uv.Add((float)(u * wide)); Uv.Add((float)v);
                        if (i == 0 || j == 0) continue;
                        var a = first + j * (across + 1) + i;
                        Idx.Add(a - across - 2); Idx.Add(a - 1); Idx.Add(a - across - 1);
                        Idx.Add(a - 1); Idx.Add(a); Idx.Add(a - across - 1);
                    }
            }
        }

        /// <summary>The emblem as dye: on the snow of the take-offs, and on the boxes' decks.</summary>
        public readonly Sheet Dye = new();
        public readonly Sheet Flags = new(), Cans = new();
        /// <summary>Flag poles (skied through, like the ropes' poles) and the cans' bodies (solid).</summary>
        public readonly Painter Poles = new(714), Solid = new(715);
        /// <summary>Where the cans stand (units).</summary>
        public readonly List<(double x, double z)> CanAt = new();
        public const double CanRadius = 1.5 * M, CanHeight = 5.6 * M;

        public static SponsorPaint Paint(WorldResult w, Func<double, double, double> surface)
        {
            var p = new SponsorPaint();
            foreach (var ramp in w.Ramps)
            {
                p.TakeOff(ramp, surface);
                foreach (var side in new[] { -1, 1 }) p.Flag(ramp, side, surface);
            }
            if (w.Parks != null)
                foreach (var park in w.Parks.List)
                {
                    foreach (var box in park.Boxes) p.Deck(box);
                    // A can by the way in, and one by each kicker, on alternate sides, outside the ropes.
                    p.Can(w, park, .75, 1, surface);
                    for (var k = 0; k < park.Ramps.Count; k++) p.Can(w, park, park.Run.At(0).S + Along(park, park.Ramps[k]) + .1, k % 2 == 0 ? -1 : 1, surface);
                }
            return p;
        }

        /// <summary>The kickers of a place on the lower mountain, and a can by the first (<paramref name="can"/>: where, and which way is down).</summary>
        public static SponsorPaint Paint(List<RampSite> ramps, (double x, double z, double dx, double dz)? can, Func<double, double, double> surface)
        {
            var p = new SponsorPaint();
            foreach (var ramp in ramps)
            {
                p.TakeOff(ramp, surface);
                foreach (var side in new[] { -1, 1 }) p.Flag(ramp, side, surface);
            }
            if (can is { } c) p.Can(c.x, c.z, c.dx, c.dz, surface);
            return p;
        }

        static double Along(Park park, RampSite ramp)
        {
            double best = 0, near = double.PositiveInfinity;
            for (var s = 0.0; s <= park.Run.Length; s += .05)
            {
                var a = park.Run.At(s);
                var d = JsMath.Hypot(a.X - ramp.X, a.Z - ramp.Z);
                if (d < near) { near = d; best = s; }
            }
            return best;
        }

        void TakeOff(RampSite ramp, Func<double, double, double> surface)
        {
            // Square, as wide as six tenths of the deck, just short of the lip. The game looks up the hill at the skier coming
            // down the screen, so everything here reads from below: its foot is the lip end.
            var wide = .6 * Ramps.Width * ramp.Size;
            var far = -.35 * M;
            Dye.Grid(8, 10, (u, v) =>
            {
                double q = (u - .5) * wide, s = far - v * wide;
                var (x, z) = Ramps.Point(ramp, s, q);
                return (x, Ramps.DeckOf(ramp, s, q, surface(x, z)).Y + .015 * M, z);
            });
        }

        void Deck(ParkBox b)
        {
            var size = 1.7 * b.Half;
            for (var at = b.Len * .28; at < b.Len; at += b.Len * .46)
            {
                var mid = at;
                Dye.Grid(1, 4, (u, v) =>
                {
                    double s = mid + (.5 - v) * size, q = (u - .5) * size, t = s / b.Len;
                    return (b.X + b.Dx * s + b.Dz * q, b.Y0 + (b.Y1 - b.Y0) * t + b.H + b.Arch * 4 * t * (1 - t) + .012 * M, b.Z + b.Dz * s - b.Dx * q);
                });
            }
        }

        void Flag(RampSite ramp, int side, Func<double, double, double> surface)
        {
            const double wide = 1.3 * M, tall = 1.3 * M * 8 / 3, clear = 1.1 * M;
            var inner = side * (Ramps.Width * ramp.Size / 2 + .7 * M);
            var (x, z) = Ramps.Point(ramp, -.4 * M, inner);
            var (ox, oz) = Ramps.Point(ramp, -.4 * M, inner + side * wide);
            double low = Math.Max(surface(x, z), surface(ox, oz)) + clear, top = low + tall;
            Poles.Mark(new[] { x, surface(x, z) - .3 * M, z }, new[] { x, top + .15 * M, z }, new[] { ramp.Dx, 0, ramp.Dz }, .05 * M, .05 * M, 0x27304f, .05);
            // Left to right from below: from -q to +q.
            var (l, r) = side > 0 ? ((x, z), (ox, oz)) : ((ox, oz), (x, z));
            Flags.Grid(4, 4, (u, v) =>
            {
                var loose = side > 0 ? u : 1 - u; // it is held at the pole, and bellies downhill
                var belly = .16 * M * Math.Sin(loose * Math.PI * .9 + v);
                return (l.Item1 + (r.Item1 - l.Item1) * u + ramp.Dx * belly * loose, low + tall * v, l.Item2 + (r.Item2 - l.Item2) * u + ramp.Dz * belly * loose);
            });
        }

        void Can(WorldResult w, Park park, double s, int side, Func<double, double, double> surface)
        {
            foreach (var hand in new[] { side, -side })
            {
                var (x, z, dx, dz) = park.Spot(s, hand * (Park.Half + .07 + CanRadius + 1.2 * M));
                if (!Free(w, x, z)) continue;
                Can(x, z, dx, dz, surface);
                return;
            }
        }

        void Can(double x, double z, double dx, double dz, Func<double, double, double> surface)
        {
            CanAt.Add((x, z));
            var low = double.PositiveInfinity;
            for (var k = 0; k < 8; k++) low = Math.Min(low, surface(x + CanRadius * Math.Cos(k * Math.PI / 4), z + CanRadius * Math.Sin(k * Math.PI / 4)));
            double foot = low - .1 * M, top = surface(x, z) + CanHeight, face = Math.Atan2(dz, dx);
            const int around = 20;
            (double x, double y, double z) Ring(double a, double r, double y) => (x + r * Math.Cos(a), y, z + r * Math.Sin(a));
            double[] P((double x, double y, double z) v) => new[] { v.x, v.y, v.z };
            // The picture goes round once; its first panel's middle faces down the piste, to the camera.
            Cans.Grid(around, 1, (u, v) => Ring(face - (u - .125) * 2 * Math.PI, CanRadius, foot + (top - foot) * v));
            for (var k = 0; k < around; k++)
            {
                double a = k * 2 * Math.PI / around, b = (k + 1) * 2 * Math.PI / around;
                // A solid core just inside the picture, the shoulder, and the lid with its tab.
                Solid.Quad(P(Ring(a, CanRadius * .985, foot)), P(Ring(b, CanRadius * .985, foot)), P(Ring(b, CanRadius * .985, top)), P(Ring(a, CanRadius * .985, top)), 0x152347);
                Solid.Quad(P(Ring(a, CanRadius, top)), P(Ring(b, CanRadius, top)), P(Ring(b, CanRadius * .8, top + .45 * M)), P(Ring(a, CanRadius * .8, top + .45 * M)), 0xcfd8e4);
                Solid.Quad(P(Ring(a, CanRadius * .8, top + .45 * M)), P(Ring(b, CanRadius * .8, top + .45 * M)), P(Ring(b, 0, top + .38 * M)), P(Ring(a, 0, top + .38 * M)), 0xaab6c6);
            }
            Solid.Mark(new[] { x - .5 * M * dx, top + .5 * M, z - .5 * M * dz }, new[] { x + .3 * M * dx, top + .5 * M, z + .3 * M * dz }, new[] { 0.0, 1, 0 }, .3 * M, .06 * M, 0xee5a24, .05);
        }

        /// <summary>Room for a can: no tree, lamp, lift, ramp, run or water within its reach.</summary>
        static bool Free(WorldResult w, double x, double z)
        {
            var r = CanRadius + .5 * M;
            foreach (var t in w.Trees) if (JsMath.Hypot(t.X - x, t.Z - z) < r + .1) return false;
            foreach (var l in w.Lamps) if (!l.Dim && JsMath.Hypot(l.X - x, l.Z - z) < r + .03) return false;
            return !w.NearLift(x, z, r) && !w.Ponds.Inside(x, z, r) && !global::Ski.Sim.World.World.OnDeck(w, x, z) && !w.Runs.Exists(run => !IsPark(w, run) && Groom.OnRun(new List<Run> { run }, x, z, r));
        }

        static bool IsPark(WorldResult w, Run run) => w.Parks.List.Exists(p => p.Run == run);
    }
}
