using System;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Pose;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>The crash ragdoll's engine-free rules (Sim/Play/Ragdoll.cs).</summary>
    public class RagdollTests
    {
        static V3[] Posed(string key)
        {
            var lib = PoseGoldenTests.Library();
            var pose = lib.Poses[key];
            var scratch = new Vec[Skeleton.JointCount];
            var j = new Vec[Skeleton.JointCount];
            Skeleton.Forward(Frame.SolveRoot(pose, scratch), pose.Local, j);
            var J = new V3[Skeleton.JointCount];
            for (var i = 0; i < J.Length; i++) J[i] = new V3(j[i].X + 10, j[i].Y + 5, j[i].Z - 3);
            return J;
        }

        [Test]
        public void TheSeededBodyDrawsThePoseItCameFrom()
        {
            var lib = PoseGoldenTests.Library();
            var bodies = new Ragdoll.BodyState[Ragdoll.Count];
            var back = new V3[Skeleton.JointCount];
            double worst = 0;
            var at = "";
            foreach (var key in lib.Poses.Keys)
            {
                var J = Posed(key);
                Ragdoll.Seed(J, new RiderState { Yaw = 0.3, V = new V3(2, -1, 8) }, null, 1, bodies);
                Ragdoll.RigJoints(bodies, back);
                for (var k = 0; k < Skeleton.JointCount; k++)
                {
                    // The shoulders hang off the torso's frame, not the posed points: they move with the spine.
                    if (k == Skeleton.LShoulder || k == Skeleton.RShoulder) continue;
                    var e = V3.Len(new V3(back[k].X - J[k].X, back[k].Y - J[k].Y, back[k].Z - J[k].Z));
                    if (e > worst) { worst = e; at = key + " " + Skeleton.Joints[k]; }
                }
            }
            Console.WriteLine($"worst joint off by {worst:E2} m at {at}");
            Assert.That(worst, Is.LessThan(1e-9));
        }

        [Test]
        public void AFastFallPitchesOverTheWayItWent()
        {
            var bodies = new Ragdoll.BodyState[Ragdoll.Count];
            var J = Posed("10");
            var s = new RiderState { Yaw = 0, V = new V3(0, 0, 12), Grounded = true };
            Ragdoll.Seed(J, s, new RideEvent { Type = RideEvent.Crash, Reason = "edge" }, 1, bodies);
            // Heading +z, going over forward: the spin is about the skier's left (+x), at half a wheel's rate, capped.
            Assert.That(bodies[Ragdoll.Pelvis].AngVel.X, Is.EqualTo(6).Within(1e-12));
            Assert.That(bodies[Ragdoll.Pelvis].Vel.Z, Is.EqualTo(12).Within(1e-12));
            // The head, above the pelvis, goes forward faster than the feet.
            Assert.That(bodies[Ragdoll.Head].Vel.Z, Is.GreaterThan(bodies[Ragdoll.LFoot].Vel.Z));
        }

        [Test]
        public void ATreeStopsTheSkisFirstAndTheBodyFollowsIntoIt()
        {
            var bodies = new Ragdoll.BodyState[Ragdoll.Count];
            var J = Posed("10");
            var s = new RiderState { Yaw = 0, V = new V3(0, 0, 10) };
            Ragdoll.Seed(J, s, new RideEvent { Type = RideEvent.Crash, Reason = "tree", HasNormal = true, Nx = 0, Nz = -1 }, 1, bodies);
            foreach (var b in bodies) Assert.That(b.Vel.Z, Is.InRange(1, 6), "slowed, still going into it: nothing springs back off a trunk");
            Assert.That(bodies[Ragdoll.Head].Vel.Z, Is.GreaterThan(bodies[Ragdoll.LFoot].Vel.Z));
        }

        [Test]
        public void AFenceTakesTheLegsAndTheBodyGoesOverIt()
        {
            var bodies = new Ragdoll.BodyState[Ragdoll.Count];
            var J = Posed("10");
            var s = new RiderState { Yaw = 0, V = new V3(0, 0, 12), Grounded = true };
            var crash = new RideEvent { Type = RideEvent.Crash, Reason = "wall", HasNormal = true, Nx = 0, Nz = -1, Top = .95 };
            Assert.IsTrue(Ragdoll.Trips(crash));
            Ragdoll.Seed(J, s, crash, 1, bodies);
            Assert.That(bodies[Ragdoll.Torso].Vel.Z, Is.GreaterThan(11), "the chest goes on as fast as it came");
            Assert.That(bodies[Ragdoll.Head].Vel.Z, Is.GreaterThan(11));
            Assert.That(bodies[Ragdoll.RSki].Vel.Z, Is.LessThan(2), "the skis are stopped");
            Assert.That(bodies[Ragdoll.LFoot].Vel.Z, Is.InRange(3, 7), "the boots are held back, and come out of them");
            Assert.That(bodies[Ragdoll.Torso].Vel.Y, Is.GreaterThan(1), "up over the edge");
            Assert.That(bodies[Ragdoll.Torso].AngVel.X, Is.GreaterThan(4), "head first, the way it was going");
            // The same fence as tall as a wall stops all of it.
            crash.Top = 3;
            Assert.IsFalse(Ragdoll.Trips(crash));
            Ragdoll.Seed(J, s, crash, 1, bodies);
            Assert.That(bodies[Ragdoll.Torso].Vel.Z, Is.LessThan(8));
        }

        [Test]
        public void ABindingLetsGoAtAHardTwistAndSoonerInAYardsale()
        {
            Assert.That(Ragdoll.Strain(60, 600, false), Is.LessThan(1), "a stumble keeps the skis on");
            Assert.That(Ragdoll.Strain(260, 600, false), Is.GreaterThan(1));
            Assert.That(Ragdoll.Strain(60, 600, true), Is.GreaterThan(1));
        }

        [Test]
        public void OnlyAFastBodyOnTheSnowTumbles()
        {
            var slow = Ragdoll.TumbleKick(new Vec(0, 0.5, 0), new Vec(0, 0, 3), Vec.Zero, 0, 1 / 60.0, 1, false);
            var flying = Ragdoll.TumbleKick(new Vec(0, 3, 0), new Vec(0, 0, 12), Vec.Zero, 0, 1 / 60.0, 1, false);
            var fast = Ragdoll.TumbleKick(new Vec(0, 0.5, 0), new Vec(0, 0, 12), Vec.Zero, 0, 1 / 60.0, 1, false);
            Assert.That(slow.Length, Is.Zero);
            Assert.That(flying.Length, Is.Zero);
            Assert.That(fast.X, Is.GreaterThan(0)); // over forward, about +x when travelling +z
            Assert.That(fast.Length, Is.LessThanOrEqualTo(0.25));
        }

        [Test]
        public void PowderHoldsABodyUpAndGroomedHardlyAtAll()
        {
            var n = new Vec(0, 1, 0);
            var powder = Ragdoll.SnowTypeAt(0, 0, 0.4);
            var groomed = Ragdoll.SnowTypeAt(1, 0, 0.06);
            var ice = Ragdoll.SnowTypeAt(1, 1, 0);
            var pos = new Vec(0, 0.2, 0);
            var down = new Vec(0, -1, 0);
            var inPowder = Ragdoll.BodyInSnow(powder, 0, n, pos, down, 0.24, false, 30, Ragdoll.DtSub);
            var onGroomed = Ragdoll.BodyInSnow(groomed, 0, n, pos, down, 0.24, false, 30, Ragdoll.DtSub);
            Assert.That(inPowder.Y, Is.GreaterThan(0));
            Assert.That(onGroomed.Length, Is.Zero); // 0.2 m up: above a 6 cm layer
            Assert.That(Ragdoll.BodyInSnow(ice, 0, n, new Vec(0, -0.1, 0), down, 0.24, false, 30, Ragdoll.DtSub).Length, Is.Zero);
        }
    }
}
