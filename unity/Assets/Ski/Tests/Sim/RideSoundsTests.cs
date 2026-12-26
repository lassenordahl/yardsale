using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>What is heard of the ride: each thing once, by how hard it was, and the snow by its kind.</summary>
    public sealed class RideSoundsTests
    {
        const double Dt = 1 / 60.0;
        SkiSession session;
        RideSounds sounds;
        List<(Sound sound, double loud, double pitch)> heard;

        [SetUp]
        public void Riding()
        {
            session = new SkiSession(new SkierGround(CoreGrid.FromBytes(File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")))));
            session.Drop("Summit");
            heard = new();
            sounds = new RideSounds { Play = (s, loud, pitch) => heard.Add((s, loud, pitch)) };
            var r = session.S;
            (r.Grounded, r.Speed, r.Edge, r.Skid, r.Slide, r.Charge) = (true, 14, 0, 0, 0, 0);
            r.Snow = new SnowAt(0, 1);
            sounds.Step(Dt, session);
            heard.Clear();
        }

        void For(double seconds, Action<double> each = null)
        {
            for (var t = 0.0; t < seconds; t += Dt) { each?.Invoke(t); sounds.Step(Dt, session); }
        }

        double Level(SoundLoop loop) => sounds.Level[(int)loop];
        Sound[] Heard => heard.Select(h => h.sound).ToArray();

        [Test]
        public void EveryTakeIsARecordingAndEveryRecordingIsUsed()
        {
            var want = Enum.GetValues(typeof(Sound)).Cast<Sound>().SelectMany(SoundBank.Takes)
                .Concat(Enum.GetValues(typeof(SoundLoop)).Cast<SoundLoop>().Select(SoundBank.Take));
            var have = Directory.GetFiles(Path.Combine(Goldens.Root, "unity/Assets/Ski/Game/Resources/Sounds"), "*.wav").Select(Path.GetFileNameWithoutExtension);
            CollectionAssert.AreEquivalent(have, want);
        }

        [Test]
        public void GlidingStraightIsOnlyTheSnowAndTheAir()
        {
            For(2);
            Assert.IsEmpty(heard);
            Assert.That(Level(SoundLoop.Groomed), Is.GreaterThan(.4));
            Assert.That(Level(SoundLoop.Powder) + Level(SoundLoop.Ice), Is.LessThan(.01));
        }

        [Test]
        public void TheSnowIsHeardByItsKindAndTheSpeed()
        {
            For(1);
            double slow = Level(SoundLoop.Groomed), air = Level(SoundLoop.Speed);
            session.S.Speed = 24; For(1);
            Assert.That(Level(SoundLoop.Groomed), Is.GreaterThan(slow));
            Assert.That(Level(SoundLoop.Speed), Is.GreaterThan(air + .3));
            session.S.Snow = new SnowAt(.4, 0); For(1.5);
            Assert.That(Level(SoundLoop.Powder), Is.GreaterThan(.8));
            Assert.That(Level(SoundLoop.Groomed), Is.LessThan(.01));
            session.S.Snow = new SnowAt(0, 1, 1); For(1.5);
            Assert.That(Level(SoundLoop.Ice), Is.GreaterThan(.8));
            session.S.Grounded = false; For(1.5);
            Assert.That(Level(SoundLoop.Ice) + Level(SoundLoop.Groomed) + Level(SoundLoop.Powder), Is.LessThan(.01), "no snow in the air");
        }

        [Test]
        public void EachTurnIsHeardOnceAndIceIsItsOwn()
        {
            For(4, t => session.S.Edge = Math.Sin(t * Math.PI));
            Assert.AreEqual(4, heard.Count, "two turns each way");
            Assert.That(heard.All(h => h.sound == Sound.Carve));
            Assert.That(heard.Select(h => h.pitch).Distinct().Count(), Is.EqualTo(4), "no two the same");
            heard.Clear();
            session.S.Snow.Ice = 1;
            For(1, t => session.S.Edge = Math.Sin(t * Math.PI));
            CollectionAssert.AreEqual(new[] { Sound.CarveIce }, Heard);
        }

        [Test]
        public void LandingsGoByHowHardAndHowDeep()
        {
            foreach (var hard in new[] { .5, 1.5, 4, 8.0 }) { session.LandImpact = hard; session.Landings++; For(.1); }
            CollectionAssert.AreEqual(new[] { Sound.LandLight, Sound.Land, Sound.LandHard, Sound.Spray }, Heard);
            Assert.That(heard[2].loud, Is.GreaterThan(heard[0].loud + .3));
            heard.Clear();
            session.S.Snow.Depth = .4; session.LandImpact = 4; session.Landings++; For(.1);
            CollectionAssert.AreEqual(new[] { Sound.Land, Sound.Spray }, Heard);
        }

        [Test]
        public void ASoftLandingIsHeardAfterAJumpButNotOffABump()
        {
            void Down(double air)
            {
                heard.Clear();
                session.S.Grounded = false;
                For(air, t => session.S.AirTime = t);
                session.S.Grounded = true; session.LandImpact = .3; session.Landings++;
                For(.1);
            }
            Down(.2);
            Assert.IsEmpty(heard);
            Down(1);
            Assert.AreEqual(Sound.LandLight, heard.Last().sound);
        }

        [Test]
        public void AStopIsOneScrapeAndASlipIsScuffs()
        {
            For(1, _ => session.S.Slide = 1);
            Assert.AreEqual(1, heard.Count(h => h.sound == Sound.SkidStop));
            heard.Clear();
            session.S.Slide = 0; For(.2);
            Assert.IsEmpty(heard);
            For(1, _ => session.S.Skid = .6);
            Assert.That(heard.Count, Is.InRange(2, 3));
            Assert.That(heard.All(h => h.sound == Sound.SkidShort));
        }

        [Test]
        public void AJumpIsChargedLaunchedSpunAndLanded()
        {
            For(.6, t => session.S.Charge = Math.Min(1, t / .5));
            session.S.Charge = 0; session.S.Grounded = false; session.PopPower = 1; session.Pops++;
            For(1, t => { session.S.AirTime = t; session.S.SpinTotal = t * 2 * Math.PI; });
            CollectionAssert.AreEqual(new[] { Sound.Charge, Sound.Charged, Sound.Launch, Sound.Whoosh, Sound.Spin, Sound.Spin }, Heard.OrderBy(h => h == Sound.Spin));
        }

        [Test]
        public void ACrashIsHeardOnceAndTheSkisGoQuiet()
        {
            For(1);
            session.Wipeout("edge", yardsale: true);
            For(2);
            CollectionAssert.AreEqual(new[] { Sound.Crash, Sound.Yardsale }, Heard);
            Assert.That(Level(SoundLoop.Groomed), Is.LessThan(.01));
            Assert.That(Level(SoundLoop.Wind), Is.GreaterThan(.4), "the mountain is still there");
        }

        [Test]
        public void TheMenuLeavesOnlyTheMountain()
        {
            For(1);
            for (var t = 0.0; t < 2; t += Dt) sounds.Pause(Dt);
            Assert.That(Level(SoundLoop.Groomed) + Level(SoundLoop.Speed), Is.LessThan(.01));
            Assert.That(Level(SoundLoop.Wind), Is.GreaterThan(.4));
        }

        /// <summary>On the game's own mountain with real turns: something to hear in each, never a din, no garbage, places where they are.</summary>
        [Test]
        public void ARealRunIsHeardAndMakesNoGarbage()
        {
            var ground = RangeWorld.Ground(true);
            var places = new SoundPlaces(ground.World);
            var lift = ground.World.Routes.First(r => r.Count > 0)[0];
            Assert.That(places.Lift(lift.X, lift.Z), Is.EqualTo(1).Within(1e-9));
            Assert.That(places.Lift(lift.X + 500, lift.Z), Is.Zero);
            Assert.That(ground.World.Trees.Average(t => places.Forest(t.X, t.Z)), Is.GreaterThan(.3), "trees stand in woods");
            var real = new SkiSession(ground) { SizePct = 100 };
            var clock = new RaceClock(ground.World.Courses, ground.World.Runs);
            var count = new int[SoundBank.Sounds];
            var hear = new RideSounds(places) { Play = (s, _, _) => count[(int)s]++ };
            double now = 0;
            long made = 0;
            foreach (var start in new[] { "Course", "Moguls", "Lifts", "Village", "Summit", "JumpLine", "Powder" })
            {
                real.Drop(start);
                for (var f = 0; f < 600 && !real.WipedOut; f++, now += Dt)
                {
                    var right = f / 75 % 2 == 0;
                    real.Frame(Dt, new HeldKeys { Left = !right, Right = right }, 0, 0);
                    clock.Step(Dt, real.S.P.X * Units.Metre, real.S.P.Z * Units.Metre);
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    hear.Step(Dt, real, clock);
                    if (now > 1) made += GC.GetAllocatedBytesForCurrentThread() - before;
                    Assert.That(hear.Level.All(l => l >= 0 && l <= 1 && !double.IsNaN(l)));
                }
            }
            var each = Enumerable.Range(0, count.Length).Where(i => count[i] > 0).Select(i => $"{(Sound)i} {count[i]}");
            Console.WriteLine($"HEARD {now:0} s, {count.Sum() / now:0.0} a second: {string.Join(", ", each)}");
            Assert.That(count.Sum() / now, Is.InRange(.4, 5));
            Assert.That(count[(int)Sound.Carve] + count[(int)Sound.CarveShort] + count[(int)Sound.CarveIce], Is.GreaterThan(10));
            Assert.AreEqual(0, made, "garbage");
        }
    }
}
