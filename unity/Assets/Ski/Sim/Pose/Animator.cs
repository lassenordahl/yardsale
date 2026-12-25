using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Pose
{
    /// <summary>A race gate about to be met (mountain/skier.mjs gateCue): reach then block. Kind "slalom" or "gs".</summary>
    public struct GateCue
    {
        public double W, Punch;
        public bool Right, Over;
        public string Kind;
    }

    /// <summary>
    /// ride/animate.mjs createAnimator: what the body is doing from what the rider is doing. Picks library poses, blends
    /// them, then fixes the legs so both skis run parallel and each foot reaches its snow. Joints come out in the stance
    /// frame (+x the skier's left, +y off the snow, +z where the skis point, origin between the ankles), metres.
    /// No allocation per update: blends go through a fixed pool.
    /// </summary>
    public sealed class Animator
    {
        public const double AnkleHeight = 0.11;
        static readonly double[] Width = { 0.2, 0.42 };
        const double Lead = 0.32, Stand = 0.62, HeadUp = 0.85;
        static readonly double[] LeanMax = { 0.42, 1.15 };
        const double Leg = Skeleton.Thigh + Skeleton.Shin;
        static readonly int[] Upper = { Skeleton.Pelvis, Skeleton.LHip, Skeleton.RHip, Skeleton.Neck, Skeleton.HeadJ, Skeleton.LShoulder, Skeleton.RShoulder,
            Skeleton.LElbow, Skeleton.RElbow, Skeleton.LWrist, Skeleton.RWrist };
        static readonly int[] Trunk = { Skeleton.Neck, Skeleton.HeadJ, Skeleton.LShoulder, Skeleton.RShoulder, Skeleton.LElbow, Skeleton.RElbow,
            Skeleton.LWrist, Skeleton.RWrist };

        sealed class Style { public string[] Neutral, Init, Apex, Release; }
        static readonly Style Race = new()
        {
            Neutral = new[] { "15s", "48s" }, Init = new[] { "18m", "09m", "10m" },
            Apex = new[] { "16", "11", "12", "19m", "21m", "13m", "22m", "14m" }, Release = new[] { "20" },
        };
        static readonly Style AllMountain = new()
        {
            Neutral = new[] { "41s", "45s", "49s", "48s", "50s" }, Init = new[] { "46", "36", "47m", "18m" },
            Apex = new[] { "38", "43", "12", "16" }, Release = new[] { "37", "20" },
        };
        static readonly Style Powder = new()
        {
            Neutral = new[] { "07s", "03s", "01s" }, Init = new[] { "05", "42", "46" }, Apex = new[] { "02", "43", "38" }, Release = new[] { "06", "07m", "03" },
        };
        static Style StyleOf(string id) => id == "race" ? Race : id == "powder" ? Powder : AllMountain;

        const string KStand = "49s", KTuck = "40s", KCrouch = "31s", KTakeoff = "26", KSlide = "04m", KPush = "23", KBackseat = "06";
        static readonly string[] KLand = { "27", "32" }, KAir = { "33", "29", "35" };
        static readonly string[] KSkate = { "24", "41s", "51m", "41s", "51", "41s", "24m", "41s" };
        static readonly string[] GateSlalom = { "52", "53" }, GateGs = { "54", "55" };

        readonly PoseLibrary _lib;
        readonly PoseData[] _pool = new PoseData[12];
        int _used;
        PoseData _shown;
        readonly PoseData _shownStore = new();
        int _turn, _airPick, _landPick;
        bool _wasTurning, _airSide, _wasGrounded = true;
        double _release, _lastEdge;
        readonly Vec[] _scratch = new Vec[Skeleton.JointCount];

        /// <summary>The joints of the last update, stance frame.</summary>
        public readonly Vec[] J = new Vec[Skeleton.JointCount];
        /// <summary>How far the upper body was lowered to keep the legs in reach, plus the squat.</summary>
        public double Drop;

        public Animator(PoseLibrary library)
        {
            _lib = library;
            for (var i = 0; i < _pool.Length; i++) _pool[i] = new PoseData();
        }

        static double Smooth(double a, double b, double x) { var t = Math.Min(1, Math.Max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }
        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static string Pick(string[] list, int i) => list[((i % list.Length) + list.Length) % list.Length];

        PoseData Get(string key, bool right)
        {
            if (right && _lib.Mirrors.TryGetValue(key, out var m)) return m;
            if (_lib.Poses.TryGetValue(key, out var p)) return p;
            return _lib.Poses["15s"];
        }

        PoseData Blend(PoseData a, PoseData b, double t) => _pool[_used++].Blend(a, b, t);

        PoseData Target(RiderState s, string style, in GateCue? cue)
        {
            var S = StyleOf(style);
            var deep = Clamp(s.Sink / 0.2, 0, 1);
            var St = deep > 0.5 && style != "powder" ? Powder : S;
            var right = s.Edge > 0 || (Math.Abs(s.Edge) < 0.02 && s.TurnSign > 0);
            var moving = Smooth(1.2, 5, s.Speed);

            if (!s.Grounded)
            {
                if (Math.Abs(s.SpinRate) > 1.5) _airSide = s.SpinRate < 0;
                PoseData pop = Get(KTakeoff, false), air = Get(Pick(KAir, _airPick), _airSide);
                var t = Smooth(0.05, 0.3, s.AirTime);
                var pa = Blend(pop, air, t);
                if (s.Tuck > 0.05) pa = Blend(pa, Get(KAir[0], false), s.Tuck * 0.8);
                return pa;
            }

            var neutral = Blend(Get(KStand, false), Get(Pick(St.Neutral, _turn >> 1), false), moving);
            var pose = neutral;
            var I = Math.Abs(s.Edge) * (0.35 + 0.65 * moving);
            if (I > 0.02)
            {
                PoseData init = Get(Pick(St.Init, _turn), right), apex = Get(Pick(St.Apex, _turn), right);
                pose = I < 0.4 ? Blend(neutral, init, I / 0.4) : Blend(init, apex, (I - 0.4) / 0.6);
            }
            if (_release > 0.02) pose = Blend(pose, Get(Pick(St.Release, _turn), !right), _release * 0.55 * moving);
            if (s.Slide > 0.03 || s.Skid > 0.25)
            {
                var side = s.Beta > 0;
                pose = Blend(pose, Get(KSlide, side), Math.Max(s.Slide, (s.Skid - 0.25) * 0.8) * (0.4 + 0.6 * moving));
            }
            if (s.Pushing > 0.03)
            {
                var ph = s.SkatePhase / (Math.PI * 2) * 2;
                var i = (int)Math.Floor(ph) * 2;
                var u = ph - Math.Floor(ph);
                PoseData a = Get(Pick(KSkate, i), false), b = Get(Pick(KSkate, i + 1), false), c = Get(Pick(KSkate, i + 2), false);
                var sk = u < 0.55 ? Blend(a, b, Smooth(0.25, 0.55, u)) : Blend(b, c, Smooth(0.55, 1, u));
                pose = Blend(pose, sk, s.Pushing * (1 - s.Slide));
            }
            if (s.Poling > 0.03) pose = Blend(pose, Get(KPush, false), s.Poling * 0.9);
            if (s.Tuck > 0.02) pose = Blend(pose, Get(s.CrouchTime > 0 ? KCrouch : KTuck, false), s.Tuck * 0.9);
            if (s.LandT < 0.4) pose = Blend(pose, Get(Pick(KLand, _landPick), false), (1 - Smooth(0.08, 0.4, s.LandT)) * 0.85);
            if (s.Stumble > 0 || Math.Abs(s.Backseat) > 0.05)
                pose = Blend(pose, Get(KBackseat, s.TurnSign > 0), Clamp(Math.Max(s.Stumble * 1.2, Math.Abs(s.Backseat)), 0, 0.8));
            if (cue is { } g && g.W > 0.02 && (g.Kind == "slalom" || g.Kind == "gs"))
            {
                var keys = g.Kind == "slalom" ? GateSlalom : GateGs;
                var shape = Blend(Get(keys[0], g.Right), Get(keys[1], g.Right), Clamp(g.Punch, 0, 1));
                pose = Blend(pose, shape, Clamp(g.W, 0, 1) * (g.Over ? 0.5 : 0.92));
            }
            return pose;
        }

        static void PitchAbout(Vec[] j, int[] names, double py, double pz, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            foreach (var k in names)
            {
                double y = j[k].Y - py, z = j[k].Z - pz;
                j[k].Y = py + y * c - z * s;
                j[k].Z = pz + y * s + z * c;
            }
        }

        /// <summary>Turn an arm, as long as it is, toward <paramref name="to"/> (stance frame) by <paramref name="w"/>.</summary>
        void Arm(bool left, Vec to, double w)
        {
            int sh = left ? Skeleton.LShoulder : Skeleton.RShoulder, el = left ? Skeleton.LElbow : Skeleton.RElbow, wr = left ? Skeleton.LWrist : Skeleton.RWrist;
            Vec upper = J[el] - J[sh], fore = J[wr] - J[el];
            double a = upper.Length, b = fore.Length;
            to = to.Normalized;
            upper = (upper * ((1 - w) / a)).AddScaled(to, w).Normalized;
            fore = (fore * ((1 - w) / b)).AddScaled(to, w).Normalized;
            J[el] = J[sh].AddScaled(upper, a);
            J[wr] = J[el].AddScaled(fore, b);
        }

        /// <summary>The snow under a foot: metres it sits above the stance plane, given the foot's stance position. Null in the air.</summary>
        public delegate double FootLift(bool left, Vec ankle);

        /// <summary>update(s, style, dt, footLift, up, cue): advance and fill <see cref="J"/> and <see cref="Drop"/>.</summary>
        public void Update(RiderState s, string style, double dt, FootLift footLift, Vec up, GateCue? cue = null)
        {
            var turning = Math.Abs(s.Edge) > 0.12;
            if (turning && !_wasTurning) _turn++;
            if ((!turning && _wasTurning) || s.Edge * _lastEdge < 0) _release = 1;
            _wasTurning = turning;
            _lastEdge = s.Edge;
            _release = Math.Max(0, _release - dt * 3.2);
            if (s.Grounded != _wasGrounded)
            {
                if (!s.Grounded) { _airPick++; _airSide = s.SpinRate < 0; }
                else _landPick++;
                _wasGrounded = s.Grounded;
            }

            _used = 0;
            var want = Target(s, style, cue);
            var tau = s.Spring > .2 ? 0.045 : !s.Grounded ? 0.1 : s.AskedT < .3 && s.AskedSide != 0 ? 0.05 : s.LandT < 0.3 || (cue is { } c0 && c0.W > 0.3) ? 0.06 : 0.12;
            if (_shown == null) _shown = _shownStore.CopyFrom(want);
            else _shown.Blend(_shown, want, 1 - Math.Exp(-dt / tau));

            var root = Frame.SolveRoot(_shown, _scratch);
            Skeleton.Forward(root, _shown.Local, J);
            var mid = (J[Skeleton.LAnkle] + J[Skeleton.RAnkle]) * 0.5;
            for (var k = 0; k < J.Length; k++) J[k] -= mid;

            var w = J[Skeleton.LAnkle].X - J[Skeleton.RAnkle].X;
            var width = Clamp(Math.Abs(w), Width[0], Width[1]) * (w < 0 ? -1 : 1);
            if (width == 0 || double.IsNaN(width)) width = Width[0];
            var lead = Clamp(J[Skeleton.LAnkle].Z - J[Skeleton.RAnkle].Z, -Lead, Lead);
            var lift = Clamp(J[Skeleton.LAnkle].Y - J[Skeleton.RAnkle].Y, -0.25, 0.25) * (s.Grounded ? 0.35 : 1);
            Vec poseL = J[Skeleton.LAnkle], poseR = J[Skeleton.RAnkle];
            J[Skeleton.LAnkle] = new Vec(width / 2, lift / 2, lead / 2);
            J[Skeleton.RAnkle] = new Vec(-width / 2, -lift / 2, -lead / 2);
            if (s.Grounded && footLift != null)
            {
                J[Skeleton.LAnkle].Y += Clamp(footLift(true, J[Skeleton.LAnkle]), -0.45, 0.5);
                J[Skeleton.RAnkle].Y += Clamp(footLift(false, J[Skeleton.RAnkle]), -0.45, 0.5);
            }

            var squat = s.Grounded ? Clamp((s.Load - 1) * 0.1, -0.03, 0.22) + 0.2 * s.Charge : -0.1 * s.Spring;
            var back = -0.16 * s.Backseat;
            foreach (var k in Upper) { J[k].Y -= squat; J[k].Z += back; }

            if (s.Grounded)
            {
                var pitch = Math.Atan2(up.Z, up.Y);
                PitchAbout(J, Upper, 0, 0, Clamp(Stand * pitch, -0.5, 0.5));
            }
            // Wound up, the arms are drawn back behind the hips; let go, they are flung out and up: what shows from above.
            if (s.Charge > 0) { Arm(true, new Vec(.45, -.35, -.85), .85 * Smooth(0, .8, s.Charge)); Arm(false, new Vec(-.45, -.35, -.85), .85 * Smooth(0, .8, s.Charge)); }
            else if (s.Spring > .02) { Arm(true, new Vec(.8, .6, .15), Smooth(0, .6, s.Spring)); Arm(false, new Vec(-.8, .6, .15), Smooth(0, .6, s.Spring)); }
            var spine = J[Skeleton.Neck] - J[Skeleton.Pelvis];
            var lean = Math.Atan2(spine.Z, spine.Y);
            var most = LeanMax[0] + (LeanMax[1] - LeanMax[0]) * Clamp(Math.Max(s.Tuck, s.Grounded ? 0 : 0.5), 0, 1);
            if (lean > most) PitchAbout(J, Trunk, J[Skeleton.Pelvis].Y, J[Skeleton.Pelvis].Z, -(lean - most) * 0.85);
            {
                var head = J[Skeleton.HeadJ] - J[Skeleton.Neck];
                var len = head.Length;
                head = head.Normalized * (1 - HeadUp);
                head.X += HeadUp * up.X;
                head.Y += HeadUp * up.Y;
                head.Z += HeadUp * (up.Z + 0.12);
                J[Skeleton.HeadJ] = J[Skeleton.Neck].AddScaled(head.Normalized, len);
            }
            double drop = 0;
            for (var side = 0; side < 2; side++)
            {
                var d = J[side == 0 ? Skeleton.LHip : Skeleton.RHip].DistanceTo(J[side == 0 ? Skeleton.LAnkle : Skeleton.RAnkle]);
                if (d > Leg * 0.985) drop = Math.Max(drop, d - Leg * 0.985);
            }
            if (drop > 0) foreach (var k in Upper) J[k].Y -= drop * 1.15;

            for (var side = 0; side < 2; side++)
            {
                int hi = side == 0 ? Skeleton.LHip : Skeleton.RHip, an = side == 0 ? Skeleton.LAnkle : Skeleton.RAnkle;
                int kn = side == 0 ? Skeleton.LKnee : Skeleton.RKnee, to = side == 0 ? Skeleton.LToe : Skeleton.RToe;
                Vec hip = J[hi], ankle = J[an];
                var hint = J[kn] - (side == 0 ? poseL : poseR) + ankle;
                var axis = ankle - hip;
                var d = Math.Min(axis.Length, Leg * 0.999);
                axis = axis.Normalized;
                var a = (Skeleton.Thigh * Skeleton.Thigh - Skeleton.Shin * Skeleton.Shin + d * d) / (2 * d);
                var r = Math.Sqrt(Math.Max(0, Skeleton.Thigh * Skeleton.Thigh - a * a));
                var o = hint - hip;
                o = o.AddScaled(axis, -o.Dot(axis));
                if (o.LengthSq < 1e-6) o = new Vec(0, 0, 1).AddScaled(axis, -axis.Z);
                o = o.Normalized;
                J[kn] = hip.AddScaled(axis, a).AddScaled(o, r);
                J[to] = new Vec(ankle.X, ankle.Y, ankle.Z + Skeleton.Foot);
            }
            Drop = drop + squat;
        }

        public void Reset()
        {
            _shown = null;
            _release = 0;
            _wasTurning = false;
            _wasGrounded = true;
        }
    }
}
