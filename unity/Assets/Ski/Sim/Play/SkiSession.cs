using System;
using System.Linq;
using System.Collections.Generic;
using Ski.Sim.Mountain;
using Ski.Sim.Look;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Sim.Play
{
    /// <summary>
    /// A run on the mountain: skier.mjs's host (spawn, place, step, standUp, worldPosition, nameTrick) and view.js's
    /// flow around it (drop at the summit or the beacon, the finish when the skier is <see cref="BaseRadius"/> from
    /// the summit, the lift back up five seconds later, R, B and T). Engine-free; the game drives it once a frame.
    ///
    /// Until the ragdoll arrives a crash leaves the skier down where it happened; Space stands them up with the hop.
    /// </summary>
    public sealed class SkiSession
    {
        const double M = Units.Metre;
        public const double BodyHeight = 0.85; // pelvis above the feet, for the camera and the air pivot
        public const double AnkleHeight = 0.11; // ride/animate.mjs ANKLE_HEIGHT
        /// <summary>view.js BASE_RADIUS: the run ends this far from the summit (mountain units) at 100%.</summary>
        public const double BaseRadiusFull = 100;
        public const double LiftDelay = 5; // seconds at the bottom before the lift

        public enum Mode { Ride, Down }

        public readonly SkierGround Ground;
        public readonly Rider Rider;
        public readonly SkiControls Controls = new();
        public Mode State { get; private set; } = Mode.Ride;
        public bool Active { get; private set; }
        public RideEvent Crash { get; private set; }

        /// <summary>The Mountain slider (25 to 300 %).</summary>
        public double SizePct = 100;
        public double BaseRadius => BaseRadiusFull * SizePct / 100;

        public double Clock { get; private set; }
        public double RunStart { get; private set; }
        /// <summary>When the bottom was reached (Clock), or NaN while still skiing.</summary>
        public double FinishedAt { get; private set; } = double.NaN;
        public bool Finished => !double.IsNaN(FinishedAt);
        public double DistanceM { get; private set; }
        public string Trick { get; private set; }
        public double TrickAt { get; private set; }
        /// <summary>Landings named so far (each makes one string).</summary>
        public int TricksNamed { get; private set; }
        public string ActiveLandmark { get; private set; } = "Summit";
        /// <summary>Planing across open water this frame (for the spray).</summary>
        public bool Skimming { get; private set; }

        /// <summary>The planted flag (mountain units), or null. Saved by whoever owns storage (OnBeaconChanged).</summary>
        public V3? Beacon { get; private set; }
        public event Action<V3?> OnBeaconChanged;
        public event Action<string> OnNote;
        /// <summary>Its notes speak of buttons, not keys.</summary>
        public bool Phone;
        /// <summary>A drop happened: the camera snaps round (view.js dropSkier).</summary>
        public event Action OnDropped;

        /// <summary>The snow the skier has moved (snowfield.mjs): the rider reads it, the ground shader draws it.</summary>
        public readonly Ski.Sim.Snow.Snowfield Snowfield = new(Units.Metre);
        public Ski.Sim.Look.SkierSpray Spray; // M8-lights hook: snow in the air (skier.mjs emitSpray); set and stepped by Game's SprayView, null headless

        /// <summary>Beyond the web game: writes down the line of each run (<see cref="Ski.Sim.Snow.RunTrack"/>), or null.</summary>
        public Ski.Sim.Snow.RunRecorder Recorder;

        /// <summary>The race gates (gates.mjs), or null on a mountain without courses.</summary>
        public readonly Gates Gates;
        /// <summary>The body while riding, when there is a pose library to draw it from (none in the headless tests).</summary>
        public SkierBody Body;
        /// <summary>skier.mjs gateCue: how far into the move that clears a pole (W), the hit itself (Punch), which side.</summary>
        public double GateW, GatePunch;
        public bool GateRight, GateOver;
        public string GateKind = "slalom";
        double gateHold;
        /// <summary>0..1: folding down under a rope line (skier.mjs ducking).</summary>
        public double Duck { get; private set; }
        double duckHold;
        struct RopeSeg { public double Ax, Az, Bx, Bz, Y; }
        readonly List<RopeSeg> ropeSegs = new();
        /// <summary>Snow shaken off a pole this frame: (x, y, z, count) in mountain units, for the spray.</summary>
        public readonly List<(double x, double y, double z, int count)> GateBursts = new();

        V3 airPivot;
        bool hasLast;
        double lastX, lastZ;
        (double x, double z, double heading) spawnPoint;
        readonly List<RideEvent> events = new();
        long frames;

        /// <param name="tune">The ride's departures from the web (playtest 2); the game's own by default.</param>
        public SkiSession(SkierGround ground, Feel feel = null, SkiDef ski = null, RideTuning tune = null)
        {
            Ground = ground;
            Rider = new Rider(ground, feel ?? Feel.Defaults(), ski ?? Skis.AllMountain) { Tune = tune ?? RideTuning.Owner() };
            if (Rider.Tune.Legs > 0) Controls.Settle = .17;
            ground.Velocity = () => Rider.State.V;
            ground.TracksAt = (x, z) => { var a = Snowfield.At(x, z); return (a.Compaction, a.HeightM); };
            ground.RebuildSolids();
            var world = ground.World;
            if (world?.Courses != null && world.Courses.Count > 0) Gates = new Gates(world.AllCourses, M, world.Surface);
            if (world?.Ropes != null)
                foreach (var line in world.Ropes)
                    for (var i = 1; i < line.Poles.Count; i++)
                    {
                        var a = line.Poles[i - 1];
                        var b = line.Poles[i];
                        // The sag in the middle.
                        ropeSegs.Add(new RopeSeg { Ax = a.x / M, Az = a.z / M, Bx = b.x / M, Bz = b.z / M, Y = (Math.Min(a.y, b.y) + line.Height) / M - 0.16 });
                    }
        }

        /// <summary>skier.mjs ropeAhead: seconds until the path crosses a rope low enough to matter, or infinity.</summary>
        double RopeAhead(RiderState s, double within)
        {
            double px = s.P.X, pz = s.P.Z, vx = s.V.X, vz = s.V.Z;
            var soonest = double.PositiveInfinity;
            foreach (var g in ropeSegs)
            {
                if (Math.Abs(g.Ax - px) > 16 || Math.Abs(g.Az - pz) > 16) continue;
                double ex = g.Bx - g.Ax, ez = g.Bz - g.Az, den = vx * ez - vz * ex;
                if (Math.Abs(den) < 1e-6) continue;
                double t = ((g.Ax - px) * ez - (g.Az - pz) * ex) / den, u = ((g.Ax - px) * vz - (g.Az - pz) * vx) / den;
                if (t < -0.02 || t > within || u < -0.03 || u > 1.03 || s.P.Y + s.V.Y * t > g.Y + 0.2) continue;
                if (t < soonest) soonest = t;
            }
            return soonest;
        }

        void RideRopes(double dt)
        {
            var t = ropeSegs.Count > 0 ? RopeAhead(S, 0.45) : double.PositiveInfinity;
            if (t < 0.45) duckHold = Math.Max(duckHold, t + 0.18);
            duckHold = Math.Max(0, duckHold - dt);
            Duck += ((duckHold > 0 ? 1 : 0) - Duck) * (1 - Math.Exp(-dt / (duckHold > 0 ? 0.06 : 0.14)));
        }

        static double Smooth01(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }

        void RideGates(double dt)
        {
            if (Gates == null) return;
            var s = S;
            double want = 0, punch = 0;
            foreach (var hit in Gates.Touch(s))
            {
                GateHits++;
                Rider.Knock(hit.Keep, hit.Over ? 0.08 : 0);
                GateRight = !hit.Left; GateKind = hit.Kind; GateOver = hit.Over;
                gateHold = 0.14;
                GateBursts.Add((hit.X, hit.Y + 0.3 * M, hit.Z, hit.Over ? 8 : 4));
            }
            if (gateHold > 0) { gateHold -= dt; want = punch = 1; }
            else if (s.Grounded && Gates.AheadOf(s, out var next))
            {
                GateRight = !next.Left; GateKind = next.Kind; GateOver = next.Over;
                want = 1 - Smooth01((next.T - 0.1) / 0.3);
                punch = 1 - Smooth01(next.T / 0.16);
            }
            if (!s.Grounded) want = punch = 0;
            GateW += (want - GateW) * (1 - Math.Exp(-dt / (want > GateW ? 0.05 : 0.16)));
            GatePunch += (punch - GatePunch) * (1 - Math.Exp(-dt / (punch > GatePunch ? 0.035 : 0.14)));
        }

        /// <summary>Whatever carries the body while the skier is down (the game's ragdoll): where its pelvis is.</summary>
        public interface ICrashBody
        {
            bool Holding { get; }
            /// <summary>Mountain units.</summary>
            V3 Pelvis { get; }
        }

        public ICrashBody CrashBody;

        public RiderState S => Rider.State;
        public bool WipedOut => State != Mode.Ride;

        public void RestoreBeacon(V3? beacon) => Beacon = beacon;

        // --- skier.mjs ---

        void Place(double mx, double mz, double heading, double speed)
        {
            Rider.Reset(mx / M, mz / M, heading, speed);
            State = Mode.Ride;
            Crash = null;
            Trick = null;
            Duck = duckHold = 0;
            Body?.Reset();
            airPivot = new V3(S.N.X * BodyHeight, S.N.Y * BodyHeight, S.N.Z * BodyHeight);
            hasLast = true;
            lastX = mx;
            lastZ = mz;
            Active = true;
        }

        /// <summary>Drop the skier in at (mx, mz), already moving (skier.mjs spawn).</summary>
        public void Spawn(double mx, double mz, double? heading = null, double speed = 4.8)
        {
            Recorder?.End();
            var h = heading ?? Ground.DownhillHeadingAt(mx, mz);
            spawnPoint = (mx, mz, h);
            DistanceM = 0;
            // A new run: a finish still waiting for its lift (a course restarted at the bottom) must not carry it off.
            FinishedAt = double.NaN;
            RunStart = Clock;
            Place(mx, mz, h, speed * 1.6 * Rider.Tune.Pace);
        }

        /// <summary>Go down on the spot, as if the rider had crashed (captures and tests).</summary>
        public void Wipeout(string reason, bool yardsale = false)
        {
            if (State != Mode.Ride) return;
            BeginCrash(new RideEvent { Type = RideEvent.Crash, Reason = reason, Yardsale = yardsale });
        }

        /// <summary>skier.mjs beginCrash: down, with a burst of snow (and rock chips off rock).</summary>
        void BeginCrash(RideEvent ev)
        {
            Crash = ev;
            Crashes++;
            State = Mode.Down;
            if (Spray == null) return;
            var s = S;
            var wp = WorldPosition();
            var y = Ground.SurfaceY(wp.X, wp.Z) + 0.01;
            Spray.Emit(wp.X, y, wp.Z, s.V.X * 0.3 * M, 1.5 * M, s.V.Z * 0.3 * M, ev.Yardsale ? 30 : 16, 5, 1, SprayLook.Burst);
            if (ev.Reason == "rock") Spray.Emit(wp.X, y, wp.Z, s.V.X * 0.4 * M, 2 * M, s.V.Z * 0.4 * M, 40, 6, 0.34, SprayLook.Chips);
        }

        /// <summary>Stand back up where the crash ended, skis on, pointed downhill, with a hop.</summary>
        public void StandUp()
        {
            if (State == Mode.Ride) return;
            var wp = WorldPosition();
            double x = wp.X, z = wp.Z;
            // Out of a lake: stand up on the nearest shore.
            if (Ground.World != null && Ground.WaterAt(x, z, out _) == Ski.Sim.World.Ponds.Water.Open) (x, z) = Ground.OutOfWater(x, z);
            // Off bare rock (playtest 11): there it would only be the next crash.
            else if (Ground.World != null && !ClearAhead(x, z)) (x, z) = SnowNear(x, z);
            Place(x, z, Ground.DownhillHeadingAt(x, z), 0);
            Rider.Hop(3.4 * Rider.Tune.Pace);
        }

        /// <summary>How much snow there must be down the hill from where the skier stands up (metres).</summary>
        const double StandClear = 7;

        bool ClearAhead(double x, double z)
        {
            var h = Ground.DownhillHeadingAt(x, z);
            for (var d = 0.0; d <= StandClear; d += 1)
                if (Ground.SnowAtMountain(x + Math.Sin(h) * d * M, z + Math.Cos(h) * d * M).Rock > .5) return false;
            return true;
        }

        /// <summary>The nearest snow with a clear way down from it, sooner below than above; where it was, if there is none within 40 m.</summary>
        (double x, double z) SnowNear(double x, double z)
        {
            var (bx, bz) = (x, z);
            double best = double.PositiveInfinity, y = Ground.SurfaceY(x, z);
            for (var r = 2.0; r <= 40 && r < best; r += 2)
                for (var k = 0; k < 16; k++)
                {
                    double px = x + Math.Sin(k * Math.PI / 8) * r * M, pz = z + Math.Cos(k * Math.PI / 8) * r * M;
                    var cost = r + 1.5 * Math.Max(0, (Ground.SurfaceY(px, pz) - y) / M);
                    if (cost >= best || !ClearAhead(px, pz)) continue;
                    if (Ground.WaterAt(px, pz, out _) == Ski.Sim.World.Ponds.Water.Open) continue;
                    if (Ground.Collide(new V3(px / M, Ground.SurfaceY(px, pz) / M + .3, pz / M), .6, out _)) continue;
                    best = cost;
                    (bx, bz) = (px, pz);
                }
            return (bx, bz);
        }

        /// <summary>
        /// Where the picture should draw the riding skier relative to the state, in metres: the rider steps at a fixed
        /// 1/120 s and a frame rarely ends on a step, so the skier is carried on along its velocity by the time left over
        /// (under 8 ms). Without it the skier lurches whenever a frame takes one step and the next two. Zero off the skis.
        /// </summary>
        public V3 ViewLead()
        {
            if (State != Mode.Ride || !Active) return V3.Zero;
            var t = Rider.Lead;
            var v = S.V;
            return new V3(v.X * t, v.Y * t, v.Z * t);
        }

        /// <summary><see cref="WorldPosition"/> carried on by <see cref="ViewLead"/>: what the camera follows.</summary>
        public V3 ViewPosition()
        {
            var wp = WorldPosition();
            var l = ViewLead();
            return new V3(wp.X + l.X * M, wp.Y + l.Y * M, wp.Z + l.Z * M);
        }

        /// <summary>Pelvis height above the snow in mountain units: the camera's target (skier.mjs worldPosition).</summary>
        public V3 WorldPosition()
        {
            if (State != Mode.Ride && CrashBody != null && CrashBody.Holding) return CrashBody.Pelvis;
            var s = S;
            var up = Rider.Tune.Legs > 0 ? s.BodyN : s.N;
            var c = s.Grounded || Rider.Tune.Legs > 0 ? new V3(up.X * BodyHeight, up.Y * BodyHeight + s.Legs, up.Z * BodyHeight) : airPivot;
            return new V3((s.P.X + c.X) * M, (s.P.Y + c.Y) * M, (s.P.Z + c.Z) * M);
        }

        /// <summary>
        /// skier.mjs poseRide's frame for the body, in the rider's metres: the ankle point O and the axes X (across),
        /// Y (up the body) and Z (along the skis). On the snow it stands on the slope; in the air it turns about the
        /// middle of the body with the skier's yaw and pitch.
        /// </summary>
        public void BodyFrame(out V3 o, out V3 x, out V3 y, out V3 z)
        {
            var s = S;
            if (s.Grounded)
            {
                y = s.N;
                var h0 = new V3(Math.Sin(s.Yaw), 0, Math.Cos(s.Yaw));
                var d = V3.Dot(h0, y);
                z = V3.Unit(new V3(h0.X - y.X * d, h0.Y - y.Y * d, h0.Z - y.Z * d));
                x = V3.Cross(y, z);
                var up = AnkleHeight - s.Sink + s.Hop;
                o = new V3(s.P.X + y.X * up, s.P.Y + y.Y * up, s.P.Z + y.Z * up);
            }
            else
            {
                double cp = Math.Cos(s.Pitch), sp = Math.Sin(s.Pitch);
                z = new V3(Math.Sin(s.Yaw) * cp, sp, Math.Cos(s.Yaw) * cp);
                x = new V3(Math.Cos(s.Yaw), 0, -Math.Sin(s.Yaw));
                y = V3.Cross(z, x);
                if (s.AirLean != 0)
                {
                    // Into the pull.
                    double a = .5 * s.AirLean, ca = Math.Cos(a), sa = Math.Sin(a);
                    var x0 = x;
                    x = new V3(x0.X * ca - y.X * sa, x0.Y * ca - y.Y * sa, x0.Z * ca - y.Z * sa);
                    y = new V3(y.X * ca + x0.X * sa, y.Y * ca + x0.Y * sa, y.Z * ca + x0.Z * sa);
                }
                var k = AnkleHeight - BodyHeight;
                o = new V3(s.P.X + airPivot.X + y.X * k, s.P.Y + airPivot.Y + y.Y * k, s.P.Z + airPivot.Z + y.Z * k);
            }
        }

        /// <summary>skier.mjs nameTrick: what a landing is called, or null for one not worth naming.</summary>
        public static string NameTrick(RideEvent ev)
        {
            if (ev.AirTime < 0.45 && ev.Quality != "backseat") return null;
            var parts = new List<string>();
            var spins = JsMath.Round(Math.Abs(ev.SpinDeg) / 180) * 180;
            var flips = JsMath.Round(Math.Abs(ev.Flips));
            if (flips != 0) parts.Add((flips > 1 ? new[] { "", "", "Double ", "Triple " }[(int)Math.Min(3, flips)] : "") + (ev.Flips > 0 ? "backflip" : "frontflip"));
            if (spins != 0) parts.Add(JsMath.NumberToString(spins));
            if (ev.Switch) parts.Add("to switch");
            var what = parts.Count > 0 ? string.Join(" ", parts) : "Air";
            var tail = ev.Quality == "sketchy" ? " · sketchy" : ev.Quality == "backseat" ? " · saved it" : "";
            return char.ToUpperInvariant(what[0]) + what.Substring(1) + " · " + JsMath.ToFixed(ev.AirTime, 1).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s" + tail;
        }

        /// <summary>Branches brushed, gates knocked, pole plants and crashes so far.</summary>
        public int Brushes, GateHits, Poles, Crashes;
        /// <summary>Poles planted for a turn, and rebounds out of deep snow (playtest 15) with the last one's power, 0..1.</summary>
        public int Plants { get; private set; }
        public int Rebounds { get; private set; }
        public double ReboundPower { get; private set; }

        /// <summary>Jumps and landings so far, and the last one's power (a share of a full pop) and speed into the snow (m/s):
        /// for what the player is to feel of them.</summary>
        public int Pops, Landings;
        public double PopPower, LandImpact;

        /// <summary>A jump kicks a ring of snow out from under the skis, and a puff up after them.</summary>
        void Burst(double power)
        {
            Pops++;
            PopPower = power;
            if (Spray == null) return;
            var s = S;
            double x = s.P.X * M, z = s.P.Z * M, y = Ground.SurfaceY(x, z);
            const int ways = 12;
            for (var i = 0; i < ways; i++)
            {
                double a = i * 2 * Math.PI / ways, sx = Math.Sin(a), sz = Math.Cos(a), fast = (2.2 + 3.2 * power) * M;
                Spray.Emit(x + sx * .5 * M, y + .05 * M, z + sz * .5 * M, s.V.X * .25 * M + sx * fast, (.7 + .8 * power) * M, s.V.Z * .25 * M + sz * fast, (int)Math.Ceiling(3 * power), .8, 1, SprayLook.Burst);
            }
            Spray.Emit(x, y + .1 * M, z, s.V.X * .2 * M, 1.4 * power * M, s.V.Z * .2 * M, (int)Math.Ceiling(5 * power), 1.6, 1, SprayLook.Cloud);
        }

        /// <summary>skier.mjs step: the rider, its events, the air pivot, the distance.</summary>
        void StepSkier(double dtSec, in RideInput input)
        {
            if (!Active) return;
            var dt = Math.Min(dtSec, 0.05);
            Clock += dt;
            if (State == Mode.Ride)
            {
                Rider.Step(input, dt);
                events.Clear();
                Rider.TakeEvents(events);
                foreach (var ev in events)
                {
                    if (ev.Type == RideEvent.Brush) Brushes++;
                    else if (ev.Type == RideEvent.Pole) Poles++;
                    else if (ev.Type == RideEvent.Plant) Plants++;
                    else if (ev.Type == RideEvent.Rebound) { Rebounds++; ReboundPower = ev.Power; }
                    if (ev.Type == RideEvent.Pop && Rider.Tune.ChargeGain > 0) Burst(ev.Power);
                    if (ev.Type == RideEvent.Land)
                    {
                        Landings++;
                        LandImpact = ev.Impact;
                        var text = NameTrick(ev);
                        if (text != null) { Trick = text; TrickAt = Clock; TricksNamed++; }
                        if (ev.Impact > 2 && Spray != null)
                        {
                            // A landing bursts the snow outward; into deep snow it also throws up a cloud that hangs.
                            var ls = S;
                            var lp = WorldPosition();
                            var cushion = Math.Min(1, Math.Max(0, ls.Snow.Depth / 0.4));
                            var y = Ground.SurfaceY(lp.X, lp.Z);
                            Spray.Emit(lp.X, y + 0.006, lp.Z, ls.V.X * 0.3 * M, 1.2 * M, ls.V.Z * 0.3 * M, (int)Math.Min(40, JsMath.Round(ev.Impact * (2.5 + 3 * cushion))), 4.5 + 3 * cushion, 1, SprayLook.Burst);
                            if (cushion > 0.3) Spray.Emit(lp.X, y + 0.02, lp.Z, ls.V.X * 0.25 * M, 0.6 * M, ls.V.Z * 0.25 * M, (int)JsMath.Round(10 * cushion), 3, 1, SprayLook.Cloud);
                        }
                    }
                    else if (ev.Type == RideEvent.Brush && ev.Kind == "tree" && Spray != null)
                    {
                        // Through a sapling or a buried top: the snow comes off it, and that is all.
                        var bp = WorldPosition();
                        Spray.Emit(bp.X, Ground.SurfaceY(bp.X, bp.Z) + 0.5 * M, bp.Z, S.V.X * 0.4 * M, 0.8 * M, S.V.Z * 0.4 * M, 10, 3.5, 1, SprayLook.Burst);
                    }
                    else if (ev.Type == RideEvent.Crash) BeginCrash(ev);
                }
                // Open water: in you go, unless fast and flat enough to skim across (skier.mjs step).
                if (State == Mode.Ride && S.Grounded && Ground.World != null &&
                    Ground.WaterAt(S.P.X * M, S.P.Z * M, out _) == Ski.Sim.World.Ponds.Water.Open)
                {
                    var st = S;
                    var sp = JsMath.Hypot(st.V.X, st.V.Z);
                    if (sp > Rider.Effective.SkimSpeed && Math.Abs(st.Edge) < 0.6 && st.Slide < 0.35)
                    {
                        var keep = Math.Exp(-dt * (0.16 + 0.5 * Math.Abs(st.Edge)));
                        st.V = new V3(st.V.X * keep, st.V.Y, st.V.Z * keep);
                        Skimming = true;
                        Spray?.Emit(st.P.X * M, Ground.SurfaceY(st.P.X * M, st.P.Z * M) + 0.01, st.P.Z * M, st.V.X * 0.5 * M, 2.2 * M, st.V.Z * 0.5 * M, (int)Math.Ceiling(sp * dt * 9), 2.6);
                    }
                    else
                    {
                        BeginCrash(new RideEvent { Type = RideEvent.Crash, Reason = "water" });
                        Spray?.Emit(st.P.X * M, Ground.SurfaceY(st.P.X * M, st.P.Z * M) + 0.01, st.P.Z * M, st.V.X * 0.2 * M, 3 * M, st.V.Z * 0.2 * M, 44, 7);
                    }
                }
                else Skimming = false;
                if (State == Mode.Ride)
                {
                    RideGates(dt);
                    RideRopes(dt);
                }
                if ((int)(Clock * 2) != (int)((Clock - dt) * 2)) Ground.RebuildSolids();
                // poseRide's pivot: the middle of the body in the air, drifting toward the snow below.
                var s = S;
                if (Rider.Tune.Legs > 0) airPivot = new V3(s.BodyN.X * BodyHeight, s.BodyN.Y * BodyHeight + s.Legs, s.BodyN.Z * BodyHeight);
                else if (s.Grounded) airPivot = new V3(s.N.X * BodyHeight, s.N.Y * BodyHeight, s.N.Z * BodyHeight);
                else
                {
                    var n = Ground.Normal(s.P.X, s.P.Z);
                    var k = 1 - Math.Exp(-dt / 0.3);
                    airPivot = new V3(airPivot.X + (n.X * BodyHeight - airPivot.X) * k, airPivot.Y + (n.Y * BodyHeight - airPivot.Y) * k,
                        airPivot.Z + (n.Z * BodyHeight - airPivot.Z) * k);
                }
            }
            // poseRide and stampRide: the body stood on the rider's frame, the skis pressed into the snow.
            if (Body != null && State == Mode.Ride)
            {
                Body.Pose(dt, Rider.Ski.Id);
                Body.Stamp(dt, Rider.Ski);
            }
            Recorder?.Step(S, State == Mode.Ride);
            var wp = WorldPosition();
            if (hasLast)
            {
                var dm = JsMath.Hypot(wp.X - lastX, wp.Z - lastZ) / M;
                if (dm < 20) DistanceM += dm;
                // A tumbling body takes the gates down with it.
                if (Gates != null && State != Mode.Ride && dm < 20 && dt > 0)
                    Gates.Sweep(new V3(wp.X / M, wp.Y / M - BodyHeight, wp.Z / M), (wp.X - lastX) / M / dt, (wp.Z - lastZ) / M / dt);
            }
            Gates?.Update(dt);
            hasLast = true;
            lastX = wp.X;
            lastZ = wp.Z;
        }

        // --- view.js ---

        // rail.mjs presets: where each landmark is on seed 178, and how far back the camera stands to look at it.
        public static readonly (string name, double x, double z, double distance)[] Presets =
        {
            ("Course", 1.676, 8.624, 3.5), ("Moguls", 8.105, -2.554, 3), ("Ramp", 6.57667, -8.73662, 3), ("Catwalk", 4.12, 12.66, 5.5),
            ("Chute", -7.62744587659, 2.79656447447, 6.1), ("Summit", 0, 0, 13), ("Lip", -6.99237, -3.58527, 5), ("Lifts", -7.465, 7.317, 6.5),
            ("Powder", -13.17, -7.1, 7),
        };

        List<(string name, double x, double z, double distance)> views;

        /// <summary>view.js views: the landmarks of this mountain, in the order the web lists its buttons.</summary>
        public IReadOnlyList<(string name, double x, double z, double distance)> Views
        {
            get
            {
                if (views != null) return views;
                views = new List<(string, double, double, double)>(Presets);
                var w = Ground.World;
                if (w == null) return views;
                if (!w.Original)
                    for (var i = views.Count - 1; i >= 0; i--)
                    {
                        if (!w.Landmarks.TryGetValue(views[i].name, out var p)) continue;
                        if (p is { } q) views[i] = (views[i].name, q.x, q.z, views[i].distance);
                        else views.RemoveAt(i);
                    }
                // The park and the first tarn are found on every mountain, the authored one included.
                foreach (var (name, d) in new[] { ("Slalom", 6.0), ("Park", 5.0), ("Pond", 4.5), ("Pipe", 4.5) })
                {
                    if (!w.Landmarks.TryGetValue(name, out var p) || p is not { } q) continue;
                    var at = views.FindIndex(v => v.name == name);
                    if (at >= 0) views[at] = (name, q.x, q.z, d);
                    else views.Add((name, q.x, q.z, d));
                }
                // Beyond the web game: the world's own named drops (homemade jumps, cornices, gullies, the creek, the ski jumps).
                foreach (var kv in w.Drops)
                {
                    var at = views.FindIndex(v => v.name == kv.Key);
                    if (at >= 0) views[at] = (kv.Key, kv.Value.X, kv.Value.Z, views[at].distance);
                    else views.Add((kv.Key, kv.Value.X, kv.Value.Z, 4.5));
                }
                return views;
            }
        }

        /// <summary>view.js skiDropFor: where a drop puts the skier.</summary>
        (double x, double z, double? heading, double speed) DropFor(string name)
        {
            if (name == "@beacon" && Beacon is { } b) return (b.X, b.Z, null, 1.5);
            var w = Ground.World;
            // The giant slalom is on the first race piste, the slalom on the second.
            var piste = w == null ? null : name == "Course" && w.Runs.Count > 0 ? w.Runs[0] : name == "Slalom" && w.Runs.Count > 1 ? w.Runs[1] : null;
            if (piste != null)
            {
                var p = piste.At(Math.Min(.6, piste.Length * .1));
                return (p.X, p.Z, Math.Atan2(p.Dx, p.Dz), 5.2);
            }
            if (name == "Ramp" && w != null && w.Landmarks.TryGetValue("Ramp", out var rp) && rp is { } r0)
            {
                var r = w.Ramps.Find(k => k.X == r0.x && k.Z == r0.z);
                const double runIn = 2.1; // near the top of its packed in-run
                if (r != null) return (r.X - r.Dx * runIn, r.Z - r.Dz * runIn, Math.Atan2(r.Dx, r.Dz), 6.0);
            }
            if (name == "Park" && w?.ParkEntry is { } e) return (e.x, e.z, e.heading, 4.5);
            if (name == "Pipe" && w?.Pipe is { } pipe) { var (px, pz) = pipe.World(0, 3); return (px, pz, Math.Atan2(pipe.Dx, pipe.Dz), 4.5); } // beyond the web game
            if (w?.Drops != null && w.Drops.TryGetValue(name, out var nd)) return (nd.X, nd.Z, nd.Heading, nd.Speed); // beyond the web game
            if (name == "Summit" || w == null)
            {
                var a = 247 * Math.PI / 180;
                return (.55 * Math.Sin(a), .55 * Math.Cos(a), a, 3.8);
            }
            var all = Views;
            var v = all.FirstOrDefault(q => q.name == name);
            if (v.name == null) v = all.FirstOrDefault(q => q.name == "Course");
            if (v.name == null) v = all[0];
            double x = v.x, z = v.z;
            if (name == "Chute")
            {
                var rr = JsMath.Hypot(x, z);
                if (rr == 0) rr = 1;
                x -= x / rr * .45;
                z -= z / rr * .45;
            }
            return (x, z, null, 4.8);
        }

        /// <summary>view.js dropSkier.</summary>
        public void Drop(string name = null)
        {
            name ??= ActiveLandmark;
            if (name[0] != '@') ActiveLandmark = name;
            FinishedAt = double.NaN;
            var drop = DropFor(name);
            Spawn(drop.x, drop.z, drop.heading, drop.speed);
            Controls.Reset();
            RunStart = Clock;
            OnDropped?.Invoke();
        }

        /// <summary>
        /// A tap on a signpost (playtest 15): the skier is there, on the nearest snow with a clear way down, and going.
        /// A restart still goes back to the start or the beacon they chose.
        /// </summary>
        public void GoTo(double x, double z, double heading = double.NaN)
        {
            if (Ground.World != null && (!ClearAhead(x, z) || Ground.WaterAt(x, z, out _) == Ski.Sim.World.Ponds.Water.Open
                || Ground.Collide(new V3(x / M, Ground.SurfaceY(x, z) / M + .3, z / M), .6, out _)))
                (x, z) = SnowNear(x, z);
            Spawn(x, z, double.IsNaN(heading) ? null : heading, 4);
            Controls.Reset();
            OnDropped?.Invoke();
        }

        /// <summary>R: restart at the beacon, or the last landmark.</summary>
        public void Restart() => Drop(Beacon != null ? "@beacon" : ActiveLandmark);

        /// <summary>T: the lift to the summit.</summary>
        public void Summit() => Drop("Summit");

        /// <summary>B: plant the beacon where the skier stands.</summary>
        public void PlantBeacon()
        {
            if (WipedOut || !S.Grounded) { OnNote?.Invoke(ShellText.BeaconNeedsSnow(Phone)); return; }
            var wp = WorldPosition();
            Beacon = wp;
            OnBeaconChanged?.Invoke(Beacon);
            OnNote?.Invoke(ShellText.BeaconPlanted(Phone));
        }

        /// <summary>Shift+B: take the beacon away.</summary>
        public void ClearBeacon()
        {
            if (Beacon == null) return;
            Beacon = null;
            OnBeaconChanged?.Invoke(null);
            OnNote?.Invoke(ShellText.BeaconRemoved(Phone));
        }

        /// <summary>One frame (view.js draw, ski mode): read the keys, step the skier, finish and lift.</summary>
        public void Frame(double dtSec, in HeldKeys keys, double camAngle, double orbitDeg)
        {
            GateBursts.Clear();
            HillUnder(out var hillHeading, out var hillSlope);
            var input = Controls.Read(keys, S, WipedOut, camAngle, orbitDeg, dtSec, hillHeading, hillSlope);
            // At the bottom the skier throws the skis sideways and stops, whatever is held.
            if (Finished) input = new RideInput { Slide = 1 };
            StepSkier(dtSec, input);
            if (++frames % 240 == 0) Ground.TrimCaches();
            var wp = WorldPosition();
            Snowfield.Recenter(wp.X, wp.Z);
            var r = JsMath.Hypot(wp.X, wp.Z);
            if (!Finished && !WipedOut && (ToValley ? InTheValley(wp) : r > BaseRadius)) FinishedAt = Clock;
            if (Finished && Clock - FinishedAt > LiftDelay) Summit();
        }

        /// <summary>Beyond the web game: the whole mountain ends where it runs out into its valley, not at a ring round it.</summary>
        public bool ToValley => SizePct >= 100 && Ground.World?.Country != null;
        /// <summary>Summit to valley floor, metres.</summary>
        public double WholeM => ToValley ? (Massif.Summit - Country.Bottom) / M : BaseRadius / M;

        /// <summary>How far there is to go from a place, metres: down to the valley floor, or out to the ring.</summary>
        public double LeftM(double x, double z) => ToValley ? (Ground.SurfaceY(x, z) - Country.Bottom) / M : (BaseRadius - JsMath.Hypot(x, z)) / M;

        /// <summary>How far down the mountain a place is: 0 the summit, 1 the bottom.</summary>
        public double DownAt(double x, double z) => Math.Min(1, Math.Max(0, 1 - LeftM(x, z) / Math.Max(1e-9, WholeM)));

        /// <summary>The flat is run out across as far as the skis carry, or to the banner before a village; then the run is over.</summary>
        const double RunOutM = 90;
        double flatX, flatZ;
        bool onFlat;

        bool InTheValley(in V3 wp)
        {
            if (wp.Y > Country.Bottom + .25) { onFlat = false; return false; }
            if (!onFlat && wp.Y <= Country.Bottom && S.Grounded) (onFlat, flatX, flatZ) = (true, wp.X, wp.Z);
            if (!onFlat || !S.Grounded) return false;
            var home = Ground.World.Country.PlaceAt(wp.X, wp.Z);
            if (home?.Kind == PlaceKind.Base) return home.Frame(wp.X, wp.Z).s > -50 || S.Speed < 2;
            return S.Speed < 4 || JsMath.Hypot(wp.X - flatX, wp.Z - flatZ) > RunOutM * M;
        }

        /// <summary>How far each way the hill is read for which way it falls, metres: the lie of the slope, not its bumps.</summary>
        const double HillSpan = 14;

        /// <summary>The yaw straight down the hill the skier stands on and its steepness (rise over run), read broadly.</summary>
        public void HillUnder(out double heading, out double slope)
        {
            double x = S.P.X, z = S.P.Z;
            var gx = (Ground.Rough(x - HillSpan, z) - Ground.Rough(x + HillSpan, z)) / (2 * HillSpan);
            var gz = (Ground.Rough(x, z - HillSpan) - Ground.Rough(x, z + HillSpan)) / (2 * HillSpan);
            slope = JsMath.Hypot(gx, gz);
            heading = Math.Atan2(gx, gz);
        }

        /// <summary>Which way the land falls round the skier and a little ahead of them (metres down per metre along x and z), over rings of
        /// 12, 30 and 65 m: the ridge or the valley side they are on, not the bump. The nearer counts for more. All of it is looked at
        /// when it is asked for <paramref name="afresh"/>; else two more of its points, the rest as they were a moment ago.</summary>
        public void LieOfTheLand(out double x, out double z, bool afresh = true)
        {
            x = z = 0;
            double cx = S.P.X + S.V.X * .6, cz = S.P.Z + S.V.Z * .6;
            lieAt = (lieAt + 1) % lie.Length;
            for (var n = 0; n < lie.Length; n++)
            {
                // Opposite points, the rings turned against each other.
                int ring = n / 4, k = n % 4;
                double r = ring == 0 ? 12 : ring == 1 ? 30 : 65, w = (ring == 0 ? .4 : ring == 1 ? .37 : .23) / (4 * r);
                double a = (k + .5 * ring) * Math.PI / 4, sx = Math.Sin(a), sz = Math.Cos(a);
                if (afresh || n == lieAt) lie[n] = Ground.Rough(cx - sx * r, cz - sz * r) - Ground.Rough(cx + sx * r, cz + sz * r);
                x += sx * lie[n] * w;
                z += sz * lie[n] * w;
            }
        }
        readonly double[] lie = new double[12];
        int lieAt;

        /// <summary>m:ss of the run so far, or of the finished run.</summary>
        public string RunClock()
        {
            var ms = Math.Max(0, ((Finished ? FinishedAt : Clock) - RunStart) * 1000);
            return $"{Math.Floor(ms / 60000)}:{(Math.Floor(ms / 1000) % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture)}";
        }

        /// <summary>view.js REASONS: the wipeout card's line.</summary>
        public static string Reason(string why) => why switch
        {
            "rock" => "Skied onto rock", "tree" => "Clipped a tree", "wall" => "Hit something solid", "speed" => "Too fast to hold",
            "spun" => "Spun out", "sideways" => "Landed sideways", "backslap" => "Landed on your back", "faceplant" => "Over the tips",
            "slam" => "Landed flat", "stumble" => "Could not save it", "water" => "Went for a swim", _ => "Down",
        };

        /// <summary>skier.mjs telemetry().snowType.</summary>
        public string SnowType()
        {
            var s = S.Snow;
            return s.Rock != 0 ? "rock" : s.Ice != 0 ? "ice" : s.Firm > 0.6 ? "groomed" : s.Depth > 0.3 ? "deep powder" : "powder";
        }
    }
}
