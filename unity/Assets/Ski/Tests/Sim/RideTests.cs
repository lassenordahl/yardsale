using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>scripts/ski-ride.test.mjs: what must stay true of the rider however the feel numbers are tuned.</summary>
    public sealed class RideTests
    {
        const double DEG = Math.PI / 180;

        static RunResult R(IRideTerrain terrain, double seconds, InputFn input = null, string ski = null, Feel feel = null,
            double speed = 0, double yaw = 0, UntilFn until = null) =>
            Run(terrain, new RunOptions { Seconds = seconds, Input = input, Ski = ski ?? Skis.DefaultSki, Feel = feel, Speed = speed, Yaw = yaw, Until = until });

        [Test]
        public void EveryFeelNumberSitsInsideItsOwnRange()
        {
            Assert.AreEqual(71, Feel.Table.Length);
            var defaults = Feel.Defaults();
            foreach (var d in Feel.Table)
            {
                Assert.That(d.V >= d.Min && d.V <= d.Max, $"{d.Key} = {d.V} outside {d.Min}..{d.Max}");
                Assert.That(!string.IsNullOrEmpty(d.Group) && !string.IsNullOrEmpty(d.About), $"{d.Key} has a group and a description");
                Assert.AreEqual(d.V, d.Get(defaults), d.Key);
            }
        }

        [Test]
        public void EachSkiCarriesAFullCard()
        {
            foreach (var k in Skis.All)
            {
                foreach (var stat in new[] { k.Carve, k.Float, k.Stability, k.Playful, k.Pop }) Assert.That(stat is >= 0 and <= 10, k.Id);
                foreach (var m in new[] { k.Ride.Grip, k.Ride.EdgeQuick, k.Ride.Stability, k.Ride.Pivot, k.Ride.Swing, k.Ride.Float, k.Ride.Pop, k.Ride.Spin })
                    Assert.That(m > 0, k.Id);
            }
        }

        [Test]
        public void SpeedSettlesATuckIsFasterAndSteeperIsFaster()
        {
            double a = Cruise(22), b = Cruise(22, seconds: 80);
            Assert.That(Math.Abs(a - b) < 0.2, $"settled: {a} vs {b}");
            Assert.That(a > 16 && a < 24, $"22° cruise {a}");
            Assert.That(Cruise(22, true) > a * 1.2);
            Assert.That(Cruise(32) > a && Cruise(12) < a);
        }

        [Test]
        public void TooFastForTheSkiFallsTheRaceSkiHoldsMore()
        {
            RiderState Fast(string ski) => R(Plane(32), 40, (_, _) => new RideInput { Tuck = true }, ski).S;
            Assert.AreEqual("speed", Fast("powder").CrashReason);
            Assert.IsFalse(Fast("race").Crashed);
        }

        [Test]
        public void NeverStuckTheFlatIsGlidedThenSkatedRollersAreClimbed()
        {
            Assert.That(Glide() > 30, "glides well across the flat");
            var flat = R(Plane(0), 10).S;
            Assert.That(flat.Speed > 2 && flat.P.Z > 15, "skates on the flat from a standstill");
            Assert.That(R(Plane(-12), 10).S.P.Z > 8, "skates up a 12° hill");
            Assert.That(Climb().Cleared, "coasts over a 5 m roller after a 20 m drop");
            Assert.That(Climb(8, 50, true).Cleared, "skates over what momentum will not clear");
            // Parked across a slope with no input: the skis find the fall line.
            var across = R(Plane(15), 8, yaw: Math.PI / 2).S;
            Assert.That(across.P.Z > 10, $"moved downhill {across.P.Z}");
            // Pointed up something too steep to skate: turns round instead of sitting there.
            var steep = R(Plane(-40), 12).S;
            Assert.That(steep.P.Z < -5, $"came back down {steep.P.Z}");
        }

        [Test]
        public void AHeldCarveKeepsItsSpeedAndComesRoundUpTheHill()
        {
            var s = R(Plane(10), 3.2, (_, _) => new RideInput { Steer = 1 }, speed: 10).S;
            Assert.That(Math.Cos(s.Yaw) < -0.3, "turned past across the hill to face up it");
            Assert.IsFalse(s.Crashed);
            var flat = R(Plane(0), 1.6, (_, _) => new RideInput { Steer = 1 }, speed: 9).S;
            var straight = R(Plane(0), 1.6, speed: 9).S;
            Assert.That(flat.Speed > straight.Speed - 0.3, $"a carve costs next to nothing: {flat.Speed} vs {straight.Speed} straight");
            Assert.That(Math.Abs(Carve(9).DriftDeg) < 12);
        }

        [Test]
        public void ASlideThrowsTheSkisAcrossAndChecksSpeedHard()
        {
            var s = Carve(slide: 1, seconds: 0.6);
            Assert.That(Math.Abs(s.DriftDeg) > 50, $"drift {s.DriftDeg}");
            Assert.That(Check() < 8, "12 m/s is under 8 after a second");
            Assert.That(Check(seconds: 4) < 1.5, "and nearly stopped after four");
        }

        [Test]
        public void SkisDifferWhereTheyShould()
        {
            Assert.That(Carve(ski: "race").Radius < Carve(ski: "allMountain").Radius, "race carves tighter");
            RiderState Sink(string ski) => R(PowderPlane(18), 12, ski: ski).S;
            Assert.That(Sink("powder").Sink < Sink("allMountain").Sink && Sink("allMountain").Sink < Sink("race").Sink, "wider floats higher");
            Assert.That(Sink("powder").Speed > Sink("race").Speed, "and is faster through deep snow");
        }

        [Test]
        public void TheKickerFloatsAboutTwoSecondsAndLandsCleanRiddenStraight()
        {
            var j = JumpOff();
            Assert.That(j.AirTime > 1.4 && j.AirTime < 2.6, $"airtime {j.AirTime}");
            Assert.AreEqual("clean", j.Quality);
            Assert.That(JumpOff(true).AirTime > j.AirTime + 0.15, "a pop off the lip adds air");
            Assert.That(j.S.Speed > j.TakeoffSpeed * 0.85, "and momentum is kept through the landing");
        }

        [Test]
        public void LandingsCloseIsCleanOffIsSketchyStupidIsACrash()
        {
            Assert.AreEqual("clean", Landing(15));
            Assert.AreEqual("sketchy", Landing(40));
            Assert.AreEqual("backseat", Landing(60), "a little past the limit is saved, in the back seat");
            Assert.AreEqual("sideways", Landing(80));
            Assert.AreEqual("sideways", Landing(180));
            Assert.AreEqual("clean", Landing(180, ski: "powder"), "a twin lands backwards");
            Assert.AreEqual("clean", Landing(pitchDeg: 30), "room in the back seat");
            Assert.AreEqual("clean", Landing(pitchDeg: -30), "and over the tips");
            Assert.AreEqual("backseat", Landing(pitchDeg: 80), "sat back hard is saved too");
            Assert.AreEqual("backslap", Landing(pitchDeg: 100));
        }

        [Test]
        public void TricksAHeldSpinIsA360HalfOfOneIsACrashAndAFlipGoesRound()
        {
            var full = Spin(1);
            Assert.That(Math.Abs(full.Deg - 360) < 25 && full.Quality == "clean", $"{full.Deg} {full.Quality}");
            Assert.AreNotEqual("clean", Spin(0.5).Quality);
            var flip = Spin(1, 1);
            Assert.That(flip.Flips > 0.8 && flip.Quality == "clean", $"{flip.Flips} {flip.Quality}");
        }

        [Test]
        public void SomethingSolidAtSpeedIsACrashAndAFastOneIsAYardsale()
        {
            var hit = R(Plane(20, solids: new[] { new Solid(0, 40, 0.3) }), 20);
            Assert.AreEqual("tree", hit.S.CrashReason);
            Assert.IsTrue(hit.Log.Find(RideEvent.Crash).Yardsale);
            var slow = R(Plane(0, solids: new[] { new Solid(0, 6, 0.3) }), 10);
            Assert.IsFalse(slow.S.Crashed, "walking pace into a tree just stops you");
        }

        [Test]
        public void DeterministicAndCheap()
        {
            Profile Wavy() => new(z => -0.3 * z + Math.Sin(z / 4));
            var a = R(Wavy(), 8, (t, _) => new RideInput { Steer = Math.Sin(t * 2) }).S;
            var b = R(Wavy(), 8, (t, _) => new RideInput { Steer = Math.Sin(t * 2) }).S;
            Assert.AreEqual(a.P, b.P);
            // A cost budget: the one check here about the wall clock.
            var watch = Stopwatch.StartNew();
            R(Plane(20), 60);
            Assert.That(watch.Elapsed.TotalMilliseconds < 400, "a minute of riding in well under half a second");
        }

        [Test]
        public void ASmallRollIsAbsorbedAHeldTurnOrTuckThroughUnplannedAirDoesNoTrick()
        {
            // A 0.25 m hump on a 15° run at speed: the skis stay on the snow.
            var hump = new Profile(z => -z * Math.Tan(15 * DEG) + 0.25 * Math.Exp(-Math.Pow((z - 60) / 2.5, 2)));
            Assert.AreEqual(0, R(hump, 8).Log.Events.Count(e => e.Type == RideEvent.Takeoff), "no air off a small hump");
            // Off the kicker with a turn and a tuck held from the ground: no spin, no flip.
            var held = R(Kicker(22), 30, (_, st) => new RideInput { Steer = st.P.Z > 45 ? 1 : 0, Tuck = true, Flip = st.P.Z > 45 ? -1 : 0 },
                until: (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash));
            var land = held.Log.Find(RideEvent.Land);
            Assert.That(land != null && Math.Abs(land.SpinDeg) < 60 && Math.Abs(land.Flips) < 0.2, $"held input: {land?.SpinDeg} {land?.Flips}");
        }

        static RideEvent Fly(IRideTerrain terrain, Func<RiderState, bool> when, double side, string ski = null)
        {
            var done = false;
            var r = R(terrain, 30, (_, st) =>
            {
                if (!done && st.Grounded && when(st)) { done = true; return RideInput.Flick(1, side); }
                return new RideInput { Tuck = done && !st.Grounded };
            }, ski, until: (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash));
            return r.Log.Find(RideEvent.Land) ?? r.Log.Find(RideEvent.Crash);
        }

        [Test]
        public void AFlickJumpsBothLegsGoStraightOneLegSpinsAsFarAsTheAirAllows()
        {
            Func<RiderState, bool> flat = st => st.Speed > 12, lip = st => st.P.Z > 49.3;
            // A hop on the flat: no room to come round, so the skis are thrown out and brought back.
            var both = Fly(Plane(18), flat, 0);
            var hop = Fly(Plane(18), flat, 1);
            Assert.AreEqual(RideEvent.Land, both.Type);
            Assert.AreEqual("clean", hop.Quality);
            Assert.That(Math.Abs(both.SpinDeg) < 20 && Math.Abs(hop.SpinDeg) < 30, $"hops: {both.SpinDeg}°, {hop.SpinDeg}°");
            Assert.That(hop.AirTime < both.AirTime, "one leg pushes less");
            // Off the kicker there is room for a full turn, either way.
            var right = Fly(Kicker(22), lip, 1);
            var left = Fly(Kicker(22), lip, -1);
            Assert.AreEqual(RideEvent.Land, right.Type);
            Assert.That(Math.Abs(Math.Abs(right.SpinDeg) - 360) < 25 && Math.Abs(Math.Abs(left.SpinDeg) - 360) < 25, $"kicker: {right.SpinDeg}°, {left.SpinDeg}°");
            Assert.AreEqual(-Math.Sign(left.SpinDeg), Math.Sign(right.SpinDeg), "and the side picks the direction");
            // The playful ski gets a trick out of even a hop.
            var play = Fly(Plane(18), flat, 1, "powder");
            Assert.That(play.Quality == "clean" && Math.Abs(play.SpinDeg) > 150, $"powder hop: {play.SpinDeg}° {play.Quality}");
        }

        [Test]
        public void ADoublePolePushShovesASlowSkierForwardRockThrowsEverything()
        {
            var noSkate = Feel.Defaults().With(("skateSpeed", 0));
            var still = R(Plane(0), 0.7, feel: noSkate, speed: 0.5).S.Speed;
            var pushed = false;
            var poled = R(Plane(0), 0.7, (_, _) => pushed ? default : (pushed = true) ? new RideInput { Pole = true } : default, feel: noSkate, speed: 0.5).S.Speed;
            Assert.That(poled > still + 1.5, $"poled {poled} vs {still}");
            // The web throws on any rock (15° here); the port skids down flatter rock (RockSkid), so the throw is on steep rock.
            var rocky = new Profile(z => -z * Math.Tan(45 * DEG), snowAt: (_, z) => new SnowAt(0.05, 1, 0, 0, z > 40 ? 1 : 0));
            var crash = R(rocky, 20).Log.Find(RideEvent.Crash);
            Assert.That(crash != null && crash.Reason == "rock" && crash.Yardsale, crash?.ToString());
        }

        [Test]
        public void HoldingHikeFromAStandstillTurnsUpTheHillAndClimbsIt()
        {
            // Parked pointing down a 25° slope: held, the skier steps round and walks back up.
            var up = R(Plane(25), 8, (_, _) => new RideInput { Hike = true }).S;
            Assert.That(up.P.Z < -6, $"climbed {-up.P.Z} m back up the fall line");
            Assert.That(up.Speed > 1.5 && up.Speed < Feel.Find("hikeSpeed").V + 0.5 && !up.Crashed, $"at a walk: {up.Speed}");
            // Let go and the hill takes over again.
            var down = R(Plane(25), 12, (t, _) => new RideInput { Hike = t < 4 }).S;
            Assert.That(down.Hiking < 0.1 && down.P.Z > up.P.Z, "released, the skier goes back down");
            // At speed the same input does nothing: it only starts from nearly stopped.
            var fast = R(Plane(25), 3, (_, _) => new RideInput { Hike = true }, speed: 12).S;
            Assert.That(fast.Hiking < 0.1 && fast.P.Z > 20);
        }
    }
}
