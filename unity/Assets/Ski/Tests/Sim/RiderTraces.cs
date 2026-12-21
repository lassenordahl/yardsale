using System;
using System.Collections.Generic;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The scripted runs of reference/scripts/golden-rider.mjs SCENARIOS, by the same names: keep the two in step.
    /// Each runs 20 s through <see cref="Strips.Run"/> and samples every 6th frame (0.1 s), and the crash frame.
    /// </summary>
    public static class RiderTraces
    {
        public const int Columns = 12;
        public static readonly string[] Fields = { "frame", "x", "y", "z", "yaw", "speed", "edge", "sink", "pitch", "wobble", "grounded", "crashed" };

        public sealed class Scenario
        {
            public Func<IRideTerrain> Terrain;
            public string Ski;
            public double Speed, Yaw;
            public Feel Feel;
            public Func<Strips.InputFn> Input; // a fresh input (with its own state) per run
        }

        const double DEG = Math.PI / 180;
        static double Alternate(double t, double period) => Math.Floor(t / period) % 2 != 0 ? -1 : 1;

        public static readonly Dictionary<string, Scenario> All = new()
        {
            ["carve-s"] = new() { Terrain = () => Strips.Plane(15), Speed = 8, Input = () => (t, _) => new RideInput { Steer = Alternate(t, 1.4) } },
            ["carve-s-race"] = new() { Terrain = () => Strips.Plane(15), Ski = "race", Speed = 8, Input = () => (t, _) => new RideInput { Steer = Alternate(t, 1.1) } },
            ["slide-stop"] = new() { Terrain = () => Strips.Plane(18), Input = () => (t, _) => t < 4 ? default : new RideInput { Slide = 1, Steer = 1 } },
            ["tuck"] = new() { Terrain = () => Strips.Plane(25), Input = () => (_, _) => new RideInput { Tuck = true } },
            ["kicker-pop-spin"] = new()
            {
                Terrain = () => Strips.Kicker(22),
                Input = () => (_, st) => st.Grounded
                    ? new RideInput { Crouch = st.P.Z > 38 && st.P.Z < 49.8 }
                    : st.AirTime > 0.05 && st.AirTime < 1.05 ? new RideInput { Steer = 1, Tuck = true } : default,
            },
            ["kicker-backflip"] = new()
            {
                Terrain = () => Strips.Kicker(22),
                Input = () => (_, st) => !st.Grounded && st.AirTime > 0.05 && st.AirTime < 1.05 ? new RideInput { Flip = 1, Tuck = true } : default,
            },
            ["powder-turns"] = new() { Terrain = () => Strips.PowderPlane(25), Speed = 6, Input = () => (t, _) => new RideInput { Steer = Alternate(t, 1.2) } },
            ["powder-turns-wide"] = new() { Terrain = () => Strips.PowderPlane(25), Ski = "powder", Speed = 6, Input = () => (t, _) => new RideInput { Steer = Alternate(t, 1.2) } },
            ["tree"] = new() { Terrain = () => Strips.Plane(20, solids: new[] { new Strips.Solid(0, 40, 0.3) }) },
            ["flick"] = new()
            {
                Terrain = () => Strips.Plane(18),
                Input = () =>
                {
                    var done = false;
                    return (_, st) =>
                    {
                        if (!done && st.Grounded && st.Speed > 12) { done = true; return RideInput.Flick(1, 1); }
                        return new RideInput { Tuck = done && !st.Grounded };
                    };
                },
            },
            ["skate-pole"] = new() { Terrain = () => Strips.Plane(0), Input = () => (t, _) => new RideInput { Pole = t % 1.5 < 1.0 / 60 } },
            ["hike"] = new() { Terrain = () => Strips.Plane(12), Yaw = Math.PI, Input = () => (t, _) => new RideInput { Hike = t < 12, Steer = t > 6 && t < 7 ? 1 : 0 } },
            ["wavy"] = new() { Terrain = () => new Strips.Profile(z => -0.3 * z + Math.Sin(z / 4)), Input = () => (t, _) => new RideInput { Steer = Math.Sin(t * 2) } },
            ["landing-backseat"] = new()
            {
                Terrain = () => Strips.Kicker(22),
                Feel = Feel.Defaults().With(("assistDeg", 0)),
                Input = () =>
                {
                    var set = false;
                    return (_, st) =>
                    {
                        if (!st.Grounded && st.AirTime > 0.4 && !set) { set = true; st.Yaw += 60 * DEG; }
                        if (set && !st.Grounded) { st.SpinRate = 0; st.PitchRate = 0; st.Tricked = true; }
                        return default;
                    };
                },
            },
        };

        public sealed class Trace
        {
            public readonly List<double[]> Samples = new();
            public readonly List<(int frame, RideEvent e)> Events = new();
        }

        public static Trace Run(Scenario sc)
        {
            var trace = new Trace();
            var frame = 0;
            var seen = 0;
            void Record(Rider rider, Strips.RunLog log)
            {
                frame++;
                for (; seen < log.Events.Count; seen++) trace.Events.Add((frame, log.Events[seen]));
                var s = rider.State;
                if (frame % 6 == 0 || s.Crashed)
                    trace.Samples.Add(new double[] { frame, s.P.X, s.P.Y, s.P.Z, s.Yaw, s.Speed, s.Edge, s.Sink, s.Pitch, s.Wobble, s.Grounded ? 1 : 0, s.Crashed ? 1 : 0 });
            }
            Strips.Run(sc.Terrain(), new Strips.RunOptions
            {
                Seconds = 20, Ski = sc.Ski ?? Skis.DefaultSki, Speed = sc.Speed, Yaw = sc.Yaw, Feel = sc.Feel,
                Input = sc.Input?.Invoke(), Frame = Record,
            });
            return trace;
        }
    }
}
