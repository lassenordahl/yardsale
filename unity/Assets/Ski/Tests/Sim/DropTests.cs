using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// Beyond the web game: every drop and race course rides its first seconds without running into a crag (the giant
    /// slalom drop once went into a cliff band about 3 s in), and the crags keep off the courses and the drops' fans.
    /// </summary>
    public sealed class DropTests
    {
        const double M = Units.Metre;
        /// <summary>How long each drop is ridden (seconds).</summary>
        const double Seconds = 6;

        internal static float[] Axis() => CoreGrid.FromBytes(File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();

        /// <summary>The world with its crags and the solids the game builds from them (crags, railings, netting, lift lines).</summary>
        internal static (WorldResult w, SkierGround ground) Dressed(double seed)
        {
            var w = WorldParityTests.Build(seed, out _);
            var axis = Axis();
            var winter = new Winter(seed);
            if (w.Crags == null) World.PlaceCrags(w, (x, z) => SkierGround.CoverAt(axis, w.Mesh.Snow, winter, x, z));
            var columns = new List<Crags.Column>();
            Crags.Build(w.Crags, w.Surface, new Crags.Mesh(), columns);
            var solids = new List<(Painted, bool)> { (w.LiftPaint.Solid.Mesh, false), (w.LiftPaint.Fence.Mesh, true), (w.Edging.Mesh, false) };
            var grid = SolidGrid.Build(solids, w.Surface, .4 * M, 1.7 * M, columns);
            return (w, new SkierGround(w, axis) { Built = grid });
        }

        /// <summary>
        /// The hands on the keys: 0 none (straight on), 1 the captures' linked turns (90 frames a side, steered toward the
        /// screen's sides), 2 and 3 turns either side of the drop's heading, gentle and wide.
        /// </summary>
        static HeldKeys Keys(int script, int frame, double h0, RiderState s)
        {
            if (script == 0) return default;
            if (script == 1) { var left = frame / 90 % 2 == 0; return new HeldKeys { Left = left, Right = !left }; }
            var amp = script == 2 ? .5 : .9;
            var want = h0 + amp * Math.Sin(frame / 60.0 * Math.PI / 1.2);
            var gap = Math.Atan2(Math.Sin(want - s.Yaw), Math.Cos(want - s.Yaw));
            return new HeldKeys { Right = gap > .06, Left = gap < -.06 };
        }

        [TestCase(178)]
        [TestCase(42)]
        public void EveryDropRidesItsFirstSecondsWithoutHittingACrag(double seed)
        {
            var (w, ground) = Dressed(seed);
            var session = new SkiSession(ground) { SizePct = 25 };
            var errors = new List<string>();
            var other = new List<string>();
            foreach (var v in session.Views)
                for (var script = 0; script < 4; script++)
                {
                    session.Drop(v.name);
                    var h0 = session.S.Yaw;
                    for (var f = 0; f < 60 * Seconds; f++)
                    {
                        var wp = session.WorldPosition();
                        session.Frame(1 / 60.0, Keys(script, f, h0, session.S), Math.Atan2(wp.X, wp.Z), 0);
                        if (!session.WipedOut) continue;
                        var at = session.WorldPosition();
                        var line = $"seed {seed}: {v.name} (script {script}) at {f / 60.0:0.00} s, ({at.X:0.00}, {at.Z:0.00}): {session.Crash?.Reason}";
                        if (Crags.Covers(w.Crags, at.X, at.Z, .2)) errors.Add(line + " on a crag");
                        else other.Add(line);
                        break;
                    }
                }
            Console.WriteLine($"{session.Views.Count} drops; other falls (the web's ground, trees, water):\n  " + string.Join("\n  ", other));
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [TestCase(178)]
        [TestCase(42)]
        public void EveryRaceCourseRunsToItsFinishWithoutHittingRock(double seed)
        {
            var (w, ground) = Dressed(seed);
            var session = new SkiSession(ground) { SizePct = 25 };
            var race = new RaceClock(w.Courses, w.Runs);
            Assert.That(race.Courses.Count, Is.GreaterThan(0));
            foreach (var course in race.Courses)
            {
                race.Restart(course.Start.X, course.Start.Z, out var x, out var z, out var heading);
                session.Spawn(x, z, heading, 1.5);
                session.Controls.Reset();
                var finished = false;
                for (var f = 0; f < 60 * 90 && !finished; f++)
                {
                    var wp = session.WorldPosition();
                    session.Frame(1 / 60.0, RaceLine.Keys(course, session.S), Math.Atan2(wp.X, wp.Z), 0);
                    var at = session.WorldPosition();
                    race.Step(1 / 60.0, at.X, at.Z);
                    if (session.WipedOut)
                    {
                        // The race line's bot is no racer: it may clip the piste netting on a tight slalom. Never rock.
                        var line = $"seed {seed}: {course.Name} down at {f / 60.0:0.00} s, ({at.X:0.00}, {at.Z:0.00}): {session.Crash?.Reason}";
                        Assert.That(session.Crash?.Reason != "rock" && !Crags.Covers(w.Crags, at.X, at.Z, .2), line);
                        Console.WriteLine(line);
                        session.StandUp();
                    }
                    finished = race.State == RaceClock.Phase.Finished;
                }
                Assert.That(finished, $"seed {seed}: {course.Name} reached its finish");
            }
        }

        /// <summary>RETRY at the bottom: the lift that was about to leave must not take the skier off the new run.</summary>
        [Test]
        public void ARunStartedAtTheBottomIsNotCarriedOffByTheLift()
        {
            var (_, ground) = Dressed(178);
            var session = new SkiSession(ground) { SizePct = 25 };
            session.Drop("Course");
            var up = session.WorldPosition();
            var far = (session.BaseRadius + .5) / JsMath.Hypot(up.X, up.Z);
            session.Spawn(up.X * far, up.Z * far, null, 0);
            session.Frame(1 / 60.0, default, 0, 0);
            Assert.That(session.Finished, "past the bottom");
            session.Spawn(up.X, up.Z, null, 1.5);
            Assert.That(session.Finished, Is.False);
            var dropped = false;
            session.OnDropped += () => dropped = true;
            for (var f = 0; f < 60 * 5 && !session.Finished; f++) session.Frame(1 / 60.0, default, 0, 0);
            Assert.That(dropped, Is.False, "no lift while skiing");
        }

        [TestCase(178)]
        [TestCase(42)]
        public void CragsKeepOffTheCoursesAndTheDropFans(double seed)
        {
            var (w, _) = Dressed(seed);
            var starts = KeepClear.Starts(w, KeepClear.WebViews(seed));
            foreach (var c in w.Crags)
                foreach (var p in c.Pieces)
                    for (var k = 0; k < 16; k++)
                    {
                        double a = k * Math.PI / 8, u = 1.15 * p.A * Math.Cos(a), v = 1.15 * p.B * Math.Sin(a);
                        double x = p.X + u * p.Ux + v * p.Uz, z = p.Z + u * p.Uz - v * p.Ux;
                        Assert.That(KeepClear.OnCourse(w, x, z), Is.False, $"seed {seed}: crag at ({c.X:0.00}, {c.Z:0.00}) on a race course");
                        Assert.That(KeepClear.InDrop(starts, x, z), Is.False, $"seed {seed}: crag at ({c.X:0.00}, {c.Z:0.00}) in a drop's first seconds");
                    }
        }
    }
}
