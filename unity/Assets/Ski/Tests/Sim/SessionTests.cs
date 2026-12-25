using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;

namespace Ski.Tests.Sim
{
    /// <summary>The first playable, headless: a run down seed 178 from the summit with the keyboard rules.</summary>
    public sealed class SessionTests
    {
        static SkierGround ground;
        static SkierGround Ground => ground ??= new SkierGround(CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))));

        [Test]
        public void TheCoreSamplerReadsTheGridAtItsVertices()
        {
            var grid = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")));
            var core = new CoreSurface(grid);
            for (var k = 0; k < 50; k++)
            {
                int i = 7 + k * 9, j = 500 - k * 8;
                Assert.AreEqual(grid.Height(j * CoreGrid.N + i), core.At(grid.Axis(i), grid.Axis(j)), 1e-6, $"corner {i},{j}");
                var m = CoreGrid.Centre(i, j);
                Assert.AreEqual(grid.Height(m), core.At((grid.Axis(i) + grid.Axis(i + 1)) / 2, (grid.Axis(j) + grid.Axis(j + 1)) / 2), 1e-5, $"centre {i},{j}");
            }
        }

        [Test]
        public void TheSummitDropRidesDownhillAndFinishesAtTheBase()
        {
            var session = new SkiSession(Ground) { SizePct = 25 };
            session.Drop("Summit");
            var start = session.WorldPosition();
            // Linked turns across the fall line: ←, then →, a second and a half each, with the camera behind.
            var finished = false;
            for (var frame = 0; frame < 60 * 120 && !finished; frame++)
            {
                var t = frame / 60.0;
                var left = Math.Floor(t / 1.5) % 2 == 0;
                var keys = new HeldKeys { Left = left, Right = !left };
                var wp = session.WorldPosition();
                session.Frame(1 / 60.0, keys, Math.Atan2(wp.X, wp.Z), 0);
                if (session.WipedOut) session.StandUp();
                finished = session.Finished;
            }
            var end = session.WorldPosition();
            Console.WriteLine($"from {start} to {end}, {session.DistanceM:0} m in {session.RunClock()}");
            Assert.That(finished, $"reached the base ring ({session.BaseRadius} units) in two minutes");
            Assert.That(end.Y < start.Y - 5, "and came down the mountain");
        }

        [Test]
        public void TheBeaconIsWhereRStarts()
        {
            var session = new SkiSession(Ground);
            session.Drop("Summit");
            for (var i = 0; i < 240; i++) session.Frame(1 / 60.0, default, 0, 0);
            session.PlantBeacon();
            Assert.NotNull(session.Beacon);
            var b = session.Beacon.Value;
            for (var i = 0; i < 240; i++) session.Frame(1 / 60.0, default, 0, 0);
            session.Restart();
            var p = session.S.P;
            Assert.AreEqual(b.X, p.X * Units.Metre, 1e-9);
            Assert.AreEqual(b.Z, p.Z * Units.Metre, 1e-9);
            session.ClearBeacon();
            session.Restart();
            Assert.That(Math.Abs(session.S.P.X * Units.Metre - .55 * Math.Sin(247 * Math.PI / 180)) < 1e-9, "back to the summit drop");
        }

        [Test]
        public void OnThePhoneTheBeaconSpeaksOfButtonsAndIsMovedByLeavingAnother()
        {
            var session = new SkiSession(Ground) { Phone = true };
            var notes = new System.Collections.Generic.List<string>();
            session.OnNote += notes.Add;
            session.Drop("Summit");
            void Ski(int frames)
            {
                for (var i = 0; i < frames || session.WipedOut || !session.S.Grounded; i++)
                {
                    if (session.WipedOut) session.StandUp();
                    session.Frame(1 / 60.0, default, 0, 0);
                }
            }
            Ski(240);
            session.PlantBeacon();
            var first = session.Beacon.Value;
            Ski(120);
            session.PlantBeacon();
            var second = session.Beacon.Value;
            Assert.AreNotEqual((first.X, first.Z), (second.X, second.Z));
            Assert.That(ShellHud.Down(second.X, second.Z, session.BaseRadius), Is.GreaterThan(ShellHud.Down(first.X, first.Z, session.BaseRadius)).And.LessThan(1));
            Assert.AreEqual(0, ShellHud.Down(0, 0, session.BaseRadius));
            session.ClearBeacon();
            Assert.AreEqual(3, notes.Count);
            foreach (var note in notes) Assert.That(note, Does.Not.Contain("Shift").And.Not.Contain(" R "), "a key no phone has");
        }

        [Test]
        public void TricksAreNamedAsTheWebNamesThem()
        {
            Assert.AreEqual("360 · 1.2 s", SkiSession.NameTrick(new Ski.Sim.Ride.RideEvent { AirTime = 1.23, SpinDeg = 352, Quality = "clean" }));
            Assert.AreEqual("Backflip · 1.5 s · sketchy", SkiSession.NameTrick(new Ski.Sim.Ride.RideEvent { AirTime = 1.5, Flips = 1.02, Quality = "sketchy" }));
            Assert.AreEqual("Air · 0.6 s", SkiSession.NameTrick(new Ski.Sim.Ride.RideEvent { AirTime = 0.6, Quality = "clean" }));
            Assert.IsNull(SkiSession.NameTrick(new Ski.Sim.Ride.RideEvent { AirTime = 0.3, Quality = "clean" }));
        }
    }
}
