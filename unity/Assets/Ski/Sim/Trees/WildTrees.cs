using System;
using Ski.Sim.Paint;

namespace Ski.Sim.Trees
{
    /// <summary>
    /// The forest's dry-brush tree (<see cref="TreeOptions"/> 7C: the same strokes, inks and ledges of snow) grown unevenly:
    /// the trunk wanders, boughs come off it at odd heights and lengths, one side is fuller than the other, and here and there
    /// a stretch is bare where one broke off. Each form has <see cref="Variants"/> of them, and the Canopy shader leans and
    /// swells every tree a little its own way besides (TreeSway), so no two stand alike.
    /// </summary>
    public static class WildTrees
    {
        public const int Variants = 3;

        /// <summary>Which of its form's trees stands at a place: always the same one there.</summary>
        public static int VariantAt(double x, double z)
        {
            var n = Math.Sin(x * 61.7 + z * 27.1) * 24634.63;
            return Math.Min(Variants - 1, (int)((n - Math.Floor(n)) * Variants));
        }

        /// <summary>A crown's own unevenness: how far its foliage reaches from the trunk, by height and by side.</summary>
        internal sealed class Crown
        {
            readonly double fuller, much, wave, wide;
            readonly (double u, double a, double tall, double broad, double deep)[] gaps;

            public Crown(TreeKit k, int gapCount)
            {
                fuller = k.R() * 2 * Math.PI;
                much = .16 + .10 * k.R();
                wave = k.R() * 2 * Math.PI;
                wide = .07 + .05 * k.R();
                gaps = new (double, double, double, double, double)[gapCount];
                for (var i = 0; i < gapCount; i++)
                    gaps[i] = (.12 + .62 * (i + k.R()) / gapCount, k.R() * 2 * Math.PI, .07 + .05 * k.R(), .75 + .5 * k.R(), .40 + .25 * k.R());
            }

            /// <summary>The share of an even crown's radius it has at u (0 its foot, 1 its tip) on side a.</summary>
            public double At(double u, double a)
            {
                var part = 1 + much * Math.Cos(a - fuller - 1.4 * u) + wide * Math.Sin(9 * u + wave) + .06 * Math.Sin(2 * a + wave);
                foreach (var g in gaps)
                {
                    double da = Math.Abs(Wrap(a - g.a)) / g.broad, du = Math.Abs(u - g.u) / g.tall;
                    part *= 1 - g.deep * Math.Exp(-da * da - du * du);
                }
                return part;
            }

            static double Wrap(double a) => a - 2 * Math.PI * Math.Round(a / (2 * Math.PI));
        }

        /// <summary>The way a trunk wanders on its way up: nothing at the snow, a sweep and a kink above it.</summary>
        internal static Func<V, V> Wander(TreeKit k, double most)
        {
            double a = k.R() * 2 * Math.PI, sweep = most * (.45 + .55 * k.R()), b = a + 1.6 + 1.4 * k.R(), kink = most * (.18 + .2 * k.R()), phase = k.R() * 2;
            return p =>
            {
                var y = Math.Max(0, p.Y);
                double s = sweep * y * y, q = kink * y * Math.Sin(5.2 * y + phase);
                return new V(p.X + s * Math.Cos(a) + q * Math.Cos(b), p.Y - .4 * s * sweep, p.Z + s * Math.Sin(a) + q * Math.Sin(b));
            };
        }
    }
}
