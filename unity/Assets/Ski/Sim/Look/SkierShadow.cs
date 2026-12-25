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

        /// <summary>The flattest the light falls on the snow for the skier's shadow (the sine of 34 degrees).</summary>
        public const double Graze = .559;

        /// <summary>
        /// The light the shadow is cast along on snow facing (nx, ny, nz): the sun's, but never flatter to that snow than
        /// <see cref="Graze"/>. The sun stands 39 degrees up and does not move, and this mountain is steeper than that: on
        /// a slope facing away from it the true shadow never lands, or lands far down the hill (playtest 11: "the shadows on
        /// the ground dont always connect to my character"). Bent, it always starts at the skis and is about a body long.
        /// </summary>
        public static (double x, double y, double z) Cast(double nx, double ny, double nz)
        {
            var (lx, ly, lz) = Light;
            var up = lx * nx + ly * ny + lz * nz;
            if (up >= Graze) return (lx, ly, lz);
            double tx = lx - up * nx, ty = ly - up * ny, tz = lz - up * nz, t = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            var along = Math.Sqrt(1 - Graze * Graze) / Math.Max(1e-9, t);
            return (tx * along + nx * Graze, ty * along + ny * Graze, tz * along + nz * Graze);
        }

        /// <summary>The way the snow faces round (x, z), taken over a body's length either side, not bump by bump.</summary>
        public static (double x, double y, double z) Faces(double x, double z, double metre, Func<double, double, double> surfaceY)
        {
            var e = 1.8 * metre;
            double gx = (surfaceY(x + e, z) - surfaceY(x - e, z)) / (2 * e), gz = (surfaceY(x, z + e) - surfaceY(x, z - e)) / (2 * e);
            var l = Math.Sqrt(gx * gx + 1 + gz * gz);
            return (-gx / l, 1 / l, -gz / l);
        }

        /// <summary>
        /// How far the snow is to be thought of as raised to the feet (metres, down if negative), when their soles are
        /// <paramref name="gap"/> over the snow as it is drawn: the skier rides a softened slope and sinks into powder, so on
        /// the snow the two are rarely the same, and the shadow must start at the skis. All of it on the snow; in the air
        /// it is let go over the first metre.
        /// </summary>
        public static double Meets(double gap, bool grounded) => grounded || gap <= 0 ? gap : gap * Math.Max(0, 1 - gap);

        /// <summary>Where the middle of the shadow lands: down the light from (x, y, z) to the snow.</summary>
        public static (double x, double z) Lands(double x, double y, double z, Func<double, double, double> surfaceY) => Lands(x, y, z, Light, surfaceY);

        public static (double x, double z) Lands(double x, double y, double z, (double x, double y, double z) light, Func<double, double, double> surfaceY)
        {
            var (lx, ly, lz) = light;
            // Step by step down the light until it is under the snow, then halve in on where it went in.
            double step = Math.Max(.05 * Units.Metre, (y - surfaceY(x, z)) * .5), a = 0, b = 0;
            if (y <= surfaceY(x, z)) return (x, z);
            for (var k = 0; k < 24; k++)
            {
                b = a + step;
                if (y - ly * b <= surfaceY(x - lx * b, z - lz * b)) break;
                a = b;
                step *= 1.15;
            }
            for (var k = 0; k < 12; k++)
            {
                var m = (a + b) / 2;
                if (y - ly * m <= surfaceY(x - lx * m, z - lz * m)) b = m; else a = m;
            }
            return (x - lx * b, z - lz * b);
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
