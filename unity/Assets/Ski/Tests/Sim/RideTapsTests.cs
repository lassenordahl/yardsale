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
        public void ASkidRaspsWhileItLastsAndRockRattlesHarder()
        {
            For(1, _ => session.S.Slide = 1);
            var skid = felt.ToList();
            Assert.That(skid.Count, Is.InRange(8, 13));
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
        public void PressureBuildsWithTheTurnAndLetsGoAsAPush()
        {
            var hum = new List<(double k, double grain)>();
            taps.Hum = (k, grain) => hum.Add((k, grain));
            For(1, t => session.S.Press = t);
            Assert.That(hum.Count, Is.GreaterThan(20));
            Assert.That(hum.Zip(hum.Skip(1), (a, b) => b.k >= a.k).All(up => up), "it only builds");
            Assert.That(hum[^1].k, Is.GreaterThan(.7));
            session.S.Press = 0;
            For(1);
            Assert.AreEqual(0, hum[^1].k);
            Assert.That(felt.All(f => f.tap == Tap.Soft));
            Assert.AreEqual(1, felt.Count, "the edge lets go once");
        }

        [Test]
        public void TheAirFeelsLikeWindAndCountsTheTurns()
        {
            var hum = new List<(double k, double grain)>();
            taps.Hum = (k, grain) => hum.Add((k, grain));
            session.S.Grounded = false;
            For(1, t => { session.S.AirTime = t; session.S.V = new V3(0, 9 * (1 - 2 * t), 0); session.S.SpinTotal = t * 2 * Math.PI; });
            Assert.That(hum.Max(h => h.k), Is.LessThan(.25), "thin");
            Assert.That(hum.Where(h => h.k > 0).All(h => h.grain == 1), "and crisp");
            CollectionAssert.AreEqual(new[] { Tap.Tick, Tap.Tick, Tap.Tick, Tap.Rigid }, felt.Select(f => f.tap), "a click each quarter, a knock for the whole");
            taps.Quiet();
            Assert.AreEqual(0, hum[^1].k);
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
