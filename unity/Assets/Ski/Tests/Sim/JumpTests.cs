using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's eighth playtest: a jump whose charge shows, that is worth charging, and that is seen from above.</summary>
    public sealed class JumpTests
    {
        const double DEG = Math.PI / 180;

        /// <summary>Crouched for <paramref name="hold"/> s on a 25° slope at 12 m/s, then let go or flicked out of.</summary>
        static (double height, double air, string landing, double charge, double spring) Jump(double hold, bool flick = false, RideTuning tune = null, double slope = 25, double side = 0)
        {
            double most = 0, charge = 0, spring = 0;
            var gone = false;
            var r = Run(Plane(slope), new RunOptions
            {
                Seconds = 6, Tune = tune ?? RideTuning.Owner(), Speed = 12, Ski = "allMountain",
                Input = (t, s) =>
                {
                    if (gone || t < .5) return default;
                    if (t < .5 + hold) return new RideInput { Crouch = true };
                    gone = true;
                    return flick ? new RideInput { Crouch = true, Jump = true, JumpPower = .85, JumpSide = side } : default;
                },
                Frame = (rider, _) =>
                {
                    var s = rider.State;
                    charge = Math.Max(charge, s.Charge);
                    spring = Math.Max(spring, s.Spring);
                    if (!s.Grounded) most = Math.Max(most, s.P.Y + Math.Tan(slope * DEG) * s.P.Z);
                },
                Until = (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash),
            });
            var land = r.Log.Find(RideEvent.Land);
            return (most, land?.AirTime ?? 0, land?.Quality ?? r.Log.Find(RideEvent.Crash)?.Reason ?? "none", charge, spring);
        }

        [Test]
        public void ALongerChargeJumpsHigherAndAFullOneIsWorthTheWait()
        {
            double last = 0;
            foreach (var hold in new[] { .08, .2, .4, .6, 1.5 })
            {
                var j = Jump(hold);
                Console.WriteLine($"held {hold:0.00} s: charge {j.charge:0.00}, {j.height:0.00} m, {j.air:0.00} s, {j.landing}");
                Assert.That(j.height, Is.GreaterThanOrEqualTo(last - .1));
                Assert.AreEqual("clean", j.landing);
                last = j.height;
            }
            var flick = Jump(0, true);
            var full = Jump(.7);
            Console.WriteLine($"flick alone {flick.height:0.00} m, {flick.air:0.00} s; full charge {full.height:0.00} m, {full.air:0.00} s; web's {Jump(.7, false, RideTuning.Web).height:0.00} m");
            Assert.That(full.height, Is.GreaterThan(flick.height * 1.6), "a charge beats a flick");
            Assert.AreEqual(1, full.charge, 1e-9);
            Assert.That(full.spring, Is.GreaterThan(.8));
        }

        [Test]
        public void AFlickOutOfACrouchKeepsTheCharge()
        {
            Assert.AreEqual(Jump(.7).height, Jump(.7, true).height, .15);
            Assert.That(Jump(.7, true, side: 1).height, Is.GreaterThan(Jump(0, true, side: 1).height * 1.5), "one-legged too");
        }

        [Test]
        public void TheWebsRiderShowsNoCharge()
        {
            var j = Jump(.7, false, RideTuning.Web);
            Assert.AreEqual(0, j.charge);
            Assert.AreEqual(0, j.spring);
        }

        [Test]
        public void AFullJumpIsLandedOnTheFlatToo()
        {
            var j = Jump(.7, slope: 4);
            Console.WriteLine($"on 4 degrees: {j.height:0.00} m, {j.air:0.00} s, {j.landing}");
            Assert.That(j.landing, Is.EqualTo("clean").Or.EqualTo("sketchy"));
        }

        [Test]
        public void TheThumbThatLiftsLastDoesNotSpinTheJump()
        {
            var touch = new ShellTouch { LetGo = ShellTouch.PhoneLetGo };
            touch.Begin(1, 10, 300, 390, 1);
            touch.Begin(2, 380, 300, 390, 1);
            Assert.That(touch.Held(1.1).Space);
            touch.End(1);
            var k = touch.Held(1.15);
            Assert.That(!k.Space && !k.Left && !k.Right, "let go, and no side yet");
            Assert.That(!touch.Held(1.25).Right);
            Assert.That(touch.Held(1.4).Right, "still held: that is meant");
        }

        [Test]
        public void TheCameraLetsAJumpRise()
        {
            var cam = new ChaseCam(new CameraSettings());
            var from = new V3(0, 5, 10);
            cam.Snap(from);
            // Up 3 m and hanging there, as a skier at the top of a jump.
            const double up = 3 * Units.Metre;
            for (var i = 0; i < 60; i++) { cam.Air = up; cam.Update(new V3(0, 5 + up, 10), 16.7, .46); }
            var seen = (5 + up - cam.Target.Y) / Units.Metre;
            Assert.That(seen, Is.InRange(1.1, 1.7), "it lifts off the middle of the picture");
            for (var i = 0; i < 60; i++) { cam.Air = 40 * Units.Metre; cam.Update(new V3(0, 5 + 40 * Units.Metre, 10), 16.7, .46); }
            Assert.That((5 + 40 * Units.Metre - cam.Target.Y) / Units.Metre, Is.LessThan(1.7), "a huge one stays in the picture");
            Assert.That(V3.Len(new V3(cam.Eye.X - cam.Target.X, cam.Eye.Y - cam.Target.Y, cam.Eye.Z - cam.Target.Z)), Is.LessThan(cam.Distance * .86), "and comes at the lens");
            cam.Air = 0;
            for (var i = 0; i < 90; i++) cam.Update(from, 16.7, .46);
            Assert.AreEqual(5, cam.Target.Y, 1e-3);
            // A charge leans in; a launch knocks it back out; then it is where it was.
            double Away() { var d = new V3(cam.Eye.X - cam.Target.X, cam.Eye.Y - cam.Target.Y, cam.Eye.Z - cam.Target.Z); return V3.Len(d); }
            var rest = Away();
            cam.Charge = 1;
            for (var i = 0; i < 60; i++) cam.Update(from, 16.7, .46);
            Assert.That(Away(), Is.LessThan(rest * .92));
            cam.Charge = 0;
            cam.Kick(.12);
            double most = 0;
            for (var i = 0; i < 90; i++) { cam.Update(from, 16.7, .46); most = Math.Max(most, Away()); }
            Assert.That(most, Is.GreaterThan(rest * 1.02));
            Assert.AreEqual(rest, Away(), rest * .01);
        }
    }
}
