using System;
using System.Collections.Generic;

namespace Ski.Sim.Pose
{
    /// <summary>A library pose: local rotations (LOCALS order) and the stance correction (pose/library.mjs).</summary>
    public sealed class PoseData
    {
        public readonly Quat[] Local = new Quat[Skeleton.LocalCount];
        public Quat Stance = Quat.Identity;

        public PoseData CopyFrom(PoseData p)
        {
            Array.Copy(p.Local, Local, Local.Length);
            Stance = p.Stance;
            return this;
        }

        /// <summary>blend(a, b, t) into this (which may be a or b).</summary>
        public PoseData Blend(PoseData a, PoseData b, double t)
        {
            for (var i = 0; i < Local.Length; i++) Local[i] = a.Local[i].Slerp(b.Local[i], t);
            Stance = a.Stance.Slerp(b.Stance, t);
            return this;
        }
    }

    /// <summary>
    /// The pose library (pose/library.mjs buildLibrary), read from its baked form: reference/scripts/golden-pose.mjs
    /// runs poses.json through buildLibrary once and writes every key's rotations, which is all the game needs.
    /// </summary>
    public sealed class PoseLibrary
    {
        public readonly Dictionary<string, PoseData> Poses = new();
        /// <summary>Each key's mirror image, looked up once (mirrorKey builds a string).</summary>
        public readonly Dictionary<string, PoseData> Mirrors = new();

        public static PoseLibrary Parse(string json)
        {
            var lib = new PoseLibrary();
            var root = (Dictionary<string, object>)Json.Parse(json);
            var locals = (List<object>)root["locals"];
            var order = new int[locals.Count];
            for (var i = 0; i < order.Length; i++) order[i] = Skeleton.LocalIndex((string)locals[i]);
            foreach (var pair in (Dictionary<string, object>)root["poses"])
            {
                var p = (Dictionary<string, object>)pair.Value;
                var pose = new PoseData();
                var local = (Dictionary<string, object>)p["local"];
                for (var i = 0; i < order.Length; i++) pose.Local[order[i]] = Q((List<object>)local[(string)locals[i]]);
                pose.Stance = Q((List<object>)p["stance"]);
                lib.Poses[pair.Key] = pose;
            }
            foreach (var key in lib.Poses.Keys)
                if (lib.Poses.TryGetValue(MirrorKey(key), out var m)) lib.Mirrors[key] = m;
            return lib;
        }

        static Quat Q(List<object> a) => new((double)a[0], (double)a[1], (double)a[2], (double)a[3]);

        /// <summary>mirrorKey: the key of a pose's mirror image.</summary>
        public static string MirrorKey(string key) => key.EndsWith("s") ? key : key.EndsWith("m") ? key.Substring(0, key.Length - 1) : key + "m";
    }

    /// <summary>pose/frame.mjs: the flat stance frame and the root that follows from it.</summary>
    public static class Frame
    {
        /// <summary>stanceFrame(J, {up: "flat"}).q: stance axes to the joints' frame.</summary>
        public static Quat StanceFlat(Vec[] j)
        {
            Vec lShin = (j[Skeleton.LKnee] - j[Skeleton.LAnkle]).Normalized, rShin = (j[Skeleton.RKnee] - j[Skeleton.RAnkle]).Normalized;
            Vec lDir = (j[Skeleton.LToe] - j[Skeleton.LAnkle]).Normalized, rDir = (j[Skeleton.RToe] - j[Skeleton.RAnkle]).Normalized;
            var shins = (lShin + rShin).Normalized;
            var f = lDir + rDir;
            var legs = (j[Skeleton.LHip] - j[Skeleton.RHip]).Cross(shins).Normalized;
            var agree = f.Length / 2;
            if (agree < 1e-3) f = legs;
            f = f.Normalized;
            var n = shins.Across(f).Normalized;
            f = f.Across(n).Normalized;
            var x = n.Cross(f);
            return Quat.FromBasis(x, n, f);
        }

        /// <summary>solveRoot: the pelvis' orientation in the stance frame, from the local rotations and the correction.</summary>
        public static Quat SolveRoot(PoseData pose, Vec[] scratch)
        {
            Skeleton.Forward(Quat.Identity, pose.Local, scratch);
            var q = StanceFlat(scratch) * pose.Stance;
            return q.Inverse.Normalized;
        }
    }
}
