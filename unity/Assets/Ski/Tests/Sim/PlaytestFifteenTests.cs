using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's fifteenth playtest (2026-12-25): jumps only when they are asked for, air turns that follow the thumb, a camera
    /// that looks up the hill the skier is on.</summary>
    public sealed class PlaytestFifteenTests
    {
        const double M = Units.Metre, Dt = 1 / 60.0;
        static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>The touch reading and the rider alone (no mountain): 60 frames a second.</summary>
        sealed class Hands
        {
            public readonly ShellTouch Touch = new() { Sticks = true };
            public readonly SkiControls Controls = new();
            public readonly Rider Rider;
            public readonly List<RideEvent> Events = new();
            public double T, Most;
            readonly double slope;
            public Hands(double slope = 25, string ski = "allMountain", SnowAt? snow = null)
            {
                this.slope = slope;
                Rider = new Rider(snow is { } on ? Plane(slope, on) : Plane(slope), new Feel(), Ski.Sim.Ride.Skis.Get(ski)) { Tune = RideTuning.Owner() };
                Rider.Reset(0, 0, 0, 12);
            }
            public RiderState S => Rider.State;
            public void Go(double seconds, Action<double> each = null)
            {
                for (var to = T + seconds - 1e-9; T < to;)
                {
                    T += Dt;
                    each?.Invoke(T);
                    Touch.Airborne = !S.Grounded;
                    var k = Touch.Held(T);
                    Rider.Step(Controls.Read(k, S, false, 0, 0, Dt), Dt);
                    Rider.TakeEvents(Events);
                    if (!S.Grounded) Most = Math.Max(Most, S.P.Y + Math.Tan(slope * Math.PI / 180) * S.P.Z);
                }
            }
            public bool Jumped => Events.Any(e => e.Type == RideEvent.Pop);
            public void Down(int id) => Touch.Begin(id, id == 1 ? 90 : 300, 500, 390, T);
        }

        [Test]
        public void PullingATurnNeverJumps()
        {
            var h = new Hands();
            h.Down(1);
            h.Go(.2);
            // Yanked out to the side and up, as a hard turn is: this used to be a flick, and a flick was a jump.
            for (var n = 0; n < 8; n++) { h.Touch.Move(1, 90 - 10 * n, 500 - 14 * n, h.T); h.Go(Dt); }
            h.Go(.4);
            // Straight over to the other side, both thumbs down for a moment on the way.
            h.Down(2);
            h.Go(.1);
            h.Touch.End(1);
            h.Go(.5);
            h.Down(1);
            h.Go(.15);
            h.Touch.End(2);
            h.Go(.5);
            Assert.False(h.Jumped, "no jump");
            Assert.That(h.S.Grounded);
        }

        [Test]
        public void OneThumbLeftDownStandsUpAndTurns()
        {
            var h = new Hands();
            h.Down(1); h.Down(2);
            h.Go(.6);
            Assert.That(h.S.Charge, Is.GreaterThan(.9));
            h.Touch.End(1);
            h.Go(.6);
            Assert.False(h.Jumped);
            Assert.AreEqual(0, h.S.Charge);
            Assert.That(Math.Abs(h.S.Edge), Is.GreaterThan(.5), "and it turns");
            h.Touch.End(2);
            h.Go(.3);
            Assert.False(h.Jumped, "and letting go of a turn is no jump");
        }

        [TestCase(0, 0)]
        [TestCase(.033, 0)]
        [TestCase(.1, 0)]
        [TestCase(.2, 360)]
        public void LetGoOneAfterTheOtherTheJumpTurns(double gap, double spin)
        {
            foreach (var last in new[] { 1, 2 })
            {
                var h = new Hands();
                h.Down(1); h.Down(2);
                h.Go(.7);
                h.Touch.End(3 - last);
                if (gap > 0) h.Go(gap);
                h.Touch.End(last);
                h.Go(3, _ => { });
                var land = h.Events.FirstOrDefault(e => e.Type == RideEvent.Land);
                Console.WriteLine($"gap {gap:0.000}, {(last == 1 ? "left" : "right")} last: {h.Most:0.0} m up, {land?.AirTime:0.00} s, {land?.SpinDeg:0} degrees, {land?.Quality}");
                Assert.True(h.Jumped);
                Assert.AreEqual(spin * (last == 1 ? -1 : 1), land.SpinDeg, 35);
                Assert.That(land.Quality, Is.EqualTo("clean").Or.EqualTo("sketchy"));
                Assert.That(h.Most, Is.GreaterThan(4.5));
            }
        }

        [Test]
        public void ThePoleSwingIsNoJump()
        {
            var h = new Hands(2);
            h.Rider.Reset(0, 0, 0, 1);
            h.Down(1); h.Down(2);
            h.Go(.12);
            for (var n = 1; n < 9; n++) { h.Touch.Move(1, 90, 500 + 9 * n, h.T); h.Touch.Move(2, 300, 500 + 9 * n, h.T); h.Go(Dt); }
            h.Go(.2);
            h.Touch.End(1); h.Touch.End(2);
            h.Go(.4);
            Assert.False(h.Jumped);
            Assert.That(h.Events.Any(e => e.Type == RideEvent.Pole));
        }

        [Test]
        public void InTheAirTheSkierFollowsTheThumb()
        {
            var h = new Hands();
            h.Down(1); h.Down(2);
            h.Go(.7);
            h.Touch.End(1); h.Touch.End(2);
            h.Go(.15);
            h.Down(2);
            h.Go(.1);
            Assert.That(Math.Abs(h.S.SpinTotal), Is.LessThan(.1), "a thumb put down turns nothing");
            // A quarter of a turn's pull, to the right of the screen.
            for (var n = 1; n <= 6; n++) { h.Touch.Move(2, 300 + ShellTouch.SpinPx / 4 * n / 6, 500, h.T); h.Go(Dt); }
            h.Go(.5);
            var quarter = h.S.SpinTotal * 180 / Math.PI;
            h.Go(.2);
            var held = h.S.SpinTotal * 180 / Math.PI;
            Console.WriteLine($"pulled a quarter: {quarter:0} degrees, and held there {held:0}");
            Assert.AreEqual(90, quarter, 12);
            Assert.AreEqual(quarter, held, 6, "held still, it stays where it was turned to");
            h.Go(3);
            var land = h.Events.First(e => e.Type == RideEvent.Land);
            Assert.That(land.Quality, Is.EqualTo("clean").Or.EqualTo("sketchy"), "still held, and square again for the snow");
        }

        [Test]
        public void AnyPullIsLandedSquare()
        {
            var good = 0;
            var all = 0;
            foreach (var turns in new[] { -1.0, -.6, -.2, .15, .4, .75, 1 })
            foreach (var flips in new[] { 0, .5, 1.0 })
            foreach (var letGo in new[] { false, true })
            {
                var h = new Hands();
                h.Down(1); h.Down(2);
                h.Go(.7);
                h.Touch.End(1); h.Touch.End(2);
                h.Go(.12);
                h.Down(1);
                for (var n = 1; n <= 14; n++) { h.Touch.Move(1, 90 + turns * ShellTouch.SpinPx * n / 14, 500 + flips * ShellTouch.FlipPx * n / 14, h.T); h.Go(Dt); }
                if (letGo) h.Touch.End(1);
                h.Go(3.5);
                var land = h.Events.FirstOrDefault(e => e.Type == RideEvent.Land);
                all++;
                var ok = land != null && land.Quality is "clean" or "sketchy";
                if (ok) good++;
                else Console.WriteLine($"{turns} round, {flips} over, {(letGo ? "let go" : "held")}: {h.Events.FirstOrDefault(e => e.Type == RideEvent.Crash)?.Reason ?? land?.Quality}, {land?.SpinDeg:0} and {land?.Flips:0.0}");
            }
            Console.WriteLine($"{good} of {all} landed");
            Assert.AreEqual(all, good);
        }

        /// <summary>Held turns from every start of the trail map: how far round the hill the camera stands, how fast it swings, and how
        /// often a held side has the skis steered back and forth.</summary>
        [Test]
        public void TheCameraLooksUpTheHillAndTheControlsHold()
        {
            double worst = 0, astray = 0, fastest = 0, sum = 0, flips = 0, seconds = 0;
            var n = 0;
            {
                var session = new SkiSession(RangeWorld.Ground(true)) { SizePct = 100 };
                foreach (var v in session.Views)
                {
                    session.Drop(v.name);
                    var chase = new ChaseCam(new CameraSettings()) { Hill = session };
                    chase.Snap(session.WorldPosition());
                    double was = chase.Angle, steer = 0;
                    for (var f = 0; f < 60 * 14 && !session.WipedOut; f++)
                    {
                        var right = f / 90 % 2 == 0;
                        session.Frame(Dt, new HeldKeys { Left = !right, Right = right, Hard = f / 180 % 2 }, chase.Angle, 0);
                        chase.Update(session.WorldPosition(), 1000 / 60.0, .46);
                        fastest = Math.Max(fastest, Math.Abs(Wrap(chase.Angle - was)) / Dt);
                        was = chase.Angle;
                        var s = session.S;
                        if (f % 90 > 24 && s.Grounded && s.Steer * steer < 0 && Math.Abs(s.Steer - steer) > .02) flips++;
                        steer = s.Steer;
                        seconds += Dt;
                        session.LieOfTheLand(out var x, out var z);
                        if (Maths.Hypot(x, z) < .15) continue;
                        var off = Math.Abs(Wrap(chase.Angle - Math.Atan2(x, z))) * 180 / Math.PI;
                        sum += off; worst = Math.Max(worst, off); if (off > 45) astray++; n++;
                    }
                }
                Console.WriteLine($"the hill's camera: {sum / n:0.0} degrees off the hill, {worst:0} at worst, over 45 for {100 * astray / n:0.0}% of the time, swings {fastest * 180 / Math.PI:0} degrees a second at most, {flips / seconds * 60:0.0} steering flips a minute");
            }
            Assert.That(sum / n, Is.LessThan(12));
            // Over a crest the hill turns about at once, and the camera takes a moment to come round: a moment, no more.
            Assert.That(astray / n, Is.LessThan(.03));
            Assert.That(fastest * 180 / Math.PI, Is.LessThan(70));
        }

        // --- skis ---

        static readonly SnowAt Deep = new(0.6, 0);

        /// <summary>Linked turns in deep snow for 14 s, each as long as <paramref name="turn"/> says: distance down the last 8 s and how it went.</summary>
        static (double speed, double across, double rhythm, double hop, double sink, int plants, int rebounds, double low, double high) Link(string ski, Func<int, double> turn, SnowAt snow, double slope = 24)
        {
            // With the thumbs, as it is played: they ask for a way across the hill, so every ski is asked for the same turn.
            var hands = new Hands(slope, ski, snow);
            hands.Controls.Settle = .17;
            var (rider, events) = (hands.Rider, hands.Events);
            double next = turn(0) / 2, across = 0, speed = 0, rhythm = 0, hop = 0, sink = 0, low = 0, high = 9;
            int k = 0, n = 0, id = 1;
            hands.Down(1);
            for (var t = 0.0; t < 14; t += Dt)
            {
                if (t >= next) { hands.Touch.End(id); id = 3 - id; hands.Down(id); next += turn(++k); }
                hands.Go(Dt);
                Assert.IsFalse(rider.State.Crashed, $"{ski} fell at {t:0.0} s: {rider.State.CrashReason}");
                hop = Math.Max(hop, rider.State.Hop);
                if (t < 6) continue;
                n++; speed += rider.State.Speed; across = Math.Max(across, Math.Abs(Wrap(rider.State.Yaw))); rhythm += rider.State.Rhythm; sink += rider.State.Sink; low = Math.Max(low, rider.State.Sink); high = Math.Min(high, rider.State.Sink);
                Assert.IsTrue(rider.State.Grounded, "on the snow all the way");
            }
            return (speed / n, across * 180 / Math.PI, rhythm / n, hop, sink / n, events.Count(e => e.Type == RideEvent.Plant), events.Count(e => e.Type == RideEvent.Rebound), low, high);
        }

        [Test]
        public void PowderSkisBounceFromTurnToTurnWhenTheTurnsAreInTime()
        {
            var ragged = new[] { .45, 1.7, .6, 2.3, .4, 1.3, .9, 2 };
            foreach (var ski in Skis.Ids)
                foreach (var (name, turn) in new (string, Func<int, double>)[] { ("even .7 s", _ => .7), ("even .95 s", _ => .95), ("ragged", k => ragged[k % 8]), ("one long", _ => 9) })
                {
                    var r = Link(ski, turn, Deep);
                    Console.WriteLine($"{ski,-12}{name,-11}{r.speed:0.0} m/s, {r.across:0} degrees across, rhythm {r.rhythm:0.00}, {r.sink:0.00} m deep ({r.high:0.00} to {r.low:0.00}), {r.plants} plants, {r.rebounds} rebounds");
                }
            var even = Link("powder", _ => .95, Deep);
            var uneven = Link("powder", k => ragged[k % 8], Deep);
            var all = Link("allMountain", _ => .95, Deep);
            var race = Link("race", _ => .95, Deep);
            Assert.Greater(even.rhythm, .7);
            Assert.Less(uneven.rhythm, .35, "it takes keeping time");
            // "I don't think the snow bounce is right": it threw the skier over the snow. Down into it and up through it, and never off it.
            Assert.AreEqual(0, even.hop, "never off the snow");
            Assert.Greater(even.low, .3, "well down in the turn");
            Assert.Less(even.high, .08, "and up to the top of the snow for the next");
            Assert.Greater(race.high, .2, "a thin ski gives nothing back");
            Assert.Greater(even.speed, 1.12 * uneven.speed, "worth keeping");
            Assert.Greater(even.speed, all.speed);
            Assert.Greater(all.speed, 1.12 * race.speed, "race skis plough");
            Assert.Greater(race.speed, 4, "and are still skied");
            Assert.Greater(even.plants, 10, "a pole for every turn");
        }

        [Test]
        public void ACarveHeldCleanGoesFasterMostOfAllOnRaceSkis()
        {
            var speeds = Skis.Ids.Select(id => (id, tuned: Link(id, _ => 1.4, new SnowAt(.03, 1), 14), plain: Before(id))).ToList();
            foreach (var (id, tuned, plain) in speeds) Console.WriteLine($"{id}: {tuned.speed:0.0} m/s linked on packed snow, {tuned.across:0} degrees across, {plain:0.0} before; {tuned.plants} plants");
            double Gain(int k) => speeds[k].tuned.speed / speeds[k].plain;
            Assert.Greater(Gain(0), 1.12, "carving well makes speed");
            for (var k = 2; k < 4; k++) Assert.Greater(Math.Min(Gain(0), Gain(1)), Gain(k) + .05, "it is what race skis are for");
            Assert.Greater(speeds[1].tuned.speed, 1.35 * speeds[0].tuned.speed, "and there is nothing like the long ones");
            Assert.AreEqual(0, speeds[0].tuned.rebounds);

            double Before(string id)
            {
                var tune = RideTuning.Owner(); tune.CleanDrive = 0; tune.Bounce = 0;
                var rider = new Rider(Plane(14, new SnowAt(.03, 1)), new Feel(), Skis.Get(id)) { Tune = tune };
                rider.Reset(0, 0, 0, 9);
                double sum = 0; int n = 0, k = 0; double next = .7, side = 1;
                for (var t = 0.0; t < 14; t += Dt) { if (t >= next) { side = -side; next += 1.4; k++; } rider.Step(new RideInput { Steer = side }, Dt); if (t >= 6) { sum += rider.State.Speed; n++; } }
                return sum / n;
            }
        }

        // --- kickers ---

        [TestCase(18, 12)]
        [TestCase(26, 14)]
        [TestCase(34, 15)]
        public void AKickerSwingsYouUp(double slope, double speed)
        {
            var (old, oldUp, _) = Hit(false);
            var (air, up, high) = Hit(true);
            Console.WriteLine($"{slope} degrees at {speed} m/s: {air:0.0} s in the air, leaving {up:0} degrees up and rising {high:0.0} m (was {old:0.0} s, {oldUp:0})");
            Assert.Greater(up, 14, "it throws you at the sky");
            Assert.Greater(up, oldUp + 5);
            Assert.Greater(high, 1);
            Assert.That(air, Is.InRange(1.4, 4.2));

            (double air, double up, double high) Hit(bool swing)
            {
                double g = Math.Tan(slope * Math.PI / 180), at = 40;
                var site = new Ski.Sim.World.RampSite { Dz = 1, Grade = g, Y = -g * at * M, Size = Ski.Sim.World.Ramps.Bigger, Swing = swing };
                var rider = new Rider(new Profile(z => Ski.Sim.World.Ramps.DeckOf(site, (z - at) * M, 0, -g * z * M).Y / M), new Feel(), Skis.Get("allMountain")) { Tune = RideTuning.Owner() };
                rider.Reset(0, at - 22, 0, speed);
                double air = 0, up = double.NaN, from = 0, high = 0;
                for (var t = 0.0; t < 9; t += Dt)
                {
                    rider.Step(new RideInput(), Dt);
                    var s = rider.State;
                    Assert.IsFalse(s.Crashed, $"fell at {t:0.0} s, {s.P.Z - at:0.0} m past the lip: {s.CrashReason}");
                    if (s.Grounded && !double.IsNaN(up)) break;
                    if (s.Grounded || s.P.Z < at - 3) continue;
                    if (double.IsNaN(up)) { up = Math.Atan2(s.V.Y, s.V.Z) * 180 / Math.PI; from = s.P.Y; }
                    air += Dt; high = Math.Max(high, s.P.Y - from);
                }
                return (air, up, high);
            }
        }

        [Test]
        public void TheTilesKickersAreThereToRide()
        {
            var groves = new Ski.Sim.World.Groves();
            var site = Ski.Sim.World.Ramps.Built(new Ski.Sim.World.RampSite { X = 3, Dz = 1, Grade = .4 });
            groves.SetKickers("a", new List<Ski.Sim.World.RampSite> { site });
            groves.SetKickers("b", new List<Ski.Sim.World.RampSite>());
            CollectionAssert.AreEqual(new[] { site }, groves.Kickers);
            groves.SetKickers("a", null);
            Assert.IsEmpty(groves.Kickers);
        }

        // --- race courses down the mountain ---

        /// <summary>The game lays the courses out on several cores, a ground each: gate for gate as one after another.</summary>
        [Test]
        public void TheCoursesAreTheSameLaidOutAllAtOnce()
        {
            var country = RangeWorld.Country();
            var ground = RangeWorld.Ground(true);
            country.SetCourses(ground.Bare);
            var one = country.Courses;
            var world = ground.World;
            var had = world.Country;
            world.Country = country; // only lent, as RangeWorld.Ground does
            try { country.SetCourses(ground.Bare, () => new SkierGround(world, RangeWorld.Grid().AxisCopy(), new Groves(), ground.Powder).Bare); }
            finally { world.Country = had; }
            Assert.AreEqual(one.Count, country.Courses.Count);
            for (var k = 0; k < one.Count; k++)
            {
                Assert.AreEqual(one[k].RunId, country.Courses[k].RunId);
                CollectionAssert.AreEqual(one[k].Mesh.Pos, country.Courses[k].Mesh.Pos, $"course {k}");
            }
        }

        [Test]
        public void TheGroomedTrailsHaveCoursesOnThem()
        {
            var country = RangeWorld.Country();
            RangeWorld.Coursed(RangeWorld.Ground(true));
            var kinds = new Dictionary<string, int>();
            foreach (var run in country.RaceRuns)
            {
                kinds[run.Race.Kind] = kinds.GetValueOrDefault(run.Race.Kind) + 1;
                Console.WriteLine($"{run.Race.Kind}: {run.Race.Gates} gates {run.Race.Spacing / M:0} m apart over {run.Length / M:0} m, lane {2 * run.At(1).HalfWidth / M:0} m");
            }
            var trails = country.Trails.List.FindAll(t => !t.Road && !t.Catwalk);
            Console.WriteLine($"{country.Courses.Count} courses on {trails.Count} trails");
            Assert.That(country.Courses.Count, Is.InRange(12, 30), "a good many");
            Assert.GreaterOrEqual(trails.FindAll(t => t.Race == null).Count, 3, "and some trails left as they are");
            foreach (var kind in new[] { "slalom", "gs", "downhill" }) Assert.GreaterOrEqual(kinds.GetValueOrDefault(kind), 2, kind);
            var beside = 0;
            foreach (var run in country.RaceRuns)
                for (var s = .5; s < run.Length; s += 1)
                {
                    var at = run.At(s);
                    var (t, q) = Nearest(trails, at.X, at.Z);
                    Assert.LessOrEqual(Math.Abs(q) + at.HalfWidth, t.Half + 1.5 * M, $"{t.Name}: the course stays on the trail");
                    if (run.Race.Kind != "downhill" && t.Half - Math.Abs(q) + t.Half - at.HalfWidth > 0 && t.Half + Math.Abs(q) - at.HalfWidth > 7 * M) beside++;
                    Assert.IsTrue(double.IsFinite(at.Y));
                }
            Assert.Greater(beside, 100, "a way past, beside a slalom or a giant slalom");

            static (Ski.Sim.World.Trail, double) Nearest(List<Ski.Sim.World.Trail> trails, double x, double z)
            {
                Ski.Sim.World.Trail best = null; double least = 1e9, off = 0;
                foreach (var t in trails)
                    foreach (var p in t.Line)
                    {
                        double dx = x - p.X, dz = z - p.Z, d = dx * dx + dz * dz;
                        if (d < least) { least = d; best = t; off = dx * p.Dz - dz * p.Dx; }
                    }
                return (best, off);
            }
        }

        [Test]
        public void EveryCourseDownTheMountainCanBeRaced()
        {
            var country = RangeWorld.Country();
            var ground = RangeWorld.Ground(true);
            RangeWorld.Coursed(ground);
            var clock = new RaceClock(country.Courses, country.RaceRuns);
            Assert.AreEqual(country.Courses.Count, clock.Courses.Count);
            var had = ground.World.Country;
            ground.World.Country = country; // the run ends in the valley, as in the game
            var done = 0;
            var falls = new List<string>();
            var flown = 0;
            var axis = RangeWorld.Grid().AxisCopy();
            Assert.IsTrue(clock.Courses.Count > 0);
            // Each on a ground and a clock of its own, a few at a time: one after another they were the longest wait in the gate.
            System.Threading.Tasks.Parallel.ForEach(clock.Courses, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 },
                () => (new SkierGround(ground.World, axis, new Groves(), ground.Powder) { Built = ground.Built }, new RaceClock(country.Courses, country.RaceRuns)), (course, loop, mine) =>
            {
                var (snow, clock) = mine;
                var session = new SkiSession(snow) { SizePct = 100 };
                Assert.IsTrue(clock.Restart(course.Start.X, course.Start.Z, out var x, out var z, out var heading));
                Assert.AreEqual(course.Name, clock.Active.Name);
                course = clock.Active;
                session.Spawn(x, z, heading, 4);
                var chase = new ChaseCam(new CameraSettings()) { Hill = session };
                chase.Snap(session.WorldPosition());
                for (var t = 0.0; t < 120 && clock.State != RaceClock.Phase.Finished; t += 1 / 60.0)
                {
                    if (session.WipedOut) { lock (falls) falls.Add($"{course.Name} at {t:0} s: {session.S.CrashReason}"); break; }
                    session.Frame(1 / 60.0, RaceLine.Keys(course, session.S, tuckBelow: 9, gates: true), chase.Angle, chase.Cam.Orbit);
                    if (course.Name == "Slalom" && !session.S.Grounded) System.Threading.Interlocked.Increment(ref flown);
                    chase.Update(session.WorldPosition(), 1000 / 60.0, .46);
                    clock.Step(1 / 60.0, session.S.P.X * M, session.S.P.Z * M);
                }
                if (clock.State == RaceClock.Phase.Finished) System.Threading.Interlocked.Increment(ref done);
                Console.WriteLine($"{course.Name}: {clock.State}, {clock.Elapsed:0.0} s, {session.S.Speed:0.0} m/s at the end");
                clock.Restart(0, 0, out _, out _, out _);
                return mine;
            }, _ => { });
            ground.World.Country = had;
            // "It kept jumping off. I should stay pretty locked to the ground no?": a roll threw slalom turns up for three seconds.
            Assert.That(flown / 60.0, Is.LessThan(1), "seconds in the air, over all the slaloms");
            // The hand on the keys is no racer: a steep one may throw it, now and then.
            Assert.GreaterOrEqual(done, .8 * clock.Courses.Count, string.Join("; ", falls));
        }

        // --- the signs at the bottom of the screen ---

        [Test]
        public void ATapOnASignGoesWhereItPoints()
        {
            var ground = RangeWorld.Ground(true);
            var country = RangeWorld.Country();
            RangeWorld.Coursed(ground);
            var signs = new ShellGuides();
            signs.AddCountry(country);
            var session = new SkiSession(ground);
            var kinds = new Dictionary<int, int>();
            var bad = new List<string>();
            var tried = 0;
            foreach (var place in signs.Places)
            {
                if ((kinds[place.Kind] = kinds.GetValueOrDefault(place.Kind) + 1) > 3) continue;
                tried++;
                session.GoTo(place.GoX, place.GoZ, place.Heading);
                var at = session.WorldPosition();
                Assert.Less(Maths.Hypot(at.X - place.X, at.Z - place.Z), 90 * M, signs.KindName(place.Kind));
                for (var t = 0.0; t < 1.5; t += 1 / 60.0) session.Frame(1 / 60.0, new HeldKeys(), 0, 0);
                if (session.WipedOut) bad.Add($"{signs.KindName(place.Kind)}: {session.S.CrashReason}");
            }
            Console.WriteLine($"{tried} signs of {kinds.Count} kinds; fell at once at {string.Join("; ", bad)}");
            Assert.Greater(kinds.Count, 15);
            Assert.LessOrEqual(bad.Count, tried / 20, string.Join("; ", bad));
        }

        /// <summary>"near the end, it frequently started lagging": the signposts' features come from another thread, are the same ones, and what is asked of the game's thread is next to nothing.</summary>
        [Test]
        public void TheSignpostsNeverHoldTheGameUp()
        {
            var ground = RangeWorld.Ground(true);
            var plain = new Wild(new Winter(178, ridges: true));
            double worst = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var scout = ground.Scout(42);
            worst = watch.Elapsed.TotalMilliseconds;
            for (var k = 0; k <= 6; k++)
            {
                double x = -36 - 3 * k, z = -18 - k;
                watch.Restart();
                scout.Update(x, z);
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
                while (scout.Busy)
                {
                    scout.Wait();
                    watch.Restart();
                    scout.Update(x, z);
                    worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
                }
                var found = new HashSet<(int, int)>();
                foreach (var f in scout.Near) found.Add((f.I, f.J));
                foreach (var f in plain.Near(x, z, 42)) Assert.That(found.Contains((f.I, f.J)), $"a {f.Kind} at {f.X:0.0}, {f.Z:0.0}");
                // The skier's own field has them too, so nothing is left to work out under the skis.
                foreach (var f in scout.Near) Assert.That(ground.Wild.Cell(f.I, f.J), Is.SameAs(f));
            }
            Console.WriteLine($"  at worst {worst:0.00} ms of the game's thread, {scout.Near.Count} features");
            Assert.That(worst, Is.LessThan(20), "ms on the game's thread, with room for a busy computer: it was 180, and 1500 after a drop");
        }
    }
}
