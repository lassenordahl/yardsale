using System;
using System.Collections.Generic;

namespace Ski.Sim.Ride
{
    /// <summary>
    /// Where the skier is, how fast, which way the skis point, and whether they are still
    /// standing. An authored model, not a simulation: every behaviour reads its numbers from <see cref="Feel"/> and the
    /// ski from <see cref="Skis"/>. It owns the trajectory while the skier rides; the ragdoll takes over once it says
    /// crashed. The order of operations matters: runs match the goldens.
    /// </summary>
    public sealed class Rider
    {
        public const double RideDt = 1.0 / 120;
        const double DEG = Math.PI / 180;
        const double TAU = Math.PI * 2;

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Lerp(double a, double b, double t) => a + (b - a) * t;
        static double Smooth(double a, double b, double x) { var t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
        static double Wrap(double a) { a = (a + Math.PI) % TAU; if (a < 0) a += TAU; return a - Math.PI; }
        static double Toward(double cur, double target, double dt, double tau) => cur + (target - cur) * (1 - Math.Exp(-dt / Math.Max(1e-4, tau)));
        static double Sign(double x) => Maths.Sign(x);

        // Skis bridge small bumps: the surface they follow is the mean under their length.
        static readonly double[] FOOT = { -0.7, -0.35, 0, 0.35, 0.7 };
        static readonly double[] FOOT_W = { 0.12, 0.22, 0.32, 0.22, 0.12 };

        readonly IRideTerrain terrain;
        readonly IAirGuide airGuide;
        Feel F;
        SkiDef K;
        double acc;
        List<RideEvent> events = new();
        bool brushed;

        public readonly RiderState State = new();
        RiderState s => State;

        public Rider(IRideTerrain terrain, Feel feel = null, SkiDef ski = null)
        {
            this.terrain = terrain;
            airGuide = terrain as IAirGuide;
            F = U = feel ?? Feel.Defaults();
            K = ski ?? Skis.AllMountain;
        }

        // Playtest 2: the feel panel edits U; the rider rides F, which is U itself under the baseline and U paced
        // (RideTuning.Apply, into a kept instance) otherwise.
        Feel U;
        readonly Feel paced = new();
        public RideTuning Tune = RideTuning.Baseline;
        /// <summary>The feel numbers as set (the feel panel's); <see cref="Effective"/> is what is ridden.</summary>
        public Feel Feel { get => U; set => F = U = value; }
        public Feel Effective => F;
        bool Tuned => !ReferenceEquals(Tune, RideTuning.Baseline);
        public SkiDef Ski { get => K; set => K = value; }

        double Footprint(double x, double z, double yaw)
        {
            double sx = Math.Sin(yaw), cz = Math.Cos(yaw);
            double h = 0;
            for (var i = 0; i < FOOT.Length; i++) h += FOOT_W[i] * terrain.Height(x + sx * FOOT[i] * Tune.Span, z + cz * FOOT[i] * Tune.Span);
            return h;
        }

        static void SlopeFrame(V3 n, double yaw, out V3 f, out V3 l)
        {
            var h0 = new V3(Math.Sin(yaw), 0, Math.Cos(yaw));
            var d = V3.Dot(h0, n);
            f = V3.Unit(new V3(h0.X - n.X * d, h0.Y - n.Y * d, h0.Z - n.Z * d));
            l = V3.Cross(n, f);
        }

        // Only the tilt across the direction of travel is eased (s.NEase holds it); the pitch along it is felt
        // at once, so a kicker still kicks and a roll-over still drops away. h = 0 reads without advancing.
        V3 EasedNormal(V3 raw, double h)
        {
            var tau = F.RidgeEase;
            var vh = Maths.Hypot(s.V.X, s.V.Z);
            double tx = vh > 1 ? s.V.X / vh : Math.Sin(s.Yaw), tz = vh > 1 ? s.V.Z / vh : Math.Cos(s.Yaw);
            double along = raw.X * tx + raw.Z * tz, across = raw.X * tz - raw.Z * tx;
            if (!(tau > 0) || !s.HasNEase) { s.NEase = across; s.HasNEase = true; return raw; }
            double eased;
            if (h > 0) eased = s.NEase = Lerp(s.NEase, across, 1 - Math.Exp(-h / tau));
            else eased = s.NEase;
            return V3.Unit(new V3(tx * along + tz * eased, raw.Y, tz * along - tx * eased));
        }

        // Playtest 2: deep snow deeper, and its depth felt along the path over Tune.PowderBlend metres, so riding from
        // packed snow into powder (or out) sinks and slows over a few metres instead of in one step.
        SnowAt Felt(SnowAt snow, double h)
        {
            var target = Tune.Deepen(snow.Depth);
            if (Tune.PowderBlend > 0 && s.HasFelt)
            {
                var go = Math.Max(1, Maths.Hypot(s.V.X, s.V.Z)) * h;
                s.FeltDepth += (target - s.FeltDepth) * (1 - Math.Exp(-go / Tune.PowderBlend));
            }
            else { s.FeltDepth = target; s.HasFelt = true; }
            snow.Depth = s.FeltDepth;
            return snow;
        }

        // Playtest 2, race ski: once a carve is taking the skis round past the fall line, hold some of its turn back,
        // so the end of the turn does not hook on across the hill. Turning toward the fall line (initiation) is untouched.
        double HookDamp(V3 n, double wCarve)
        {
            if (!Tune.RaceHook || K.Ride.Hook <= 0) return 1;
            var slope = Maths.Hypot(n.X, n.Z);
            if (slope < 0.03) return 1;
            var off = Wrap(Math.Atan2(n.X, n.Z) - s.Yaw);
            if (wCarve * off >= 0) return 1;
            return 1 - K.Ride.Hook * Smooth(50 * DEG, 95 * DEG, Math.Abs(off)) * Smooth(0.03, 0.15, slope);
        }

        public void Crash(string reason) => Crash(reason, null);

        void Crash(string reason, RideEvent extra)
        {
            if (s.Crashed) return;
            s.Crashed = true;
            s.CrashReason = reason;
            var speed = V3.Len(s.V);
            var e = extra ?? new RideEvent();
            e.Type = RideEvent.Crash;
            e.Reason = reason;
            e.Speed = speed;
            e.Yardsale = speed > F.Yardsale || reason == "rock" || ((reason == "tree" || reason == "wall") && speed > F.Yardsale * 0.6);
            events.Add(e);
        }

        bool Solids()
        {
            if (!terrain.HasSolids) return false;
            if (!terrain.Collide(s.P, 0.22, out var hit)) { brushed = false; return false; }
            var into = -(s.V.X * hit.Nx + s.V.Z * hit.Nz);
            if (hit.Soft)
            {
                // Something small enough to ski through: it costs speed and balance, once.
                if (!brushed && (into > 1 || (hit.Depth == 0 && s.Speed > 2)))
                {
                    var keep = hit.Keep; // a sapling, a buried top, a stick: skied through
                    s.V = new V3(s.V.X * keep, s.V.Y * keep, s.V.Z * keep);
                    if (s.Grounded && keep < 0.9) s.Stumble = Math.Max(s.Stumble, F.StumbleTime * 0.6);
                    events.Add(new RideEvent { Type = RideEvent.Brush, Kind = hit.Kind });
                }
                brushed = true;
                return false;
            }
            if (into > F.TreeCrash)
            {
                Crash(string.IsNullOrEmpty(hit.Kind) ? "tree" : hit.Kind, new RideEvent { Nx = hit.Nx, Nz = hit.Nz, HasNormal = true, Top = hit.Top });
                return true;
            }
            s.P.X += hit.Nx * hit.Depth;
            s.P.Z += hit.Nz * hit.Depth;
            if (into > 0)
            {
                s.V.X += hit.Nx * into;
                s.V.Z += hit.Nz * into;
            }
            return false;
        }

        bool Charges => Tune.ChargeGain > 0;

        /// <summary>What a crouch held that long jumps with, as a share of a full pop.</summary>
        double PopPower(double held)
        {
            var t = Math.Min(1, held / F.PopCharge);
            return Charges ? Lerp(RideTuning.ChargeLeast, Tune.ChargeGain, t) : 0.4 + 0.6 * t;
        }

        /// <summary>A jump's event, and the spring the body shows.</summary>
        void Popped(double power, double side = 0, bool late = false)
        {
            events.Add(new RideEvent { Type = RideEvent.Pop, Power = power, Side = side, Late = late });
            if (Charges) s.Spring = Math.Min(1, power);
            s.Jumped = true;
        }

        // What comes with every turn is told with events used over again, so that linking turns makes no garbage. They are read the
        // frame they happen; sixteen on, they are somebody else's.
        readonly RideEvent[] often = new RideEvent[16];
        int oftenAt;

        void Often(string type, double side, double power)
        {
            var e = often[oftenAt = (oftenAt + 1) % often.Length] ??= new RideEvent();
            (e.Type, e.Side, e.Power) = (type, side, power);
            events.Add(e);
        }

        /// <summary>The turn a one-legged push throws, toward <paramref name="side"/> (+1 the skier's right).</summary>
        void WindUp(double side, double power, double split)
        {
            // How much air is there to turn in? Follow the flight ahead until it meets the snow.
            double T = 0, pull = Charges ? Tune.PopPull : 1;
            for (var t = 0.05; t < 4; t += 0.05)
            {
                T = t;
                if (s.P.Y + s.V.Y * t - 0.5 * F.AirGravity * pull * t * t < terrain.Rough(s.P.X + s.V.X * t, s.P.Z + s.V.Z * t)) break;
            }
            // The skier winds up for the turn the air allows: a full turn if there is room (a half
            // on skis that land switch), wound a little harder when it is tight. With no room for
            // either it is a shifty: the skis are thrown out and come back.
            if (Tune.AirHand > 0)
            {
                // Once round, or twice for a foot held well back, and only where a body can: thrown out and back otherwise.
                double most = Tune.AirSpin, time = Math.Max(.3, .9 * T - .3);
                double round = split > .55 && 2 * TAU < most * time ? 2 * TAU : TAU < most * time ? TAU : K.Ride.SwitchOk && Math.PI < most * time ? Math.PI : 0;
                s.SpinRate = -side * (round != 0 ? Clamp(round / time, 2.4, most) : 1.6);
                if (round == 0) return;
                s.SpinMomentum = s.SpinRate;
                s.SpinGoal = round;
                s.Tricked = true;
                return;
            }
            double rate = F.FlickSpin * K.Ride.Spin * (0.6 + 0.4 * power), reach = rate * 1.3 * T;
            double goal = reach > TAU * Tune.SpinRoom ? TAU : K.Ride.SwitchOk && reach > Math.PI * Tune.SpinRoom ? Math.PI : 0;
            // One leg well after the other (playtest 15): twice round, if there is the air for that.
            if (split > .55 && reach * 1.5 > 2 * TAU * Tune.SpinRoom) (goal, rate) = (2 * TAU, rate * 1.6);
            if (goal != 0)
            {
                // Twice round has to be done with before the skis are squared up to land (from .45 s out).
                var spin = goal > TAU ? goal / Math.Max(.3, .9 * T - .55) : goal / (0.8 * T) / 1.3;
                s.SpinMomentum = -side * Clamp(spin, rate * 0.5, rate * 1.5);
                s.SpinRate = s.SpinMomentum;
                s.SpinGoal = goal;
                s.Tricked = true;
            }
            else s.SpinRate = -side * Math.Min(rate, 2.6);
        }

        void BeginAir(V3 f)
        {
            s.Hop = s.HopV = 0;
            s.Grounded = false;
            s.AirTime = 0;
            landIn = 9;
            looked = 0;
            (turnedAt, tippedAt, oweYaw, owePitch) = (double.NaN, 0, 0, 0);
            s.SpinRate = s.YawRate * F.SpinCarry;
            s.ArmSpin = s.ArmFlip = false;
            s.Tricked = false;
            s.SpinMomentum = 0;
            s.Floaty = s.V.Y > 0.8;
            s.Pitch = Math.Asin(Clamp(f.Y, -1, 1));
            s.PitchRate = 0;
            s.SpinTotal = 0;
            s.FlipTotal = 0;
            s.Edge *= 0.5;
            s.Skid = 0;
            s.PipeSide = 0;
            events.Add(new RideEvent { Type = RideEvent.Takeoff, Speed = V3.Len(s.V) });
        }

        void Ground(in RideInput input, double h)
        {
            double x = s.P.X, z = s.P.Z;
            // Over a ridge or a side-hill crest the slope changes in a step. The skis roll onto the new
            // pitch over a moment (ridgeEase), so a turn across one is one arc and not two with a jolt between.
            var n = EasedNormal(terrain.Normal(x, z), h);
            SlopeFrame(n, s.Yaw, out var f, out var l);
            var snow = terrain.Snow(x, z);
            if (Tuned) snow = Felt(snow, h);
            s.N = n;
            s.Snow = snow;
            // Bare rock grabs the bases: at any real speed that is the end of the run. Flatter rock is skidded
            // down instead, with little steering (RockSkid).
            var rockSkid = snow.Rock > 0.5 ? RockSkid.Amount(n.Y) : 0;
            s.RockSkid = rockSkid;
            if (snow.Rock > 0.5)
            {
                s.RockT += h;
                // A scrape across the edge of an outcrop is survived; staying on it is not.
                if (RockSkid.Throws(rockSkid, s.RockT, V3.Len(s.V), F.RockCrash)) { Crash("rock"); return; }
            }
            else s.RockT = 0;

            // Travel stays in the snow plane.
            var vn = V3.Dot(s.V, n);
            var vt = new V3(s.V.X - n.X * vn, s.V.Y - n.Y * vn, s.V.Z - n.Z * vn);
            var vf = V3.Dot(vt, f);
            var vl = V3.Dot(vt, l);
            var speed = V3.Len(vt);
            var beta = speed > 0.3 ? Math.Atan2(vl, vf) : 0;
            s.Speed = speed;
            s.Beta = beta;
            // Thrown into the back seat by a landing: no steering at all until the skier is back over the skis.
            double control = s.LockT > 0 ? 0 : s.Stumble > 0 ? 0.5 : 1;
            if (rockSkid > 0) control *= RockSkid.Steering(rockSkid);

            // --- jump: a flick. Both legs push straight up off the snow; one leg pushes less and, being
            // off-centre, twists the body round: the spin it starts is kept until the landing (see air).
            if (input.Jump && s.Stumble <= 0)
            {
                double side = input.JumpSide, power = Clamp(input.JumpPower, 0.3, 1);
                // Flicked out of a crouch: what was charged goes into it.
                if (Charges && s.CrouchTime > 0.05) power = Math.Max(power, PopPower(s.CrouchTime));
                var pop = F.PopSpeed * K.Ride.Pop * power * (side != 0 ? F.OneLegPop : 1);
                s.V = new V3(vt.X + n.X * pop, vt.Y + n.Y * pop, vt.Z + n.Z * pop);
                Popped(power, side);
                s.CrouchTime = 0;
                BeginAir(f);
                s.ArmSpin = s.ArmFlip = s.Floaty = true;
                if (side != 0)
                {
                    WindUp(side, power, 0);
                }
                return;
            }

            // --- pop: crouch, then let go ---
            if (input.Crouch) s.CrouchTime += h;
            else if (input.LetDown) s.CrouchTime = 0;
            else if (s.CrouchTime > 0)
            {
                var held = s.CrouchTime;
                s.CrouchTime = 0;
                if (held > 0.05)
                {
                    var power = PopPower(held);
                    var pop = F.PopSpeed * K.Ride.Pop * power;
                    s.V = new V3(vt.X + n.X * pop, vt.Y + n.Y * pop, vt.Z + n.Z * pop);
                    Popped(power, input.OffSide);
                    BeginAir(f);
                    s.ArmSpin = s.ArmFlip = s.Floaty = true; // a jump you meant: what you are holding counts
                    if (input.OffSide != 0) WindUp(input.OffSide, 1, input.Split);
                    return;
                }
            }

            // --- edge ---
            var edgeTarget = s.Steer * (1 - s.Slide) * control;
            var rolling = Math.Abs(edgeTarget) > Math.Abs(s.Edge) && edgeTarget * s.Edge >= 0;
            // Asked for the other edge while still on this one: on firm snow the skis are thrown across under
            // the body in one move (the faster the tighter the last arc was), not eased flat and then rolled over.
            var crossing = edgeTarget * s.Edge < 0 ? snow.Firm * Math.Min(1, Math.Abs(edgeTarget)) : 0;
            var edgeWas = s.Edge;
            // Changing edges on packed snow: not while the skis are being got back under the body after a landing or in a slide.
            var smooth = snow.Firm > .5 && s.LandT > .5 && s.Stumble <= 0 && s.Slide < .1 && Math.Abs(beta) < .3;
            s.Edge = Toward(s.Edge, edgeTarget, h, SoftBy(K.Ride.SoftRoll) * Lerp(rolling ? F.EdgeIn / K.Ride.EdgeQuick : F.EdgeOut / (Tune.RaceHook ? K.Ride.Release : 1), F.EdgeCross / K.Ride.EdgeQuick, crossing) / bite);
            if (smooth && Tune.EdgeMost > 0) s.Edge = edgeWas + Clamp(s.Edge - edgeWas, -Tune.EdgeMost * h, Tune.EdgeMost * h);
            var engage = Smooth(0.04, 0.3, Math.Abs(s.Edge));
            // On rails: a ski laid on its edge on packed snow, not being slid. Its sidecut alone decides the arc,
            // it does not drift off its line, and it answers at once.
            var rail = F.Rails * snow.Firm * engage * (1 - s.Slide) * (s.Stumble > 0 ? 0 : 1);
            // A race ski is laid further over than a wide one can be, so its arc tightens further below its sidecut.
            var edgeDeg = Math.Min(80, F.EdgeMaxDeg * K.Ride.EdgeMax);
            var radius = Math.Max(2.5, K.Radius * F.RadiusScale * SoftBy(K.Ride.SoftArc) * Math.Cos(Math.Abs(s.Edge) * edgeDeg * DEG)) * (1 - 0.45 * s.Hard);
            // No two metres of snow are quite the same: the edge holds a hair more here, a hair less there.
            var grain = Tune.Grain > 0 ? Tune.Grain * Grain(x, z) * Smooth(2, 7, speed) : 0;
            radius *= 1 + .8 * grain;
            // Hiking: held on purpose when nearly stopped. Lasts while it is held and the skier stays slow.
            var hiking = input.Hike && s.Stumble <= 0 && s.Slide < 0.3 && speed < (s.Hiking > 0.5 ? F.HikeSpeed + 2.5 : 2.2);
            // Letting go ends the climb: no skating on up the hill until the skis have come back round.
            if (!hiking && s.WasHiking) s.Rest = true;
            if (f.Y <= 0) s.Rest = false;
            s.WasHiking = hiking;
            s.Hiking = Toward(s.Hiking, hiking ? 1 : 0, h, 0.12);

            // --- which way the skis turn ---
            var softness = Clamp(s.Sink / 0.35, 0, 1);
            // Sideways hold of the snow under an edged ski (m/s²).
            var gripSnow = snow.Ice != 0 ? 0.45 : Lerp(0.82, 1, snow.Firm);
            if (rockSkid > 0) gripSnow = Lerp(gripSnow, RockSkid.Grip, rockSkid);
            var capCarve = Lerp(F.GripFlat, F.GripCarve * K.Ride.Grip * gripSnow * Lerp(1, K.Ride.GroomGrip, snow.Firm) * (1 + 0.7 * s.Hard) * SoftBy(K.Ride.SoftGrip), engage);
            capCarve *= 1 - grain;
            var wCarve = -Sign(s.Edge) * engage * Math.Max(0, vf) / radius;
            if (Tuned) wCarve *= HookDamp(n, wCarve);

            var pf = speed / F.PivotFade;
            var wPivot = -s.Steer * control * (1 + 0.6 * s.Hard) * F.PivotRate * K.Ride.Pivot * (1 - 0.45 * softness * (1 - 0.6 * K.Ride.Float))
                / (1 + pf * pf) * (1 - 0.7 * rail * Smooth(3, 8, speed))
                // Slow skis are not twisted round to point up the hill: only a carve with speed behind it climbs.
                * (hiking ? 1 : 1 - Smooth(0.02, 0.22, f.Y) * (1 - Smooth(4, 8, speed)) * (s.Steer * Wrap(Math.Atan2(n.X, n.Z) - s.Yaw) < 0 ? 0 : 1));
            var idle = (1 - Math.Abs(s.Steer)) * (1 - s.Slide);
            var wAlign = speed > 0.5 ? beta * F.AlignRate * idle * Smooth(0.5, 3, speed) : 0;
            // Just landed close to straight: pulled into line.
            if (s.LandT < 0.35 && Math.Abs(beta) < F.AssistDeg * DEG * 1.6) wAlign += beta * F.AssistRate * (1 - s.Slide);
            double wFall = 0;
            var slope = Maths.Hypot(n.X, n.Z);
            // Nearly stopped and not pointed uphill: let the skis swing down the fall line.
            if (hiking)
            {
                // Step round to face straight up the hill; holding a side aims somewhere else for as long as it is held.
                var off = Wrap(Math.Atan2(-n.X, -n.Z) - s.Yaw);
                if (slope > 0.03 && Math.Abs(s.Steer) < 0.1) wFall = Sign(off) * Math.Min(2.4, Math.Abs(off) * 3);
            }
            else if (speed < 1.2 && slope > 0.03 && ((idle > 0.5 && f.Y <= 0.03) || s.StallT > 0.7 || s.Rest))
            {
                wFall = Wrap(Math.Atan2(n.X, n.Z) - s.Yaw) * F.FallLineSeek * (1 - speed / 1.2) * Math.Min(1, slope * 4);
            }
            var side2 = Math.Abs(s.Steer) > 0.1 ? Sign(s.Steer) : s.TurnSign;
            var betaTarget = side2 * s.Slide * F.SlideAngleDeg * DEG;
            var wSlide = speed > 0.8
                ? Clamp((beta - betaTarget) * F.SlideRate, -F.SlideRate, F.SlideRate) * K.Ride.Pivot
                : wPivot;
            var wTurn = wCarve + wPivot;
            // On rails the arc is never tighter than the edge can hold at this speed: held hard at speed the
            // skis draw the tightest clean arc there is, rather than being wound past it and breaking away.
            if (rail > 0 && speed > 3)
            {
                var most = 0.7 * capCarve * (1 + 0.3 * rail) * Clamp(s.Load, Math.Max(0.25, Tune.Planted * snow.Firm), 1.6) / speed;
                if (Math.Abs(wTurn) > most) wTurn = Lerp(wTurn, Sign(wTurn) * most, rail);
            }
            var wTarget = Lerp(wTurn + wAlign + wFall, wSlide, Smooth(0, 1, s.Slide));
            if (s.Wobble > 0.25) wTarget += Math.Sin(s.T * 23) * Math.Sin(s.T * 7.3) * (s.Wobble - 0.25) * 2.4;
            var rateWas = s.YawRate;
            s.YawRate = Toward(s.YawRate, wTarget, h, F.Swing * K.Ride.Swing * Lerp(1, 0.5, rail) / bite);
            if (smooth && Tune.TurnMost > 0) s.YawRate = rateWas + Clamp(s.YawRate - rateWas, -Tune.TurnMost * h, Tune.TurnMost * h);
            s.Yaw = Wrap(s.Yaw + s.YawRate * h);

            // --- forces, as accelerations in the snow plane ---
            var g = F.Gravity;
            var gt = new V3(g * n.Y * n.X, -g + g * n.Y * n.Y, g * n.Y * n.Z);
            // Going up, the hill takes back less than it gave: momentum carries over rollers.
            {
                var dir = speed > 0.5 ? new V3(vt.X / speed, vt.Y / speed, vt.Z / speed) : f;
                var up = gt.X * dir.X + gt.Y * dir.Y + gt.Z * dir.Z;
                if (up < 0)
                {
                    gt.X -= dir.X * up * (1 - F.ClimbEase);
                    gt.Y -= dir.Y * up * (1 - F.ClimbEase);
                    gt.Z -= dir.Z * up * (1 - F.ClimbEase);
                }
            }
            var a = gt;
            var load = Clamp(s.Load, Math.Max(0.25, Tune.Planted * snow.Firm), 1.6);

            // Sideways: an edged ski pulls travel into line; past its hold it drifts.
            var capSlide = F.SlideBrake * (snow.Ice != 0 ? 0.4 : 1 + 0.9 * softness);
            var cap = Math.Max(Lerp(capCarve, capSlide, s.Slide) * (1 + 0.3 * rail) * load * (s.Stumble > 0 ? 0.6 : 1), hiking ? 20 : 0); // steps hold the hill
            var want = -vl / F.GripTau;
            // A railed ski pulls back onto its line sooner; whether it has let go is judged as it always was.
            var aL = Clamp(-vl / (F.GripTau * Lerp(1, 0.4, rail)), -cap, cap);
            var over = Clamp((Math.Abs(want) - cap) / (cap + 1e-6), 0, 1);
            // Over the snow, there is nothing to hold them and nothing to rub on.
            if (s.Hop > 0) { var clear = Smooth(0, .05, s.Hop); aL *= 1 - .85 * clear; over *= 1 - clear; }
            s.Skid = Toward(s.Skid, over > 0 ? Clamp(Math.Abs(vl) / 4, 0, 1) : 0, h, 0.08);
            // A holding edge only bends the path (no speed lost); a sliding one rubs
            // across the skis and brakes. So the force swings from square to travel
            // toward square to the skis as the hold gives out.
            var rub = Math.Max(s.Slide, over);
            var d = l;
            if (speed > 0.5 && rub < 1)
            {
                var lv = V3.Cross(n, new V3(vt.X / speed, vt.Y / speed, vt.Z / speed));
                d = V3.Unit(new V3(Lerp(lv.X, l.X, rub), Lerp(lv.Y, l.Y, rub), Lerp(lv.Z, l.Z, rub)));
            }
            a.X += d.X * aL; a.Y += d.Y * aL; a.Z += d.Z * aL;

            // A clean carve drives the skis forward out of the turn, as a pumped arc does.
            if (F.CarveDrive > 0 && speed > 2)
            {
                var drive = F.CarveDrive * Lerp(1, K.Ride.GroomDrive, snow.Firm) * Math.Abs(s.Edge) * engage * (1 - rub) * Clamp(load, 0, 1.6);
                if (Tune.CleanDrive > 0)
                {
                    // Held clean, it goes on getting faster: the skis are made to be left on their edge.
                    var clean = snow.Firm * engage * Smooth(.35, .7, Math.Abs(s.Edge)) * (s.Skid < .06 && s.Slide < .05 ? 1 : 0);
                    s.Clean = Toward(s.Clean, clean, h, clean > s.Clean ? .45 : .12);
                    drive *= 1 + Tune.CleanDrive * K.Ride.Clean * s.Clean;
                }
                if (Tune.Pump > 0) drive = (drive + Pumped(h, speed) * snow.Firm) * (1 - 2 * grain);
                // In deep snow what drives them is the snow springing back under a turn made in time with the last.
                if (Tune.Bounce > 0) drive += Tune.Bounce * K.Ride.Rebound * K.Ride.Rebound * s.Rhythm * (1 - Smooth(13.5, 18, speed)) * (1 - snow.Firm) * Math.Abs(s.Edge) * engage * (1 - rub);
                a.X += f.X * drive; a.Y += f.Y * drive; a.Z += f.Z * drive;
            }

            // Along: air, and ploughing through soft snow.
            var drag = Lerp(F.DragUpright, F.DragTuck, s.Tuck) * K.Ride.Glide * speed + F.PowderDrag * s.Sink * SoftBy(K.Ride.Plough) * (1 - .45 * K.Ride.Rebound * s.Rhythm) * (s.Hop > 0 ? .3 : 1);
            a.X -= vt.X * drag; a.Y -= vt.Y * drag; a.Z -= vt.Z * drag;

            // Skating when gravity is not doing the work.
            var gf = V3.Dot(gt, f);
            // Pointed up something too steep to skate: give up and let the skis swing round.
            s.StallT = hiking ? 0 : f.Y > 0.03 && vf < 0.3 ? s.StallT + h : f.Y > 0.03 ? Math.Max(0, s.StallT - h) : 0;
            if (hiking)
            {
                // Herringbone steps: a steady walk the way the skis point, whatever the pitch. Deep snow is slower going.
                s.SkatePhase += h * TAU / 0.7;
                var pace = F.HikeSpeed * (1 - 0.45 * softness) * (0.75 + 0.25 * Math.Abs(Math.Sin(s.SkatePhase)));
                var stepA = Clamp((pace - vf) / 0.25, -14, 14) - gf;
                a.X += f.X * stepA; a.Y += f.Y * stepA; a.Z += f.Z * stepA;
            }
            var pushing = !hiking && !s.Rest && !input.Crouch && s.Slide < 0.2 && s.Stumble <= 0 && vf < F.SkateSpeed && gf < 0.6 && s.StallT < 0.7;
            if (pushing)
            {
                s.SkatePhase += h * TAU / 0.8;
                var push = F.SkatePush * (1 - Math.Max(0, vf) / F.SkateSpeed) * (0.55 + 0.45 * Math.Abs(Math.Sin(s.SkatePhase)));
                a.X += f.X * push; a.Y += f.Y * push; a.Z += f.Z * push;
            }
            s.Pushing = Toward(s.Pushing, pushing || hiking ? 1 : 0, h, 0.15);
            // A double-pole push: both poles planted and driven back, a shove forward that fades with speed.
            if (input.Pole && s.PoleT <= 0 && s.Slide < 0.3 && s.Stumble <= 0) { s.PoleT = 0.6; events.Add(new RideEvent { Type = RideEvent.Pole }); }
            if (s.PoleT > 0)
            {
                if (s.PoleT > 0.32)
                {
                    var shove = (F.PolePush / 0.28) * Math.Max(0, 1 - Math.Max(0, vf) / F.PoleSpeed);
                    a.X += f.X * shove; a.Y += f.Y * shove; a.Z += f.Z * shove;
                }
                s.PoleT -= h;
            }
            s.Poling = Toward(s.Poling, s.PoleT > 0.2 ? 1 : 0, h, 0.08);

            vt = new V3(vt.X + a.X * h, vt.Y + a.Y * h, vt.Z + a.Z * h);

            // Glide friction, which can hold a standing skier still.
            var mu = F.GlideMu * K.Ride.Glide * (snow.Ice != 0 ? 0.6 : Lerp(1.6, 1, snow.Firm)) * g * n.Y;
            if (rockSkid > 0) mu *= Lerp(1, RockSkid.Rub, rockSkid);
            var sp = V3.Len(vt);
            if (sp <= mu * h)
            {
                if (!pushing && !hiking && V3.Len(gt) < mu + (s.Slide > 0.5 ? capSlide : 0.2)) vt = V3.Zero;
            }
            else
            {
                var k = 1 - (mu * h) / sp;
                vt = new V3(vt.X * k, vt.Y * k, vt.Z * k);
            }
            sp = V3.Len(vt);

            // --- losing it ---
            var vStable = F.StableSpeed * K.Ride.Stability * Lerp(1, 0.72 + 0.28 * K.Ride.Float, softness);
            var fast = sp / vStable - 1;
            if (fast > 0) s.Wobble += fast * F.WobbleGain * (1 + 1.5 * s.Skid + 2 * snow.Rough * F.RutPull) * h;
            else s.Wobble -= F.WobbleRecover * (1 - fast) * h;
            // Old ruts and piles knock the skis about as they cross them.
            var rut = snow.Rough * F.RutPull;
            if (rut > 0 && sp > 2) s.YawRate += Math.Sin(s.P.X * 7.3 + s.P.Z * 5.1) * rut * 0.5 * sp * h;
            s.Wobble = Clamp(s.Wobble, 0, 1);
            if (s.Wobble >= 1) { Crash("speed"); return; }
            if (s.RevertT <= 0 && sp > 6 && Math.Abs(beta) > F.SpinOutDeg * DEG && s.Slide < 0.5)
            {
                s.SpinOutT += h;
                if (s.SpinOutT > 0.18) { Crash("spun"); return; }
            }
            else s.SpinOutT = 0;

            // --- follow the snow, or leave it ---
            // The skis leave only when the ground falls away faster than they can be pressed after it,
            // and stays away: legs soak up a ripple or a small roll, so only a real drop or a lip is air.
            if (airGuide != null && airGuide.Launch(s, vt))
            {
                s.V = vt;
                BeginAir(f);
                return;
            }
            if (sp > 1.5 && Gap(x, z, vt, g, 0.05) > 0.012 && Gap(x, z, vt, g, 0.2) > F.Absorb && Gap(x, z, vt, g, 0.12) > F.Absorb * 0.5
                // A groomed roll drops away a little and runs on: the skis stay down on it. Off a kicker the snow is gone.
                && !(Tune.RollMost > 0 && snow.Firm > .6 && Gap(x, z, vt, g, 0.4) < Tune.RollMost))
            {
                s.V = vt;
                BeginAir(f);
                return;
            }
            double nx = x + vt.X * h, nz = z + vt.Z * h;
            // The same eased slope a step on, so crossing a crest does not kick the legs.
            var n2 = EasedNormal(terrain.Normal(nx, nz), 0);
            var into = -V3.Dot(vt, n2);
            var v2 = new V3(vt.X + n2.X * into, vt.Y + n2.Y * into, vt.Z + n2.Z * into);
            var sp2 = V3.Len(v2);
            if (sp2 > 1e-6)
            {
                var keep = (sp2 + (sp - sp2) * F.MomentumKeep) / sp2;
                v2 = new V3(v2.X * keep, v2.Y * keep, v2.Z * keep);
            }
            s.Load = Clamp(Toward(s.Load, 1 + into / h / g, h, 0.09), 0, 3);
            s.P = new V3(nx, Footprint(nx, nz, s.Yaw), nz);
            s.V = v2;

            // --- sink ---
            var floatK = Clamp(K.Ride.Float * (0.3 + 0.7 * Smooth(0, F.PlaneSpeed, sp)) * F.FloatMax, 0, 0.95);
            var sinkTo = snow.Depth * (1 - floatK) * Clamp(s.Load, 0.6, 1.5);
            // A turn stood on goes down into it, whatever the ski: that is what there is to come up from.
            if (Tune.InTheSnow) sinkTo += .34 * K.Ride.Rebound * Soft * s.TurnLoad * Math.Abs(s.Edge);
            // Pressed harder than that in a turn, the last of it comes softly.
            double free = 0.78 * Tune.SinkMost, last = 0.17 * Tune.SinkMost;
            if (Tune.SinkMost > 0 && sinkTo > free) sinkTo = free + last * (1 - Math.Exp(-(sinkTo - free) / last));
            // Deep snow is a spring: pressed into in a turn, it pushes back, and the skis come up through
            // the surface as the turn is let go before settling into the next one.
            var springy = F.PowderBounce * Smooth(0.12, 0.32, snow.Depth);
            if (springy > 0.01)
            {
                var edgeSign = Math.Abs(s.Edge) > 0.12 ? Sign(s.Edge) : 0;
                // The change of edge is the rebound.
                if (edgeSign != 0 && s.SinkSide != 0 && edgeSign != s.SinkSide) s.SinkV -= 1.5 * springy * Smooth(3, 10, sp) * Math.Min(1, s.Sink / 0.12);
                if (edgeSign != 0) s.SinkSide = edgeSign;
                double k = Lerp(70, 95, springy), c = Lerp(17, 4.2, springy);
                if (Tune.InTheSnow)
                {
                    // Slower and rounder: down into it, and up through it to the other side.
                    k *= .62;
                    s.Load = Math.Min(s.Load, Lerp(1, .5, Smooth(.15, 1.1, -s.SinkV)));
                }
                s.SinkV += ((sinkTo - s.Sink) * k - s.SinkV * c) * h;
                s.Sink += s.SinkV * h;
            }
            else
            {
                s.SinkV = 0;
                s.Sink = Toward(s.Sink, sinkTo, h, 0.12);
            }
            if (Tune.SinkMost > 0 && s.Sink > Tune.SinkMost) { s.Sink = Tune.SinkMost; s.SinkV = Math.Min(0, s.SinkV); }
            if (s.Sink > snow.Depth) { s.Sink = snow.Depth; s.SinkV = Math.Min(0, s.SinkV); }
            if (s.Sink < 0) { s.Sink = 0; s.SinkV = Math.Max(0, s.SinkV); }
            if (Tune.Bounce > 0) Bounces(h, sp, snow);

            Solids();
        }

        /// <summary>The snow's own unevenness at a place (-1..1, metres): broad patches with smaller ones on them.</summary>
        static double Grain(double x, double z) =>
            .55 * Math.Sin(.61 * x + 1.7 * Math.Sin(.23 * z)) * Math.Cos(.37 * z) + .45 * Math.Sin(1.3 * z - .83 * x + 2);

        double arcSide, arcT, arcBest, pump;

        /// <summary>The push out of one carve into the next: as much as the arc just left was clean, and long enough to be one.</summary>
        double Pumped(double h, double speed)
        {
            var side = Math.Abs(s.Edge) > .12 ? Sign(s.Edge) : 0;
            if (side != 0 && side != arcSide)
            {
                pump = arcBest * Smooth(.35, .8, arcT) * (1 - Smooth(2.2, 3.5, arcT));
                (arcSide, arcT, arcBest) = (side, 0, 0);
            }
            arcT += h;
            arcBest = Math.Max(arcBest, s.Clean);
            if (s.Skid > .15 || s.Slide > .1) arcBest = pump = 0;
            pump *= Math.Exp(-h / .35);
            return Tune.Pump * K.Ride.Clean * pump * (1 - Smooth(20, 30, speed));
        }

        // How much the snow under the skis is deep and loose (0..1), as a turn in it feels.
        double Soft => Tune.Bounce > 0 ? Smooth(.13, .34, s.Snow.Depth) * (1 - s.Snow.Firm) : 0;
        double SoftBy(double much) => much == 1 ? 1 : 1 + (much - 1) * Soft;

        /// <summary>A turn that suits the next (s), and what is too short or too long to be one.</summary>
        const double TurnShort = .28, TurnGood = .5, TurnLong = 1.35, TurnOver = 2.2;

        /// <summary>
        /// Powder turns. A turn presses the skis down and the snow is packed under them; let go into the next in time, it throws them back up,
        /// over the snow to the other side. It takes turns of a length, one as long as the last, each pressed: that is <see cref="RiderState.Rhythm"/>.
        /// </summary>
        void Bounces(double h, double sp, in SnowAt snow)
        {
            var soft = Soft;
            s.TurnT += h;
            s.TurnLoad = Math.Min(1, s.TurnLoad + Math.Abs(s.Edge) * Smooth(3, 8, sp) * h / .42);
            if (s.PlantT > 0) s.PlantT -= h;
            var side = Math.Abs(s.Edge) > .12 ? Sign(s.Edge) : 0;
            if (side != 0 && turnSide != 0 && side != turnSide)
            {
                double t = s.TurnT, time = Smooth(TurnShort, TurnGood, t) * (1 - Smooth(TurnLong, TurnOver, t));
                var even = s.LastTurn > 0 ? 1 - .75 * Smooth(.12, .65, Math.Abs(t - s.LastTurn)) : .5;
                var good = time * even * s.TurnLoad * soft * Lerp(.35, 1, K.Ride.Rebound); // a thin ski never quite gets there
                s.Rhythm = good < .25 ? s.Rhythm * .35 : s.Rhythm + (good - s.Rhythm) * .5;
                var up = K.Ride.Rebound * time * s.TurnLoad * soft * (.75 + 1.75 * s.Rhythm);
                if (up > .25 && s.Hop <= 0)
                {
                    if (Tune.InTheSnow) s.SinkV -= up;
                    else (s.HopV, s.Hop) = (up, 1e-4);
                    Often(RideEvent.Rebound, side, Math.Min(1, up / 2.4));
                }
                // The pole goes in for the new turn, on its inside.
                if (soft > .3 && sp > 2.5 && t > TurnShort)
                {
                    s.PlantT = PlantFor;
                    s.PlantSide = side;
                    Often(RideEvent.Plant, side, 0);
                }
                s.LastTurn = t;
                s.TurnT = s.TurnLoad = 0;
            }
            if (side != 0) turnSide = side;
            if (s.TurnT > TurnOver || soft < .05) { s.Rhythm = Toward(s.Rhythm, 0, h, .4); if (s.TurnT > TurnOver) s.LastTurn = 0; }
            if (s.Hop <= 0) return;
            s.HopV -= HopPull * h;
            s.Hop += s.HopV * h;
            // Weightless on the way over, and down into the snow again with what it fell with.
            s.Load = Math.Min(s.Load, Lerp(1, .45, Smooth(0, .1, s.Hop)));
            if (s.Hop > 0) return;
            s.SinkV += -.55 * s.HopV;
            s.Hop = s.HopV = 0;
        }

        public const double PlantFor = .36;
        const double HopPull = 8;
        double turnSide;

        double Gap(double x, double z, V3 vt, double g, double look) =>
            s.P.Y + vt.Y * look - 0.5 * g * F.Stick * look * look - Footprint(x + vt.X * look, z + vt.Z * look, s.Yaw);

        void Air(in RideInput input, double h)
        {
            s.AirTime += h;
            // A pop let go a moment late, just past the lip, still counts.
            if (s.CrouchTime > 0 && s.AirTime < 0.18)
            {
                if (input.Crouch) s.CrouchTime += h;
                else if (input.LetDown) s.CrouchTime = 0;
                else
                {
                    var power = PopPower(s.CrouchTime);
                    if (s.CrouchTime > 0.05)
                    {
                        s.V.Y += F.PopSpeed * K.Ride.Pop * power;
                        Popped(power, input.OffSide, late: true);
                        s.ArmSpin = s.ArmFlip = s.Floaty = true;
                        if (input.OffSide != 0) WindUp(input.OffSide, 1, input.Split);
                    }
                    s.CrouchTime = 0;
                }
            }
            else s.CrouchTime = 0;
            // Tricks are on purpose: a turn or a tuck held through an unplanned bit of air does nothing.
            // Letting go and pressing again in the air, or popping off the lip, is what spins and flips.
            // Only in air worth the name: a launch, or a fall that has gone on a while.
            var real = s.Floaty || s.AirTime > 0.6;
            if (real && Math.Abs(input.Steer) < 0.1) s.ArmSpin = true;
            if (real && Math.Abs(input.Flip) < 0.1) s.ArmFlip = true;
            var hand = Tune.AirHand > 0;
            var steering = s.ArmSpin && Math.Abs(input.Steer) > 0.1;
            var flipping = s.ArmFlip && Math.Abs(input.Flip) > 0.1;
            // How long until the snow? Looked at now and then: it says whether a turn let go of can still be finished.
            landIn -= h;
            if (hand && --looked < 0) { looked = 9; landIn = TimeToSnow(); }
            if (hand && input.Stick)
            {
                // The skier goes with the thumb: what it has pulled since last time is owed, and is turned off as fast as a body can.
                if (double.IsNaN(turnedAt)) (turnedAt, tippedAt) = (input.Turned, input.Tipped);
                double dYaw = (input.Turned - turnedAt) * TAU, dPitch = (input.Tipped - tippedAt) * TAU;
                (turnedAt, tippedAt) = (input.Turned, input.Tipped);
                if (dYaw != 0 || dPitch != 0)
                {
                    s.Tricked = true;
                    if (dYaw != 0) s.SpinMomentum = 0;
                    oweYaw = Clamp(oweYaw + dYaw, -1.05 * TAU, 1.05 * TAU);
                    owePitch = Clamp(owePitch + dPitch, -1.05 * TAU, 1.05 * TAU);
                }
            }
            // Held where it is turned to while a thumb is down, until it is time to land.
            var holding = hand && input.Stick && input.AirHeld && s.Tricked && landIn > Tune.LandReady;
            if (steering || flipping) s.Tricked = true;
            var quick = 1 + 0.35 * s.Tuck;
            var vh = Maths.Hypot(s.V.X, s.V.Z);

            if (steering) { s.SpinRate = Toward(s.SpinRate, -(hand ? steerNow : s.Steer) * F.SpinRate * K.Ride.Spin * quick * (hand ? 1.2 : 1), h, hand ? Tune.AirHand : F.SpinTau); s.SpinMomentum = 0; }
            else if (s.SpinMomentum != 0)
            {
                // A spin thrown at take-off keeps turning (tucking in speeds it up) until the skis come
                // round close to the line of flight after at least most of a turn; then it is stopped there.
                var e = Wrap(Math.Atan2(s.V.X, s.V.Z) - s.Yaw);
                if (K.Ride.SwitchOk && Math.Abs(e) > Math.PI / 2) e = Wrap(e + Math.PI);
                var need = (s.SpinGoal != 0 ? s.SpinGoal : TAU) - 40 * DEG;
                // Out of time: square up from here rather than land across the skis.
                if (hand && landIn < 0.45) s.SpinMomentum = 0;
                else if (Math.Abs(s.SpinTotal) > need && Math.Abs(e) < F.AssistDeg * DEG) s.SpinMomentum = 0;
                else s.SpinRate = Toward(s.SpinRate, s.SpinMomentum * quick, h, 0.1);
            }
            else
            {
                var e = Wrap(Math.Atan2(s.V.X, s.V.Z) - s.Yaw);
                if (K.Ride.SwitchOk && Math.Abs(e) > Math.PI / 2) e = Wrap(e + Math.PI);
                // Close to straight: pulled into line. Otherwise the spin keeps going.
                // With no trick thrown the skis simply follow the flight.
                if (hand && s.Tricked && vh > 1)
                {
                    double most = Tune.AirSpin * quick, to = holding ? oweYaw : Square(e, oweYaw + .12 * s.SpinRate, most);
                    if (!holding) oweYaw = to;
                    s.SpinRate = Toward(s.SpinRate, Clamp(to * AirQuick, -most, most), h, Tune.AirHand);
                    oweYaw -= s.SpinRate * h;
                }
                else if (vh > 1 && Math.Abs(e) < (s.Tricked ? F.AssistDeg : 80) * DEG) s.SpinRate = Toward(s.SpinRate, e * F.AssistRate, h, 0.08);
                else s.SpinRate = Toward(s.SpinRate, 0, h, F.SpinStop);
            }

            var n = airN = terrain.Normal(s.P.X, s.P.Z);
            SlopeFrame(n, s.Yaw, out var sf, out _);
            var slopePitch = Math.Asin(Clamp(sf.Y, -1, 1));
            if (flipping) s.PitchRate = Toward(s.PitchRate, input.Flip * F.FlipRate * quick * (hand ? 1.15 : 1), h, hand ? Tune.AirHand : F.SpinTau);
            else if (hand && s.Tricked)
            {
                double most = Tune.AirFlip * quick, to = holding ? owePitch : Square(Wrap(slopePitch - s.Pitch), owePitch + .12 * s.PitchRate, most);
                if (!holding) owePitch = to;
                s.PitchRate = Toward(s.PitchRate, Clamp(to * AirQuick, -most, most), h, Tune.AirHand);
                owePitch -= s.PitchRate * h;
            }
            else
            {
                var e = Wrap(slopePitch - s.Pitch);
                if (Math.Abs(e) < 50 * DEG) s.PitchRate = Toward(s.PitchRate, e * F.AssistRate * 0.8, h, 0.1);
                else s.PitchRate = Toward(s.PitchRate, 0, h, F.SpinStop);
            }
            s.Yaw = Wrap(s.Yaw + s.SpinRate * h);
            s.Pitch = Wrap(s.Pitch + s.PitchRate * h);
            s.SpinTotal += s.SpinRate * h;
            s.FlipTotal += s.PitchRate * h;
            airGuide?.GuideAir(s, h);

            // A jump you launched (popped, or thrown upward by a lip) floats; rolling off a drop just falls.
            s.V.Y -= (s.Floaty ? F.AirGravity * (s.Jumped ? Tune.PopPull : 1) : F.DropGravity) * h;
            var k = 1 - F.AirDrag * h;
            s.V.X *= k; s.V.Z *= k;
            s.P = new V3(s.P.X + s.V.X * h, s.P.Y + s.V.Y * h, s.P.Z + s.V.Z * h);
            s.Speed = V3.Len(s.V);
            s.Sink = Toward(s.Sink, 0, h, 0.1);
            s.Load = Toward(s.Load, 0, h, 0.08);
            if (Solids()) return;

            var hs = Footprint(s.P.X, s.P.Z, s.Yaw);
            if (s.P.Y <= hs) Land(hs);
        }

        void Land(double hs)
        {
            double x = s.P.X, z = s.P.Z;
            var n = terrain.Normal(x, z);
            var snow = terrain.Snow(x, z);
            var vn = V3.Dot(s.V, n);
            if (vn > 0.4) { s.P.Y = hs; return; } // still rising off the lip
            // The heavy pull that brings a rolled-off drop back to the snow is not how hard it lands.
            var impact = Math.Max(0, -vn) * (s.Floaty ? s.Jumped ? 1 / Math.Sqrt(Tune.PopPull) : 1 : Math.Sqrt(F.AirGravity / F.DropGravity));
            s.Jumped = false;
            var vt = new V3(s.V.X - n.X * vn, s.V.Y - n.Y * vn, s.V.Z - n.Z * vn);
            var sp = V3.Len(vt);
            var total = V3.Len(s.V);

            var yawErr = Wrap(s.Yaw - Math.Atan2(vt.X, vt.Z));
            var sw = false;
            if (K.Ride.SwitchOk && Math.Abs(yawErr) > Math.PI / 2) { yawErr = Wrap(yawErr + Math.PI); sw = true; }
            SlopeFrame(n, s.Yaw, out var sf, out _);
            var slopePitch = Math.Asin(Clamp(sf.Y, -1, 1));
            var pitchErr = Wrap(s.Pitch - slopePitch);
            var cushion = 1 + 0.6 * Clamp(snow.Depth / 0.4, 0, 1);
            var micro = s.AirTime < 0.14;

            var quality = "clean";
            var keep = sp + (total - sp) * F.LandKeep;
            // A landing that used to be a crash is now, up to a point, saved: the skier is thrown into the
            // back seat, loses speed and cannot steer for a moment. Soft snow forgives the most. Only well
            // past the old limits (landSave times them, a little more in powder) is it still a fall.
            var soft = Clamp(snow.Depth / 0.4, 0, 1);
            var save = 1 + F.LandSave * (1 + 0.5 * soft);
            var saved = false;
            if (!micro)
            {
                var yawBad = sp > 4 ? Math.Abs(yawErr) / (F.CrashYawDeg * DEG) : 0;
                var pitchBad = Math.Abs(pitchErr) / (F.CrashPitchDeg * DEG);
                var hitBad = impact / (F.CrashImpact * cushion);
                if (yawBad > Math.Min(save, 85 / F.CrashYawDeg)) quality = "sideways";
                else if (pitchBad > save) quality = pitchErr > 0 ? "backslap" : "faceplant";
                else if (hitBad > save) quality = "slam";
                else if (yawBad > 1 || pitchBad > 1 || hitBad > 1) { quality = "backseat"; saved = true; }
                else if ((sp > 3 && Math.Abs(yawErr) > F.SketchyYawDeg * DEG) || Math.Abs(pitchErr) > F.SketchyPitchDeg * DEG
                    || impact > 0.68 * F.CrashImpact * cushion)
                {
                    quality = s.Stumble > 0 ? "stumble" : "sketchy";
                }
            }

            s.Grounded = true;
            s.P.Y = hs;
            s.LandT = 0;
            s.Load = Clamp(1 + impact / 3, 1, 3);
            s.YawRate = s.SpinRate * 0.3;
            s.N = n;
            s.HasNEase = false;
            s.HasFelt = false;
            var land = new RideEvent
            {
                Type = RideEvent.Land, Quality = quality, AirTime = s.AirTime, Switch = sw, Impact = impact,
                SpinDeg = s.SpinTotal / DEG, Flips = s.FlipTotal / TAU,
            };
            if (!micro) events.Add(land);

            if (quality == "clean")
            {
                s.V = sp > 1e-6 ? new V3(vt.X * keep / sp, vt.Y * keep / sp, vt.Z * keep / sp) : vt;
            }
            else if (saved)
            {
                // Sat back on the tails: a good part of the speed goes into the snow, the skis are dragged
                // round into the direction of travel, and there is no turning until the skier is forward again.
                var worst = Math.Max(Math.Max(sp > 4 ? Math.Abs(yawErr) / (F.CrashYawDeg * DEG) : 0, Math.Abs(pitchErr) / (F.CrashPitchDeg * DEG)), impact / (F.CrashImpact * cushion));
                keep = sp * Clamp(0.82 - 0.22 * (worst - 1) / Math.Max(0.05, save - 1), 0.55, 0.82);
                s.V = sp > 1e-6 ? new V3(vt.X * keep / sp, vt.Y * keep / sp, vt.Z * keep / sp) : vt;
                if (sp > 1) s.Yaw = Wrap(s.Yaw - yawErr * 0.7);
                s.YawRate = 0;
                s.LockT = F.BackseatTime;
                s.Stumble = s.LockT + F.StumbleTime;
                s.Wobble = Math.Min(0.8, s.Wobble + 0.25);
                s.Backseat = pitchErr < -F.SketchyPitchDeg * DEG ? -1 : 1;
                s.RevertT = 1.2;
            }
            else if (quality == "sketchy")
            {
                keep = sp * (1 - 0.35 * Math.Abs(Math.Sin(yawErr)));
                s.V = sp > 1e-6 ? new V3(vt.X * keep / sp, vt.Y * keep / sp, vt.Z * keep / sp) : vt;
                s.Stumble = F.StumbleTime;
                s.Wobble = Math.Min(0.85, s.Wobble + 0.3);
                s.Backseat = Clamp(pitchErr / (F.CrashPitchDeg * DEG), -1, 1);
            }
            else
            {
                s.V = new V3(vt.X + n.X * vn * 0.2, vt.Y + n.Y * vn * 0.2, vt.Z + n.Z * vn * 0.2);
                Crash(quality, new RideEvent { Landing = land });
                return;
            }
            if (sw || Math.Abs(yawErr) > 0.5) s.RevertT = 1.0;
        }

        /// <summary>The fastest a pull turns and flips the skier (rad/s), and how sharply they come round to where it points (1/s).</summary>
        const double AirQuick = 8;
        /// <summary>What the thumb had pulled when last looked at (turns), and what of it is still to be turned (radians).</summary>
        double turnedAt = double.NaN, tippedAt, oweYaw, owePitch;
        double landIn = 9, steerNow;
        int looked;

        /// <summary>Follow the flight ahead until it meets the snow (s; 3 at most).</summary>
        double TimeToSnow()
        {
            var g = s.Floaty ? F.AirGravity * (s.Jumped ? Tune.PopPull : 1) : F.DropGravity;
            // Long strides, and the last one cut where the flight met the snow in it.
            double was = 0, over = 0;
            for (var t = 0.0; t < 3; t += t < .32 ? .08 : .2)
            {
                var up = s.P.Y + s.V.Y * t - 0.5 * g * t * t - terrain.Rough(s.P.X + s.V.X * t, s.P.Z + s.V.Z * t);
                if (t > 0 && up < 0) return was + (t - was) * (over > 0 ? over / (over - up) : 0);
                (was, over) = (t, up);
            }
            return 3;
        }

        /// <summary>How far to turn to come down square: <paramref name="e"/> off (radians, the short way), or that and whole turns more,
        /// whichever is nearest what is still owed to the thumb and can be made before the snow.</summary>
        double Square(double e, double owed, double most)
        {
            var on = e + TAU * Math.Round((owed - e) / TAU);
            // With time in hand: a turn begun and not finished is landed across the skis.
            while (Math.Abs(on) > Math.PI && Math.Abs(on) > most * 0.8 * (landIn - 0.12)) on -= Sign(on) * TAU;
            return on;
        }

        double bite = 1;

        void Sub(in RideInput input, double h)
        {
            s.T += h;
            var steerIn = Clamp(input.Steer, -1, 1);
            var side = steerIn > 0.1 ? 1 : steerIn < -0.1 ? -1 : 0;
            if (side != s.AskedSide) { s.AskedSide = side; s.AskedT = 0; }
            else s.AskedT += h;
            // The first moment of a new turn: everything between the thumb and the skis is this much quicker.
            bite = Tune.Bite > 0 && side != 0 && s.Grounded ? 1 + Tune.Bite * Math.Exp(-s.AskedT / RideTuning.BiteFor) : 1;
            s.Steer = Toward(s.Steer, steerIn, h, (Math.Abs(steerIn) > Math.Abs(s.Steer) ? 0.05 : 0.08) / bite);
            steerNow = steerIn;
            s.Hard = Toward(s.Hard, s.Grounded && side != 0 ? Clamp(input.Hard, 0, 1) : 0, h, 0.06);
            s.Slide = Toward(s.Slide, Clamp(input.Slide, 0, 1), h, 0.07);
            s.Tuck = Toward(s.Tuck, input.Tuck || input.Crouch ? 1 : 0, h, 0.12);
            if (Math.Abs(steerIn) > 0.1) s.TurnSign = Sign(steerIn);
            if (s.Stumble > 0) s.Stumble = Math.Max(0, s.Stumble - h);
            if (s.RevertT > 0) s.RevertT -= h;
            if (s.LockT > 0) s.LockT -= h;
            s.LandT += h;
            s.Backseat = Toward(s.Backseat, 0, h, 0.35);
            s.Spring = Toward(s.Spring, 0, h, 0.16);
            if (s.Crashed) { s.Charge = 0; return; }
            var y0 = s.P.Y;
            if (s.Grounded) Ground(input, h);
            else Air(input, h);
            Stand(h, y0);
            Show(input, h);
            s.Charge = Charges && !s.Crashed ? Math.Min(1, s.CrouchTime / F.PopCharge) : 0;
        }

        /// <summary>What the body shows and the hand feels of a turn and of a pull in the air.</summary>
        void Show(in RideInput input, double h)
        {
            if (!(Tune.AirHand > 0)) return;
            var air = !s.Grounded && s.Tricked;
            s.AirLean = Toward(s.AirLean, air ? Clamp(s.SpinRate / 8, -1, 1) : 0, h, 0.08);
            s.AirReach = Toward(s.AirReach, air ? Clamp(s.PitchRate / 7, -1, 1) : 0, h, 0.08);
            s.FirstOff = s.Grounded && s.CrouchTime > 0 ? input.FirstOff : 0;
            // The snow coming up: the legs reach for it, and the hand is told.
            s.Landing = Toward(s.Landing, !s.Grounded && s.AirTime > .25 && landIn < Tune.LandReady ? 1 : 0, h, 0.07);
            // The turn's pull across the skier, on an edge that holds: it builds as the arc is held, and goes at once.
            var turn = s.Grounded && s.Stumble <= 0
                ? Smooth(0.25, 0.8, Math.Abs(s.Edge)) * (1 - s.Slide) * (1 - 0.6 * s.Skid) * Clamp(s.Speed * Math.Abs(s.YawRate) / PressFull, 0, 1) : 0;
            s.Press = Toward(s.Press, turn, h, turn > s.Press ? 0.45 : 0.07);
        }

        /// <summary>The sideways pull of a turn that presses as hard as a turn can (m/s²).</summary>
        const double PressFull = 22;

        /// <summary>The body over the skis: a spring that follows the snow's line but not its bumps, and takes a landing's fall.</summary>
        void Stand(double h, double y0)
        {
            if (!(Tune.Legs > 0)) { s.Legs = 0; s.BodyN = s.N; return; }
            if (!s.Grounded)
            {
                s.Legs = Toward(s.Legs, 0, h, 0.12);
                s.BodyV = lineV = s.V.Y;
                Lean(airN, h, 0.3);
                return;
            }
            // Where the body was, over where the snow has now carried the skis.
            // The deeper they are bent, the harder they push.
            double off = s.Legs + y0 - s.P.Y, w = Tune.Legs * (1 + 2.5 * off * off / (LegsLow * LegsLow));
            // The snow's own line down the hill, not each facet of it.
            lineV = Toward(lineV, s.V.Y, h, 0.11);
            s.BodyV += (-off * w * w + (lineV - s.BodyV) * 1.7 * w) * h;
            off += s.BodyV * h;
            if (off < LegsLow || off > LegsHigh) { off = Clamp(off, LegsLow, LegsHigh); s.BodyV = s.V.Y; }
            s.Legs = off;
            Lean(s.N, h, 0.12);
        }

        V3 airN = V3.Up;
        double lineV;

        void Lean(V3 to, double h, double tau)
        {
            var k = 1 - Math.Exp(-h / tau);
            s.BodyN = V3.Unit(new V3(s.BodyN.X + (to.X - s.BodyN.X) * k, s.BodyN.Y + (to.Y - s.BodyN.Y) * k, s.BodyN.Z + (to.Z - s.BodyN.Z) * k));
        }

        const double LegsLow = -.45, LegsHigh = .22;

        /// <summary>Seconds of input not yet stepped (under one 1/120 s sub-step): how far the picture should lead the state.</summary>
        public double Lead => acc;

        /// <summary>Advance by dt seconds of input: fixed 1/120 s sub-steps, at most 14 a call.</summary>
        public void Step(in RideInput input, double dt)
        {
            acc += Math.Min(dt, 0.1);
            if (Tuned) { Tune.Apply(U, paced); F = paced; }
            else F = U;
            var n = 0;
            while (acc >= RideDt && n++ < 14)
            {
                Sub(input, RideDt);
                acc -= RideDt;
            }
            if (n >= 14) acc = 0;
        }

        /// <summary>Stand the skier at (x, z) heading yaw with speed along the snow.</summary>
        public void Reset(double x = 0, double z = 0, double yaw = 0, double speed = 0)
        {
            var n = terrain.Normal(x, z);
            SlopeFrame(n, yaw, out var f, out _);
            s.T = 0; s.P = new V3(x, Footprint(x, z, yaw), z); s.V = new V3(f.X * speed, f.Y * speed, f.Z * speed);
            s.Yaw = yaw; s.YawRate = 0; s.Grounded = true; s.Crashed = false; s.CrashReason = null;
            s.Steer = 0; s.Slide = 0; s.Tuck = 0; s.Edge = 0; s.Skid = 0; s.Beta = 0; s.Speed = speed; s.Load = 1; s.Sink = 0;
            s.Pushing = 0; s.Hiking = 0; s.Wobble = 0; s.Stumble = 0; s.LockT = 0; s.HasNEase = false; s.Backseat = 0; s.CrouchTime = 0; s.Charge = 0; s.Spring = 0;
            s.RockT = 0; s.PoleT = 0; s.Poling = 0; s.SpinMomentum = 0; s.Rest = false; s.WasHiking = false; s.LandT = 9; s.RevertT = 0;
            s.SpinOutT = 0; s.StallT = 0; s.RockSkid = 0; s.PipeSide = 0; s.HasFelt = false; s.AskedSide = 0; s.AskedT = 9;
            s.AirTime = 0; s.Pitch = 0; s.SpinRate = 0; s.PitchRate = 0; s.SpinTotal = 0; s.FlipTotal = 0; s.N = n;
            s.Hard = s.AirLean = s.AirReach = s.Press = 0; s.Jumped = false; landIn = 9;
            s.Legs = 0; s.BodyV = lineV = s.V.Y; s.BodyN = n;
            s.Rhythm = s.Hop = s.HopV = s.TurnT = s.TurnLoad = s.LastTurn = s.PlantT = s.Clean = turnSide = arcSide = arcT = arcBest = pump = 0;
            acc = 0;
            events.Clear();
        }

        /// <summary>A small jump on the spot: off the snow at up m/s, to land back on the skis.</summary>
        public void Hop(double up)
        {
            SlopeFrame(s.N, s.Yaw, out var f, out _);
            s.V = new V3(s.V.X, s.V.Y + up, s.V.Z);
            BeginAir(f);
            s.Floaty = false;
        }

        /// <summary>Something light met on the way (a gate pole): keep this share of the speed, and shake a little.</summary>
        public void Knock(double keep = 1, double wobble = 0)
        {
            s.V = new V3(s.V.X * keep, s.V.Y * keep, s.V.Z * keep);
            if (wobble != 0) s.Wobble = Math.Min(0.85, s.Wobble + wobble);
        }

        /// <summary>Moves the events since the last call into <paramref name="into"/>.</summary>
        public void TakeEvents(List<RideEvent> into)
        {
            into.AddRange(events);
            events.Clear();
        }
    }
}
