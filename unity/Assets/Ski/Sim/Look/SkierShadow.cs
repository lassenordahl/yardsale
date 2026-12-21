using System;

namespace Ski.Sim.Look
{
    /// <summary>
    /// skier-shadow.mjs: the skier's own shadow, cast along the sun onto the snow. The figure is drawn as a silhouette
    /// from the sun into a small texture (the adapter's job); this is where that light lands, the patch of ground it is
    /// drawn on and how soft and strong it is. Mountain units.
    /// </summary>
    public static class SkierShadow
    {
        public const int Size = 256, Cells = 16;

        /// <summary>The silhouette covers 4 m (skis, poles and a spread-out fall): half its side, in metres.</summary>
        public const double HalfM = 2.0, CellM = 0.42;

        /// <summary>The unit vector toward the sun (world.mjs's key light, which the shadow is cast along).</summary>
        public static (double x, double y, double z) Light
        {
            get
            {
                var (x, y, z) = TimeOfDay.Sun;
                var l = Math.Sqrt(x * x + y * y + z * z);
                return (x / l, y / l, z / l);
            }
        }

        /// <summary>Where the middle of the shadow lands: down the light from (x, y, z) to the snow.</summary>
        public static (double x, double z) Lands(double x, double y, double z, Func<double, double, double> surfaceY)
        {
            var (lx, ly, lz) = Light;
            double t = 0;
            for (var k = 0; k < 5; k++) t = Math.Max(0, (y - surfaceY(x - lx * t, z - lz * t)) / ly);
            return (x - lx * t, z - lz * t);
        }

        /// <summary>The patch's first lattice cell (it is Cells + 1 points a side, CellM apart).</summary>
        public static (int ix, int iz) PatchOrigin(double gx, double gz, double metre)
        {
            var cell = CellM * metre;
            return ((int)JsMath.Round(gx / cell) - Cells / 2, (int)JsMath.Round(gz / cell) - Cells / 2);
        }

        /// <summary>Sharp where the skis touch, softer and a little fainter the further it has fallen. above: metres of air.</summary>
        public static (double blur, double strength) Softness(double aboveM)
        {
            var fall = Math.Min(1, aboveM / 12);
            return ((0.02 + 0.2 * fall) / (2 * HalfM), 0.62 - 0.14 * fall);
        }
    }

    /// <summary>
    /// The uphill chevrons (world.mjs's ground shader, view.js's rider uniform): where the skier is and which way they
    /// are going, for the ground to point up the snow ahead that climbs that way. All zero when nobody is skiing.
    /// </summary>
    public static class Chevrons
    {
        public static (double x, double z, double dx, double dz) Rider(double wpX, double wpZ, double vx, double vz, double yaw, bool wipedOut)
        {
            if (wipedOut) return (0, 0, 0, 0);
            var vh = JsMath.Hypot(vx, vz);
            return vh > 1.2 ? (wpX, wpZ, vx / vh, vz / vh) : (wpX, wpZ, Math.Sin(yaw), Math.Cos(yaw));
        }

        /// <summary>view.js riderTime: seconds, wrapped at 1000 so a float keeps its precision.</summary>
        public static double Time(double seconds) => seconds % 1000;
    }
}
