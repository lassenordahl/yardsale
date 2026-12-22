using System;
using System.Linq;
using NUnit.Framework;
using Ski.Sim.Paint;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>The port's gates bounce more than the web's when skied through (<see cref="GateSpring.Bouncy"/>), and still stand still again.</summary>
    public sealed class GateBounceTests
    {
        const double M = .075;
        static readonly double Slope = Math.Tan(16 * Math.PI / 180);
        static double Height(double x, double z) => -Slope * z;

        /// <summary>A skier straight over a slalom pole at 15 m/s; how far the pole whips back past upright, how often it
        /// swings through upright, and how long until it is still.</summary>
        static (double overshoot, int swings, double still) Bounce(GateSpring spring)
        {
            var course = RaceCourse.Build(Height, new Run(1, 14, s => new RunAt { X = 0, Z = s, Dx = 0, Dz = 1, HalfWidth = .44 }));
            var gates = new Gates(new[] { course }, M, Height) { Spring = spring };
            var pole = gates.Poles.First(p => p.Turning);
            var s = new RiderState { P = new V3(pole.Px, pole.Py + 3 * Slope, pole.Pz - 3), V = new V3(0, 0, 15), Grounded = true };
            const double dt = 1.0 / 120;
            double overshoot = 0, still = double.NaN;
            int swings = 0, sign = 0;
            for (double t = 0; t < 8; t += dt)
            {
                if (t < 1.2)
                {
                    s.P = new V3(s.P.X, Height(s.P.X, s.P.Z + s.V.Z * dt), s.P.Z + s.V.Z * dt);
                    gates.Touch(s);
                }
                gates.Update(dt);
                // Laid over along +z (the skier's way); past upright is a lean back up the hill.
                overshoot = Math.Max(overshoot, -pole.Tz);
                var now = Math.Abs(pole.Tz) < 1e-3 ? 0 : Math.Sign(pole.Tz);
                if (now != 0 && sign != 0 && now != sign) swings++;
                if (now != 0) sign = now;
                if (double.IsNaN(still) && t > 1.2 && pole.Tx == 0 && pole.Tz == 0 && pole.Wx == 0 && pole.Wz == 0) still = t;
            }
            return (overshoot, swings, still);
        }

        [Test]
        public void ASkiedThroughGateWhipsFurtherAndShiversLongerThanOnTheWeb()
        {
            var web = Bounce(GateSpring.Web);
            var bouncy = Bounce(GateSpring.Bouncy);
            Assert.That(web.overshoot > 0.1, $"the web's pole whips past upright too ({web.overshoot:0.00} rad)");
            Assert.That(bouncy.overshoot > 1.4 * web.overshoot, $"overshoot {bouncy.overshoot:0.00} rad against the web's {web.overshoot:0.00}");
            Assert.That(bouncy.swings > web.swings, $"{bouncy.swings} swings through upright against the web's {web.swings}");
            Assert.That(bouncy.still < 6, $"and it stands still again ({bouncy.still:0.0} s; the web's {web.still:0.0} s)");
            Assert.That(GateSpring.Bouncy.DampingRatio < GateSpring.Web.DampingRatio);
        }
    }
}
