using System;
using System.Collections.Generic;

namespace Ski.Sim.Ride
{
    /// <summary>
    /// strips.mjs: simple terrains that each isolate one part of the feel, and the measurements taken on them.
    /// Every strip runs downhill along +z from the origin. Headless; used by the ride tests and the feel table.
    /// </summary>
    public static class Strips
    {
        const double DEG = Math.PI / 180;
        public static readonly SnowAt Groomed = new(0.03, 1);
        public static readonly SnowAt PowderSnow = new(0.45, 0);

        public struct Solid { public double X, Z, R; public Solid(double x, double z, double r) { X = x; Z = z; R = r; } }

        /// <summary>A terrain from a height profile y(z), uniform across x (strips.mjs profile).</summary>
        public sealed class Profile : IRideTerrain
        {
            readonly Func<double, double> y;
            readonly Func<double, double, SnowAt> snow;
            readonly Solid[] solids;
            const double e = 0.05;

            public Profile(Func<double, double> y, SnowAt? snow = null, Func<double, double, SnowAt> snowAt = null, Solid[] solids = null)
            {
                this.y = y;
                var fixedSnow = snow ?? Groomed;
                this.snow = snowAt ?? ((_, _) => fixedSnow);
                this.solids = solids ?? Array.Empty<Solid>();
            }

            public double Height(double x, double z) => y(z);

            public V3 Normal(double x, double z)
            {
                var d = (y(z + e) - y(z - e)) / (2 * e);
                var l = JsMath.Hypot(d, 1);
                return new V3(0, 1 / l, -d / l);
            }

            public SnowAt Snow(double x, double z) => snow(x, z);
            public bool HasSolids => true;

            public bool Collide(V3 p, double r, out SolidHit hit)
            {
                foreach (var o in solids)
                {
                    double dx = p.X - o.X, dz = p.Z - o.Z, d = JsMath.Hypot(dx, dz);
                    if (d < o.R + r)
                    {
                        var dd = d == 0 ? 1 : d;
                        hit = new SolidHit { Kind = "tree", Nx = dx / dd, Nz = dz / dd, Depth = o.R + r - d, Keep = 1 };
                        return true;
                    }
                }
                hit = default;
                return false;
            }
        }

        public static Profile Plane(double deg, SnowAt? snow = null, Solid[] solids = null)
        {
            var t = Math.Tan(deg * DEG);
            return new Profile(z => -t * z, snow, null, solids);
        }

        public static Profile PowderPlane(double deg) => Plane(deg, PowderSnow);

        /// <summary><c>drop</c> metres of slope at <c>deg</c>, then dead flat, joined over 12 m.</summary>
        public static Profile Runout(double deg = 20, double drop = 25)
        {
            double t = Math.Tan(deg * DEG), zEnd = drop / t;
            return new Profile(z =>
            {
                if (z < zEnd - 6) return -t * z;
                if (z > zEnd + 6) return -drop;
                var u = (z - (zEnd - 6)) / 12;
                return -t * (zEnd - 6) - t * 12 * (u - u * u / 2);
            });
        }

        /// <summary>Slope at <c>deg</c>, then a rise of <c>up</c> metres over <c>width</c>, then slope again.</summary>
        public static Profile Roller(double deg = 20, double drop = 20, double up = 3, double width = 24)
        {
            double t = Math.Tan(deg * DEG), z0 = drop / t;
            return new Profile(z =>
            {
                var b = -t * Math.Min(z, z0) - t * Math.Max(0, z - z0 - width);
                if (z <= z0 || z >= z0 + width) return b;
                var u = (z - z0) / width;
                var sn = Math.Sin(Math.PI * u);
                return b + up * (sn * sn) + (-t * 0) * u;
            });
        }

        /// <summary>A show kicker on a slope: <c>length</c> of ramp curling up to <c>lipDeg</c> above the horizon, then a
        /// landing at the slope's angle.</summary>
        public static Profile Kicker(double deg = 22, double runIn = 45, double length = 6, double lipDeg = 12, double gap = 0)
        {
            double t = Math.Tan(deg * DEG), lip = Math.Tan(lipDeg * DEG);
            double z0 = runIn, z1 = runIn + length;
            // Quadratic from the slope's grade to the lip's grade.
            double Ramp(double z) { var u = z - z0; return -t * z0 - t * u + (t + lip) * u * u / (2 * length); }
            var top = Ramp(z1);
            return new Profile(z =>
            {
                if (z < z0) return -t * z;
                if (z <= z1) return Ramp(z);
                // Past the lip the deck drops straight back to the slope.
                return Math.Max(top - 20 * (z - z1 - gap), -t * z);
            });
        }

        /// <summary>Input for a frame: (t, state) → what is held.</summary>
        public delegate RideInput InputFn(double t, RiderState state);
        /// <summary>Stop early when this says so.</summary>
        public delegate bool UntilFn(RiderState state, RunLog log);

        public sealed class RunLog
        {
            public readonly List<RideEvent> Events = new();
            public double MaxSpeed, T;
            public RideEvent Find(string type) => Events.Find(e => e.Type == type);
            public bool Has(string type) => Events.Exists(e => e.Type == type);
        }

        public sealed class RunOptions
        {
            public double Seconds = 10;
            public InputFn Input;
            public Feel Feel;
            public string Ski = Skis.DefaultSki;
            public double X, Z, Yaw, Speed;
            public UntilFn Until;
            /// <summary>The ride's departures from the web (null: the web's own).</summary>
            public RideTuning Tune;
            /// <summary>Called after every frame, before the stop checks (for traces).</summary>
            public Action<Rider, RunLog> Frame;
        }

        public readonly struct RunResult
        {
            public readonly Rider Rider;
            public readonly RunLog Log;
            public RiderState S => Rider.State;
            public RunResult(Rider rider, RunLog log) { Rider = rider; Log = log; }
        }

        /// <summary>strips.mjs run: a rider on a terrain for <c>seconds</c> at 60 frames a second.</summary>
        public static RunResult Run(IRideTerrain terrain, RunOptions o)
        {
            var rider = new Rider(terrain, o.Feel ?? Feel.Defaults(), Skis.Get(o.Ski ?? Skis.DefaultSki));
            if (o.Tune != null) rider.Tune = o.Tune;
            rider.Reset(o.X, o.Z, o.Yaw, o.Speed);
            const double dt = 1.0 / 60;
            var log = new RunLog();
            for (double t = 0; t < o.Seconds; t += dt)
            {
                var input = o.Input?.Invoke(t, rider.State) ?? default;
                rider.Step(input, dt);
                rider.TakeEvents(log.Events);
                log.MaxSpeed = Math.Max(log.MaxSpeed, rider.State.Speed);
                log.T = t + dt;
                o.Frame?.Invoke(rider, log);
                if (rider.State.Crashed || (o.Until != null && o.Until(rider.State, log))) break;
            }
            return new RunResult(rider, log);
        }

        static RunOptions Opts(string ski, Feel feel) => new() { Ski = ski ?? Skis.DefaultSki, Feel = feel };

        // --- measurements -------------------------------------------------------

        /// <summary>Speed after <c>seconds</c> straight down a slope.</summary>
        public static double Cruise(double deg, bool tuck = false, double seconds = 40, string ski = null, Feel feel = null)
        {
            var o = Opts(ski, feel);
            o.Seconds = seconds;
            o.Input = (_, _) => new RideInput { Tuck = tuck };
            return Run(Plane(deg), o).S.Speed;
        }

        /// <summary>Metres glided across the flat after a 25 m drop, with no skating.</summary>
        public static double Glide(string ski = null, Feel feel = null)
        {
            var t = Math.Tan(20 * DEG);
            var zEnd = 25 / t + 6;
            var o = Opts(ski, (feel ?? Feel.Defaults()).With(("skateSpeed", 0)));
            o.Seconds = 60;
            o.Until = (st, _) => st.P.Z > zEnd && st.Speed < 0.3;
            return Run(Runout(20, 25), o).S.P.Z - zEnd;
        }

        public struct Jump { public double AirTime, TakeoffSpeed; public string Quality; public RiderState S; }

        /// <summary>Airtime and distance off the standard kicker, riding straight in.</summary>
        public static Jump JumpOff(bool pop = false, string ski = null, Feel feel = null)
        {
            var o = Opts(ski, feel);
            o.Seconds = 30;
            o.Input = (_, st) => new RideInput { Crouch = pop && st.Grounded && st.P.Z > 38 && st.P.Z < 49.8 };
            o.Until = (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash);
            var r = Run(Kicker(22), o);
            var takeoff = r.Log.Find(RideEvent.Takeoff);
            var land = r.Log.Find(RideEvent.Land);
            var crash = r.Log.Find(RideEvent.Crash);
            return new Jump
            {
                AirTime = land?.AirTime ?? crash?.Landing?.AirTime ?? 0,
                TakeoffSpeed = takeoff?.Speed ?? 0,
                Quality = land?.Quality ?? crash?.Reason ?? "none",
                S = r.S,
            };
        }

        public struct Carving { public double Radius, DriftDeg, Speed; public bool Crashed; public List<RideEvent> Events; }

        /// <summary>Radius of a held carve at <c>speed</c> on a gentle slope, and the drift angle in it.</summary>
        public static Carving Carve(double speed = 10, double steer = 1, double slide = 0, double seconds = 1.6, string ski = null, Feel feel = null)
        {
            var o = Opts(ski, feel);
            o.Seconds = seconds;
            o.Speed = speed;
            o.Input = (_, _) => new RideInput { Steer = steer, Slide = slide };
            var r = Run(Plane(8), o);
            var s = r.S;
            var yawRate = s.YawRate == 0 ? 1e-9 : s.YawRate;
            return new Carving { Radius = Math.Abs(s.Speed / yawRate), DriftDeg = s.Beta / DEG, Speed = s.Speed, Crashed = s.Crashed, Events = r.Log.Events };
        }

        /// <summary>Speed left after a full slide held for <c>seconds</c> from <c>speed</c>.</summary>
        public static double Check(double speed = 12, double seconds = 1, string ski = null, Feel feel = null)
        {
            var o = Opts(ski, feel);
            o.Seconds = seconds;
            o.Speed = speed;
            o.Input = (_, _) => new RideInput { Slide = 1, Steer = 1 };
            return Run(Plane(15), o).S.Speed;
        }

        /// <summary>Does a landing with the skis <c>yawDeg</c> off straight and the body <c>pitchDeg</c> back stay up?
        /// Returns the landing quality, or the crash reason.</summary>
        public static string Landing(double yawDeg = 0, double pitchDeg = 0, string ski = null, Feel feel = null)
        {
            var set = false;
            var o = Opts(ski, (feel ?? Feel.Defaults()).With(("assistDeg", 0)));
            o.Seconds = 30;
            // Turn the skier in mid-air by hand, with the pull toward straight switched off.
            o.Input = (_, st) =>
            {
                if (!st.Grounded && st.AirTime > 0.4 && !set) { set = true; st.Yaw += yawDeg * DEG; st.Pitch += pitchDeg * DEG; }
                if (set) { st.SpinRate = 0; st.PitchRate = 0; st.Tricked = true; }
                return default;
            };
            o.Until = (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash);
            var r = Run(Kicker(22), o);
            var land = r.Log.Find(RideEvent.Land);
            var crash = r.Log.Find(RideEvent.Crash);
            return crash?.Reason ?? land?.Quality ?? "none";
        }

        public struct Trick { public double Deg, Flips; public string Quality; }

        /// <summary>A spin (or with flip, a flip) held for <c>hold</c> seconds off the kicker.</summary>
        public static Trick Spin(double hold = 1, double flip = 0, string ski = null, Feel feel = null)
        {
            var o = Opts(ski, feel);
            o.Seconds = 30;
            // Pressed once in the air: a trick has to be asked for there (or popped into).
            o.Input = (_, st) => !st.Grounded && st.AirTime > 0.05 && st.AirTime < hold + 0.05
                ? new RideInput { Steer = flip != 0 ? 0 : 1, Flip = flip, Tuck = true }
                : default;
            o.Until = (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash);
            var r = Run(Kicker(22), o);
            var crash = r.Log.Find(RideEvent.Crash);
            var land = r.Log.Find(RideEvent.Land) ?? crash?.Landing;
            return new Trick { Deg = Math.Abs(land?.SpinDeg ?? 0), Flips = Math.Abs(land?.Flips ?? 0), Quality = crash?.Reason ?? land?.Quality ?? "none" };
        }

        public struct Climbing { public bool Cleared; public double Speed; }

        /// <summary>Over a roller after a 20 m drop: coasting, or skating.</summary>
        public static Climbing Climb(double up = 5, double width = 30, bool skate = false, string ski = null, Feel feel = null)
        {
            var t = Math.Tan(20 * DEG);
            var z0 = 20 / t;
            var top = false;
            var f = feel ?? Feel.Defaults();
            var o = Opts(ski, skate ? f : f.With(("skateSpeed", 0)));
            o.Seconds = 90;
            o.Until = (st, _) =>
            {
                if (st.P.Z > z0 + width / 2) top = true;
                return top || (!skate && st.P.Z > z0 && st.Speed < 0.3);
            };
            var r = Run(Roller(20, 20, up, width), o);
            return new Climbing { Cleared = top, Speed = r.S.Speed };
        }

        /// <summary>strips.mjs report: the whole table, values rounded as the JS rounds them for printing.</summary>
        public static List<(string key, object value)> Report(string ski = null, Feel feel = null)
        {
            static double R(double n, int d = 1) => JsMath.ToFixed(n, d);
            static string Str(double n) => JsMath.NumberToString(n);
            var j = JumpOff(false, ski, feel);
            var jp = JumpOff(true, ski, feel);
            var c = Carve(ski: ski, feel: feel);
            var sl = Carve(slide: 1, seconds: 0.6, ski: ski, feel: feel);
            object Tuck32()
            {
                var oo = Opts(ski, feel);
                oo.Seconds = 40;
                oo.Input = (_, _) => new RideInput { Tuck = true };
                var s = Run(Plane(32), oo).S;
                return s.Crashed ? $"crash at {Str(R(s.T))} s" : R(s.Speed);
            }
            double To8()
            {
                var oo = Opts(ski, feel);
                oo.Seconds = 40;
                oo.Until = (st, _) => st.Speed >= 8;
                return Run(Plane(22), oo).Log.T;
            }
            double SkateOn(double deg)
            {
                var oo = Opts(ski, feel);
                oo.Seconds = 12;
                return Run(Plane(deg), oo).S.Speed;
            }
            string SpinText(double hold, double flip = 0)
            {
                var x = Spin(hold, flip, ski, feel);
                return flip != 0 ? $"{Str(R(x.Flips, 2))} {x.Quality}" : $"{Str(R(x.Deg, 0))}° {x.Quality}";
            }
            return new List<(string, object)>
            {
                ("cruise 12° (m/s)", R(Cruise(12, ski: ski, feel: feel))),
                ("cruise 22° (m/s)", R(Cruise(22, ski: ski, feel: feel))),
                ("tuck 22° (m/s)", R(Cruise(22, true, ski: ski, feel: feel))),
                ("cruise 32° (m/s)", R(Cruise(32, ski: ski, feel: feel))),
                ("tuck 32° (m/s, or crash)", Tuck32()),
                ("to 8 m/s on 22° (s)", R(To8())),
                ("flat glide after 25 m drop (m)", R(Glide(ski, feel))),
                ("skate speed on flat (m/s)", R(SkateOn(0))),
                ("skate speed up 12° (m/s)", R(SkateOn(-12))),
                ("5 m roller after 20 m drop, coasting", Climb(ski: ski, feel: feel).Cleared ? "cleared" : "stalled"),
                ("8 m roller after 20 m drop, skating", Climb(8, 50, true, ski, feel).Cleared ? "cleared" : "stalled"),
                ("carve radius at 10 m/s (m)", R(c.Radius)),
                ("carve drift at 10 m/s (°)", R(c.DriftDeg)),
                ("slide drift after 0.6 s (°)", R(sl.DriftDeg)),
                ("12 m/s after 1 s slide (m/s)", R(Check(ski: ski, feel: feel))),
                ("kicker airtime (s)", R(j.AirTime, 2)),
                ("kicker airtime with pop (s)", R(jp.AirTime, 2)),
                ("kicker landing", $"{j.Quality} / {jp.Quality}"),
                ("land 15° off", Landing(15, ski: ski, feel: feel)),
                ("land 40° off", Landing(40, ski: ski, feel: feel)),
                ("land 70° off", Landing(70, ski: ski, feel: feel)),
                ("land backwards", Landing(180, ski: ski, feel: feel)),
                ("land 30° back seat", Landing(pitchDeg: 30, ski: ski, feel: feel)),
                ("land 50° back seat", Landing(pitchDeg: 50, ski: ski, feel: feel)),
                ("land 80° back seat", Landing(pitchDeg: 80, ski: ski, feel: feel)),
                ("spin held 1.0 s", SpinText(1.0)),
                ("spin held 0.5 s", SpinText(0.5)),
                ("backflip held 1.0 s", SpinText(1.0, 1)),
            };
        }
    }
}
