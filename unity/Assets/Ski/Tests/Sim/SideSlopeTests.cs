using System;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// A held side on ground that falls across the screen. Read against the screen alone (the baseline's rule) it points the
    /// skis up the snow they are on: they climb, stall and drop. Read against the snow it is a traverse.
    /// </summary>
    public sealed class SideSlopeTests
    {
        const double DEG = Math.PI / 180;
        static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        struct Held { public double OffFall, Slowest, Fastest, SteerTravel; public bool Crashed; }

        /// <summary>Twelve seconds holding screen-left on a plane whose fall line sits <paramref name="fallOnScreen"/> degrees round the screen.</summary>
        static Held Hold(double slopeDeg, double fallOnScreen, bool onSnow)
        {
            var terrain = Strips.Plane(slopeDeg);
            var rider = new Rider(terrain);
            var s = rider.State;
            var n = terrain.Normal(0, 0);
            var fall = Math.Atan2(n.X, n.Z);
            var cam = fall - fallOnScreen * DEG;
            rider.Reset(0, 0, cam, 8);
            var controls = new SkiControls { HoldOnSnow = onSnow };
            var r = new Held { Slowest = double.PositiveInfinity };
            double lastSteer = 0;
            for (var f = 0; f < 60 * 12 && !s.Crashed; f++)
            {
                var input = controls.Read(new HeldKeys { Left = true }, s, false, cam, 0, 1 / 60.0, fall, Math.Tan(slopeDeg * DEG));
                rider.Step(input, 1 / 60.0);
                if (f < 300) continue;
                r.Slowest = Math.Min(r.Slowest, s.Speed);
                r.Fastest = Math.Max(r.Fastest, s.Speed);
                r.SteerTravel += Math.Abs(s.Steer - lastSteer);
                lastSteer = s.Steer;
            }
            r.OffFall = Wrap(s.Yaw - fall) / DEG;
            r.Crashed = s.Crashed;
            return r;
        }

        [Test]
        public void ASideHeldOnASlopeThatRunsDownTheScreenIsReadAsItAlwaysWas()
        {
            foreach (var deg in new[] { 12.0, 20, 28 })
            {
                Held baseline = Hold(deg, 0, false), now = Hold(deg, 0, true);
                Assert.AreEqual(baseline.OffFall, now.OffFall, 1e-12, $"{deg}°");
                Assert.AreEqual(baseline.Slowest, now.Slowest, 1e-12, $"{deg}°");
            }
        }

        [Test]
        public void ASideHeldUpASlopeThatFallsAcrossTheScreenIsATraverse()
        {
            foreach (var deg in new[] { 12.0, 20, 28 })
                foreach (var across in new[] { 45.0, 90 })
                {
                    var baseline = Hold(deg, across, false);
                    var now = Hold(deg, across, true);
                    Console.WriteLine($"{deg}° falling {across}° round the screen: screen rule {baseline.OffFall:0}° off the fall line at {baseline.Slowest:0.0} m/s; on the snow {now.OffFall:0}° at {now.Slowest:0.0}..{now.Fastest:0.0} m/s");
                    Assert.That(Math.Abs(baseline.OffFall) > 125, $"the screen rule points up the hill ({baseline.OffFall:0}°)");
                    Assert.IsFalse(now.Crashed);
                    Assert.That(Math.Abs(now.OffFall), Is.InRange(86, 94), $"{deg}°/{across}°: held across the snow");
                    Assert.That(now.Fastest - now.Slowest < 0.6, $"{deg}°/{across}°: at a steady pace ({now.Slowest:0.0}..{now.Fastest:0.0})");
                    Assert.That(now.Slowest > baseline.Slowest + 1, "and not ground to a crawl up the hill");
                    Assert.That(now.SteerTravel < 0.5, $"{deg}°/{across}°: the skis are not sawed back and forth ({now.SteerTravel:0.00})");
                }
        }

        [Test]
        public void TheFlatAndTheDownhillSideStayOnTheScreen()
        {
            // Nearly flat: no fall line worth the name.
            Held baseline = Hold(3, 90, false), now = Hold(3, 90, true);
            Assert.AreEqual(baseline.OffFall, now.OffFall, 1e-12);
            // The slope falls to screen-left and left is held: straight down it, as before.
            baseline = Hold(20, -90, false); now = Hold(20, -90, true);
            Assert.AreEqual(baseline.OffFall, now.OffFall, 1e-12);
        }
    }
}
