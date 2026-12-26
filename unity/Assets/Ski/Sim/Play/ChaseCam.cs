using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// The camera sliders (view.js CAMERA_RANGE), kept between sessions. The defaults depart from view.js
    /// CAMERA_DEFAULT (playtest 2): a wider lens, a flatter look and the skier a little above the middle, so more of
    /// the hill round and ahead of the skier is in view, with the camera brought in so the skier is drawn
    /// <see cref="SkierScale"/> of the web's size.
    /// The skier itself is not scaled: its size is the simulation's (ragdoll, tracks, spray, shadow), so the framing does it.
    /// </summary>
    public sealed class CameraSettings
    {
        /// <summary>view.js CAMERA_DEFAULT and SKI_DISTANCE on desktop: the faithful port's camera.</summary>
        public const double WebTilt = 55.7, WebLens = 32, WebDistance = 11;
        /// <summary>How big the skier is drawn against the web's camera.</summary>
        public const double SkierScale = 0.85;
        public const double OwnerLens = 48, OwnerTilt = 52;

        /// <summary>The skier sits a little above the middle of the picture, so more of the hill ahead is in it.</summary>
        public const double OwnerHigh = 0.3;

        /// <summary>How big the skier is drawn on a phone against the web's phone camera (playtest 3: "too zoomed out").
        /// The three framings the settings offer, near to far.</summary>
        public const double PhoneClose = 3.4, PhoneMid = 2.5, PhoneFar = 1.7;
        /// <summary>view.js SKI_DISTANCE: the web holds a phone twice as close as a desktop.</summary>
        public const double PhoneWebDistance = 5.5;

        /// <summary>The phone's distance for a skier drawn <paramref name="scale"/> of the size the web's phone draws it.</summary>
        public static double PhoneDistance(double scale) => DistanceFor(OwnerLens, scale) * PhoneWebDistance / WebDistance;

        public double Tilt = OwnerTilt, Orbit = 0, Lens = OwnerLens, High = OwnerHigh;
        /// <summary>Distance from the skier in mountain units.</summary>
        public double Distance = DistanceFor(OwnerLens);

        /// <summary>The distance at which a lens of <paramref name="lensDeg"/> draws the skier at <see cref="SkierScale"/>
        /// of the web's size (on-screen size goes as 1 / (distance · tan(fov / 2))).</summary>
        public static double DistanceFor(double lensDeg, double scale = SkierScale) =>
            WebDistance * Math.Tan(WebLens * Math.PI / 360) / (scale * Math.Tan(lensDeg * Math.PI / 360));

        /// <summary>How big the skier is drawn against the web's camera: 1 / (distance · tan(fov / 2)), relative.</summary>
        public static double Scale(double lensDeg, double distance) =>
            WebDistance * Math.Tan(WebLens * Math.PI / 360) / (distance * Math.Tan(lensDeg * Math.PI / 360));

        public static CameraSettings Web() => new() { Tilt = WebTilt, Lens = WebLens, Distance = WebDistance, High = 0 };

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
        /// <summary>Looked at from straight down the hill this skier is on, taken broadly (playtest 15). Null: the web's, from the line
        /// through the summit, which on a mountain of ridges looks along the slope from its side.</summary>
        public SkiSession Hill;
        double fallX, fallZ, turning;
        /// <summary>The fall line is averaged over about this long (s); under this much off it (radians) the camera stays where it is;
        /// and it swings round no faster than this (rad/s).</summary>
        const double FallFor = .55, Still = .05, MostTurn = 1.15;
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

        // --- the jump (beyond the web game; all 0 is the web's camera) ---
        /// <summary>How high the skier is off the snow below (mountain units), and how full the crouch's charge is.</summary>
        public double Air, Charge;
        /// <summary>The most of a flight the camera leaves to be seen (mountain units): it stays down by the snow while the
        /// skier rises toward it, and follows only what is over this.</summary>
        public const double Seen = 1.6 * Units.Metre;
        /// <summary>How much closer a full charge draws the camera, as a share of its distance.</summary>
        public const double LeanIn = .1;
        /// <summary>How much closer a high flight brings it: the skier comes up at the lens and grows.</summary>
        public const double Closer = .2;
        double below, lean, near, kick, kicked;

        /// <summary>A knock back (a launch) or in (a landing, under 0), as a share of the camera's distance; gone in a moment.</summary>
        public void Kick(double by) => kick = Math.Max(-.12, Math.Min(.16, by));

        /// <summary>How far the camera stays under a skier that high up.</summary>
        public static double StaysBelow(double air) => air <= 0 ? 0 : Seen * (1 - Math.Exp(-air / Seen));

        public ChaseCam(CameraSettings cam) { Cam = cam; Distance = cam.Distance; }

        /// <summary>
        /// The stretch of hill in the picture, along the line through the camera and the skier: how far down the hill
        /// from the skier (toward the camera, the way the skier is going) the bottom edge of the picture meets the snow,
        /// and how far up it the top edge does, on a slope of <paramref name="slopeDeg"/> rising away from the camera
        /// (it sits down the hill from the skier, on the line from the summit). Mountain units; infinity for an edge
        /// that looks out over the hill.
        /// </summary>
        public static (double ahead, double behind) GroundSpan(double tiltDeg, double lensDeg, double high, double distance, double slopeDeg)
        {
            double tilt = tiltDeg * Math.PI / 180, half = lensDeg * Math.PI / 360;
            var h = Math.Max(-.8, Math.Min(.8, .6 * high));
            var pitch = Math.Atan(h * Math.Tan(half)); // view.js high: the extra look down
            double back = distance * Math.Cos(tilt), up = distance * Math.Sin(tilt), ts = Math.Tan(slopeDeg * Math.PI / 180);
            // Where a ray that far below the horizon meets the snow, measured up the hill from the skier.
            double Meet(double down) => down >= Math.PI / 2 ? -back : (up - Math.Tan(down) * back) / (Math.Tan(down) + ts);
            var bottom = tilt + half + pitch;
            var top = tilt - half + pitch;
            return (-Meet(Math.Min(bottom, Math.PI / 2)), Math.Tan(top) + ts <= 0 ? double.PositiveInfinity : Meet(top));
        }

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
            turning = 0;
            if (Hill != null)
            {
                Hill.LieOfTheLand(out fallX, out fallZ);
                if (JsMath.Hypot(fallX, fallZ) > .02) Angle = Math.Atan2(fallX, fallZ);
            }
            CamY = wp.Y;
            below = lean = near = kick = kicked = 0;
            init = true;
            Distance = Math.Min(14, Math.Max(1, Cam.Distance));
        }

        /// <summary>Round toward the foot of the hill. Averaged as a slope and not as an angle: over a crest the old way down fades
        /// before the new one takes over, and on the flat, where nothing points anywhere, the camera stays put.</summary>
        void Round(double dt)
        {
            Hill.LieOfTheLand(out var x, out var z, false);
            var k = 1 - Math.Exp(-dt / FallFor);
            fallX += (x - fallX) * k;
            fallZ += (z - fallZ) * k;
            var steep = Math.Min(1, Math.Max(0, (JsMath.Hypot(fallX, fallZ) - .03) / .12));
            var off = WrapAngleDelta(Math.Atan2(fallX, fallZ), Angle);
            off = Math.Sign(off) * Math.Max(0, Math.Abs(off) - Still);
            var want = Math.Max(-MostTurn, Math.Min(MostTurn, off * 2.2)) * steep;
            turning += (want - turning) * (1 - Math.Exp(-dt / .18));
            Angle += turning * dt;
        }

        /// <param name="wp">The skier's world position (skier.worldPosition), mountain units.</param>
        public void Update(V3 wp, double dtMs, double aspect)
        {
            var r = JsMath.Hypot(wp.X, wp.Z);
            if (!init) Snap(wp);
            else
            {
                if (Hill != null) Round(dtMs / 1000);
                else if (r > .25) Angle += WrapAngleDelta(Math.Atan2(wp.X, wp.Z), Angle) * Ease(dtMs, 120);
                below += (StaysBelow(Air) - below) * Ease(dtMs, 110);
                CamY += (wp.Y - below - CamY) * Ease(dtMs, 60);
                lean += (Charge - lean) * Ease(dtMs, Charge > lean ? 120 : 60);
                near += (Closer * Air / (Air + 3 * Units.Metre) - near) * Ease(dtMs, 180);
                kick -= kick * Ease(dtMs, 170);
                kicked += (kick - kicked) * Ease(dtMs, 35);
            }
            var gap = Cam.Distance - Distance;
            Distance = Math.Abs(gap) < 1e-4 ? Cam.Distance : Distance + gap * Ease(dtMs, 75);

            // A flatter look or a wider lens sees further up the hill, so more of it has to be there.
            double tilt = Cam.Tilt * Math.PI / 180, around = Angle + Cam.Orbit * Math.PI / 180;
            var reach = Math.Min(3, 1 / Math.Sin(tilt)) * Math.Max(1, Math.Tan(Cam.Lens * Math.PI / 360) / Math.Tan(16 * Math.PI / 180));
            StreamRadius = Distance * Math.Max(.87, Math.Min(2, .5 * aspect)) * reach;
            var away = Distance * (1 - LeanIn * lean - near + kicked);
            var offset = away * Math.Cos(tilt);
            Eye = new V3(wp.X + offset * Math.Sin(around), CamY + away * Math.Sin(tilt), wp.Z + offset * Math.Cos(around));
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
