using System;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Paint;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>gates.test.mjs: race gates that fold.</summary>
    public class GatesTests
    {
        const double M = .075;
        static readonly double Slope = Math.Tan(16 * Math.PI / 180);
        static double Height(double x, double z) => -Slope * z;
        static Run Piste(int id) => new(id, 14, s => new RunAt { X = 0, Z = s, Dx = 0, Dz = 1, HalfWidth = .44 });

        static (RaceCourse course, Gates gates) Build(int id)
        {
            var course = RaceCourse.Build(Height, Piste(id));
            return (course, new Gates(new[] { course }, M, Height));
        }

        static double Tilt(Gates.Pole p) => JsMath.Hypot(p.Tx, p.Tz);

        static RiderState Skier(Gates.Pole pole, double u = 0, double back = 3, double speed = 15, double edge = 0, double up = 0) => new()
        {
            P = new V3(pole.Px - u, pole.Py + back * Slope + up, pole.Pz - back), V = new V3(0, 0, speed), Yaw = 0, Edge = edge, Grounded = up == 0, YawRate = 0,
        };

        static (int hits, string how, bool left, double keep, double most, double under, RiderState s) Pass(Gates gates, Gates.Pole pole, double u = 0, double edge = 0, double up = 0)
        {
            var s = Skier(pole, u, 3, 15, edge, up);
            const double dt = 1.0 / 120;
            int hits = 0;
            string how = null;
            bool left = false;
            double keep = 1, most = 0, under = 0;
            for (double t = 0; t < 1.2; t += dt)
            {
                s.P = new V3(s.P.X, Height(s.P.X, s.P.Z + s.V.Z * dt) + up, s.P.Z + s.V.Z * dt);
                foreach (var h in gates.Touch(s)) { hits++; how = h.Over ? "over" : "block"; left = h.Left; keep = h.Keep; }
                gates.Update(dt);
                most = Math.Max(most, Tilt(pole));
                if (Math.Abs(s.P.Z - pole.Pz) < .15) under = Tilt(pole);
            }
            return (hits, how, left, keep, most, under, s);
        }

        static void Settle(Gates gates, double seconds = 4) { for (double t = 0; t < seconds; t += 1.0 / 60) gates.Update(1.0 / 60); }

        [Test]
        public void ARunOverPoleLiesFlatThenSpringsBack()
        {
            var (course, gates) = Build(1);
            var pole = gates.Poles.First(p => p.Turning);
            var r = Pass(gates, pole);
            Assert.That(r.hits, Is.EqualTo(1));
            Assert.That(r.how, Is.EqualTo("over"));
            Assert.That(r.keep, Is.GreaterThan(.95).And.LessThan(1));
            Assert.That(r.under, Is.GreaterThan(1.4), "flat under the skis");
            Assert.That(r.s.P.Z, Is.GreaterThan(pole.Pz + 5), "the skier carried on");
            Settle(gates);
            Assert.That(Tilt(pole), Is.EqualTo(0));
            Assert.That(gates.Sets[0].Out, Is.EqualTo(course.Rest), "back where it stood");
        }

        [Test]
        public void CarvedRoundItIsBlockedAsideWideOfItNothingIsTouched()
        {
            var (_, gates) = Build(1);
            var pole = gates.Poles.First(p => p.Turning);
            var blocked = Pass(gates, pole, u: .7, edge: -.9);
            Assert.That(blocked.hits, Is.EqualTo(1));
            Assert.That(blocked.how, Is.EqualTo("block"));
            Assert.That(blocked.left, Is.True);
            Assert.That(blocked.keep, Is.GreaterThan(.99));
            Assert.That(blocked.most, Is.GreaterThan(.9).And.LessThan(1.45));
            Settle(gates);
            Assert.That(Pass(gates, pole, u: .7, edge: 0).hits, Is.EqualTo(0));
            Assert.That(Pass(gates, pole, u: .7, edge: .9).hits, Is.EqualTo(0));
            Assert.That(Pass(gates, pole, u: 1.6, edge: -1).hits, Is.EqualTo(0));
            Assert.That(Tilt(pole), Is.EqualTo(0));
        }

        [Test]
        public void JumpedCleanOverIsNotTouchedClippedLowGoesDown()
        {
            var (_, gates) = Build(1);
            var pole = gates.Poles[0];
            Assert.That(Pass(gates, pole, up: pole.Hm + .2).hits, Is.EqualTo(0));
            Assert.That(Tilt(pole), Is.EqualTo(0));
            var low = Pass(gates, pole, up: .6);
            Assert.That(low.hits, Is.EqualTo(1));
            Assert.That(low.most, Is.GreaterThan(1.2));
        }

        [Test]
        public void AGiantSlalomPanelGoesDownAsOne()
        {
            var (course, gates) = Build(0);
            var panel = gates.Poles.Where(p => p.Gate == 0 && p.Panel == 0).ToArray();
            var outside = gates.Poles.First(p => p.Gate == 0 && p.Panel == 1);
            var cloth = Enumerable.Range(0, course.BindA.Count).Where(i => course.BindA[i] != course.BindB[i] && (course.BindA[i] == 0 || course.BindB[i] == 0)).ToArray();
            Assert.That(cloth.Length, Is.GreaterThan(20));
            var before = cloth.Max(i => gates.Sets[0].Out[i * 3 + 1]);
            var s = Skier(panel[0], 0, .1);
            for (var i = 0; i < 6; i++) { gates.Touch(s); gates.Update(1.0 / 120); }
            Assert.That(Tilt(panel[0]), Is.GreaterThan(1.2));
            Assert.That(Tilt(panel[1]), Is.GreaterThan(1.1));
            Assert.That(Tilt(outside), Is.EqualTo(0), "the outside panel stands");
            var after = cloth.Max(i => gates.Sets[0].Out[i * 3 + 1]);
            Assert.That(after, Is.LessThan(before - .03), "the cloth came down");
        }

        [Test]
        public void TheBodyIsToldAPoleIsComing()
        {
            var (_, gates) = Build(1);
            var pole = gates.Poles.First(p => p.Turning);
            Assert.That(gates.AheadOf(Skier(pole, .7, 12, edge: -.8), out _), Is.False);
            var near = Skier(pole, .7, 5, edge: -.8);
            Assert.That(gates.AheadOf(near, out var cue), Is.True);
            Assert.That(cue.T, Is.GreaterThan(.2).And.LessThan(.4));
            Assert.That(cue.Over, Is.False);
            Assert.That(cue.Left, Is.True);
            Assert.That(cue.Kind, Is.EqualTo("slalom"));
            Assert.That(gates.AheadOf(Skier(pole, 0, 5), out var over) && over.Over, Is.True);
            Assert.That(gates.AheadOf(Skier(pole, 2.5, 5, edge: -.8), out _), Is.False);
            Assert.That(gates.AheadOf(Skier(pole, .7, 5, edge: 0), out _), Is.False);
            Assert.That(gates.AheadOf(Skier(pole, .7, 5, edge: .8), out _), Is.False);
            near.YawRate = -1.2;
            Assert.That(gates.AheadOf(near, out _), Is.False);
        }
    }
}
