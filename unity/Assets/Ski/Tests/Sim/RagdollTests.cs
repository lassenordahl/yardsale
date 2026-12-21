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
            var lib = PoseParityTests.Library();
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
            var lib = PoseParityTests.Library();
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
        public void TreesBounceTheBodyBackAtAThirdOfItsSpeed()
        {
            var bodies = new Ragdoll.BodyState[Ragdoll.Count];
            var J = Posed("10");
            var s = new RiderState { Yaw = 0, V = new V3(0, 0, 10) };
            Ragdoll.Seed(J, s, new RideEvent { Type = RideEvent.Crash, Reason = "tree", HasNormal = true, Nx = 0, Nz = -1 }, 1, bodies);
            Assert.That(bodies[Ragdoll.Pelvis].Vel.Z, Is.EqualTo(-0.6 * 10 * 0.45).Within(1e-12));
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
