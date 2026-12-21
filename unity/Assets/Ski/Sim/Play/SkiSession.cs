using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;
using Ski.Sim.Ride;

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
        /// <summary>A drop happened: the camera snaps round (view.js dropSkier).</summary>
        public event Action OnDropped;

        V3 airPivot;
        bool hasLast;
        double lastX, lastZ;
        (double x, double z, double heading) spawnPoint;
        readonly List<RideEvent> events = new();
        long frames;

        public SkiSession(SkierGround ground, Feel feel = null, SkiDef ski = null)
        {
            Ground = ground;
            Rider = new Rider(ground, feel ?? Feel.Defaults(), ski ?? Skis.AllMountain);
            ground.Velocity = () => Rider.State.V;
            ground.RebuildSolids();
        }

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
            airPivot = new V3(S.N.X * BodyHeight, S.N.Y * BodyHeight, S.N.Z * BodyHeight);
            hasLast = true;
            lastX = mx;
            lastZ = mz;
            Active = true;
        }

        /// <summary>Drop the skier in at (mx, mz), already moving (skier.mjs spawn).</summary>
        public void Spawn(double mx, double mz, double? heading = null, double speed = 4.8)
        {
            var h = heading ?? Ground.DownhillHeadingAt(mx, mz);
            spawnPoint = (mx, mz, h);
            DistanceM = 0;
            Place(mx, mz, h, speed * 1.6);
        }

        /// <summary>Stand back up where the crash ended, skis on, pointed downhill, with a hop.</summary>
        public void StandUp()
        {
            if (State == Mode.Ride) return;
            var wp = WorldPosition();
            double x = wp.X, z = wp.Z;
            // Out of a lake: stand up on the nearest shore.
            if (Ground.World != null && Ground.WaterAt(x, z, out _) == Ski.Sim.World.Ponds.Water.Open) (x, z) = Ground.World.Ponds.Exit(x, z);
            Place(x, z, Ground.DownhillHeadingAt(x, z), 0);
            Rider.Hop(3.4);
        }

        /// <summary>Pelvis height above the snow in mountain units: the camera's target (skier.mjs worldPosition).</summary>
        public V3 WorldPosition()
        {
            var s = S;
            var c = s.Grounded ? new V3(s.N.X * BodyHeight, s.N.Y * BodyHeight, s.N.Z * BodyHeight) : airPivot;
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
                var up = AnkleHeight - s.Sink;
                o = new V3(s.P.X + y.X * up, s.P.Y + y.Y * up, s.P.Z + y.Z * up);
            }
            else
            {
                double cp = Math.Cos(s.Pitch), sp = Math.Sin(s.Pitch);
                z = new V3(Math.Sin(s.Yaw) * cp, sp, Math.Cos(s.Yaw) * cp);
                x = new V3(Math.Cos(s.Yaw), 0, -Math.Sin(s.Yaw));
                y = V3.Cross(z, x);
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
                    if (ev.Type == RideEvent.Land)
                    {
                        var text = NameTrick(ev);
                        if (text != null) { Trick = text; TrickAt = Clock; TricksNamed++; }
                    }
                    else if (ev.Type == RideEvent.Crash) { Crash = ev; State = Mode.Down; }
                }
                // Open water: in you go, unless fast and flat enough to skim across (skier.mjs step).
                if (State == Mode.Ride && S.Grounded && Ground.World != null &&
                    Ground.WaterAt(S.P.X * M, S.P.Z * M, out _) == Ski.Sim.World.Ponds.Water.Open)
                {
                    var st = S;
                    var sp = JsMath.Hypot(st.V.X, st.V.Z);
                    if (sp > Rider.Feel.SkimSpeed && Math.Abs(st.Edge) < 0.6 && st.Slide < 0.35)
                    {
                        var keep = Math.Exp(-dt * (0.16 + 0.5 * Math.Abs(st.Edge)));
                        st.V = new V3(st.V.X * keep, st.V.Y, st.V.Z * keep);
                        Skimming = true;
                    }
                    else
                    {
                        Crash = new RideEvent { Type = RideEvent.Crash, Reason = "water" };
                        State = Mode.Down;
                    }
                }
                else Skimming = false;
                if ((int)(Clock * 2) != (int)((Clock - dt) * 2)) Ground.RebuildSolids();
                // poseRide's pivot: the middle of the body in the air, drifting toward the snow below.
                var s = S;
                if (s.Grounded) airPivot = new V3(s.N.X * BodyHeight, s.N.Y * BodyHeight, s.N.Z * BodyHeight);
                else
                {
                    var n = Ground.Normal(s.P.X, s.P.Z);
                    var k = 1 - Math.Exp(-dt / 0.3);
                    airPivot = new V3(airPivot.X + (n.X * BodyHeight - airPivot.X) * k, airPivot.Y + (n.Y * BodyHeight - airPivot.Y) * k,
                        airPivot.Z + (n.Z * BodyHeight - airPivot.Z) * k);
                }
            }
            var wp = WorldPosition();
            if (hasLast)
            {
                var dm = JsMath.Hypot(wp.X - lastX, wp.Z - lastZ) / M;
                if (dm < 20) DistanceM += dm;
            }
            hasLast = true;
            lastX = wp.X;
            lastZ = wp.Z;
        }

        // --- view.js ---

        /// <summary>view.js skiDropFor: where a drop puts the skier.</summary>
        (double x, double z, double? heading, double speed) DropFor(string name)
        {
            if (name == "@beacon" && Beacon is { } b) return (b.X, b.Z, null, 1.5);
            // Summit, and every landmark not yet placed on this mountain.
            var a = 247 * Math.PI / 180;
            return (.55 * Math.Sin(a), .55 * Math.Cos(a), a, 3.8);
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

        /// <summary>R: restart at the beacon, or the last landmark.</summary>
        public void Restart() => Drop(Beacon != null ? "@beacon" : ActiveLandmark);

        /// <summary>T: the lift to the summit.</summary>
        public void Summit() => Drop("Summit");

        /// <summary>B: plant the beacon where the skier stands.</summary>
        public void PlantBeacon()
        {
            if (WipedOut || !S.Grounded) { OnNote?.Invoke("Plant a beacon while standing on snow"); return; }
            var wp = WorldPosition();
            Beacon = wp;
            OnBeaconChanged?.Invoke(Beacon);
            OnNote?.Invoke("Beacon planted · R restarts here · Shift+B removes it");
        }

        /// <summary>Shift+B: take the beacon away.</summary>
        public void ClearBeacon()
        {
            if (Beacon == null) return;
            Beacon = null;
            OnBeaconChanged?.Invoke(null);
            OnNote?.Invoke("Beacon removed · R restarts at the last landmark");
        }

        /// <summary>One frame (view.js draw, ski mode): read the keys, step the skier, finish and lift.</summary>
        public void Frame(double dtSec, in HeldKeys keys, double camAngle, double orbitDeg)
        {
            var input = Controls.Read(keys, S, WipedOut, camAngle, orbitDeg);
            // At the bottom the skier throws the skis sideways and stops, whatever is held.
            if (Finished) input = new RideInput { Slide = 1 };
            StepSkier(dtSec, input);
            if (++frames % 240 == 0) Ground.TrimCaches();
            var wp = WorldPosition();
            var r = JsMath.Hypot(wp.X, wp.Z);
            if (!Finished && r > BaseRadius && !WipedOut) FinishedAt = Clock;
            if (Finished && Clock - FinishedAt > LiftDelay) Summit();
        }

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
