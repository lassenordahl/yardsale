using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Pose;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>pose/ and ride/animate.mjs against reference/goldens/pose-library.json and pose-animator.json.</summary>
    public class PoseParityTests
    {
        static PoseLibrary _lib;
        static Dictionary<string, object> _libJson;
        public static PoseLibrary Library() => Lib();
        static PoseLibrary Lib()
        {
            if (_lib != null) return _lib;
            var text = File.ReadAllText(Goldens.Path_("pose-library.json"));
            _libJson = Json.Obj(Json.Parse(text));
            return _lib = PoseLibrary.Parse(text);
        }

        static Vec V(object o) { var a = (List<object>)o; return new Vec((double)a[0], (double)a[1], (double)a[2]); }

        [Test]
        public void EveryPoseStandsWhereTheLibraryPutIt()
        {
            var lib = Lib();
            var poses = Json.Obj(_libJson["poses"]);
            var scratch = new Vec[Skeleton.JointCount];
            var j = new Vec[Skeleton.JointCount];
            double worst = 0;
            string worstKey = null;
            foreach (var pair in poses)
            {
                var pose = lib.Poses[pair.Key];
                var root = Frame.SolveRoot(pose, scratch);
                Skeleton.Forward(root, pose.Local, j);
                var mid = (j[Skeleton.LAnkle] + j[Skeleton.RAnkle]) * 0.5;
                var want = Json.Obj(Json.Obj(pair.Value)["joints"]);
                for (var k = 0; k < Skeleton.JointCount; k++)
                {
                    var e = ((j[k] - mid) - V(want[Skeleton.Joints[k]])).Length;
                    if (e > worst) { worst = e; worstKey = pair.Key + " " + Skeleton.Joints[k]; }
                }
            }
            Console.WriteLine($"{poses.Count} poses, worst joint off by {worst:E2} m at {worstKey}");
            Assert.That(worst, Is.LessThan(1e-9));
        }

        // The scripted states of reference/scripts/golden-pose.mjs.
        static void State(RiderState s, double t)
        {
            s.Grounded = true; s.Speed = 8; s.Edge = 0; s.TurnSign = 1; s.Sink = 0.05; s.Slide = 0; s.Skid = 0; s.Beta = 0; s.Pushing = 0;
            s.SkatePhase = 0; s.Poling = 0; s.Tuck = 0; s.CrouchTime = 0; s.LandT = 5; s.Stumble = 0; s.Backseat = 0; s.SpinRate = 0; s.AirTime = 0; s.Load = 1;
            if (t < 2) s.Speed = 2 + 3 * t;
            else if (t < 6) { s.Edge = 0.7 * Math.Sin((t - 2) * Math.PI); s.Load = 1 + 0.6 * Math.Abs(s.Edge); }
            else if (t < 7) { s.Slide = 0.8; s.Skid = 0.6; s.Beta = 0.5; s.Edge = 0.3; }
            else if (t < 8.5) { s.Speed = 1.5; s.Pushing = 1; s.SkatePhase = (t - 7) * 6; }
            else if (t < 9) { s.Speed = 1; s.Poling = 1; }
            else if (t < 10) { s.Tuck = 1; s.Speed = 15; }
            else if (t < 10.5) { s.Tuck = 0.8; s.CrouchTime = t - 10; }
            else if (t < 11.5) { s.Grounded = false; s.AirTime = t - 10.5; s.SpinRate = 3; }
            else if (t < 12.2) { s.LandT = t - 11.5; s.Load = 1.8; }
            else if (t < 13) { s.Backseat = 0.5 * Math.Sin((t - 12.2) * 4); s.Stumble = 0.3; }
            else { s.Edge = -0.5; s.Sink = 0.3; }
        }

        static GateCue? Cue(double t) => t >= 13.5 && t < 14.5
            ? new GateCue { W = Math.Min(1, (t - 13.5) * 3), Punch = Math.Max(0, (t - 14) * 4), Right = true, Kind = t < 14 ? "slalom" : "gs" }
            : null;

        [TestCase("race")]
        [TestCase("allMountain")]
        [TestCase("powder")]
        public void TheAnimatorTracksTheWeb(string style)
        {
            var lib = Lib();
            var golden = Json.Obj(Json.Parse(File.ReadAllText(Goldens.Path_("pose-animator.json"))));
            var rows = (List<object>)Json.Obj(golden["trace"])[style];
            var anim = new Animator(lib);
            var s = new RiderState();
            const double dt = 1.0 / 60;
            double worst = 0;
            var at = "";
            var row = 0;
            for (var i = 0; i < 900; i++)
            {
                var t = i * dt;
                State(s, t);
                var up = new Vec(0.1 * Math.Sin(t), Math.Cos(0.1 * Math.Sin(t)), -0.25);
                var tt = t;
                Animator.FootLift lift = (left, a) => 0.04 * Math.Sin(3 * a.Z + (left ? 0.5 : 0) + tt);
                anim.Update(s, style, dt, s.Grounded ? lift : null, up, Cue(t));
                if (i % 5 != 0) continue;
                var want = Json.Obj(rows[row++]);
                var j = Json.Obj(want["J"]);
                for (var k = 0; k < Skeleton.JointCount; k++)
                {
                    var e = (anim.J[k] - V(j[Skeleton.Joints[k]])).Length;
                    if (e > worst) { worst = e; at = $"frame {i} {Skeleton.Joints[k]}"; }
                }
                Assert.That(Math.Abs(anim.Drop - (double)want["drop"]), Is.LessThan(1e-6), $"drop at frame {i}");
            }
            Console.WriteLine($"{style}: worst joint off by {worst:E2} m at {at}");
            Assert.That(worst, Is.LessThan(1e-6));
        }
    }
}
