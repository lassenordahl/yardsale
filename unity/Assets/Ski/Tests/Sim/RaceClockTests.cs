using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.Play;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>The time trial (<see cref="RaceClock"/>, beyond the web game): first gate starts it, the finish line stops it, best per course, restart.</summary>
    public sealed class RaceClockTests
    {
        const double Dt = 1.0 / 60;

        /// <summary>A straight slalom run down +z, 14 units long (16 gates from 1.24 to 11.74, finish at 12.51).</summary>
        static RaceClock Clock(out RaceClock.Course course)
        {
            var run = new Run(1, 14, s => new RunAt { X = 0, Z = s, Dx = 0, Dz = 1, HalfWidth = .44 });
            var race = RaceCourse.Build((x, z) => -.3 * z, run);
            var clock = new RaceClock(new[] { race }, new[] { run });
            course = clock.Courses[0];
            return clock;
        }

        /// <summary>Ski straight down x = <paramref name="x"/> from z0 at <paramref name="speed"/> units a second until past z1; returns the last z.</summary>
        static double Ski(RaceClock clock, double z0, double z1, double speed, double x = 0, Func<double, double> drift = null)
        {
            var z = z0;
            for (; z <= z1; z += speed * Dt) clock.Step(Dt, x + (drift?.Invoke(z) ?? 0), z);
            return z - speed * Dt;
        }

        [Test]
        public void TheFirstGateStartsTheClockAndTheFinishLineStopsIt()
        {
            var clock = Clock(out var course);
            Assert.AreEqual("Slalom", course.Name);
            Assert.AreEqual(course.Race.Gates[0].S, course.StartS, 1e-12);
            Assert.That(course.FinishS, Is.GreaterThan(course.Race.Gates[^1].S).And.LessThan(14), "the finish line after the last gate");
            var z = Ski(clock, 0.2, course.StartS - .01, 2);
            Assert.AreEqual(RaceClock.Phase.Ready, clock.State, "not running above the first gate");
            z = Ski(clock, z + 2 * Dt, course.StartS + 1, 2);
            Assert.AreEqual(RaceClock.Phase.Running, clock.State);
            Assert.AreSame(course, clock.Active);
            Ski(clock, z + 2 * Dt, 13.5, 2);
            Assert.AreEqual(RaceClock.Phase.Finished, clock.State);
            // Interpolated at both lines, so the time is the distance over the speed to well under a frame.
            Assert.AreEqual((course.FinishS - course.StartS) / 2, clock.Elapsed, 1e-6);
            Assert.That(clock.NewBest, "the first finish is the best");
            Assert.AreEqual(clock.Elapsed, course.Best, 1e-12);
            Assert.That(clock.SinceFinish, Is.GreaterThan(0));
        }

        [Test]
        public void TheBestTimeIsKeptPerCourseForTheSession()
        {
            var clock = Clock(out var course);
            Ski(clock, 0.2, 13.5, 2);
            var first = course.Best;
            Assert.That(clock.Restart(0, 13.5, out _, out var z, out _));
            Ski(clock, z, 13.5, 1.5);
            Assert.AreEqual(RaceClock.Phase.Finished, clock.State);
            Assert.That(!clock.NewBest, "slower is not a best");
            Assert.AreEqual(first, course.Best, 1e-12);
            Assert.AreEqual(first, clock.PreviousBest, 1e-12);
            Assert.That(clock.Restart(0, 13.5, out _, out z, out _));
            Ski(clock, z, 13.5, 3);
            Assert.That(clock.NewBest, "faster is");
            Assert.AreEqual((course.FinishS - course.StartS) / 3, course.Best, 1e-6);
        }

        [Test]
        public void RestartPutsTheSkierJustAboveTheFirstGateWithTheClockReset()
        {
            var clock = Clock(out var course);
            Ski(clock, 0.2, 6, 2);
            Assert.AreEqual(RaceClock.Phase.Running, clock.State);
            Assert.That(clock.Restart(0, 6, out var x, out var z, out var heading));
            Assert.AreEqual(0, x, 1e-12);
            Assert.AreEqual(course.StartS - RaceClock.StartAbove, z, 1e-9, "just above the first gate");
            Assert.AreEqual(0, heading, 1e-12, "facing down the course");
            Assert.AreEqual(RaceClock.Phase.Ready, clock.State);
            Assert.AreEqual(0, clock.Elapsed);
            // From the restart (a jump the clock must not take for skiing) the first gate starts it again.
            var last = Ski(clock, z, course.StartS + .5, 2);
            Assert.AreEqual(RaceClock.Phase.Running, clock.State);
            Assert.AreEqual((last - course.StartS) / 2, clock.Elapsed, 1e-6);
        }

        [Test]
        public void ARunIsAbandonedOffTheCourseOrDroppedElsewhere()
        {
            var clock = Clock(out var course);
            Ski(clock, 0.2, 5, 2);
            Ski(clock, 5 + 2 * Dt, 9, 2, 0, z => (z - 5) * 1.2);
            Assert.AreEqual(RaceClock.Phase.Ready, clock.State, "skied off the piste");
            Assert.AreEqual(1, clock.Abandoned);
            Assert.That(double.IsNaN(course.Best));

            Ski(clock, 0.2, 5, 2);
            Assert.AreEqual(RaceClock.Phase.Running, clock.State);
            clock.Step(Dt, 20, 3);
            Assert.AreEqual(RaceClock.Phase.Ready, clock.State, "dropped elsewhere");
            Assert.AreEqual(2, clock.Abandoned);
        }

        [Test]
        public void ClimbingBackUpThroughTheFirstGateDoesNotStartIt()
        {
            var clock = Clock(out var course);
            for (var z = course.StartS + 1; z > 0.2; z -= 2 * Dt) clock.Step(Dt, 0, z);
            Assert.AreEqual(RaceClock.Phase.Ready, clock.State);
        }

        [Test]
        public void TimesReadAsMinutesSecondsAndHundredths()
        {
            Assert.AreEqual("0:00.00", RaceClock.Format(0));
            Assert.AreEqual("0:07.40", RaceClock.Format(7.4));
            Assert.AreEqual("1:05.43", RaceClock.Format(65.437));
            Assert.AreEqual("1:05.4", RaceClock.Format(65.437, false));
            Assert.AreEqual("12:00.00", RaceClock.Format(720));
            Assert.AreEqual("0:00.00", RaceClock.Format(double.NaN));
            var into = new char[12];
            Assert.AreEqual(7, RaceClock.Format(59.999, true, into));
            Assert.AreEqual("0:59.99", new string(into, 0, 7));
        }

        [Test]
        public void Seed178sCoursesCanBeRunAndTimedFromARestart()
        {
            var world = WorldParityTests.Build(178, out _);
            var axis = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();
            var session = new SkiSession(new SkierGround(world, axis));
            var clock = new RaceClock(world.Courses, world.Runs);
            Assert.AreEqual(2, clock.Courses.Count, "both race pistes have a course");
            foreach (var course in clock.Courses)
            {
                var start = clock.Courses.IndexOf(course);
                var c0 = course.Start;
                Assert.That(clock.Restart(c0.X, c0.Z, out var x, out var z, out var heading));
                Assert.AreSame(course, clock.Active, "the restart goes to the nearest course");
                session.Spawn(x, z, heading, 1.5);
                session.Controls.Reset();
                var frames = 0;
                for (; frames < 60 * 120 && clock.State != RaceClock.Phase.Finished; frames++)
                {
                    session.Frame(Dt, RaceLine.Keys(course, session.S), 0, 0);
                    clock.Step(Dt, session.S.P.X * Units.Metre, session.S.P.Z * Units.Metre);
                    if (session.WipedOut) session.StandUp();
                }
                Assert.AreEqual(RaceClock.Phase.Finished, clock.State, $"{course.Name}: over the finish line (abandoned {clock.Abandoned}, at {session.S.P.X * Units.Metre:0.00}, {session.S.P.Z * Units.Metre:0.00})");
                Assert.That(clock.Elapsed, Is.InRange(10.0, 120.0), $"{course.Name}: {RaceClock.Format(clock.Elapsed)}");
                Assert.That(clock.NewBest);
                Console.WriteLine($"{course.Name}: {RaceClock.Format(clock.Elapsed)} over {(course.FinishS - course.StartS) / Units.Metre:0} m");
            }
        }
    }
}
