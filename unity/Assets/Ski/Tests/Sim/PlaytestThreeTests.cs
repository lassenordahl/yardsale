using System;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's third playtest, the first on an iPhone (2026-12-24): slower to answer than the thumbs, and
    /// too zoomed out.</summary>
    public sealed class PlaytestThreeTests
    {
        const double DEG = Math.PI / 180;

        // Playtest 3's tuning, and playtest 2's before it: the knobs still do what they did (the game rides PlaytestFiveTests').
        static RideTuning Before() => new() { Pace = 0.7, PowderGain = 1.3, PowderDragGain = 1.1, FloatGain = 0.9, PowderBlend = 4, RaceHook = true };
        static RideTuning Then()
        {
            var t = Before();
            t.Quick = 1.6;
            t.TurnRadius = 0.75;
            return t;
        }

        /// <summary>Seconds from a side being held, skiing straight down, until the skis have come round this far.</summary>
        static double Answer(RideTuning tune, double slope, double speed, double deg, string ski = "allMountain")
        {
            var at = double.NaN;
            Run(Plane(slope), new RunOptions
            {
                Seconds = 4, Tune = tune, Input = (_, _) => new RideInput { Steer = 1 }, Ski = ski, Speed = speed,
                Until = (st, lg) => { if (Math.Abs(st.Yaw) < deg * DEG) return false; at = lg.T; return true; },
            });
            return at;
        }

        [TestCase(10, 6)]
        [TestCase(20, 9)]
        [TestCase(20, 14)]
        public void TheSkisAnswerTheThumbSooner(double slope, double speed)
        {
            foreach (var ski in new[] { "race", "allMountain", "powder" })
            {
                double first = Answer(Before(), slope, speed, 8, ski), firstNow = Answer(Then(), slope, speed, 8, ski);
                double turn = Answer(Before(), slope, speed, 45, ski), turnNow = Answer(Then(), slope, speed, 45, ski);
                var web = Answer(null, slope, speed / .7, 45, ski);
                Console.WriteLine($"{ski}, {slope}° at {speed} m/s: 8° in {first:0.00} → {firstNow:0.00} s, 45° in {turn:0.00} → {turnNow:0.00} s (web at its own pace {web:0.00})");
                Assert.That(firstNow, Is.LessThan(first * .85), $"{ski}: the first of the turn");
                Assert.That(turnNow, Is.LessThan(turn * .85), $"{ski}: a turn");
            }
        }

        [TestCase("race")]
        [TestCase("allMountain")]
        [TestCase("powder")]
        public void LinkedTurnsStillHoldTogether(string ski)
        {
            var r = Run(Plane(22), new RunOptions
            {
                Seconds = 20, Tune = Then(), Ski = ski, Speed = 6,
                Input = (t, _) => new RideInput { Steer = (int)(t / .8) % 2 == 0 ? 1 : -1 },
            });
            Assert.IsFalse(r.S.Crashed, $"{ski} fell in linked turns");
        }

        [Test]
        public void ThePhoneDrawsTheSkierBigger()
        {
            // Before: the wider lens at half the desktop's distance, 0.85 of the web's phone.
            Assert.AreEqual(CameraSettings.DistanceFor(CameraSettings.OwnerLens) / 2, CameraSettings.PhoneDistance(CameraSettings.SkierScale), 1e-9);
            var ratio = CameraSettings.PhoneDistance(CameraSettings.SkierScale) / CameraSettings.PhoneDistance(CameraSettings.PhoneMid);
            Console.WriteLine($"phone distance {CameraSettings.PhoneDistance(CameraSettings.SkierScale):0.00} → {CameraSettings.PhoneDistance(CameraSettings.PhoneMid):0.00}, the skier {ratio:0.00} times as big");
            Assert.That(ratio, Is.GreaterThan(1.7));
            Assert.That(CameraSettings.PhoneDistance(CameraSettings.PhoneClose), Is.GreaterThan(0.8), "inside the slider's range");
        }

        [Test]
        public void AShortFlickJumpsOnThePhone()
        {
            var phone = new ShellTouch { FlickPx = ShellTouch.PhoneFlickPx, FlickHold = ShellTouch.PhoneFlickHold };
            var web = new ShellTouch();
            foreach (var t in new[] { phone, web }) { t.Begin(1, 10, 300, 390, 1); t.Move(1, 285, 1.03); t.Move(1, 268, 1.06); }
            Assert.That(phone.Held(1.12).JumpPower, Is.GreaterThan(0), "32 px, let go within 50 ms");
            Assert.AreEqual(0, web.Held(1.2).JumpPower, "the web's still asks for 42");
        }
    }
}
