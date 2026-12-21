using System;

namespace Ski.Sim.Pose
{
    /// <summary>pose/skeleton.mjs: the skier as a tree of rigid bodies, one rotation each, on the 1.8 m skeleton.</summary>
    public static class Skeleton
    {
        public const double Hip = 0.1, Thigh = 0.44, Shin = 0.43, Foot = 0.14, Spine = 0.52, Head = 0.22, Clavicle = 0.19, UpperArm = 0.29, ForeArm = 0.26;

        // JOINTS, in poses.json order.
        public const int Pelvis = 0, LHip = 1, RHip = 2, LKnee = 3, RKnee = 4, LAnkle = 5, RAnkle = 6, LToe = 7, RToe = 8, Neck = 9, HeadJ = 10,
            LShoulder = 11, RShoulder = 12, LElbow = 13, RElbow = 14, LWrist = 15, RWrist = 16, JointCount = 17;
        public static readonly string[] Joints = { "pelvis", "lhip", "rhip", "lknee", "rknee", "lankle", "rankle", "ltoe", "rtoe", "neck", "head",
            "lshoulder", "rshoulder", "lelbow", "relbow", "lwrist", "rwrist" };

        // BODIES, parents first. Index 0 the pelvis (the root); the rest carry a local rotation (LOCALS, same order).
        public const int BodyCount = 15, LocalCount = 14;
        public static readonly string[] Bodies = { "pelvis", "spine", "head", "lclavicle", "lupperarm", "lforearm", "lthigh", "lshin", "lfoot",
            "rclavicle", "rupperarm", "rforearm", "rthigh", "rshin", "rfoot" };
        static readonly int[] Parent = { -1, 0, 1, 1, 1, 4, 0, 6, 7, 1, 1, 10, 0, 12, 13 };
        static readonly int[] At = { Pelvis, Pelvis, Neck, Neck, LShoulder, LElbow, LHip, LKnee, LAnkle, Neck, RShoulder, RElbow, RHip, RKnee, RAnkle };
        static readonly int[] End = { -1, Neck, HeadJ, LShoulder, LElbow, LWrist, LKnee, LAnkle, LToe, RShoulder, RElbow, RWrist, RKnee, RAnkle, RToe };
        static readonly Vec[] Offset =
        {
            Vec.Zero, new(0, Spine, 0), new(0, Head, 0),
            new(Clavicle, 0, 0), new(0, -UpperArm, 0), new(0, -ForeArm, 0), new(0, -Thigh, 0), new(0, -Shin, 0), new(0, 0, Foot),
            new(-Clavicle, 0, 0), new(0, -UpperArm, 0), new(0, -ForeArm, 0), new(0, -Thigh, 0), new(0, -Shin, 0), new(0, 0, Foot),
        };

        /// <summary>LOCALS index (body index - 1) of a body by name.</summary>
        public static int LocalIndex(string body) => Array.IndexOf(Bodies, body) - 1;

        /// <summary>forward: joint positions, pelvis at the origin, from root and local rotations. Writes into j (17).</summary>
        public static void Forward(Quat root, Quat[] local, Vec[] j, Quat[] world = null)
        {
            Span<Quat> r = stackalloc Quat[BodyCount];
            r[0] = root;
            for (var b = 1; b < BodyCount; b++) r[b] = r[Parent[b]] * local[b - 1];
            j[Pelvis] = Vec.Zero;
            j[LHip] = root.Rotate(new Vec(Hip, 0, 0));
            j[RHip] = root.Rotate(new Vec(-Hip, 0, 0));
            for (var b = 1; b < BodyCount; b++) j[End[b]] = r[b].Rotate(Offset[b]) + j[At[b]];
            if (world != null) for (var b = 0; b < BodyCount; b++) world[b] = r[b];
        }
    }
}
