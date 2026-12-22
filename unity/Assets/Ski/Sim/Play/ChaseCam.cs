using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>The camera sliders (view.js CAMERA_DEFAULT / CAMERA_RANGE), kept between sessions.</summary>
    public sealed class CameraSettings
    {
        public double Tilt = 55.7, Orbit = 0, Lens = 32, High = 0;
        /// <summary>Distance from the skier in mountain units (view.js SKI_DISTANCE on desktop).</summary>
        public double Distance = 11;

        public static readonly (string key, double min, double max)[] Ranges =
            { ("tilt", 15, 88), ("orbit", -180, 180), ("lens", 18, 70), ("high", -1, 1), ("distance", 0.8, 14) };

        public void Clamp()
        {
            Tilt = Math.Min(88, Math.Max(15, Tilt));
            Orbit = Math.Min(180, Math.Max(-180, Orbit));
            Lens = Math.Min(70, Math.Max(18, Lens));
            High = Math.Min(1, Math.Max(-1, High));
            Distance = Math.Min(14, Math.Max(0.8, Distance));
        }
    }

    /// <summary>
    /// view.js's ski camera: a chase-orbit that sits up the hill from the skier, on the line from the summit, eased round
    /// as the skier moves. Everything in mountain units; the adapter converts the pose to the scene.
    /// </summary>
    public sealed class ChaseCam
    {
        public readonly CameraSettings Cam;
        public double Angle, CamY, Distance;
        bool init;

        public V3 Eye, Target;
        /// <summary>Extra pitch down after looking at the target, radians (view.js rotateX(-atan(high·tan(fov/2)))).</summary>
        public double PitchDown;
        /// <summary>How far round the skier the tiles must be in (view.js streamRadius).</summary>
        public double StreamRadius;
        /// <summary>The camera's vertical field of view, degrees: the lens on a wide screen; on a tall one (a phone held
        /// upright) the lens spans the short side, the width, so the skier is drawn as big and the extra height shows
        /// slope (beyond the web game, which is landscape).</summary>
        public double Fov = 32;

        public ChaseCam(CameraSettings cam) { Cam = cam; Distance = cam.Distance; }

        static double WrapAngleDelta(double target, double current)
        {
            var d = (target - current) % (2 * Math.PI);
            if (d > Math.PI) d -= 2 * Math.PI;
            if (d < -Math.PI) d += 2 * Math.PI;
            return d;
        }

        static double Ease(double dtMs, double tauMs) => -Expm1(-dtMs / tauMs);
        static double Expm1(double x) => Math.Abs(x) < 1e-5 ? x + x * x / 2 : Math.Exp(x) - 1;

        /// <summary>dropSkier: snap round to the skier, keeping the chosen distance.</summary>
        public void Snap(V3 wp)
        {
            Angle = Math.Atan2(wp.X, wp.Z);
            CamY = wp.Y;
            init = true;
            Distance = Math.Min(14, Math.Max(1, Cam.Distance));
        }

        /// <param name="wp">The skier's world position (skier.worldPosition), mountain units.</param>
        public void Update(V3 wp, double dtMs, double aspect)
        {
            var r = JsMath.Hypot(wp.X, wp.Z);
            if (!init) Snap(wp);
            else
            {
                if (r > .25) Angle += WrapAngleDelta(Math.Atan2(wp.X, wp.Z), Angle) * Ease(dtMs, 120);
                CamY += (wp.Y - CamY) * Ease(dtMs, 60);
            }
            var gap = Cam.Distance - Distance;
            Distance = Math.Abs(gap) < 1e-4 ? Cam.Distance : Distance + gap * Ease(dtMs, 75);

            // A flatter look or a wider lens sees further up the hill, so more of it has to be there.
            double tilt = Cam.Tilt * Math.PI / 180, around = Angle + Cam.Orbit * Math.PI / 180;
            var reach = Math.Min(3, 1 / Math.Sin(tilt)) * Math.Max(1, Math.Tan(Cam.Lens * Math.PI / 360) / Math.Tan(16 * Math.PI / 180));
            StreamRadius = Distance * Math.Max(.87, Math.Min(2, .5 * aspect)) * reach;
            var offset = Distance * Math.Cos(tilt);
            Eye = new V3(wp.X + offset * Math.Sin(around), CamY + Distance * Math.Sin(tilt), wp.Z + offset * Math.Cos(around));
            Target = new V3(wp.X, CamY, wp.Z);
            var high = Math.Max(-.8, Math.Min(.8, .6 * Cam.High));
            Fov = Portrait.Fov(Cam.Lens, aspect);
            // Upright, the skier sits higher up the screen so more of the slope coming toward the camera shows.
            high = Math.Max(-.8, Math.Min(.8, high + Portrait.Lift(aspect)));
            PitchDown = high != 0 ? Math.Atan(high * Math.Tan(Fov * Math.PI / 360)) : 0;
        }
    }

    /// <summary>The chase camera on a screen taller than it is wide (beyond the web game).</summary>
    public static class Portrait
    {
        /// <summary>How far up the screen the skier is lifted at full portrait (a fraction of the half height).</summary>
        public const double MaxLift = .3;

        /// <summary>The vertical field of view (degrees) for a lens on a screen of this aspect (width / height): the
        /// lens itself when wide, else the angle that puts the lens across the width.</summary>
        public static double Fov(double lensDeg, double aspect)
        {
            if (!(aspect > 0) || aspect >= 1) return lensDeg;
            return 2 * Math.Atan(Math.Tan(lensDeg * Math.PI / 360) / aspect) * 180 / Math.PI;
        }

        /// <summary>The extra "high" (screen fractions of the half height) that lifts the skier up a tall screen: none
        /// when square or wide, <see cref="MaxLift"/> at 9:19.5 and taller.</summary>
        public static double Lift(double aspect) =>
            !(aspect > 0) || aspect >= 1 ? 0 : MaxLift * Math.Min(1, (1 - aspect) / (1 - 9 / 19.5));
    }
}
