using System;
using System.Collections.Generic;
using Ski.Sim.Play;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// Each race course's finish (beyond the web game): a checkered line across the piste where <see cref="RaceClock"/>
    /// stops the clock, two posts at its ends and a FINISH banner between them. Mountain units, world space.
    /// </summary>
    public sealed class FinishPaint
    {
        public readonly Painter Mesh = new(721);
        /// <summary>Banner quads (mountain units), uv 0..1 as <see cref="ParkPaint.Banner"/>.</summary>
        public readonly List<double[]> Banners = new();

        const double M = Units.Metre;
        /// <summary>How far outside the piste's edge the posts stand (mountain units).</summary>
        public const double PostOut = .06;
        public const double SquareM = .7, PostM = 6.4;

        public static FinishPaint Paint(IEnumerable<RaceCourse> courses, IReadOnlyList<Run> runs, Func<double, double, double> surface)
        {
            var p = new FinishPaint();
            foreach (var race in courses)
            {
                if (race.Gates.Count == 0) continue;
                Run run = null;
                foreach (var r in runs) if (r.Id == race.RunId) { run = r; break; }
                if (run == null) continue;
                var at = run.At(RaceClock.FinishS(race, run));
                double ax = at.Dz, az = -at.Dx; // across the piste
                var half = at.HalfWidth + PostOut;
                double[] On(double w, double d, double lift)
                {
                    double x = at.X + ax * w + at.Dx * d, z = at.Z + az * w + at.Dz * d;
                    return new[] { x, surface(x, z) + lift * M, z };
                }
                // The line: two rows of squares, black and white, right across the piste.
                var sq = SquareM * M;
                var n = (int)Math.Ceiling(2 * at.HalfWidth / sq);
                for (var i = 0; i < n; i++)
                    for (var row = 0; row < 2; row++)
                    {
                        double w0 = -at.HalfWidth + i * sq, w1 = Math.Min(at.HalfWidth, w0 + sq), d0 = (row - 1) * sq, d1 = d0 + sq;
                        p.Mesh.Quad(On(w0, d0, .05), On(w1, d0, .05), On(w1, d1, .05), On(w0, d1, .05), (i + row) % 2 == 0 ? 0x18181eu : 0xf6f6f2u);
                    }
                // The posts and the banner between them, its foot high enough to ski under.
                var left = On(-half, 0, 0);
                var right = On(half, 0, 0);
                var top = Math.Max(left[1], right[1]) + PostM * M;
                foreach (var foot in new[] { left, right })
                    p.Mesh.Mark(new[] { foot[0], foot[1] - .2 * M, foot[2] }, new[] { foot[0], top + .2 * M, foot[2] }, new[] { at.Dx, 0, at.Dz }, .1 * M, .1 * M, 0x1d2340, .05);
                var tall = 2 * half / 4; // the picture is four times as wide as it is tall
                p.Banners.Add(new[] { left[0], top - tall, left[2], right[0], top - tall, right[2], right[0], top, right[2], left[0], top, left[2] });
            }
            return p;
        }
    }
}
