using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Pose;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>Speed out of good carving, snow that is not quite even, tricks by swiping, pulling and holding, and the downhill skis.</summary>
    public sealed class RideFeelTests
    {
        const double Dt = 1 / 60.0;
        static readonly SnowAt Groomed = new(.03, 1), Deep = new(.6, 0);

        static double Linked(string ski, SnowAt snow, Action<RideTuning> change = null, double turn = 1.4, double slope = 14)
        {
            var tune = RideTuning.Owner();
            change?.Invoke(tune);
            var rider = new Rider(Plane(slope, snow), new Feel(), Skis.Get(ski)) { Tune = tune };
            rider.Reset(0, 0, 0, 9);
            double sum = 0;
            var n = 0;
            for (var t = 0.0; t < 14; t += Dt)
            {
                rider.Step(new RideInput { Steer = (int)((t + turn / 2) / turn) % 2 == 0 ? 1 : -1 }, Dt);
                if (t > 6) { sum += rider.State.Speed; n++; }
            }
            Assert.IsFalse(rider.State.Crashed, rider.State.CrashReason);
            return sum / n;
        }

        [Test]
        public void TheSnowIsNeverQuiteTheSameAndNeverMuchDifferent()
        {
            List<(double r, double x)> Hold(double grain)
            {
                var tune = RideTuning.Owner();
                tune.Grain = grain;
                var rider = new Rider(Plane(12, Groomed), new Feel(), Skis.AllMountain) { Tune = tune };
                rider.Reset(0, 0, 0, 10);
                var turned = new List<(double, double)>();
                for (var t = 0.0; t < 3; t += Dt) { rider.Step(new RideInput { Steer = .5 }, Dt); if (t > .8 && t < 1.8) turned.Add((rider.State.YawRate, rider.State.P.X)); }
                return turned;
            }
            var even = Hold(0);
            var real = Hold(RideTuning.Owner().Grain);
            var off = real.Zip(even, (a, b) => Math.Abs(a.r - b.r) / Math.Abs(b.r)).ToList();
            Console.WriteLine($"the turn differs by {100 * off.Average():0.0}% on average and {100 * off.Max():0.0}% at most; {real[^1].x - even[^1].x:0.00} m apart at the end");
            Assert.That(off.Max(), Is.InRange(.01, .15), "there to be felt, and only just");
            Assert.AreEqual(real, Hold(RideTuning.Owner().Grain), "the same place is always the same");
        }

        [Test]
        public void TheDownhillSkisFlyOnGroomedSnowAndPloughLikeTheRaceSkis()
        {
            double race = Linked("race", Groomed), down = Linked("downhill", Groomed), raceDeep = Linked("race", Deep, slope: 24), downDeep = Linked("downhill", Deep, slope: 24);
            Console.WriteLine($"groomed: race {race:0.0} m/s, downhill {down:0.0}; deep: race {raceDeep:0.0}, downhill {downDeep:0.0}");
            Assert.Greater(down, 1.3 * race);
            Assert.AreEqual(raceDeep, downDeep, .15 * raceDeep, "as heavy as they are in powder");
        }

        /// <summary>The powder turn is a real skier's, measured from film (<see cref="PowderTurn"/>): folded between turns, long in the middle of one.</summary>
        [TestCase("powder", .95)]
        [TestCase("allMountain", .95)]
        [TestCase("powder", 1.3)]
        public void APowderTurnFoldsThenPushesOutLong(string ski, double turn)
        {
            var rider = new Rider(Plane(24, Deep), new Feel(), Skis.Get(ski)) { Tune = RideTuning.Owner() };
            rider.Reset(0, 0, 0, 9);
            var body = new Animator(PoseLibrary.Parse(System.IO.File.ReadAllText(Goldens.Path_("pose-library.json")))) { Racing = true };
            var j = body.J;
            double mid = 0, change = 9, steepest = 0, level = 0;
            var last = new Vec[Skeleton.JointCount];
            var jump = 0.0;
            var where = "";
            for (var n = 0; n * Dt < 12; n++)
            {
                double t = n * Dt, u = t / turn % 1, side = (int)(t / turn) % 2 == 0 ? 1 : -1;
                rider.Step(new RideInput { Steer = side }, Dt);
                var s = rider.State;
                body.Update(s, ski, Dt, (_, _) => 0, new Vec(0, 1, 0));
                double leg = 0;
                for (var k = 0; k < 2; k++) leg = Math.Max(leg, j[Skeleton.LHip + k].DistanceTo(j[Skeleton.LAnkle + k]) / (Skeleton.Thigh + Skeleton.Shin));
                var feet = (j[Skeleton.LAnkle] + j[Skeleton.RAnkle]) * .5;
                var legs = j[Skeleton.Pelvis] - feet;
                var lean = Math.Atan2(legs.X, legs.Y) * 180 / Math.PI;
                if (t > 8)
                {
                    for (var k = 0; k < last.Length; k++) if (last[k].DistanceTo(j[k]) > jump) (jump, where) = (last[k].DistanceTo(j[k]), $"{Skeleton.Joints[k]} at {u:0.00}");
                    if (u is > .45 and < .6) { mid = Math.Max(mid, leg); steepest = Math.Max(steepest, Math.Abs(lean)); level = Math.Abs(j[Skeleton.LWrist].Y - j[Skeleton.RWrist].Y); }
                    if (u is < .15 or > .85) change = Math.Min(change, leg);
                }
                for (var k = 0; k < last.Length; k++) last[k] = j[k];
                if (t >= 8 * turn && t < 9 * turn + Dt && n % 6 == 0)
                    Console.WriteLine($"J {u:0.00} sink {s.Sink:0.00} leg {leg:0.00} lean {lean:0} " + string.Join(" ", j.Select(p => $"{p.X:0.000},{p.Y:0.000},{p.Z:0.000}")));
            }
            Console.WriteLine($"{ski} {turn}: leg {change:0.00} between turns and {mid:0.00} in the middle, {steepest:0} degrees over, hands {level:0.00} m apart in height, {jump:0.000} m a frame at most ({where})");
            Assert.Less(change, .68, "knees up between turns");
            Assert.Greater(mid, .85, "and long in the middle of one");
            Assert.That(steepest, Is.InRange(18, 50));
            Assert.Greater(level, .2, "one hand by the snow, the other out high");
            Assert.Less(jump, .13, "nothing snaps");
        }

        // --- in the air ---

        sealed class Flight
        {
            public readonly ShellTouch Touch = new() { Sticks = true };
            readonly SkiControls controls = new();
            public readonly Rider Rider = new(Plane(25), new Feel(), Skis.AllMountain) { Tune = RideTuning.Owner() };
            public readonly List<RideEvent> Events = new();
            public double T, Fastest;

            public Flight()
            {
                Rider.Reset(0, 0, 0, 12);
                Touch.Begin(1, 90, 500, 390, T); Touch.Begin(2, 300, 500, 390, T);
                Go(.8);
                Touch.End(1); Touch.End(2);
                Go(.15);
            }

            public void Go(double seconds)
            {
                for (var to = T + seconds - 1e-9; T < to;)
                {
                    T += Dt;
                    Touch.Airborne = !Rider.State.Grounded;
                    Rider.Step(controls.Read(Touch.Held(T), Rider.State, false, 0, 0, Dt), Dt);
                    Rider.TakeEvents(Events);
                    if (!Rider.State.Grounded) Fastest = Math.Max(Fastest, Math.Max(Math.Abs(Rider.State.SpinRate), Math.Abs(Rider.State.PitchRate)));
                }
            }

            public void Drag(double dx, double dy, int frames)
            {
                Touch.Begin(3, 200, 400, 390, T);
                for (var n = 1; n <= frames; n++) { Touch.Move(3, 200 + dx * n / frames, 400 + dy * n / frames, T); Go(Dt); }
            }

            public RideEvent Land() { Go(3); return Events.First(e => e.Type == RideEvent.Land); }
        }

        [TestCase(6, 3)]
        [TestCase(10, -8)]
        public void ATapInTheAirIsNoTrick(double dx, double dy)
        {
            var f = new Flight();
            f.Drag(dx, dy, 3);
            f.Touch.End(3);
            var land = f.Land();
            Assert.Less(Math.Abs(land.SpinDeg), 15);
            Assert.Less(Math.Abs(land.Flips), .15);
        }

        [TestCase(60)]
        [TestCase(110)]
        [TestCase(-60)]
        [TestCase(-170)]
        public void OneSwipeIsOneSpin(double dx)
        {
            var f = new Flight();
            f.Drag(dx, 5, 5);
            f.Touch.End(3);
            var land = f.Land();
            Console.WriteLine($"swiped {dx} points: {land.SpinDeg:0} degrees in {land.AirTime:0.0} s, {land.Quality}, {f.Fastest:0.0} rad/s at most");
            Assert.AreEqual(360, Math.Abs(land.SpinDeg), 25);
            Assert.That(land.Quality, Is.EqualTo("clean").Or.EqualTo("sketchy"));
            Assert.Less(f.Fastest, 6.2, "under a turn a second");
        }

        [TestCase(80)]
        [TestCase(-80)]
        public void OneSwipeUpOrDownIsOneFlip(double dy)
        {
            var f = new Flight();
            f.Drag(4, dy, 5);
            f.Touch.End(3);
            var land = f.Land();
            Console.WriteLine($"swiped {dy} points: {land.Flips:0.00} over in {land.AirTime:0.0} s, {land.Quality}");
            Assert.AreEqual(1, Math.Abs(land.Flips), .2);
            Assert.Less(Math.Abs(land.SpinDeg), 25, "and no spin with it");
        }
    }
}
