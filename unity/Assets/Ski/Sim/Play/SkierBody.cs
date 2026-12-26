using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;
using Ski.Sim.Pose;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// The skier's body while riding: the animator's joints stood on the
    /// rider's frame in the world, and the skis pressed into the snowfield. Rider metres throughout; the snowfield takes
    /// mountain units. Allocation-free per frame.
    /// </summary>
    public sealed class SkierBody
    {
        const double M = Units.Metre;
        public const double BootAhead = 0.06, SkiBase = 0.1125;

        readonly SkiSession session;
        readonly Animator animator;
        readonly Dictionary<string, SkiMesh> skiMeshes;
        readonly Animator.FootLift footLift;
        readonly RiderState shown = new();

        /// <summary>The joints in the world, rider metres (Skeleton joint order). Valid once <see cref="Posed"/>.</summary>
        public readonly V3[] Joints = new V3[Skeleton.JointCount];
        public bool Posed { get; private set; }

        double proud;
        V3 landSlip;
        bool wasGrounded = true;
        V3 frameO, frameX, frameY, frameZ;
        double footSink;

        // stampRide
        double slipS, outS = 1;
        bool havePrev, havePrevMid;
        SkiEnds prevL, prevR;
        double prevMidX, prevMidZ;
        public double Slip => slipS;

        struct SkiEnds { public double TailX, TailZ, TipX, TipZ, MidX, MidZ; }

        public SkierBody(SkiSession session, PoseLibrary library, Dictionary<string, SkiMesh> skiMeshes)
        {
            this.session = session;
            animator = new Animator(library);
            this.skiMeshes = skiMeshes;
            footLift = FootLiftAt;
        }

        double Height(double x, double z) => session.Ground.SurfaceY(x * M, z * M) / M;

        V3 World(Vec v) => new(
            frameO.X + frameX.X * v.X + frameY.X * v.Y + frameZ.X * v.Z,
            frameO.Y + frameX.Y * v.X + frameY.Y * v.Y + frameZ.Y * v.Z,
            frameO.Z + frameX.Z * v.X + frameY.Z * v.Y + frameZ.Z * v.Z);

        double FootLiftAt(bool left, Vec a)
        {
            var w = World(new Vec(a.X, 0, a.Z));
            return (Height(w.X, w.Z) - footSink + Animator.AnkleHeight - w.Y) * frameY.Y;
        }

        /// <summary>A fresh start: the next pose snaps to its target.</summary>
        public void Reset()
        {
            animator.Reset();
            Posed = false;
            havePrev = havePrevMid = false;
            landSlip = V3.Zero;
            proud = 0;
        }

        /// <summary>poseRide(dt).</summary>
        public void Pose(double dt, string style)
        {
            var s = session.S;
            session.BodyFrame(out var o, out var x, out var y, out var z);
            if (s.Grounded)
            {
                proud += (Math.Max(0, Height(s.P.X, s.P.Z) - s.P.Y - 0.22) - proud) * (1 - Math.Exp(-dt / 0.05));
                o.Y += proud;
                if (!wasGrounded && Posed)
                {
                    var a = Joints[Skeleton.LAnkle];
                    var b = Joints[Skeleton.RAnkle];
                    landSlip = new V3((a.X + b.X) / 2 - o.X, (a.Y + b.Y) / 2 - o.Y, (a.Z + b.Z) / 2 - o.Z);
                }
                var k = Math.Exp(-dt / 0.07);
                landSlip = new V3(landSlip.X * k, landSlip.Y * k, landSlip.Z * k);
                o = new V3(o.X + landSlip.X, o.Y + landSlip.Y, o.Z + landSlip.Z);
            }
            wasGrounded = s.Grounded;
            frameO = o; frameX = x; frameY = y; frameZ = z;
            footSink = s.Sink - s.Hop;

            // Ducking under a rope is drawn as a tuck; the rider itself carries on as it was.
            var state = s;
            if (session.Duck > 0.02)
            {
                Copy(s, shown);
                shown.Tuck = Math.Max(s.Tuck, session.Duck);
                shown.CrouchTime = 0;
                shown.Charge = 0;
                state = shown;
            }
            GateCue? cue = null;
            if (session.GateW > 0) cue = new GateCue { W = session.GateW, Punch = session.GatePunch, Right = session.GateRight, Over = session.GateOver, Kind = session.GateKind };
            animator.Racing = session.Rider.Tune.Legs > 0;
            animator.Update(state, style, dt, s.Grounded ? footLift : null, new Vec(x.Y, y.Y, z.Y), cue);
            for (var i = 0; i < Skeleton.JointCount; i++) Joints[i] = World(animator.J[i]);
            Posed = true;
        }

        static void Copy(RiderState a, RiderState b)
        {
            b.Grounded = a.Grounded; b.Speed = a.Speed; b.Edge = a.Edge; b.TurnSign = a.TurnSign; b.Sink = a.Sink; b.Slide = a.Slide; b.Skid = a.Skid;
            b.Beta = a.Beta; b.Pushing = a.Pushing; b.SkatePhase = a.SkatePhase; b.Poling = a.Poling; b.Tuck = a.Tuck; b.CrouchTime = a.CrouchTime; b.Charge = a.Charge; b.Spring = a.Spring; b.AskedSide = a.AskedSide; b.AskedT = a.AskedT;
            b.LandT = a.LandT; b.Landing = a.Landing; b.FirstOff = a.FirstOff; b.PlantT = a.PlantT; b.PlantSide = a.PlantSide; b.Hop = a.Hop; b.TurnT = a.TurnT; b.LastTurn = a.LastTurn; b.Rhythm = a.Rhythm; b.Stumble = a.Stumble; b.Backseat = a.Backseat; b.SpinRate = a.SpinRate; b.Legs = a.Legs; b.YawRate = a.YawRate; b.Snow = a.Snow; b.Hard = a.Hard; b.AirTime = a.AirTime; b.Load = a.Load;
        }

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>
        /// How far the lowest part of the figure is over <paramref name="snow"/> (the drawn snow, metres), as it is drawn:
        /// the soles of the skis while riding, whatever lies lowest in a fall.
        /// </summary>
        public double Clearance(Func<double, double, double> snow, V3 lead)
        {
            if (!session.WipedOut)
            {
                double Sole(int joint) { var a = Joints[joint]; return a.Y + lead.Y - Animator.AnkleHeight - snow(a.X + lead.X, a.Z + lead.Z); }
                return Math.Min(Sole(Skeleton.LAnkle), Sole(Skeleton.RAnkle));
            }
            var low = double.PositiveInfinity;
            for (var i = 0; i < Skeleton.JointCount; i++) low = Math.Min(low, Joints[i].Y - .08 - snow(Joints[i].X, Joints[i].Z));
            return low;
        }

        /// <summary>stampRide(dt), the marks in the snow (the spray it throws is the view's, from the same state).</summary>
        public void Stamp(double dt, SkiDef ski)
        {
            var s = session.S;
            var snowfield = session.Snowfield;
            if (!s.Grounded || !Posed || s.Hop > .05)
            {
                havePrev = havePrevMid = false;
                return;
            }
            var soft = Clamp(s.Sink / 0.3, 0, 1);
            var going = Clamp((s.Speed - 0.6) / 1.9, 0, 1);
            slipS += (Math.Abs(Math.Sin(s.Beta)) * going - slipS) * (1 - Math.Exp(-dt / 0.09));
            var slip = slipS;
            if (slip > 0.2) { var sg = Math.Sign(s.Beta); if (sg != 0) outS = sg; }
            else if (Math.Abs(s.Edge) > 0.1) outS = Math.Sign(s.Edge);
            var o = outS;
            var depthM = Clamp(s.Sink / Math.Max(0.5, s.N.Y) + 0.012 + 0.022 * Math.Abs(s.Edge) * Clamp(s.Load, 0, 2) * (1 - soft), 0.012, 0.58);
            var clean = Ski.Sim.Snow.RunTrack.Clean(s);
            var halfU = Lerp(ski.Waist, ski.Widest, soft) * 0.5 * M * Lerp(1, 0.4, clean);
            // Playtest 14: a carve leaves two clean lines that can be seen: as wide as the snow's grain can draw, and cut in.
            if (session.Rider.Tune.Legs > 0)
            {
                halfU = Math.Max(halfU, Lerp(0, 0.046 * M, clean));
                depthM += 0.045 * clean;
            }
            var packed = Clamp(0.3 + soft * 0.5 + s.Skid * 0.25 + (session.Rider.Tune.Legs > 0 ? 0.6 * clean : 0), 0.25, 1);
            double lx = Math.Cos(s.Yaw) * o, lz = -Math.Sin(s.Yaw) * o;
            var thrownM = Clamp(s.Sink * (0.3 + 0.55 * slip) + 0.1 * s.Skid + 0.03 * Math.Abs(s.Edge) * (1 - soft), 0, 0.34) * going * (1 - clean);
            var box = skiMeshes[ski.Id];
            var pileHalf = Math.Max(halfU * 1.4, 0.07 * M);
            for (var side = 0; side < 2; side++)
            {
                var a = Joints[side == 0 ? Skeleton.LAnkle : Skeleton.RAnkle];
                var t = Joints[side == 0 ? Skeleton.LToe : Skeleton.RToe];
                double hx = t.X - a.X, hz = t.Z - a.Z, hl = Maths.Hypot(hx, hz);
                if (hl == 0) hl = 1;
                double ax = hx / hl, az = hz / hl;
                SkiEnds cur;
                cur.TailX = (a.X + ax * (BootAhead + box.MinX)) * M; cur.TailZ = (a.Z + az * (BootAhead + box.MinX)) * M;
                cur.TipX = (a.X + ax * (BootAhead + box.MaxX * 1.02)) * M; cur.TipZ = (a.Z + az * (BootAhead + box.MaxX * 1.02)) * M;
                cur.MidX = (a.X + ax * BootAhead) * M; cur.MidZ = (a.Z + az * BootAhead) * M;
                var prev = havePrev ? (side == 0 ? prevL : prevR) : cur;
                double Across(double px, double pz, double qx, double qz) => Math.Abs((qx - px) * az - (qz - pz) * ax);
                var swept = Math.Max(Across(prev.TailX, prev.TailZ, cur.TailX, cur.TailZ), Across(prev.TipX, prev.TipZ, cur.TipX, cur.TipZ));
                var steps = (int)Clamp(Math.Ceiling(swept / Math.Max(halfU * 0.9, snowfield.TexelU)), 1, 24);
                for (var k = 1; k <= steps; k++)
                {
                    var f = (double)k / steps;
                    snowfield.Press(Lerp(prev.TailX, cur.TailX, f), Lerp(prev.TailZ, cur.TailZ, f), Lerp(prev.TipX, cur.TipX, f), Lerp(prev.TipZ, cur.TipZ, f),
                        halfU, depthM, packed, 1 - clean);
                }
                if (s.Sink > 0.14) snowfield.Press(prev.MidX, prev.MidZ, cur.MidX, cur.MidZ, 0.1 * M, s.Sink - 0.09, 0.3, 1);
                if (thrownM > 0.008)
                {
                    var reach = halfU + pileHalf * 0.9 + slip * ski.Length * 0.45 * M;
                    var both = soft > 0.35 && slip < 0.25;
                    for (var wi = 0; wi < (both ? 2 : 1); wi++)
                    {
                        var w = wi == 0 ? 1 : -0.7;
                        double ox = lx * reach * Math.Sign(w), oz = lz * reach * Math.Sign(w);
                        snowfield.Pile(prev.MidX + ox, prev.MidZ + oz, cur.MidX + ox, cur.MidZ + oz, pileHalf, thrownM * Math.Abs(w), 0.12 + thrownM);
                    }
                }
                if (side == 0) prevL = cur; else prevR = cur;
            }
            havePrev = true;
            double midX = (prevL.MidX + prevR.MidX) / 2, midZ = (prevL.MidZ + prevR.MidZ) / 2;
            if (s.Sink > 0.2 && havePrevMid)
            {
                var deepM = s.Sink - 0.2;
                snowfield.Press(prevMidX, prevMidZ, midX, midZ, 0.34 * M, 0.06 + deepM * 0.9, 0.25, 1);
                for (var w = 1; w >= -1; w -= 2)
                {
                    double ox = lx * 0.62 * M * w, oz = lz * 0.62 * M * w;
                    snowfield.Pile(prevMidX + ox, prevMidZ + oz, midX + ox, midZ + oz, 0.2 * M, (0.05 + deepM * 0.5) * going * (w > 0 ? 1 : 0.6), 0.3);
                }
            }
            prevMidX = midX; prevMidZ = midZ; havePrevMid = true;
            session.Spray?.Ride(dt, s, slip, o, new(prevL.TailX, prevL.TailZ, prevL.TipX, prevL.TipZ), new(prevR.TailX, prevR.TailZ, prevR.TipX, prevR.TipZ), session.WorldPosition()); // M8-lights hook: stampRide's snow in the air
        }
    }
}
