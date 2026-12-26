using System;
using System.Collections.Generic;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.Paint;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's eleventh playtest (2026-12-25): a rocky summit, turns that start when the thumb lands, 90% speed,
    /// a shadow that stays at the skis, and bigger sponsored kickers. The crashes are in <see cref="RagdollTests"/>.</summary>
    public sealed class PlaytestElevenTests
    {
        const double M = Units.Metre, DEG = Math.PI / 180;

        /// <summary>Seconds from a press to the skis having come round 5 degrees, from riding straight or from the other turn.</summary>
        static double Answer(RideTuning tune, SnowAt snow, double speed, bool across, string ski)
        {
            const double at = 1.2;
            double from = double.NaN, took = double.NaN;
            Run(Plane(22, snow), new RunOptions
            {
                Seconds = 3, Tune = tune, Ski = ski, Speed = speed,
                Input = (t, _) => new RideInput { Steer = t < at ? (across && t > .4 ? -1 : 0) : 1 },
                Frame = (rider, _) =>
                {
                    var s = rider.State;
                    if (s.T < at) { from = s.Yaw; return; }
                    if (double.IsNaN(took) && s.Yaw - from < -5 * DEG) took = s.T - at;
                },
            });
            return took;
        }

        [TestCase("race")]
        [TestCase("allMountain")]
        [TestCase("powder")]
        public void ATurnStartsWhenTheThumbLands(string ski)
        {
            var before = RideTuning.Owner();
            before.Bite = 0;
            foreach (var (name, snow) in new[] { ("groomed", Groomed), ("powder", PowderSnow) })
                foreach (var speed in new[] { 8.0, 16 })
                    foreach (var across in new[] { false, true })
                    {
                        double was = Answer(before, snow, speed, across, ski), now = Answer(RideTuning.Owner(), snow, speed, across, ski);
                        Console.WriteLine($"{ski} {name} {speed} m/s {(across ? "side to side" : "from straight")}: {was * 1000:0} ms before, {now * 1000:0} ms now");
                        Assert.That(now, Is.LessThan(across ? .3 : .2));
                        Assert.That(now, Is.LessThan(was * .72));
                    }
        }

        [TestCase("race")]
        [TestCase("allMountain")]
        [TestCase("powder")]
        public void TheSkisRunALittleUnderFullPace(string ski)
        {
            double Average(RideTuning tune, SnowAt snow, double slope, Func<double, RideInput> input)
            {
                double sum = 0;
                var n = 0;
                Run(Plane(slope, snow), new RunOptions
                {
                    Seconds = 14, Tune = tune, Ski = ski, Speed = 5, Input = (t, _) => input(t),
                    Frame = (rider, _) => { if (rider.State.T > 7) { sum += rider.State.Speed; n++; } },
                });
                return sum / n;
            }
            var before = RideTuning.Owner();
            before.Pace = before.DriveGain = 1;
            before.Bite = 0;
            foreach (var slope in new[] { 14.0, 22, 32 })
                foreach (var (name, input) in new (string, Func<double, RideInput>)[]
                         {
                             ("straight", _ => default), ("tucked", _ => new RideInput { Tuck = true }),
                             ("linked turns", t => new RideInput { Steer = (int)(t / .8) % 2 == 0 ? 1 : -1 }),
                         })
                {
                    var share = Average(RideTuning.Owner(), Groomed, slope, input) / Average(before, Groomed, slope, input);
                    Console.WriteLine($"{ski} {slope} degrees, {name}: {share:0.00} of the speed before");
                    Assert.That(share, Is.InRange(.86, 1.04), $"{name} on {slope} degrees");
                }
        }

        [Test]
        public void TheShadowStartsAtTheSkisOnEverySlope()
        {
            for (var steep = 0; steep <= 65; steep += 5)
                for (var facing = 0; facing < 360; facing += 15)
                {
                    double gx = Math.Tan(steep * DEG) * Math.Sin(facing * DEG), gz = Math.Tan(steep * DEG) * Math.Cos(facing * DEG);
                    Func<double, double, double> snow = (x, z) => 3 - gx * x - gz * z;
                    var where = $"{steep} degrees facing {facing}";
                    var (nx, ny, nz) = SkierShadow.Faces(.2, -.3, M, snow);
                    var light = SkierShadow.Cast(nx, ny, nz);
                    Assert.AreEqual(1, Math.Sqrt(light.x * light.x + light.y * light.y + light.z * light.z), 1e-6, where);
                    Assert.That(light.x * nx + light.y * ny + light.z * nz, Is.GreaterThan(SkierShadow.Graze - 1e-6), where);
                    var (fx, fz) = SkierShadow.Lands(.2, snow(.2, -.3), -.3, light, snow);
                    Assert.AreEqual(0, Maths.Hypot(fx - .2, fz + .3) / M, 1e-6, "the feet are on their shadow, " + where);
                    // A head 1.7 m out from the snow: about a body's length away along it, and on the snow.
                    double hx = .2 + nx * 1.7 * M, hy = snow(.2, -.3) + ny * 1.7 * M, hz = -.3 + nz * 1.7 * M;
                    var (sx, sz) = SkierShadow.Lands(hx, hy, hz, light, snow);
                    double dx = sx - .2, dz = sz + .3, dy = snow(sx, sz) - snow(.2, -.3);
                    Assert.That(Math.Sqrt(dx * dx + dy * dy + dz * dz) / M, Is.LessThan(2.6), "no longer than a body and a half, " + where);
                }
        }

        [Test]
        public void TheShadowLeavesTheSkisOnlyInTheAir()
        {
            foreach (var gap in new[] { -.3, -.05, .02, .2 }) Assert.AreEqual(gap, SkierShadow.Meets(gap, true), "on the snow, all of the gap is closed");
            Assert.AreEqual(0, SkierShadow.Meets(1.5, false), "in the air it lies on the snow below");
            double last = -1;
            for (var gap = 0.0; gap < 3; gap += .02)
            {
                var apart = gap - SkierShadow.Meets(gap, false);
                Assert.That(apart, Is.GreaterThanOrEqualTo(last), "and it parts smoothly");
                last = apart;
            }
        }

        [TestCase(178)]
        public void TheSummitIsARidgeThatSkisOffEveryWay(double seed)
        {
            var (w, ground) = DropTests.Dressed(seed);
            double Y(double x, double z) => w.Surface(x * M, z * M) / M;
            // Two horns over the notch the run starts from.
            var notch = Y(0, 0);
            double high = double.NegativeInfinity, second = double.NegativeInfinity;
            for (var x = -40.0; x <= 40; x += 1)
                for (var z = -40.0; z <= 40; z += 1)
                {
                    if (z > 0) high = Math.Max(high, Y(x, z)); else if (x > 0) second = Math.Max(second, Y(x, z));
                }
            Console.WriteLine($"seed {seed}: horns {high - notch:0.0} and {second - notch:0.0} m over the notch");
            Assert.That(high - notch, Is.InRange(6, 25));
            Assert.That(second - notch, Is.InRange(1, high - notch));
            // Hands off and linked turns get down clean. Turned hard to a side and let go, there is rock to be seen and
            // steered round, but not for the first three seconds.
            // On the mountain the game is played on: the summit of the baseline's is no longer skied.
            ground = RangeWorld.Ground(true);
            foreach (var script in new[] { "none", "left", "right", "linked" })
            {
                var session = new SkiSession(ground) { SizePct = 100 };
                session.Summit();
                // Steered by the picture, as it is played: the camera comes round behind the skier.
                var chase = new ChaseCam(new CameraSettings()) { Hill = session };
                chase.Snap(session.WorldPosition());
                var y0 = session.WorldPosition().Y;
                var seconds = script is "left" or "right" ? 3 : 7;
                for (var f = 0; f < 60 * seconds; f++)
                {
                    var side = script == "left" ? -1 : script == "right" ? 1 : script == "linked" ? (f / 50 % 2 == 0 ? 1 : -1) : 0;
                    if ((script == "left" || script == "right") && f > 40) side = 0;
                    session.Frame(1 / 60.0, new HeldKeys { Left = side < 0, Right = side > 0 }, chase.Angle, chase.Cam.Orbit);
                    chase.Update(session.WorldPosition(), 1000 / 60.0, .46);
                    Assert.IsFalse(session.WipedOut, $"seed {seed}, {script}: down at {f / 60.0:0.0} s ({session.Crash?.Reason})");
                }
                Console.WriteLine($"  {script}: {(y0 - session.WorldPosition().Y) / M:0} m down in {seconds} s, {session.S.Speed:0.0} m/s");
                Assert.That((y0 - session.WorldPosition().Y) / M, Is.GreaterThan((script is "left" or "right" ? 1.5 : 3) * seconds), script); // turned away to a side, across the hill
            }
        }

        [Test]
        public void StandingUpIsAlwaysOnSnow()
        {
            var (_, ground) = DropTests.Dressed(178);
            var session = new SkiSession(ground) { SizePct = 25 };
            int rock = 0, still = 0;
            for (var k = 0; k < 4000 && rock < 120; k++)
            {
                double a = k * 2.399963, r = Math.Sqrt(k / 4000.0) * 20;
                double x = r * Math.Sin(a), z = r * Math.Cos(a);
                if (ground.SnowAtMountain(x, z).Rock <= .5) continue;
                rock++;
                session.Spawn(x, z, null, 0);
                session.Wipeout("rock", false);
                session.StandUp();
                if (ground.SnowAtMountain(session.S.P.X * M, session.S.P.Z * M).Rock > .5) still++;
            }
            Console.WriteLine($"{rock} falls on rock, {still} stood up on rock");
            Assert.That(rock, Is.GreaterThan(60));
            Assert.That(still, Is.LessThanOrEqualTo(rock / 40), "only in the middle of a great face");
        }

        [Test]
        public void KickersAreBiggerAndCarryTheSponsor()
        {
            var w = WorldGoldenTests.Build(178, out _);
            foreach (var ramp in w.Ramps)
            {
                Assert.AreEqual(Ramps.Bigger, ramp.Size);
                var baseline = new RampSite { X = ramp.X, Z = ramp.Z, Dx = ramp.Dx, Dz = ramp.Dz, Grade = ramp.Grade, Y = ramp.Y, LipGrade = ramp.LipGrade, Bed = ramp.Bed };
                double Lip(RampSite r) => Ramps.DeckOf(r, 0, 0, r.Y - 1).Y - r.Y;
                double Slope(RampSite r) => (Ramps.DeckOf(r, 0, 0, r.Y - 1).Y - Ramps.DeckOf(r, -.01, 0, r.Y - 1).Y) / .01;
                // Until playtest 15 they were the baseline's shape, only bigger: "they don't have as much of a swing up as I want".
                Assert.Greater(Lip(ramp) / Lip(baseline), 1.6, "taller");
                Assert.AreEqual(Ramps.Up(ramp.LipGrade ?? ramp.Grade), Slope(ramp), .1, "and its lip points up");
            }
            Assert.AreEqual(2 * w.Ramps.Count, w.Sponsor.Flags.Idx.Count / (4 * 4 * 6), "a flag either side of every lip");
            Assert.That(w.Sponsor.CanAt.Count, Is.GreaterThan(0), "and a can somewhere");
            Console.WriteLine($"{w.Ramps.Count} kickers, {w.Sponsor.CanAt.Count} cans");
            foreach (var (x, z) in w.Sponsor.CanAt)
                foreach (var t in w.Trees) Assert.That(Maths.Hypot(t.X - x, t.Z - z), Is.GreaterThan(SponsorPaint.CanRadius), "no can in a tree");
        }
    }
}
