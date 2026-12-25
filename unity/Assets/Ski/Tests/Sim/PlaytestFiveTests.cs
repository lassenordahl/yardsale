using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's fifth playtest (2026-12-24): the tools page's speed and swing, bigger jumps, a pipe that is
    /// part of the snow.</summary>
    public sealed class PlaytestFiveTests
    {
        const double DEG = Math.PI / 180;

        static RunResult Ride(double slope, double seconds, RideTuning tune, InputFn input, string ski, double speed, SnowAt? snow = null, UntilFn until = null) =>
            Run(snow is { } s ? Plane(slope, s) : Plane(slope), new RunOptions { Seconds = seconds, Tune = tune, Input = input, Ski = ski, Speed = speed, Until = until });

        [TestCase("race")]
        [TestCase("allMountain")]
        [TestCase("powder")]
        public void OnPackedSnowTheSkisRideAsOnTheToolsPage(string ski)
        {
            InputFn linked = (t, _) => new RideInput { Steer = (int)(t / .8) % 2 == 0 ? 1 : -1, Tuck = t > 8 };
            RiderState web = Ride(22, 12, null, linked, ski, 6).S, owner = Ride(22, 12, RideTuning.Owner(), linked, ski, 6).S;
            Console.WriteLine($"{ski}: {web.Speed:0.000} m/s and {owner.Speed:0.000}, turned {web.Yaw / DEG:0.00} and {owner.Yaw / DEG:0.00} degrees");
            // The lighter powder drag tells a hair on the little loose snow a packed slope has.
            Assert.AreEqual(1, owner.Speed / web.Speed, .025);
            Assert.AreEqual(web.Yaw / DEG, owner.Yaw / DEG, 3);
        }

        [TestCase(14)]
        [TestCase(25)]
        public void DeepPowderLooksDeeperAndIsNoSlower(double slope)
        {
            var deep = new SnowAt(0.6, 0);
            RiderState web = Ride(slope, 12, null, null, "allMountain", 8, deep).S, owner = Ride(slope, 12, RideTuning.Owner(), null, "allMountain", 8, deep).S;
            Console.WriteLine($"{slope} degrees of powder: {web.Speed:0.0} and {owner.Speed:0.0} m/s, {web.Sink:0.00} and {owner.Sink:0.00} m deep");
            Assert.That(owner.Speed / web.Speed, Is.InRange(.9, 1.12));
            Assert.That(owner.Sink, Is.GreaterThan(web.Sink * 1.15));
        }

        /// <summary>A thumb's flick 40 px long, as the phone reads it, off a 12 degree slope at 10 m/s: height and time in the air.</summary>
        static (double height, double air, string landing) Flick(RideTuning tune, double flickBase, bool both)
        {
            var touch = new ShellTouch { FlickPx = ShellTouch.PhoneFlickPx, FlickHold = ShellTouch.PhoneFlickHold, FlickBase = flickBase };
            foreach (var id in both ? new[] { 1, 2 } : new[] { 1 }) { touch.Begin(id, id == 1 ? 10 : 380, 300, 390, 1); touch.Move(id, 280, 1.03); touch.Move(id, 260, 1.06); }
            var k = touch.Held(1.12);
            Assert.That(k.JumpPower, Is.GreaterThan(0));
            var most = 0.0;
            var done = false;
            var r = Run(Plane(12), new RunOptions
            {
                Seconds = 4, Tune = tune, Speed = 10, Ski = "allMountain",
                Input = (t, s) => { if (done || t < .5 || !s.Grounded) return default; done = true; return RideInput.Flick(k.JumpPower, k.JumpSide); },
                Frame = (rider, _) => { var s = rider.State; if (!s.Grounded) most = Math.Max(most, s.P.Y + Math.Tan(12 * DEG) * s.P.Z); },
                Until = (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash),
            });
            var land = r.Log.Find(RideEvent.Land);
            Console.WriteLine($"  landed: spun {land?.SpinDeg:0}, impact {land?.Impact:0.0}, yaw {r.S.Yaw / DEG:0} going {Math.Atan2(r.S.V.X, r.S.V.Z) / DEG:0}");
            return (most, land?.AirTime ?? 0, land?.Quality ?? r.Log.Find(RideEvent.Crash)?.Reason ?? "none");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFlickLaunchesTheSkier(bool both)
        {
            var was = Flick(new RideTuning { Pace = .7, Quick = 1.6 }, .55, both);
            var now = Flick(RideTuning.Owner(), ShellTouch.PhoneFlickBase, both);
            var web = Flick(null, .55, both);
            Console.WriteLine($"{(both ? "both thumbs" : "one thumb")}: {was.height:0.00} m, {was.air:0.00} s before; {web.height:0.00} m, {web.air:0.00} s web; {now.height:0.00} m, {now.air:0.00} s now ({now.landing})");
            Assert.That(now.height, Is.GreaterThan(was.height * 2.5));
            Assert.That(now.height, Is.GreaterThan(web.height * 1.6));
            Assert.AreEqual("clean", now.landing);
        }

        [Test]
        public void TheFloodlightsLightLiesOnTheSnowItLights()
        {
            var world = WorldParityTests.Build(178, out _);
            var lit = Ski.Sim.Look.NightLights.Drape(world.Lamps, (world.Mesh.Position, world.Mesh.Index));
            var snow = new System.Collections.Generic.HashSet<(float, float, float)>();
            for (var i = 0; i < world.Mesh.Count; i++) snow.Add((world.Mesh.Position[3 * i], world.Mesh.Position[3 * i + 1], world.Mesh.Position[3 * i + 2]));
            int corners = 0, triangles = 0;
            float most = 0;
            foreach (var g in lit)
            {
                (corners, triangles) = (corners + g.Light.Count, triangles + g.Index.Count / 3);
                foreach (var l in g.Light) most = Math.Max(most, l);
                for (var i = 0; i < g.Light.Count; i++)
                    if (!snow.Contains((g.Pos[3 * i], g.Pos[3 * i + 1], g.Pos[3 * i + 2]))) Assert.Fail("a corner of the light is not a corner of the snow");
            }
            Console.WriteLine($"{world.Lamps.Count} lamps: {corners} corners, {triangles} triangles in {lit.Count} squares, brightest {most:0.00}");
            Assert.That(most, Is.GreaterThan(.7), "a lamp's middle, as the web's .8");
            Assert.That(triangles, Is.LessThan(300000));
        }

        [Test]
        public void ThePipesBanksAreGentleAndItsPackedSnowFadesOut()
        {
            var world = WorldParityTests.Build(178, out _);
            var pipe = world.Pipe;
            double worst = 0;
            var where = "";
            for (var v = -pipe.Behind; v <= Superpipe.LengthM + pipe.RunOut; v += 2)
                for (var u = -Superpipe.Edge - Superpipe.BankM; u <= Superpipe.Edge + Superpipe.BankM; u += 1)
                {
                    if (Math.Abs(u) < Superpipe.Edge && v > 0 && v < Superpipe.LengthM) continue;
                    var (x, z) = pipe.World(u, v);
                    if (!pipe.Surface(x, z, out _, out var gx, out var gz)) continue;
                    // How much steeper than the snow it is laid on: the hill itself is steep out here.
                    var snow = JsMath.Hypot(pipe.SnowBefore(u + 1, v) - pipe.SnowBefore(u - 1, v), pipe.SnowBefore(u, v + 1) - pipe.SnowBefore(u, v - 1)) / (2 * Units.Metre);
                    var more = JsMath.Hypot(gx, gz) - snow;
                    if (more > worst) (worst, where) = (more, $"u {u:0} v {v:0} (snow {snow:0.0})");
                }
            Console.WriteLine($"banks at most {worst:0.00} steeper than the snow, at {where}; at ({pipe.X:0.0}, {pipe.Z:0.0}) heading ({pipe.Dx:0.00}, {pipe.Dz:0.00}), {pipe.Behind:0} m behind, {pipe.RunOut:0} m out");
            for (var v = 0; v <= 160; v += 20) Console.WriteLine($"  bank at {v}: {pipe.BankAt(-1, v):0} m left, {pipe.BankAt(1, v):0} m right; snow {(pipe.SnowBefore(-14, v) - pipe.Y0) / Units.Metre + v * Math.Tan(pipe.Pitch) - 6.7:0} and {(pipe.SnowBefore(14, v) - pipe.Y0) / Units.Metre + v * Math.Tan(pipe.Pitch) - 6.7:0} m over the decks");
            Assert.That(worst, Is.LessThan(1.8), "rise over run; the 10 m banks were 2.7 and more");
            Assert.AreEqual(1, pipe.Pack(0, 80, out var own), 1e-12);
            Assert.AreEqual(1, own, 1e-12);
            Assert.AreEqual(0, pipe.Pack(pipe.HalfWidth(1, 80) - .01, 80, out own), 1e-12);
            Assert.AreEqual(0, own, 1e-4);
        }
    }
}
