using System;
using Ski.Sim.Mountain;
using Ski.Sim.Pose;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// The crash ragdoll's rules, engine-free (skier/physics/body/spec.mjs, pose-map.mjs, aero.mjs, snow bodyInSnow,
    /// and the crash half of mountain/skier.mjs). The game builds the bodies and joints from this in PhysX; every
    /// number that says how the body falls lives here. Frame: the rider's metres, +x the skier's left, +y up.
    /// </summary>
    public static class Ragdoll
    {
        public const double Deg = Math.PI / 180;
        public const double DtSub = 1.0 / 480;
        public const double LumbarY = 0.27 * Skeleton.Spine;
        public const double TorsoLen = Skeleton.Spine - LumbarY;

        // spec.mjs SEGMENTS order.
        public const int Pelvis = 0, Torso = 1, Head = 2, LUpperArm = 3, LForeArm = 4, LThigh = 5, LShin = 6, LFoot = 7, LSki = 8,
            RUpperArm = 9, RForeArm = 10, RThigh = 11, RShin = 12, RFoot = 13, RSki = 14, Count = 15;

        public enum Shape { Box, Sphere, Capsule }

        public sealed class Segment
        {
            public string Name;
            public int Parent;
            public double Mass;
            public Vec Com, Inertia, At, RestPos;
            public Shape Shape;
            /// <summary>Box half extents; for a sphere X is the radius; for a capsule X the radius and Y the half height.</summary>
            public Vec Size;
            public bool IsSki;
            public int Side; // +1 left, -1 right, 0 middle
            public double DragArea;
        }

        const double ClothingScale = (80.0 + 2.5) / 80.0;
        // The all-mountain ski: ski.mjs length and waist, plus the binding (spec.mjs SKI_SPEC).
        public const double SkiLength = 1.77, SkiWidth = 0.085, SkiThickness = 0.025, SkiMass = 2.8;

        public static readonly Segment[] Segments = BuildSegments();

        static Segment[] BuildSegments()
        {
            var s = new Segment[Count];
            s[Pelvis] = new Segment { Name = "pelvis", Parent = -1, Mass = 8.94 * ClothingScale, Com = new Vec(0, 0.055, 0), Inertia = new Vec(0.055, 0.063, 0.069),
                Shape = Shape.Box, Size = new Vec(0.15, 0.075, 0.10), At = new Vec(0, 0.065, 0), RestPos = Vec.Zero, DragArea = 0.11 };
            s[Torso] = new Segment { Name = "torso", Parent = Pelvis, Mass = 25.83 * ClothingScale, Com = new Vec(0, TorsoLen - 0.157, 0), Inertia = new Vec(0.448, 0.281, 0.606),
                Shape = Shape.Box, Size = new Vec(0.17, TorsoLen * 0.46, 0.11), At = new Vec(0, TorsoLen * 0.5, 0), RestPos = new Vec(0, LumbarY, 0), DragArea = 0.24 };
            s[Head] = new Segment { Name = "head", Parent = Torso, Mass = 5.55 + 0.5, Com = new Vec(0, 0.126, 0), Inertia = new Vec(0.035, 0.024, 0.032),
                Shape = Shape.Sphere, Size = new Vec(0.11, 0, 0), At = new Vec(0, 0.12, 0), RestPos = new Vec(0, Skeleton.Spine, 0), DragArea = 0.04 };
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? 1 : -1;
                var o = side == 0 ? LUpperArm : RUpperArm;
                var l = side == 0 ? "l" : "r";
                double hipX = sign * Skeleton.Hip, shX = sign * Skeleton.Clavicle, legLen = Skeleton.Thigh + Skeleton.Shin;
                s[o] = new Segment { Name = l + "upperarm", Parent = Torso, Mass = 2.17 * ClothingScale, Com = new Vec(0, -0.167, 0), Inertia = new Vec(0.0132, 0.0046, 0.0148),
                    Shape = Shape.Capsule, Size = new Vec(0.05, 0.095, 0), At = new Vec(0, -Skeleton.UpperArm / 2, 0), RestPos = new Vec(shX, Skeleton.Spine, 0), Side = sign, DragArea = 0.04 };
                s[o + 1] = new Segment { Name = l + "forearm", Parent = o, Mass = 1.78 * ClothingScale + 0.25, Com = new Vec(0, -0.177, 0), Inertia = new Vec(0.0230, 0.0019, 0.0241),
                    Shape = Shape.Capsule, Size = new Vec(0.042, 0.09, 0), At = new Vec(0, -Skeleton.ForeArm / 2, 0), RestPos = new Vec(shX, Skeleton.Spine - Skeleton.UpperArm, 0), Side = sign, DragArea = 0.03 };
                s[o + 2] = new Segment { Name = l + "thigh", Parent = Pelvis, Mass = 11.33 * ClothingScale, Com = new Vec(0, -0.180, 0), Inertia = new Vec(0.237, 0.049, 0.237),
                    Shape = Shape.Capsule, Size = new Vec(0.075, 0.145, 0), At = new Vec(0, -Skeleton.Thigh / 2, 0), RestPos = new Vec(hipX, 0, 0), Side = sign, DragArea = 0.08 };
                s[o + 3] = new Segment { Name = l + "shin", Parent = o + 2, Mass = 3.46 * ClothingScale, Com = new Vec(0, -0.189, 0), Inertia = new Vec(0.039, 0.0067, 0.040),
                    Shape = Shape.Capsule, Size = new Vec(0.06, 0.155, 0), At = new Vec(0, -Skeleton.Shin / 2, 0), RestPos = new Vec(hipX, -Skeleton.Thigh, 0), Side = sign, DragArea = 0.05 };
                s[o + 4] = new Segment { Name = l + "foot", Parent = o + 3, Mass = 1.10 + 2.0, Com = new Vec(0, -0.04, 0.03), Inertia = new Vec(0.018, 0.015, 0.008),
                    Shape = Shape.Box, Size = new Vec(0.055, 0.05, 0.15), At = new Vec(0, -0.045, 0.04), RestPos = new Vec(hipX, -legLen, 0), Side = sign, DragArea = 0.03 };
                s[o + 5] = new Segment { Name = l + "ski", Parent = o + 4, Mass = SkiMass, Com = new Vec(0, 0, 0.03), Inertia = new Vec(0.71, 0.71, 0.015),
                    Shape = Shape.Box, Size = new Vec(SkiWidth / 2, SkiThickness / 2, SkiLength / 2), At = new Vec(0, 0, 0.05), RestPos = new Vec(hipX, -legLen - 0.10, 0),
                    IsSki = true, Side = sign, DragArea = 0.06 };
            }
            return s;
        }

        // --- joints (spec.mjs LIMITS, GAINS; index.mjs addSwingTwist / addHinge) ---

        public enum Gain { Lumbar, Neck, Shoulder, Elbow, Hip, Knee, Ankle }

        /// <summary>
        /// One joint, as the game builds it: the child turns about the parent's X (flex, which may be lopsided), its
        /// own Y (twist) and Z (side), each within its range. A swing-twist cone becomes three ranges here, which is
        /// close enough for a tumble. Angles in radians, in the rider's (right-handed) sense.
        /// </summary>
        public sealed class Joint
        {
            public string Name;
            public int Parent, Child;
            public Vec Anchor; // in the parent's frame
            public double FlexMin, FlexMax, Twist, SideBend;
            public bool Hinge;
            public Gain Gain;
        }

        public static readonly Joint[] Joints = BuildJoints();

        static Joint[] BuildJoints()
        {
            var j = new System.Collections.Generic.List<Joint>
            {
                new() { Name = "lumbar", Parent = Pelvis, Child = Torso, Anchor = new Vec(0, LumbarY, 0), FlexMin = (17.5 - 42.5) * Deg, FlexMax = (17.5 + 42.5) * Deg, Twist = 40 * Deg, SideBend = 30 * Deg, Gain = Gain.Lumbar },
                new() { Name = "neck", Parent = Torso, Child = Head, Anchor = new Vec(0, TorsoLen, 0), FlexMin = (-5 - 55) * Deg, FlexMax = (-5 + 55) * Deg, Twist = 75 * Deg, SideBend = 40 * Deg, Gain = Gain.Neck },
            };
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? 1 : -1;
                var o = side == 0 ? LUpperArm : RUpperArm;
                var l = side == 0 ? "l" : "r";
                j.Add(new Joint { Name = l + "shoulder", Parent = Torso, Child = o, Anchor = new Vec(sign * Skeleton.Clavicle, TorsoLen, 0), FlexMin = (-55 - 115) * Deg, FlexMax = (-55 + 115) * Deg, Twist = 80 * Deg, SideBend = 85 * Deg, Gain = Gain.Shoulder });
                j.Add(new Joint { Name = l + "elbow", Parent = o, Child = o + 1, Anchor = new Vec(0, -Skeleton.UpperArm, 0), FlexMin = -145 * Deg, FlexMax = 0, Hinge = true, Gain = Gain.Elbow });
                j.Add(new Joint { Name = l + "hip", Parent = Pelvis, Child = o + 2, Anchor = new Vec(sign * Skeleton.Hip, 0, 0), FlexMin = (-52.5 - 67.5) * Deg, FlexMax = (-52.5 + 67.5) * Deg, Twist = 37.5 * Deg, SideBend = 35 * Deg, Gain = Gain.Hip });
                j.Add(new Joint { Name = l + "knee", Parent = o + 2, Child = o + 3, Anchor = new Vec(0, -Skeleton.Thigh, 0), FlexMin = 0, FlexMax = 140 * Deg, Hinge = true, Gain = Gain.Knee });
                // Boot cuff: a stiff spring holding the shin 15 degrees forward over the ski (spec.mjs BOOT).
                j.Add(new Joint { Name = l + "ankle", Parent = o + 3, Child = o + 4, Anchor = new Vec(0, -Skeleton.Shin, 0), FlexMin = (-15 - 20) * Deg, FlexMax = (-15 + 10) * Deg, Hinge = true, Gain = Gain.Ankle });
            }
            return j.ToArray();
        }

        /// <summary>Where the binding holds the ski under the foot, in the foot's frame.</summary>
        public static readonly Vec BindingAnchor = new(0, -0.10, 0);

        public struct Gains { public double K, C, Cap; public Gains(double k, double c, double cap) { K = k; C = c; Cap = cap; } }

        static readonly Gains[] Tracking = { new(2200, 220, 350), new(220, 22, 50), new(450, 45, 100), new(300, 30, 70), new(2000, 160, 350), new(2000, 130, 450), new(690, 75, 400) };
        static readonly Gains[] Limp = { new(35, 7, 40), new(18, 1.5, 20), new(5, 1.5, 20), new(2, 0.8, 15), new(15, 4, 35), new(8, 2, 25), new(690, 75, 400) };

        /// <summary>applyMotorGains: the muscles at blend t, 0 holding the pose and 1 limp.</summary>
        public static Gains GainsAt(Gain g, double t)
        {
            Gains a = Tracking[(int)g], b = Limp[(int)g];
            return new Gains(a.K + (b.K - a.K) * t, a.C + (b.C - a.C) * t, a.Cap + (b.Cap - a.Cap) * t);
        }

        /// <summary>protectiveTargets: arms forward, chin tucked, a slight curl. The child's turn from its rest
        /// against the parent, per joint (null where the joint is a hinge; see <see cref="ProtectiveAngle"/>).</summary>
        public static Quat ProtectiveTarget(Joint j)
        {
            switch (j.Name)
            {
                case "lumbar": return Axis(Vec.UnitX, 15 * Deg);
                case "neck": return Axis(Vec.UnitX, 20 * Deg);
                case "lshoulder": return Axis(Vec.UnitX, -55 * Deg) * Axis(Vec.UnitZ, -15 * Deg);
                case "rshoulder": return Axis(Vec.UnitX, -55 * Deg) * Axis(Vec.UnitZ, 15 * Deg);
                case "lhip": case "rhip": return Axis(Vec.UnitX, -30 * Deg);
                default: return Axis(Vec.UnitX, ProtectiveAngle(j));
            }
        }

        public static double ProtectiveAngle(Joint j) =>
            j.Name.EndsWith("elbow") ? -75 * Deg : j.Name.EndsWith("knee") ? 45 * Deg : j.Name.EndsWith("ankle") ? -15 * Deg : 0;

        public static Quat Axis(Vec axis, double angle)
        {
            var h = angle / 2;
            var s = Math.Sin(h);
            return new Quat(axis.X * s, axis.Y * s, axis.Z * s, Math.Cos(h));
        }

        // --- seeding (skier.mjs seedRagdoll) ---

        public struct BodyState { public Vec Pos, Vel, AngVel; public Quat Rot; }

        static Vec ToVec(V3 a) => new(a.X, a.Y, a.Z);
        static Vec Dir(V3[] J, int a, int b) => (ToVec(J[a]) - ToVec(J[b])).Normalized;
        static Vec Square(Vec v, Vec n) => (v - n * v.Dot(n)).Normalized;
        static Quat Frame(Vec y, Vec xHint)
        {
            var x = Square(xHint, y);
            return Quat.FromBasis(x, y, x.Cross(y));
        }

        /// <summary>
        /// seedRagdoll: each part laid where the posed body has it, the whole thing leaving at the rider's velocity and
        /// pitching over the way it fell. J is the posed body (rider metres); bodies are filled in segment order.
        /// </summary>
        public static void Seed(V3[] J, RiderState s, RideEvent crash, double tumble, BodyState[] bodies)
        {
            var hipsX = Dir(J, Skeleton.LHip, Skeleton.RHip);
            var spineY = Dir(J, Skeleton.Neck, Skeleton.Pelvis);
            var shouldersX = Dir(J, Skeleton.LShoulder, Skeleton.RShoulder);
            var pelvis = ToVec(J[Skeleton.Pelvis]);
            bodies[Pelvis].Pos = pelvis; bodies[Pelvis].Rot = Frame(Square(spineY, hipsX), hipsX);
            bodies[Torso].Pos = pelvis + spineY * LumbarY; bodies[Torso].Rot = Frame(spineY, shouldersX);
            bodies[Head].Pos = ToVec(J[Skeleton.Neck]); bodies[Head].Rot = Frame(Dir(J, Skeleton.HeadJ, Skeleton.Neck), shouldersX);
            for (var side = 0; side < 2; side++)
            {
                var o = side == 0 ? LUpperArm : RUpperArm;
                int sh = side == 0 ? Skeleton.LShoulder : Skeleton.RShoulder, el = side == 0 ? Skeleton.LElbow : Skeleton.RElbow,
                    wr = side == 0 ? Skeleton.LWrist : Skeleton.RWrist, hip = side == 0 ? Skeleton.LHip : Skeleton.RHip,
                    kn = side == 0 ? Skeleton.LKnee : Skeleton.RKnee, an = side == 0 ? Skeleton.LAnkle : Skeleton.RAnkle, toe = side == 0 ? Skeleton.LToe : Skeleton.RToe;
                bodies[o].Pos = ToVec(J[sh]); bodies[o].Rot = Frame(Dir(J, sh, el), shouldersX);
                bodies[o + 1].Pos = ToVec(J[el]); bodies[o + 1].Rot = Frame(Dir(J, el, wr), shouldersX);
                bodies[o + 2].Pos = ToVec(J[hip]); bodies[o + 2].Rot = Frame(Dir(J, hip, kn), hipsX);
                bodies[o + 3].Pos = ToVec(J[kn]); bodies[o + 3].Rot = Frame(Dir(J, kn, an), hipsX);
                var z = Dir(J, toe, an);
                var y = Square(Dir(J, kn, an), z);
                var rot = Quat.FromBasis(y.Cross(z), y, z);
                bodies[o + 4].Pos = ToVec(J[an]); bodies[o + 4].Rot = rot;
                bodies[o + 5].Pos = ToVec(J[an]) + y * -0.1; bodies[o + 5].Rot = rot;
            }

            var v = ToVec(s.V);
            var left = new Vec(Math.Cos(s.Yaw), 0, -Math.Sin(s.Yaw));
            var fwd = new Vec(Math.Sin(s.Yaw), 0, Math.Cos(s.Yaw));
            var speed = v.Length;
            var w = new Vec(0, s.Grounded ? s.YawRate : s.SpinRate, 0);
            // Fast falls go over and over: about half the speed a wheel that size would turn at.
            var roll = Math.Min(9, Math.Max(1, speed * 0.5 * tumble));
            var reason = crash?.Reason;
            if (reason == "backslap") w += left * -roll;
            else if (reason == "sideways" || reason == "spun") w += fwd * (roll * Math.Sign(s.Beta != 0 ? s.Beta : 1));
            else if (reason == "tree" || reason == "wall") w += left * (roll * 0.5);
            else w += left * roll;
            if (!s.Grounded) w += left * -s.PitchRate;
            var into = crash != null && crash.HasNormal ? -(v.X * crash.Nx + v.Z * crash.Nz) : 0;
            var hit = into > 0;
            // Over something low the body goes on: it is pitched by what holds its feet, not by a wheel's roll.
            var trip = hit && Trips(crash);
            if (hit) w = new Vec(0, w.Y * .5, 0);
            var feet = Math.Min(bodies[LFoot].Pos.Y, bodies[RFoot].Pos.Y) - .1;
            for (var i = 0; i < Count; i++)
            {
                var vi = v + w.Cross(bodies[i].Pos - pelvis);
                var wi = w;
                if (hit)
                {
                    // The skis stay; the boots come out of them, and the legs are only dragged back as they go.
                    var held = (trip && i != LSki && i != RSki ? .6 : 1) * Held(bodies[i].Pos.Y + (i == Torso ? spineY.Y * .25 : 0) - feet, trip ? crash.Top : double.PositiveInfinity);
                    // What is held stops against it; the rest keeps the speed it had, and rides up over the edge.
                    vi += new Vec(crash.Nx * into * held, trip ? Math.Min(3, .24 * into) * (1 - .5 * held) : 0, crash.Nz * into * held);
                    // Over it, head first: the turn the held feet put into the body above them.
                    if (trip) wi += new Vec(-crash.Nz, 0, crash.Nx) * Math.Min(9, .55 * into);
                }
                bodies[i].Vel = vi;
                bodies[i].AngVel = wi;
            }
        }

        /// <summary>Lower than this over the feet (metres, the bottom of the ribs) a thing takes the legs out and the body goes over it.</summary>
        public const double Chest = 1.3;

        /// <summary>
        /// Whether a crash into something is a trip (a fence, a rail, a stump: the legs stop and the body goes on over the top)
        /// rather than a slam (a trunk, a wall: all of it stops). Playtest 11: "I just hit a fence and bounced off, instead of
        /// getting flying across it and swinging my upper body over the fence."
        /// </summary>
        public static bool Trips(RideEvent crash) => crash != null && crash.HasNormal && crash.Top > 0 && crash.Top < Chest;

        /// <summary>
        /// How much of its speed into the thing a part <paramref name="up"/> metres over the feet loses at once, when the
        /// thing's top is <paramref name="top"/> over them. Under the top, all of it but a little give; over it, none. Against
        /// something taller the feet and skis get there first and the body follows, to stop on it by itself.
        /// </summary>
        public static double Held(double up, double top)
        {
            if (double.IsInfinity(top)) return .8 - .35 * Math.Min(1, Math.Max(0, up / 1.5));
            var t = Math.Min(1, Math.Max(0, (top - .12 - up) / .6));
            return .95 * t * t * (3 - 2 * t);
        }

        // --- the bindings ---

        /// <summary>What a binding lets go at: a twist or a lean on the boot (newton metres) and a straight pull (newtons), as a
        /// binding set for a strong skier does.</summary>
        public const double ReleaseTorque = 190, ReleaseForce = 2600;
        /// <summary>A knock shorter than this (s) is ridden out, as a real binding's spring does.</summary>
        public const double ReleaseHold = .012;
        /// <summary>In a yardsale everything is knocked loose far sooner.</summary>
        public const double YardsaleRelease = .35;

        /// <summary>The strain on a binding, 1 where it lets go.</summary>
        public static double Strain(double torque, double force, bool yardsale) =>
            (torque / ReleaseTorque + force / ReleaseForce) / (yardsale ? YardsaleRelease : 1);

        /// <summary>bodiesToRigJoints: the 17 joints the rig draws, from where the parts lie.</summary>
        public static void RigJoints(BodyState[] b, V3[] J)
        {
            V3 At(int seg, Vec local)
            {
                var p = b[seg].Pos + b[seg].Rot.Rotate(local);
                return new V3(p.X, p.Y, p.Z);
            }
            J[Skeleton.Pelvis] = At(Pelvis, Vec.Zero);
            J[Skeleton.Neck] = At(Torso, new Vec(0, TorsoLen, 0));
            J[Skeleton.HeadJ] = At(Head, new Vec(0, Skeleton.Head, 0));
            J[Skeleton.LShoulder] = At(Torso, new Vec(Skeleton.Clavicle, TorsoLen, 0));
            J[Skeleton.RShoulder] = At(Torso, new Vec(-Skeleton.Clavicle, TorsoLen, 0));
            J[Skeleton.LElbow] = At(LForeArm, Vec.Zero);
            J[Skeleton.RElbow] = At(RForeArm, Vec.Zero);
            J[Skeleton.LWrist] = At(LForeArm, new Vec(0, -Skeleton.ForeArm, 0));
            J[Skeleton.RWrist] = At(RForeArm, new Vec(0, -Skeleton.ForeArm, 0));
            J[Skeleton.LHip] = At(LThigh, Vec.Zero);
            J[Skeleton.RHip] = At(RThigh, Vec.Zero);
            J[Skeleton.LKnee] = At(LShin, Vec.Zero);
            J[Skeleton.RKnee] = At(RShin, Vec.Zero);
            J[Skeleton.LAnkle] = At(LFoot, Vec.Zero);
            J[Skeleton.RAnkle] = At(RFoot, Vec.Zero);
            J[Skeleton.LToe] = At(LFoot, new Vec(0, 0, Skeleton.Foot));
            J[Skeleton.RToe] = At(RFoot, new Vec(0, 0, Skeleton.Foot));
        }

        /// <summary>
        /// tumbleOn: a body going fast down a hill catches and goes over, head then feet. While it still moves quickly
        /// along the snow it is nudged toward turning end over end about the axis square to its travel. Returns the
        /// extra spin to add to every part (about the pelvis), or zero.
        /// </summary>
        public static Vec TumbleKick(Vec pelvisPos, Vec pelvisVel, Vec pelvisAngVel, double groundY, double dt, double tumble, bool water)
        {
            if (!(tumble > 0) || water) return Vec.Zero;
            var sp = JsMath.Hypot(pelvisVel.X, pelvisVel.Z);
            if (sp < 4.5 || pelvisPos.Y - groundY > 1.3) return Vec.Zero;
            var axis = new Vec(pelvisVel.Z / sp, 0, -pelvisVel.X / sp);
            var have = pelvisAngVel.Dot(axis);
            var want = Math.Min(10, 0.5 * sp) * tumble;
            var more = Math.Min(0.25, Math.Max(0, (want - have) * Math.Min(1, 1.1 * dt)));
            return more <= 0 ? Vec.Zero : axis * more;
        }

        /// <summary>clothingFriction: sliding friction of a jacket on snow, lower the faster it goes.</summary>
        public static double ClothingFriction(double speed) => Math.Max(0.25, Math.Min(0.45, 0.40 - 0.01 * (speed - 5)));

        public const double AirDensity = 1.05;

        /// <summary>applyAero, ragdoll: each part's box drag (Cd 1).</summary>
        public static Vec Drag(Segment seg, Vec v)
        {
            var spd = v.Length;
            if (seg.IsSki || spd < 1e-4) return Vec.Zero;
            return v * (-0.5 * AirDensity * seg.DragArea * spd);
        }

        // --- snow under the body (skier.mjs RAG_GROOMED / RAG_POWDER, snow bodyInSnow) ---

        public struct SnowType { public double K, N, Rho0, RhoF, Depth, CD; public bool Soft; }

        static readonly SnowType RagGroomed = new() { K = 220, N = 1.3, Rho0 = 420, RhoF = 800, Depth = 0.06, CD = 2, Soft = true };
        static readonly SnowType RagPowder = new() { K = 30, N = 1.6, Rho0 = 110, RhoF = 500, Depth = 0.4, CD = 2, Soft = true };

        /// <summary>createLocalTerrain's loose depth: what lies on top of the firm base the heightfield is.</summary>
        public static double LooseDepth(SnowAt s) => s.Ice > 0 ? 0 : Lerp(Math.Min(RagPowder.Depth, Math.Max(0.1, s.Depth)), RagGroomed.Depth, s.Firm);

        public static SnowType SnowTypeAt(double firm, double ice, double depth)
        {
            if (ice > 0.5) return default; // ice: no soft layer
            var t = firm >= 0.96 ? RagGroomed : new SnowType { K = Lerp(RagPowder.K, RagGroomed.K, firm), N = RagPowder.N, Rho0 = RagPowder.Rho0, RhoF = RagPowder.RhoF, CD = 2, Soft = true };
            t.Depth = Math.Max(0.02, depth);
            return t;
        }

        /// <summary>
        /// bodyInSnow: a part pushed into the soft layer is held up by it (Bekker bearing on its footprint, firm once the
        /// snow is packed) and ploughs through it (drag on its frontal area). groundY is the firm base under it, n the
        /// slope normal there. Returns the force, newtons.
        /// </summary>
        public static Vec BodyInSnow(SnowType snow, double groundY, Vec n, Vec pos, Vec vel, double dragArea, bool attachedFoot, double mass, double dt)
        {
            if (!snow.Soft || !(snow.Depth > 0) || !(snow.K > 0)) return Vec.Zero;
            var zFirst = snow.Depth - (pos.Y - groundY);
            if (zFirst <= 0) return Vec.Zero;
            var buried = Math.Min(1, Math.Max(0, zFirst / 0.35));
            var frontal = dragArea * buried * (attachedFoot ? 0.35 : 1);
            var footprint = attachedFoot ? 0 : dragArea;
            var zRaw = snow.Depth - (pos.Y - groundY) * n.Y;
            if (zRaw <= 0) return Vec.Zero;
            var zMax = snow.RhoF > snow.Rho0 ? snow.Depth * (1 - snow.Rho0 / snow.RhoF) : snow.Depth;
            var zIn = Math.Min(zRaw, zMax);
            var vs = vel.Dot(n);
            var p = snow.K * 1000 * Math.Pow(zIn, snow.N);
            var pm = vs < 0 && snow.RhoF > snow.Rho0 ? snow.Rho0 * vs * vs / (1 - snow.Rho0 / snow.RhoF) : 0;
            var stiffness = snow.N * p * footprint / zIn;
            var bearing = Math.Max(0, (p + pm) * footprint - 2 * Math.Sqrt(stiffness * mass) * vs);
            if (zRaw > zMax)
            {
                var kLock = 0.25 * mass / (dt * dt);
                bearing += Math.Max(0, kLock * (zRaw - zMax) - Math.Sqrt(kLock * mass) * vs);
            }
            var drag = 0.5 * snow.CD * snow.Rho0 * vel.Length * frontal;
            return n * bearing - vel * drag;
        }

        // --- open water (playtest 2: not in skier.mjs, where a body lies on the lake as on ice) ---

        /// <summary>How far under the surface of open water the bottom is, for a body (metres).</summary>
        public const double LakeDepth = 1.6;
        /// <summary>A body is a little denser than water: what of its weight the water holds up once it is under.</summary>
        const double Afloat = 0.85;
        /// <summary>Water's hold on a moving body, per second: slow enough sinking, quickly stopped sliding.</summary>
        const double WaterDamp = 3.2;

        /// <summary>
        /// A part <paramref name="under"/> metres below the surface of open water (negative: above it): held up by most of
        /// its weight once under (so it sinks, slowly) and its motion damped. Returns the force, newtons.
        /// </summary>
        public static Vec InWater(double under, Vec vel, double mass, double gravity)
        {
            if (!(under > -0.1)) return Vec.Zero;
            var wet = Math.Min(1, Math.Max(0, (under + 0.1) / 0.3));
            return new Vec(0, Afloat * mass * gravity * wet, 0) - vel * (WaterDamp * mass * wet);
        }

        // --- loose gear after a yardsale (skier.mjs GEAR) ---

        public sealed class Gear { public string Name; public bool Hat; public Vec Half; public double Mass, Radius; }

        public static readonly Gear[] Yardsale =
        {
            new() { Name = "lpole", Half = new Vec(0.012, 0.575, 0.012), Mass = 0.25, Radius = 0.05 },
            new() { Name = "rpole", Half = new Vec(0.012, 0.575, 0.012), Mass = 0.25, Radius = 0.05 },
            new() { Name = "hat", Hat = true, Half = new Vec(0.125, 0.065, 0.135), Mass = 0.15, Radius = 0.14 },
        };

        /// <summary>stampRagdoll's parts and how wide a dent each leaves (metres).</summary>
        public static readonly (int seg, double radius)[] Dents =
        {
            (Pelvis, 0.26), (Torso, 0.28), (Head, 0.15), (LForeArm, 0.08), (RForeArm, 0.08), (LShin, 0.1), (RShin, 0.1),
        };

        static double Lerp(double a, double b, double t) => a + (b - a) * t;
    }

    /// <summary>
    /// The ground a ragdoll falls on (skier.mjs createLocalTerrain): a 96 m square heightfield of the firm base under
    /// the loose snow, centred on (OX, OZ), with the snow's firmness, ice and loose depth beside it. It samples a few
    /// rows at a time so a frame never waits on it.
    /// </summary>
    public sealed class RagdollPatch
    {
        public const int N = 72;
        public const double Size = 96, Half = Size / 2, Step = Size / (N - 1);
        public const double RecenterDist = 26;

        public readonly float[] Height = new float[N * N], Firm = new float[N * N], Ice = new float[N * N], Depth = new float[N * N];
        /// <summary>Over open water: the water's surface above OY (metres); NaN elsewhere. The ground there is the lake's
        /// bottom, <see cref="Ragdoll.LakeDepth"/> under it, so a body goes in rather than lying on the water.</summary>
        public readonly float[] Water = new float[N * N];
        public double OX, OY, OZ;
        public int Rows { get; private set; } = N;
        public bool Ready => Rows >= N;

        const double M = Units.Metre;

        /// <summary>Start sampling around (ox, oz), mountain units.</summary>
        public void Begin(SkierGround ground, double ox, double oz)
        {
            OX = ox;
            OZ = oz;
            OY = ground.SurfaceY(ox, oz);
            Rows = 0;
            column = 0;
        }

        int column;

        /// <summary>Sample up to <paramref name="rows"/> more rows. True when the patch is whole.</summary>
        public bool Sample(SkierGround ground, int rows)
        {
            for (var n = 0; n < rows * N && Rows < N; n++) SampleOne(ground);
            return Ready;
        }

        /// <summary>One more point of it: what a frame samples is by the clock, and a row can be more than it has.</summary>
        public void SampleOne(SkierGround ground)
        {
            int iz = Rows, ix = column;
            double mx = OX + (-Half + ix * Step) * M, mz = OZ + (-Half + iz * Step) * M;
            var k = iz * N + ix;
            var s = ground.SnowAtMountain(mx, mz);
            Firm[k] = (float)s.Firm;
            Ice[k] = (float)s.Ice;
            Depth[k] = (float)Ragdoll.LooseDepth(s);
            var y = (ground.SurfaceY(mx, mz) - OY) / M;
            // Frozen lakes and the ice round an open one hold a body up as before; open water does not.
            var open = ground.World != null && ground.WaterAt(mx, mz, out _) == Ski.Sim.World.Ponds.Water.Open;
            Water[k] = open ? (float)y : float.NaN;
            Height[k] = (float)(open ? y - Ragdoll.LakeDepth : y - Depth[k]);
            if (++column < N) return;
            column = 0;
            Rows++;
        }

        double Grid(float[] g, double lx, double lz)
        {
            var u = Math.Min(N - 1.0001, Math.Max(0, (lx + Half) / Step));
            var v = Math.Min(N - 1.0001, Math.Max(0, (lz + Half) / Step));
            int i = (int)u, j = (int)v;
            double fu = u - i, fv = v - j;
            var row = j * N + i;
            double a = g[row] + (g[row + 1] - g[row]) * fu, b = g[row + N] + (g[row + N + 1] - g[row + N]) * fu;
            return a + (b - a) * fv;
        }

        /// <summary>The surface of open water at (lx, lz) above OY in metres, or NaN when there is none (nearest sample).</summary>
        public double WaterAt(double lx, double lz)
        {
            var i = (int)Math.Round(Math.Min(N - 1, Math.Max(0, (lx + Half) / Step)));
            var j = (int)Math.Round(Math.Min(N - 1, Math.Max(0, (lz + Half) / Step)));
            return Water[j * N + i];
        }

        /// <summary>The firm base at (lx, lz), metres from the centre, height above OY in metres.</summary>
        public double HeightAt(double lx, double lz) => Grid(Height, lx, lz);

        public Vec NormalAt(double lx, double lz)
        {
            const double e = Step * 1.5;
            return new Vec((HeightAt(lx - e, lz) - HeightAt(lx + e, lz)) / (2 * e), 1, (HeightAt(lx, lz - e) - HeightAt(lx, lz + e)) / (2 * e)).Normalized;
        }

        public Ragdoll.SnowType SnowAt(double lx, double lz) => Ragdoll.SnowTypeAt(Grid(Firm, lx, lz), Grid(Ice, lx, lz), Grid(Depth, lx, lz));

        /// <summary>True when (x, z) in the rider's metres lies far enough inside to tumble on.</summary>
        public bool Holds(double x, double z, double margin) => Ready && JsMath.Hypot(x - OX / M, z - OZ / M) < Half - margin;
    }
}
