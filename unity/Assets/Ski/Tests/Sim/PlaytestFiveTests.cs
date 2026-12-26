using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's fifth playtest (2026-12-24): more speed and swing, bigger jumps, a pipe that is
    /// part of the snow.</summary>
    public sealed class PlaytestFiveTests
    {
        const double DEG = Math.PI / 180;

        static RunResult Ride(double slope, double seconds, RideTuning tune, InputFn input, string ski, double speed, SnowAt? snow = null, UntilFn until = null) =>
            Run(snow is { } s ? Plane(slope, s) : Plane(slope), new RunOptions { Seconds = seconds, Tune = tune, Input = input, Ski = ski, Speed = speed, Until = until });

        [TestCase("race")]
        [TestCase("allMountain")]
        [TestCase("powder")]
        public void OnPackedSnowCarvingMakesSpeed(string ski)
        {
            InputFn linked = (t, _) => new RideInput { Steer = (int)(t / .8) % 2 == 0 ? 1 : -1, Tuck = t > 8 };
            RiderState baseline = Ride(22, 12, null, linked, ski, 6).S, owner = Ride(22, 12, RideTuning.Owner(), linked, ski, 6).S;
            Console.WriteLine($"{ski}: {baseline.Speed:0.000} m/s and {owner.Speed:0.000}, turned {baseline.Yaw / DEG:0.00} and {owner.Yaw / DEG:0.00} degrees");
            // Playtest 11: "going a little too fast, 90% is what I need".
            // Playtest 15: "more speed generated when I do good carving", on race skis: they win back what that took off.
            // Then: "I wanna be a little bit faster ... generate speed on the carving turns if I carve well".
            Assert.AreEqual(ski == "race" ? 1.18 : ski == "powder" ? .97 : 1, owner.Speed / baseline.Speed, .04);
            Assert.AreEqual(baseline.Yaw / DEG, owner.Yaw / DEG, 12, "turned about as far, with a turn that starts sooner");
        }

        [TestCase(14)]
        [TestCase(25)]
        public void DeepPowderLooksDeeperAndIsNoSlower(double slope)
        {
            var deep = new SnowAt(0.6, 0);
            RiderState baseline = Ride(slope, 12, null, null, "allMountain", 8, deep).S, owner = Ride(slope, 12, RideTuning.Owner(), null, "allMountain", 8, deep).S;
            Console.WriteLine($"{slope} degrees of powder: {baseline.Speed:0.0} and {owner.Speed:0.0} m/s, {baseline.Sink:0.00} and {owner.Sink:0.00} m deep");
            Assert.That(owner.Speed / baseline.Speed, Is.InRange(.9, 1.12));
            // Deeper than the baseline's, until playtest 14: the skier went out of sight in a turn. Deep, and no deeper than it takes to see them.
            Assert.That(owner.Sink, Is.InRange(.32, .42));
        }

        [Test]
        public void TheFloodlightsLightLiesOnTheSnowItLights()
        {
            var world = WorldGoldenTests.Build(178, out _);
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
            Assert.That(most, Is.GreaterThan(.7), "a lamp's middle, as the baseline's .8");
            Assert.That(triangles, Is.LessThan(300000));
        }

        [Test]
        public void ThePipesBanksAreGentleAndItsPackedSnowFadesOut()
        {
            var world = WorldGoldenTests.Build(178, out _);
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
                    var snow = Maths.Hypot(pipe.SnowBefore(u + 1, v) - pipe.SnowBefore(u - 1, v), pipe.SnowBefore(u, v + 1) - pipe.SnowBefore(u, v - 1)) / (2 * Units.Metre);
                    var more = Maths.Hypot(gx, gz) - snow;
                    if (more > worst) (worst, where) = (more, $"u {u:0} v {v:0} (snow {snow:0.0})");
                }
            Console.WriteLine($"banks at most {worst:0.00} steeper than the snow, at {where}; at ({pipe.X:0.0}, {pipe.Z:0.0}) heading ({pipe.Dx:0.00}, {pipe.Dz:0.00}), {pipe.Behind:0} m behind, {pipe.RunOut:0} m out");
            Assert.That(worst, Is.LessThan(1.8), "rise over run; the 10 m banks were 2.7 and more");
            Assert.AreEqual(1, pipe.Pack(0, 80, out var own), 1e-12);
            Assert.AreEqual(1, own, 1e-12);
            Assert.AreEqual(0, pipe.Pack(pipe.HalfWidth(1, 80) - .01, 80, out own), 1e-12);
            Assert.AreEqual(0, own, 1e-4);
        }
    }
}
