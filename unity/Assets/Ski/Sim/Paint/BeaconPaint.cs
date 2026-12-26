using System;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// What marks the skier's own spot (playtest 15: "a better object than a flag? Maybe a sign or something?"): a bright board
    /// on a timber post, an arrow on both its faces pointing down at the snow, a pair of skis planted crossed behind it and a
    /// lantern on top to find it by at night. World space, mountain units; it faces up the hill and is skied through.
    /// </summary>
    public static class BeaconPaint
    {
        const double M = Units.Metre;
        /// <summary>To the right of the spot itself, so whoever starts again there does not start in it (metres).</summary>
        public const double Aside = 1.9;
        /// <summary>The lantern's middle, above the snow (metres).</summary>
        public const double Lantern = 4.05;

        /// <summary>(dx, dz): down the hill, unit.</summary>
        public static Painted Paint(double x, double y, double z, double dx, double dz)
        {
            var p = new Painter(4021);
            var c = new Carpenter(p, x, y, z, -dx, -dz);
            const uint board = 0xf0641e, edge = 0xfff4dc, wood = 0x6a452c;
            c.Post(0, 0, -.6, 3.75, .11, wood);
            const double half = 1.05, low = 1.75, high = 3.45, mid = (low + high) / 2;
            c.Box(-.02, .1, -half, half, low, high, edge, 0xfff8e5);
            foreach (var face in new[] { .13, -.05 })
            {
                c.Face((face, -half + .1, low + .1), (face, half - .1, low + .1), (face, half - .1, high - .1), (face, -half + .1, high - .1), board);
                var ink = face + .03 * Math.Sign(face);
                c.Face((ink, -.2, mid - .05), (ink, .2, mid - .05), (ink, .2, high - .3), (ink, -.2, high - .3), edge);
                c.Face((ink, 0, low + .25), (ink, .62, mid), (ink, -.62, mid), (ink, 0, low + .25), edge);
            }
            // Snow along its top.
            c.Stroke((.04, -half, high + .08), (.04, half, high + .08), (1, 0, 0), .2, .15, 0xfffdf1, .3);
            // The skis, tails in the snow, crossed behind it.
            foreach (var side in new[] { -1, 1 })
                c.Stroke((-.34 - .05 * side, side * 1.0, -.4), (-.34 - .05 * side, -side * .95, 2.35), (1, 0, 0), .05, .13, side < 0 ? 0x1f8a9au : 0xc6342cu, .1);
            // The lantern.
            c.Box(-.17, .17, -.17, .17, 3.72, 3.8, 0x2a2a30, 0x2a2a30);
            c.Box(-.13, .13, -.13, .13, 3.8, 4.25, 0xffd873, 0xffd873);
            c.Box(-.2, .2, -.2, .2, 4.25, 4.36, 0x2a2a30, 0xfffdf1);
            return p.Named("Beacon sign");
        }
    }
}
