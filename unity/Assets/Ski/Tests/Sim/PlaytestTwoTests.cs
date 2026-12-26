using System;
using System.Collections.Generic;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The owner's second playtest (2026-12-21): changes to the ride, each against the baseline, so a test fails if the departure is lost or the baseline is no longer reachable.
    /// </summary>
    public sealed class PlaytestTwoTests
    {
        const double DEG = Math.PI / 180;
        // Playtest 2's own tuning: the game now rides the baseline's pace and turns (PlaytestFiveTests); these hold what each
        // knob does.
        static RideTuning Owner => new() { Pace = 0.7, PowderGain = 1.3, PowderDragGain = 1.1, FloatGain = 0.9, PowderBlend = 4, RaceHook = true };

        static RunResult Ride(IRideTerrain terrain, double seconds, RideTuning tune, InputFn input = null, string ski = null, double speed = 0,
            double yaw = 0, UntilFn until = null, Action<Rider, RunLog> frame = null) =>
            Run(terrain, new RunOptions { Seconds = seconds, Tune = tune, Input = input, Ski = ski ?? Skis.DefaultSki, Speed = speed, Yaw = yaw, Until = until, Frame = frame });

        // --- 2. pace ---

        [TestCase(12, false)]
        [TestCase(22, false)]
        [TestCase(22, true)]
        public void TheOwnersPaceIsSeventyPercentOfTheBaselines(double deg, bool tuck)
        {
            double Speed(RideTuning t) => Ride(Plane(deg), 40, t, (_, _) => new RideInput { Tuck = tuck }).S.Speed;
            double baseline = Speed(null), owner = Speed(Owner);
            Console.WriteLine($"{deg}° {(tuck ? "tuck" : "upright")}: baseline {baseline:0.00} m/s, owner {owner:0.00} m/s");
            Assert.That(owner / baseline, Is.InRange(0.68, 0.72), $"{deg}° {(tuck ? "tuck" : "upright")}: baseline {baseline:0.00} m/s, owner {owner:0.00} m/s");
        }

        [TestCase("allMountain")]
        [TestCase("race")]
        public void AHeldCarveKeepsItsShapeAtTheOwnersPace(string ski)
        {
            double Radius(RideTuning t, double speed)
            {
                var s = Ride(Plane(8), 1.6, t, (_, _) => new RideInput { Steer = 1 }, ski, speed).S;
                return Math.Abs(s.Speed / s.YawRate);
            }
            // The race ski's hook damping (below) and the third playtest's quicker, tighter turns are their own
            // departures; here only the pace.
            var pace = NoHook();
            pace.Quick = pace.TurnRadius = 1;
            double baseline = Radius(null, 10), owner = Radius(pace, 7);
            Assert.That(owner / baseline, Is.InRange(0.88, 1.12), $"{ski}: radius {baseline:0.00} m at 10 m/s (baseline), {owner:0.00} m at 7 m/s (owner)");
        }

        [Test]
        public void TheKickerStillLandsCleanFloatingALittleLonger()
        {
            (double air, double takeoff, string quality) Jump(RideTuning t)
            {
                var r = Ride(Kicker(22), 30, t, until: (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash));
                var land = r.Log.Find(RideEvent.Land);
                return (land?.AirTime ?? 0, r.Log.Find(RideEvent.Takeoff)?.Speed ?? 0, land?.Quality ?? r.Log.Find(RideEvent.Crash)?.Reason ?? "none");
            }
            var baseline = Jump(null);
            var owner = Jump(Owner);
            Console.WriteLine($"kicker: takeoff {baseline.takeoff:0.0} → {owner.takeoff:0.0} m/s, airtime {baseline.air:0.00} → {owner.air:0.00} s, {owner.quality}");
            Assert.AreEqual("clean", owner.quality);
            Assert.That(owner.takeoff / baseline.takeoff, Is.InRange(0.62, 0.78), $"takeoff {baseline.takeoff:0.0} → {owner.takeoff:0.0} m/s");
            Assert.That(owner.air / baseline.air, Is.InRange(1.05, 1.35), $"airtime {baseline.air:0.00} → {owner.air:0.00} s");
        }

        // --- 3. the race ski's hook ---

        static double MaxOffFallLine(RideTuning t, double hold)
        {
            double most = 0;
            Ride(Plane(20), hold + 1.5, t, (time, _) => new RideInput { Steer = time < hold ? 1 : 0 }, "race", 9,
                frame: (r, _) => most = Math.Max(most, Math.Abs(r.State.Yaw)));
            return most / DEG;
        }

        static RideTuning NoHook()
        {
            var t = Owner;
            t.RaceHook = false;
            return t;
        }

        [Test]
        public void TheRaceSkiNoLongerHooksFarAcrossTheHillAtTheEndOfATurn()
        {
            double hooked = MaxOffFallLine(NoHook(), 0.9), owner = MaxOffFallLine(Owner, 0.9);
            Console.WriteLine($"race turn held 0.9 s from the fall line: furthest off it {MaxOffFallLine(null, 0.9):0}° (baseline), {hooked:0}° (paced, no damping), {owner:0}° (owner)");
            Assert.That(hooked, Is.GreaterThan(70), $"the turn comes well round: {hooked:0}°");
            Assert.That(owner, Is.LessThan(hooked - 10), $"furthest off the fall line: {hooked:0}° without the damping, {owner:0}° with it");
            Assert.That(owner, Is.GreaterThan(55), $"a held turn still closes: {owner:0}°");
            // The all-mountain ski is not touched.
            double Am(RideTuning t)
            {
                double most = 0;
                Ride(Plane(20), 2.4, t, (time, _) => new RideInput { Steer = time < 0.9 ? 1 : 0 }, "allMountain", 9, frame: (r, _) => most = Math.Max(most, Math.Abs(r.State.Yaw)));
                return most;
            }
            Assert.AreEqual(Am(NoHook()), Am(Owner), 1e-12);
        }

        [Test]
        public void TheRaceSkiStillDivesIntoTheFallLineAsQuickly()
        {
            // From a traverse 80° off the fall line, turned down into it: the damping only holds back a turn going away.
            double Into(RideTuning t)
            {
                double at = double.NaN;
                Ride(Plane(20), 3, t, (_, _) => new RideInput { Steer = 1 }, "race", 8, 80 * DEG,
                    until: (st, lg) => { if (Math.Abs(st.Yaw) < 10 * DEG) { at = lg.T; return true; } return false; });
                return at;
            }
            double hooked = Into(NoHook()), owner = Into(Owner);
            Assert.That(hooked, Is.LessThan(2.5), $"reaches the fall line: {hooked:0.000} s");
            Assert.AreEqual(hooked, owner, 1e-9, "the same initiation");
        }

        // --- 7. deep powder ---

        static readonly SnowAt Deep = new(0.6, 0);

        [Test]
        public void DeepPowderRidesDeeperAndSlower()
        {
            double sinkBaseline = 0, sinkOwner = 0;
            var baseline = Ride(Plane(25, Deep), 12, null, frame: (r, lg) => { if (lg.T > 10) sinkBaseline = Math.Max(sinkBaseline, r.State.Sink); });
            var owner = Ride(Plane(25, Deep), 12, Owner, frame: (r, lg) => { if (lg.T > 10) sinkOwner = Math.Max(sinkOwner, r.State.Sink); });
            Assert.IsFalse(owner.S.Crashed);
            Console.WriteLine($"25° deep powder: sink {sinkBaseline:0.000} → {sinkOwner:0.000} m, speed {baseline.S.Speed:0.0} → {owner.S.Speed:0.0} m/s");
            Assert.That(sinkOwner, Is.GreaterThan(sinkBaseline * 1.3), $"sink {sinkBaseline:0.000} m (baseline), {sinkOwner:0.000} m (owner)");
            Assert.That(owner.S.Speed / baseline.S.Speed, Is.InRange(0.5, 0.7), $"slower than the pace alone makes it, and still rideable: {owner.S.Speed:0.0} m/s");
            // A gentle powder field is still skied, not waded.
            var gentle = Ride(Plane(14, Deep), 20, Owner, speed: 5);
            Console.WriteLine($"14° deep powder: {gentle.S.Speed:0.0} m/s (baseline {Ride(Plane(14, Deep), 20, null, speed: 5).S.Speed:0.0})");
            Assert.That(gentle.S.Speed, Is.GreaterThan(3), "a gentle powder field still goes");
        }

        /// <summary>Straight down 20° with the snow changing in one step at z = 40: the largest change of sink in a frame,
        /// going in and coming out.</summary>
        static (double into, double outOf) Steps(RideTuning t, bool intoPowder)
        {
            var snow = new Profile(z => -Math.Tan(20 * DEG) * z, snowAt: (_, z) => (z < 40) == intoPowder ? Groomed : Deep);
            double last = double.NaN, worst = 0, lastZ = 0;
            Ride(snow, 20, t, speed: 8, until: (st, _) => st.P.Z > 62, frame: (r, _) =>
            {
                var s = r.State;
                if (!double.IsNaN(last) && s.P.Z > 30 && s.P.Z < 60) worst = Math.Max(worst, Math.Abs(s.Sink - last));
                last = s.Sink;
                lastZ = s.P.Z;
            });
            Assert.That(lastZ, Is.GreaterThan(60), $"rode across the change ({(t == null ? "baseline" : "owner")}, {(intoPowder ? "in" : "out")})");
            return intoPowder ? (worst, 0) : (0, worst);
        }

        [Test]
        public void IntoAndOutOfPowderTheSkisSinkAndRiseWithoutAJolt()
        {
            var baselineIn = Steps(null, true).into;
            var ownerIn = Steps(Owner, true).into;
            var baselineOut = Steps(null, false).outOf;
            var ownerOut = Steps(Owner, false).outOf;
            Console.WriteLine($"largest sink change in a frame: into powder {baselineIn:0.0000} m (baseline), {ownerIn:0.0000} m (owner); out of it {baselineOut:0.0000} m (baseline), {ownerOut:0.0000} m (owner)");
            Assert.That(baselineOut, Is.GreaterThan(0.08), "the baseline's skis pop out of the snow in one step");
            Assert.That(ownerOut, Is.LessThan(0.02), "blended, they rise over a few metres");
            Assert.That(ownerIn, Is.LessThan(baselineIn * 0.75), "and sink in over a few metres");
            Assert.That(ownerIn, Is.LessThan(0.02));
        }

        // --- 1. the camera ---

        [Test]
        public void TheCameraSeesWiderAndDrawsTheSkierAtEightyFivePercent()
        {
            var cam = new CameraSettings();
            var baseline = CameraSettings.Baseline();
            Assert.AreEqual(1, CameraSettings.Scale(baseline.Lens, baseline.Distance), 1e-12, "the baseline's own camera is the measure");
            Assert.AreEqual(0.85, CameraSettings.Scale(cam.Lens, cam.Distance), 1e-9, "the skier is drawn 15% smaller");
            Assert.That(cam.Lens, Is.GreaterThanOrEqualTo(45), "a wider lens");
            Assert.That(cam.Distance, Is.LessThan(baseline.Distance), "brought in, or the skier would be smaller still");
            Assert.That(cam.Tilt, Is.LessThan(baseline.Tilt), "a flatter look, further ahead");
            var chase = new ChaseCam(cam);
            var at = new V3(3, 10, 4);
            chase.Update(at, 16.7, 16 / 9.0);
            Assert.AreEqual(cam.Distance, V3.Len(new V3(chase.Eye.X - at.X, chase.Eye.Y - at.Y, chase.Eye.Z - at.Z)), 1e-9);
            // More of the hill in the picture: wider round the skier, and further down the hill ahead of them (the camera
            // sits below the skier looking up the hill, so the way the skier goes is the bottom of the picture).
            Assert.AreEqual(1 / 0.85, Math.Tan(cam.Lens * Math.PI / 360) * cam.Distance / (Math.Tan(baseline.Lens * Math.PI / 360) * baseline.Distance), 1e-9,
                "the picture spans 1/0.85 as much hill at the skier");
            foreach (var slope in new[] { 10.0, 20, 30 })
            {
                var now = ChaseCam.GroundSpan(cam.Tilt, cam.Lens, cam.High, cam.Distance, slope);
                var was = ChaseCam.GroundSpan(baseline.Tilt, baseline.Lens, baseline.High, baseline.Distance, slope);
                Console.WriteLine($"{slope}° hill in the picture: {was.ahead:0.00} ahead, {was.behind:0.00} behind (baseline); {now.ahead:0.00} ahead, {now.behind:0.00} behind (owner), units");
                Assert.That(now.ahead, Is.GreaterThan(was.ahead * 1.2), $"{slope}°: further ahead");
                // The tiles are wanted round the skier past what the picture shows of the hill.
                Assert.That(chase.StreamRadius, Is.GreaterThan(Math.Max(now.ahead, now.behind)), $"{slope}°: streamed");
            }
            var old = new ChaseCam(baseline);
            old.Update(at, 16.7, 16 / 9.0);
            Console.WriteLine($"stream radius {old.StreamRadius:0.0} → {chase.StreamRadius:0.0} units");
            Assert.That(chase.StreamRadius, Is.GreaterThan(old.StreamRadius), "a wider picture streams further round");
        }

        // --- 5. open water ---

        static SkierGround ground;
        static SkierGround Ground178()
        {
            if (ground != null) return ground;
            var world = WorldGoldenTests.Build(178, out _);
            var axis = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Shipped("winter.bin"))).AxisCopy();
            ground = new SkierGround(world, axis);
            ground.RebuildSolids();
            return ground;
        }

        [Test]
        public void ABodyGoesIntoOpenWaterButLiesOnTheIce()
        {
            var g = Ground178();
            const double M = Units.Metre;
            int open = 0, frozen = 0;
            foreach (var site in g.World.Ponds.List)
            {
                var (x, z) = site.Kind == "half" ? Ponds.Hole(site) : (site.X, site.Z);
                var water = g.WaterAt(x, z, out _);
                var patch = new RagdollPatch();
                patch.Begin(g, x, z);
                while (!patch.Sample(g, 8)) { }
                var surface = (g.SurfaceY(x, z) - patch.OY) / M;
                if (water == Ponds.Water.Open)
                {
                    open++;
                    Assert.AreEqual(surface, patch.WaterAt(0, 0), 1e-3, $"{site.Kind} lake at ({x:0.00}, {z:0.00}): the water's surface");
                    Assert.That(patch.HeightAt(0, 0), Is.LessThan(surface - 1.2), $"{site.Kind} lake: a body goes in");
                }
                else if (water == Ponds.Water.Ice)
                {
                    frozen++;
                    Assert.IsTrue(double.IsNaN(patch.WaterAt(0, 0)), $"{site.Kind} lake: ice");
                    Assert.AreEqual(surface, patch.HeightAt(0, 0), 0.02, $"{site.Kind} lake: the body lies on the ice");
                }
            }
            Assert.That(open, Is.GreaterThan(0), "seed 178 has open water");
            Assert.That(frozen, Is.GreaterThan(0), "and frozen lakes");
        }

        [Test]
        public void WaterHoldsUpMostOfABodySoItSinksSlowly()
        {
            const double mass = 10, g = 7, dt = 1 / 120.0;
            Assert.AreEqual(0, Ragdoll.InWater(-0.5, new Ski.Sim.Pose.Vec(0, -2, 0), mass, g).Length, "out of the water: nothing");
            // A part let go at the surface: it goes under and on down, slowly.
            double y = 0, v = 0, t = 0;
            while (t < 4)
            {
                var f = Ragdoll.InWater(-y, new Ski.Sim.Pose.Vec(0, v, 0), mass, g);
                v += (f.Y / mass - g) * dt;
                y += v * dt;
                t += dt;
            }
            Assert.That(-y, Is.InRange(0.5, 2.5), $"sank {-y:0.00} m in 4 s");
            Assert.That(-v, Is.InRange(0.1, 0.6), $"at {-v:0.00} m/s");
        }

        // --- 6. the fine litter ---

        static List<Debris.Item> fine;
        static List<Debris.Item> Fine()
        {
            if (fine != null) return fine;
            var g = Ground178();
            var axis = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Shipped("winter.bin"))).AxisCopy();
            return fine = World.FineLitter(g.World, g.Cover, axis, g.Powder.DepthAt);
        }

        [Test]
        public void FineLitterIsThickInTheTreesSparseInTheOpenAndBuriedInPowder()
        {
            var g = Ground178();
            var items = Fine();
            var trees = new List<(double, double)>();
            foreach (var t in g.World.Trees) trees.Add((t.X, t.Z));
            var woods = new Debris.Woods(trees);
            int inWoods = 0, inOpen = 0, deep = 0;
            var kinds = new int[Debris.Variants.Length];
            foreach (var it in items)
            {
                Assert.IsTrue(it.Fine && it.Kind >= Debris.Kind.Twig, "fine litter is twigs, sprigs and specks");
                kinds[(int)it.Kind]++;
                if (woods.At(it.X, it.Z) > .6) inWoods++;
                else if (woods.At(it.X, it.Z) < .05) inOpen++;
                if (g.Powder.DepthAt(it.X, it.Z) > .6) deep++;
            }
            // The share of the core that is wooded and open, sampled on a grid, for the density per area.
            int woodCells = 0, openCells = 0, deepCells = 0, cells = 0;
            for (var x = -23.0; x < 23; x += .25)
                for (var z = -23.0; z < 23; z += .25)
                {
                    cells++;
                    var w = woods.At(x, z);
                    if (w > .6) woodCells++;
                    else if (w < .05) openCells++;
                    if (g.Powder.DepthAt(x, z) > .6) deepCells++;
                }
            double inWoodsPer = (double)inWoods / woodCells, inOpenPer = (double)inOpen / Math.Max(1, openCells);
            Console.WriteLine($"{items.Count} pieces: {kinds[3]} twigs, {kinds[4]} sprigs, {kinds[5]} specks; {inWoodsPer:0.00} a cell in the woods, {inOpenPer:0.000} in the open; {deep} on powder deeper than 0.6 m, which is {100.0 * deepCells / cells:0}% of the core");
            Assert.That(items.Count, Is.InRange(3000, 30000), "many, within the frame budget");
            Assert.That(kinds[3] > 0 && kinds[4] > 0 && kinds[5] > 0, "of every kind");
            Assert.That(inWoodsPer, Is.GreaterThan(8 * inOpenPer), "thick under the trees, sparse in the open");
            Assert.That(inOpen, Is.GreaterThan(0), "but some out there too");
            Assert.That(deepCells, Is.GreaterThan(cells / 40), "the powder fields are still there");
            Assert.That((double)deep / deepCells, Is.LessThan(0.25 * items.Count / cells), "and the litter is buried in them");
        }

        [Test]
        public void NothingInTheFineLitterIsSolid()
        {
            var g = Ground178();
            const double M = Units.Metre;
            var hits = 0;
            var checkedCount = 0;
            foreach (var it in Fine())
            {
                // Away from any tree or built thing: there, only the litter could be hit.
                var near = false;
                foreach (var t in g.World.Trees)
                    if (Math.Abs(t.X - it.X) < .1 && Math.Abs(t.Z - it.Z) < .1) { near = true; break; }
                if (near) continue;
                var p = new V3(it.X / M, it.Y / M + 0.3, it.Z / M);
                checkedCount++;
                if (g.Collide(p, 0.22, out var hit) && hit.Kind == "tree") hits++;
            }
            Assert.That(checkedCount, Is.GreaterThan(1000));
            Assert.AreEqual(0, hits, "skiing over the litter never meets anything");
        }

        // --- 4. kickers ---

        [Test]
        public void AKickerOnAGroomedRunHasNoLeadUpOfItsOwn()
        {
            var w = Ground178().World;
            List<float> Weights(bool groomed)
            {
                var weights = new List<float>();
                Ramps.Geometry(w.Bare, w.Ramps, true, new List<float>(), new List<float>(), weights, new List<int>(), groomed);
                return weights;
            }
            List<float> baseline = Weights(false), owner = Weights(true);
            Assert.AreEqual(baseline.Count, owner.Count);
            int dropped = 0, kept = 0;
            for (var i = 0; i < baseline.Count; i += 2)
            {
                Assert.That(owner[i], Is.LessThanOrEqualTo(baseline[i] + 1e-6), "never more in-run than the baseline's");
                if (baseline[i] > .3) { if (Math.Abs(owner[i] - baseline[i]) < 1e-6) kept++; } // the deck itself
                if (baseline[i] > .2 && owner[i] < .02) dropped++;
            }
            Console.WriteLine($"{dropped} in-run vertices left to the groomed run, {kept} deck vertices unchanged");
            Assert.That(dropped, Is.GreaterThan(0), "some kicker on seed 178 is run into from a groomed run");
            Assert.That(kept, Is.GreaterThan(0));
        }
    }
}
