using System;
using NUnit.Framework;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// Flatter bare rock is skidded down with little steering; steep rock still throws the skier as on the web
    /// (<see cref="RockSkid"/>, the owner's ask beyond the web game).
    /// </summary>
    public sealed class RockSkidTests
    {
        const double DEG = Math.PI / 180;
        static readonly SnowAt Rock = new(0, 0, 0, 0, 1);

        static RunResult R(IRideTerrain terrain, double seconds, InputFn input = null, double speed = 0) =>
            Run(terrain, new RunOptions { Seconds = seconds, Input = input, Speed = speed });

        [Test]
        public void TheSkidAmountGoesFromWholeOnFlatterRockToNoneOnSteepRock()
        {
            double last = 2;
            for (var deg = 0; deg <= 60; deg++)
            {
                var a = RockSkid.Amount(Math.Cos(deg * DEG));
                Assert.That(a <= last + 1e-12, $"not rising with the pitch at {deg}°");
                if (deg <= RockSkid.SkidUpToDeg) Assert.AreEqual(1, a, 1e-12, $"{deg}° is skidded whole");
                if (deg >= RockSkid.CrashFromDeg) Assert.AreEqual(0, a, 1e-12, $"{deg}° is the web's crash");
                last = a;
            }
            Assert.AreEqual(RockSkid.SteerLeft, RockSkid.Steering(1), 1e-12);
            Assert.AreEqual(1, RockSkid.Steering(0), 1e-12);
        }

        [Test]
        public void FlatterRockIsSkiddedDownWithoutACrash()
        {
            foreach (var deg in new[] { 12.0, 20, 28 })
            {
                var r = R(Plane(deg, Rock), 5, speed: 12);
                Assert.That(r.Log.Find(RideEvent.Crash) == null, $"{deg}°: crashed {r.Log.Find(RideEvent.Crash)}");
                Assert.That(r.S.P.Z > 20, $"{deg}°: went {r.S.P.Z:0.0} m down the rock");
                Assert.AreEqual(1, r.S.RockSkid, 1e-9, $"{deg}° rock is skidded whole");
            }
        }

        [Test]
        public void SteepRockStillThrowsAsOnTheWeb()
        {
            foreach (var deg in new[] { 42.0, 50 })
            {
                var crash = R(Plane(deg, Rock), 3, speed: 12).Log.Find(RideEvent.Crash);
                Assert.That(crash != null && crash.Reason == "rock" && crash.Yardsale, $"{deg}°: {crash}");
            }
        }

        [Test]
        public void ASkierOnRockHasLittleSayInWhereTheyGo()
        {
            // The same full turn held for 1.5 s from the same speed, on groomed snow and on rock of the same pitch.
            InputFn right = (_, _) => new RideInput { Steer = 1 };
            var snow = R(Plane(20), 1.5, right, speed: 10).S;
            var rock = R(Plane(20, Rock), 1.5, right, speed: 10).S;
            var snowTurn = Math.Abs(snow.Yaw);
            var rockTurn = Math.Abs(rock.Yaw);
            Assert.That(snowTurn > 40 * DEG, $"on snow the skis come round ({snowTurn / DEG:0}°)");
            Assert.That(rockTurn < 0.3 * snowTurn, $"on rock they barely turn: {rockTurn / DEG:0}° against {snowTurn / DEG:0}° on snow");
            Assert.That(Math.Abs(rock.P.X) < 0.5 * Math.Abs(snow.P.X) + 0.5, $"and the line barely bends: {rock.P.X:0.0} m across against {snow.P.X:0.0} m");
        }

        [Test]
        public void RockRubsHarderThanSnow()
        {
            var snow = R(Plane(15), 4, speed: 8).S.Speed;
            var rock = R(Plane(15, Rock), 4, speed: 8).S.Speed;
            Assert.That(rock < snow, $"rock {rock:0.0} m/s against snow {snow:0.0} m/s");
        }
    }
}
