using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>Playtest 3: the snow a skier throws is left hanging behind them, where it can be seen.</summary>
    public sealed class PlaytestThreeSprayTests
    {
        const double M = Units.Metre;

        /// <summary>Straight down +z at 12 m/s for two seconds: puffs in the air, and how far behind the skier the snow reaches.</summary>
        static (int count, double behind, double ahead) Run(double trail)
        {
            var spray = new SkierSpray(M, 7) { Trail = trail };
            var s = new RiderState { Speed = 12, Grounded = true };
            s.V = new V3(0, 0, 12);
            s.N = new V3(0, 1, 0);
            s.Snow.Depth = .1;
            const double dt = 1 / 60.0;
            for (var f = 0; f < 120; f++)
            {
                s.P = new V3(0, 0, 12 * f * dt);
                double z = s.P.Z * M;
                var ski = new SkierSpray.SkiLine(0, z - .8 * M, 0, z + .85 * M);
                spray.Ride(dt, s, 0, 1, ski, ski, 0, z, (_, _) => 0);
                spray.Step(dt);
            }
            double behind = 0, ahead = 0;
            var at = s.P.Z * M;
            for (var i = 0; i < spray.Spray.Used; i++)
            {
                if (spray.Spray.Pos[i * 3 + 1] < -9000) continue;
                behind = Math.Max(behind, (at - spray.Spray.Pos[i * 3 + 2]) / M);
                ahead = Math.Max(ahead, (spray.Spray.Pos[i * 3 + 2] - at) / M);
            }
            return (spray.Spray.Count, behind, ahead);
        }

        [Test]
        public void APlumeStringsOutBehindTheSkier()
        {
            var baseline = Run(0);
            var game = Run(1);
            Console.WriteLine($"baseline {baseline}, game {game}");
            Assert.That(game.count, Is.GreaterThan(baseline.count + 30));
            Assert.That(game.behind, Is.InRange(8, 25), "metres of plume");
            Assert.That(game.ahead, Is.LessThan(2), "none of it runs ahead");
        }
    }
}
