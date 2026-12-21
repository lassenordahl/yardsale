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
        public void ASessionFrameAllocatesNothing()
        {
            var session = new SkiSession(Ground);
            session.Body = new SkierBody(session, PoseParityTests.Library(), SkiMeshes.Parse(System.IO.File.ReadAllText(Goldens.Path_("ski-meshes.json"))));
            var chase = new ChaseCam(new CameraSettings());
            session.Drop("Summit");
            var frame = 0;
            void Step()
            {
                var keys = new HeldKeys { Left = (frame / 90) % 2 == 0, Right = (frame / 90) % 2 == 1 };
                session.Frame(1 / 60.0, keys, chase.Angle, 0);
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
            Step();
            for (var i = 0; i < 2399; i++)
            {
                var b0 = GC.GetAllocatedBytesForCurrentThread();
                Step();
                var d = GC.GetAllocatedBytesForCurrentThread() - b0;
                if (d > 0) Console.WriteLine($"allocated at frame {frame} +{d} bytes, trick {session.Trick}");
                bytes += d;
            }
            tricks = session.TricksNamed - tricks;
            Console.WriteLine($"{bytes} bytes, {tricks} tricks named");
            Assert.That(bytes <= 2048 * tricks, $"{bytes} bytes over the replayed run with {tricks} tricks named");
        }
    }
}
