using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.Mountain;

namespace Ski.Tests.Sim
{
    /// <summary>What the hand feels of the ride, and that it is quiet when there is nothing to feel.</summary>
    public sealed class RideTapsTests
    {
        const double Dt = 1 / 60.0;
        SkiSession session;
        RideTaps taps;
        List<(Tap tap, double strength)> felt;

        [SetUp]
        public void Riding()
        {
            session = new SkiSession(new SkierGround(CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")))));
            session.Drop("Summit");
            felt = new();
            taps = new RideTaps { Send = (t, k) => felt.Add((t, k)) };
            taps.Step(Dt, session);
            felt.Clear();
            var s = session.S;
            (s.Grounded, s.Speed, s.Edge, s.Skid, s.Slide, s.Charge) = (true, 14, 0, 0, 0, 0);
            s.Snow = new SnowAt(0, 1);
        }

        void For(double seconds, Action<double> each = null)
        {
            for (var t = 0.0; t < seconds; t += Dt) { each?.Invoke(t); taps.Step(Dt, session); }
        }

        [Test]
        public void GlidingStraightIsQuiet()
        {
            For(2);
            Assert.IsEmpty(felt);
        }

        [Test]
        public void EachTurnBitesOnce()
        {
            For(4, t => session.S.Edge = Math.Sin(t * Math.PI));
            Assert.AreEqual(4, felt.Count, "two turns each way");
            Assert.That(felt.All(f => f.tap == Tap.Soft));
        }

        [Test]
        public void ASkidPushesWhileItLastsAndRockKnocksHarder()
        {
            For(1, _ => session.S.Slide = 1);
            var skid = felt.ToList();
            Assert.That(skid.Count, Is.InRange(4, 7));
            felt.Clear();
            session.S.Slide = 0;
            For(1);
            Assert.IsEmpty(felt, "it stops with the skid");
            session.S.Snow.Rock = 1;
            For(1);
            Assert.That(felt.Count, Is.GreaterThan(skid.Count));
            Assert.That(felt.All(f => f.tap == Tap.Rigid));
            felt.Clear();
            session.S.Grounded = false;
            For(1);
            Assert.IsEmpty(felt, "nothing in the air");
        }

        [Test]
        public void PressureBuildsInClicksAndLetsGoAsAPush()
        {
            For(1, t => session.S.Press = t);
            CollectionAssert.AreEqual(new[] { Tap.Rigid, Tap.Rigid, Tap.Rigid }, felt.Select(f => f.tap));
            Assert.That(felt[1].strength, Is.GreaterThan(felt[0].strength));
            Assert.That(felt[2].strength, Is.GreaterThan(felt[1].strength));
            felt.Clear();
            For(2, _ => session.S.Press = .95);
            Assert.IsEmpty(felt, "held steady there is nothing new to feel: no buzz");
            session.S.Press = 0;
            For(1);
            CollectionAssert.AreEqual(new[] { Tap.Soft }, felt.Select(f => f.tap), "the edge lets go once");
        }

        [Test]
        public void TheAirOnlyCountsTheTurns()
        {
            session.S.Grounded = false;
            For(1, t => { session.S.AirTime = t; session.S.V = new V3(0, 9 * (1 - 2 * t), 0); });
            Assert.IsEmpty(felt, "nothing but air");
            For(1, t => session.S.SpinTotal = t * 2 * Math.PI);
            CollectionAssert.AreEqual(new[] { Tap.Tick, Tap.Tick, Tap.Tick, Tap.Rigid }, felt.Select(f => f.tap), "a click each quarter, a knock for the whole");
        }

        /// <summary>On the game's own mountain with real turns: something to feel in each, and room between the taps.</summary>
        [Test]
        public void ARealRunIsClicksWithRoomBetweenThem()
        {
            var real = new SkiSession(RangeWorld.Ground(true)) { SizePct = 100 };
            var at = new List<(double t, Tap tap)>();
            var now = 0.0;
            var hand = new RideTaps { Send = (tap, _) => at.Add((now, tap)) };
            foreach (var start in new[] { "Course", "Moguls", "Lifts", "Village", "Summit", "JumpLine" })
            {
                real.Drop(start);
                for (var f = 0; f < 60 * 10 && !real.WipedOut; f++, now += Dt)
                {
                    var right = f / 75 % 2 == 0;
                    real.Frame(Dt, new HeldKeys { Left = !right, Right = right }, 0, 0);
                    hand.Step(Dt, real);
                }
            }
            var close = at.Zip(at.Skip(1), (a, b) => b.t - a.t).Count(g => g < .1);
            Console.WriteLine($"REAL {now:0} s, {at.Count / (now / 1.25):0.0} taps a turn, {100.0 * close / at.Count:0}% closer than 0.1 s; {string.Join(", ", at.GroupBy(a => a.tap).Select(g => $"{g.Key} {g.Count()}"))}");
            Assert.That(at.Count / (now / 1.25), Is.InRange(1, 5));
            Assert.That(close, Is.LessThan(.2 * at.Count), "one by one, not a buzz");
        }

        [Test]
        public void AChargeTicksUpToAKnock()
        {
            For(.6, t => session.S.Charge = Math.Min(1, t / .5));
            CollectionAssert.AreEqual(new[] { Tap.Tick, Tap.Tick, Tap.Tick, Tap.Rigid }, felt.Select(f => f.tap));
        }

        [Test]
        public void AHarderLandingIsFeltHarder()
        {
            session.LandImpact = 2; session.Landings++; For(.1);
            session.LandImpact = 6; session.Landings++; For(.1);
            Assert.AreEqual(2, felt.Count);
            Assert.That(felt[1].strength, Is.GreaterThan(felt[0].strength + .3));
        }

        [Test]
        public void ACrashThumpsAndTumblesThenStops()
        {
            session.Crashes++;
            For(3);
            Assert.AreEqual(Tap.Heavy, felt[0].tap);
            Assert.AreEqual(3, felt.Count);
        }

        [Test]
        public void ItMakesNoGarbage()
        {
            taps.Send = (_, _) => { };
            void Step() { session.S.Slide = 1; session.S.Edge = -session.S.Edge; taps.Step(Dt, session); }
            session.S.Edge = 1;
            for (var i = 0; i < 60; i++) Step();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 600; i++) Step();
            var made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, made); // read first: the assertion boxes its numbers
        }
    }
}
