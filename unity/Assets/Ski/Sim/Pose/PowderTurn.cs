using System;

namespace Ski.Sim.Pose
{
    /// <summary>
    /// One turn in deep snow, as a good skier makes it: measured joint by joint, twenty frames a turn, from a skier filmed from in front
    /// (Carv, "How To Ski Powder", youtube.com/watch?v=02XL-lBf6eg, 5:35 to 5:38). The knees come up between turns, the legs are pushed out
    /// long into the next, the body goes over with them and comes up first, one hand down by the snow and the other out high.
    /// Only the numbers are here. A row is a tenth of the turn, edge change to edge change.
    /// </summary>
    public static class PowderTurn
    {
        /// <summary>The leg (of its whole length); how much of the legs' lean the back has; how far the back is bent forward (radians); then the
        /// outside hand and the inside one, from the neck: out to its side, down (both in back lengths) and ahead (m, not seen from in front: by eye);
        /// and the most the legs are laid over (radians).</summary>
        public const int Leg = 0, Back = 1, Bend = 2, Outside = 3, Inside = 6, Lean = 9, Count = 10;

        static readonly double[,] Traced =
        {
            { .55, .30, .68, 1.00, 1.05, .28, .88, .52, .34, .17 },
            { .79, .30, .50, 1.11, .84, .24, 1.04, .80, .28, .28 },
            { .85, .40, .42, 1.33, .68, .20, .76, 1.16, .24, .40 },
            { .93, .72, .36, 1.33, .45, .16, .47, 1.27, .22, .50 },
            { .955, .95, .30, 1.31, .23, .14, .47, 1.30, .22, .54 },
            { .92, .88, .33, 1.44, .13, .16, .75, 1.40, .22, .63 },
            { .78, .60, .50, 1.33, .21, .26, .96, 1.33, .22, .80 },
            { .56, .53, .68, .77, .50, .38, 1.12, 1.15, .24, .70 },
            { .53, .50, .70, .60, .35, .42, 1.20, 1.07, .26, .50 },
            { .53, .40, .70, .60, .40, .40, 1.20, 1.10, .28, .30 },
            { .55, .30, .68, .88, .52, .34, 1.00, 1.05, .28, .17 },
        };

        /// <summary>The turn at <paramref name="u"/> (0 to 1) into <paramref name="to"/>.</summary>
        public static void At(double u, double[] to)
        {
            var x = Math.Min(1, Math.Max(0, u)) * 10;
            var k = Math.Min(9, (int)x);
            for (var c = 0; c < Count; c++) to[c] = Traced[k, c] + (Traced[k + 1, c] - Traced[k, c]) * (x - k);
        }

        /// <summary>
        /// How far through its turn a skier is. Nobody knows when the thumb will change sides: turns in rhythm are taken to end as the last
        /// one did, and without it the middle of the turn is held. One held on past its time goes back to the middle.
        /// </summary>
        public static double Phase(double turnT, double lastTurn, double rhythm)
        {
            var length = lastTurn > 0 ? Math.Min(1.5, Math.Max(.55, lastTurn)) : .95;
            var u = turnT / length;
            if (u <= .5) return u;
            var end = Math.Min(1, u) - .5;
            if (u > 1) end *= 1 - Math.Min(1, (turnT - length) / .35);
            return .5 + end * Math.Min(1, 1.8 * rhythm);
        }
    }
}
