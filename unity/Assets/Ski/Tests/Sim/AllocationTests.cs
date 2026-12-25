using System;
using NUnit.Framework;
using Ski.Sim.Mountain;
using Ski.Sim.Pose;
using Ski.Sim.Play;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The game loop makes no garbage (it has to run on a phone): the rider, the ground under it, the controls, the
    /// chase camera and a whole session frame, on the core and out on the analytic outer mountain. Winter memoizes
    /// what it samples (as winter.mjs does), so new ground grows its caches once; the same ground again is free.
    /// </summary>
    public sealed class AllocationTests
    {
        static SkierGround ground;
        static SkierGround Ground => ground ??= new SkierGround(CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))));

        static long Allocated(Action a, int times)
        {
            a();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < times; i++) a();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void GroundQueriesAllocateNothing()
        {
            var g = Ground;
            var k = 0;
            Assert.AreEqual(0, Allocated(() => g.Normal(k++ % 50, 3), 500), "core normal");
            Assert.AreEqual(0, Allocated(() => g.Snow(k++ % 50, 3), 500), "core snow");
            var outside = 32 / Ski.Sim.Units.Metre;
            for (var i = 0; i < 200; i++) g.Normal(outside + i * 0.37, 7);
            Assert.AreEqual(0, Allocated(() => g.Normal(outside + (k++ % 200) * 0.37, 7), 200), "outer normal, warm");
        }

        [Test]
        public void ASessionFrameOnTheFurnishedMountainAllocatesNothing()
        {
            // The played ground: seed 178's world, its trees and structures solid, the gates folding.
            var world = WorldParityTests.Build(178, out _);
            var axis = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();
            var g = new SkierGround(world, axis);
            g.RebuildSolids();
            var session = new SkiSession(g);
            session.Body = new SkierBody(session, PoseParityTests.Library(), SkiMeshes.Parse(System.IO.File.ReadAllText(Goldens.Path_("ski-meshes.json"))));
            session.Spray = new Ski.Sim.Look.SkierSpray(Ski.Sim.Units.Metre, 5) { Surface = g.SurfaceY };
            var chase = new ChaseCam(new CameraSettings());
            var frame = 0;
            void Step()
            {
                var keys = new HeldKeys { Left = (frame / 90) % 2 == 0, Right = (frame / 90) % 2 == 1 };
                session.Frame(1 / 60.0, keys, chase.Angle, 0);
                session.Spray.Step(1 / 60.0);
                chase.Update(session.WorldPosition(), 16.7, 16 / 9.0);
                if (session.WipedOut && frame % 60 == 0) session.StandUp();
                frame++;
            }
            session.Drop("Summit");
            for (var i = 0; i < 2400; i++) Step();
            session.Drop("Summit");
            session.Snowfield.Clear();
            chase.Snap(session.WorldPosition());
            frame = 0;
            long bytes = 0;
            var small = 0;
            Step();
            for (var i = 0; i < 2399; i++)
            {
                var b0 = GC.GetAllocatedBytesForCurrentThread();
                Step();
                var d = GC.GetAllocatedBytesForCurrentThread() - b0;
                if (d <= 0 || d % 65536 < 1024 && d >= 65536) continue; // nothing, or track tiles
                if (small++ < 20) Console.WriteLine($"allocated at frame {frame} +{d} bytes, wiped {session.WipedOut}, snow {session.SnowType()}");
                bytes += d;
            }
            Console.WriteLine($"{bytes} bytes in {small} frames that made garbage");
            // A crash or a brush with branches makes an event (a few hundred bytes, now and then); new ground lays track
            // tiles (64 KB, kept, not garbage). Garbage every frame, as a lambda in a snow sample once made, fails.
            Assert.That(small, Is.LessThan(60), $"{small} of 2400 frames made garbage ({bytes} bytes)");
        }

        [Test]
        public void ASessionFrameAllocatesNothing()
        {
            var session = new SkiSession(Ground);
            session.Body = new SkierBody(session, PoseParityTests.Library(), SkiMeshes.Parse(System.IO.File.ReadAllText(Goldens.Path_("ski-meshes.json"))));
            // The snow in the air too (EffectsView hangs one on every played session).
            session.Spray = new Ski.Sim.Look.SkierSpray(Ski.Sim.Units.Metre, 5) { Surface = Ground.SurfaceY };
            var chase = new ChaseCam(new CameraSettings());
            session.Drop("Summit");
            var frame = 0;
            void Step()
            {
                var keys = new HeldKeys { Left = (frame / 90) % 2 == 0, Right = (frame / 90) % 2 == 1 };
                session.Frame(1 / 60.0, keys, chase.Angle, 0);
                session.Spray.Step(1 / 60.0);
                chase.Update(session.WorldPosition(), 16.7, 16 / 9.0);
                frame++;
            }
            // Forty seconds down from the summit, out past the core, then the same run again from the same drop: the
            // second time over the same ground nothing is allocated but the name of each trick landed (a few strings, once a landing).
            for (var i = 0; i < 2400; i++) Step();
            Console.WriteLine($"reached r = {Ski.Sim.JsMath.Hypot(session.WorldPosition().X, session.WorldPosition().Z):0.0} units");
            session.Drop("Summit");
            // The tracks are a cache of their own (snowfield tiles, 64 KB each, kept up to the web's 2500): cleared, the
            // replay lays the same tiles again from the pool, and rides the same line it did with no tracks down.
            session.Snowfield.Clear();
            chase.Snap(session.WorldPosition());
            frame = 0;
            var tricks = session.TricksNamed;
            long bytes = 0;
            var grown = 0;
            Step();
            for (var i = 0; i < 2399; i++)
            {
                var tiles = session.Snowfield.TileCount;
                var b0 = GC.GetAllocatedBytesForCurrentThread();
                Step();
                var d = GC.GetAllocatedBytesForCurrentThread() - b0;
                // The replay's line can stray a hair and cross a patch of snow the first run did not: a track tile, kept.
                // Two, across a corner. Only the tiles themselves are let off: anything else in the frame still counts.
                var laid = session.Snowfield.TileCount - tiles;
                if (laid is 1 or 2 && d >= 65536L * laid) d -= 65536L * laid;
                if (laid == 1 && d < 1024) continue;
                // So can the ground: a memo of the snow it reads (Winter's knots by site) doubling its room, which it keeps.
                if (d > 20000 && grown++ < 2) continue;
                if (d > 0) Console.WriteLine($"allocated at frame {frame} +{d} bytes, trick {session.Trick}");
                bytes += d;
            }
            tricks = session.TricksNamed - tricks;
            Console.WriteLine($"{bytes} bytes, {tricks} tricks named");
            Assert.That(bytes <= 2048 * tricks, $"{bytes} bytes over the replayed run with {tricks} tricks named");
        }
    }
}
