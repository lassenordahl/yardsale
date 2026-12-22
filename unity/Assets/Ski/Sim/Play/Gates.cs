using System;
using System.Collections.Generic;
using Ski.Sim.Paint;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// gates.mjs createGates: race gates that give way, as hinged poles do. A pole struck is laid over about its hinge
    /// just above the snow, whips back up and shivers still; nothing stops a skier. The skier is in metres; the poles
    /// and the drawn positions in mountain units. Engine-free: <see cref="Positions"/> holds each course's rewritten
    /// vertices (rest order, three floats each) and <see cref="Changed"/> says which to re-upload.
    /// </summary>
    public sealed class Gates
    {
        const double LayRate = 45, Feet = .3, Arm = .12, Lean = .8, Ahead = .4, Behind = .9;

        static double Keep(string kind, bool over) => kind == "gs" ? (over ? .95 : .99) : (over ? .975 : .996);
        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Smooth(double a, double b, double x) { var t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        public sealed class Pole
        {
            public Set Set;
            public string Kind;
            public int Gate, Panel, Side;
            public bool Turning;
            public double X, Y, Z, H, Px, Py, Pz, Hm;
            public int[] Mates;
            public double Tx, Tz, Wx, Wz, Hold, Hx, Hz = 1;
            public bool Passing;
        }

        public sealed class Set
        {
            public RaceCourse Course;
            public int First, Awake;
            public bool Drawn;
            public float[] Out;
        }

        public struct Hit { public string Kind; public bool Over, Left, Turning; public double Keep, X, Y, Z; }
        public struct Next { public double T; public string Kind; public bool Over, Left, Turning; }

        readonly double M;
        /// <summary>The hinge's spring: <see cref="GateSpring.Web"/> unless the game asks for more bounce.</summary>
        public GateSpring Spring = GateSpring.Web;
        readonly Func<double, double, double> groundAt;
        public readonly List<Set> Sets = new();
        public readonly List<Pole> Poles = new();
        /// <summary>Sets redrawn by the last <see cref="Update"/>.</summary>
        public readonly List<Set> Changed = new();
        readonly List<Hit> hits = new();

        public Gates(IEnumerable<RaceCourse> courses, double metre, Func<double, double, double> groundAt = null)
        {
            M = metre;
            this.groundAt = groundAt;
            foreach (var course in courses)
            {
                if (course.Rest == null || course.Feet.Count == 0) continue;
                var set = new Set { Course = course, First = Poles.Count, Out = (float[])course.Rest.Clone() };
                Sets.Add(set);
                foreach (var f in course.Feet)
                {
                    var mates = new int[f.Mates?.Length ?? 0];
                    for (var i = 0; i < mates.Length; i++) mates[i] = set.First + f.Mates[i];
                    Poles.Add(new Pole
                    {
                        Set = set, Kind = f.Kind, Gate = f.Gate, Panel = f.Panel, Turning = f.Turning, Side = f.Side,
                        X = f.X, Y = f.Y, Z = f.Z, H = f.H, Px = f.X / M, Py = f.Y / M, Pz = f.Z / M, Hm = f.H / M, Mates = mates,
                    });
                }
            }
        }

        public int Count => Poles.Count;

        /// <summary>How far a pole can lie over toward (dx, dz) before it is on the snow.</summary>
        double Flat(Pole pole, double dx, double dz)
        {
            if (groundAt == null) return Math.PI / 2 - .06;
            var e = pole.H * .7;
            var fall = pole.Y - groundAt(pole.X + dx * e, pole.Z + dz * e);
            return Math.PI / 2 + Math.Atan2(fall, e) - .06;
        }

        /// <summary>Where a pole is against a body at p travelling along (fx, fz), edged (+ a right turn).</summary>
        static (double a, double u, string how) Against(Pole pole, V3 p, double fx, double fz, double edge, double lean)
        {
            double rx = pole.Px - p.X, rz = pole.Pz - p.Z;
            double a = rx * fx + rz * fz, u = rx * fz - rz * fx;
            string how = null;
            double left = Feet + Arm + (edge < 0 ? Lean * lean : 0), right = Feet + Arm + (edge > 0 ? Lean * lean : 0);
            if (u < left && u > -right) how = Math.Abs(u) < Feet ? "over" : "block";
            return (a, u, how);
        }

        static (double fx, double fz, double speed) Heading(RiderState s)
        {
            var sp = JsMath.Hypot(s.V.X, s.V.Z);
            return sp > .5 ? (s.V.X / sp, s.V.Z / sp, sp) : (Math.Sin(s.Yaw), Math.Cos(s.Yaw), sp);
        }

        static void Lay(Pole pole, double angle, double dx, double dz, double speed, double reach)
        {
            if (!pole.Passing && speed > 0)
            {
                var w = Math.Min(LayRate, speed / Math.Max(.3, reach));
                pole.Wx = dx * w; pole.Wz = dz * w;
            }
            pole.Hold = Math.Max(pole.Hold, angle);
            pole.Hx = dx; pole.Hz = dz;
        }

        /// <summary>touch: the skier against the gates, once a frame; what was struck this frame (reused list).</summary>
        public List<Hit> Touch(RiderState s)
        {
            hits.Clear();
            var (fx, fz, speed) = Heading(s);
            foreach (var pole in Poles)
            {
                if (Math.Abs(pole.Px - s.P.X) > 3 || Math.Abs(pole.Pz - s.P.Z) > 3) { pole.Passing = false; continue; }
                var (a, u, how) = Against(pole, s.P, fx, fz, s.Edge, Math.Abs(s.Edge));
                if (how == null || a > Ahead || a < -Behind) { pole.Passing = false; continue; }
                var up = !s.Grounded ? s.P.Y - (groundAt != null ? groundAt(s.P.X * M, s.P.Z * M) / M : pole.Py) : 0;
                if (up > pole.Hm * .9) { pole.Passing = false; continue; }
                var over = how == "over" || up > .25;
                var outward = over ? 0 : .3 * Math.Sign(u);
                var l = JsMath.Hypot(fx + outward * fz, fz - outward * fx);
                if (l == 0) l = 1;
                double dx = (fx + outward * fz) / l, dz = (fz - outward * fx) / l;
                var most = Flat(pole, dx, dz);
                var angle = over ? most : Math.Min(most, 1.05 + .3 * Smooth(Feet + .5, Feet, Math.Abs(u)));
                var fresh = !pole.Passing;
                Lay(pole, angle, dx, dz, speed, over ? .3 : .9);
                foreach (var m in pole.Mates)
                    if (Poles[m] != pole) { Lay(Poles[m], angle * (over ? .97 : .85), dx, dz, speed, over ? .3 : .9); Poles[m].Passing = true; }
                if (fresh) hits.Add(new Hit { Kind = pole.Kind, Over = over, Left = u > 0, Turning = pole.Turning, Keep = Keep(pole.Kind, over), X = pole.X, Y = pole.Y, Z = pole.Z });
                pole.Passing = true;
            }
            return hits;
        }

        /// <summary>sweep: anything else that sweeps through (a tumbling body) lays over the poles within r metres of p.</summary>
        public void Sweep(V3 p, double vx, double vz, double r = .6)
        {
            var sp = JsMath.Hypot(vx, vz);
            if (sp < .3) return;
            double fx = vx / sp, fz = vz / sp;
            foreach (var pole in Poles)
            {
                var d = JsMath.Hypot(pole.Px - p.X, pole.Pz - p.Z);
                if (d > r || p.Y - pole.Py > pole.Hm) continue;
                Lay(pole, Flat(pole, fx, fz), fx, fz, sp, .4);
                pole.Passing = true;
            }
        }

        /// <summary>ahead: the next pole the skier is about to meet, for the body to get ready.</summary>
        public bool AheadOf(RiderState s, out Next best, double within = .5)
        {
            best = default;
            var found = false;
            var (fx, fz, speed) = Heading(s);
            if (speed < 3) return false;
            foreach (var pole in Poles)
            {
                if (Math.Abs(pole.Px - s.P.X) > 14 || Math.Abs(pole.Pz - s.P.Z) > 14) continue;
                if (pole.Passing || JsMath.Hypot(pole.Tx, pole.Tz) > .5) continue;
                var z = Against(pole, s.P, fx, fz, 0, 0);
                var t = (z.a - Ahead) / speed;
                if (t < 0 || t > within || (found && t >= best.T)) continue;
                var u = z.u - .5 * speed * s.YawRate * t * t;
                var inside = u * s.Edge < 0 && Math.Abs(s.Edge) > .15;
                var reach = Feet + Arm + (inside ? Lean * Math.Max(.7, Math.Abs(s.Edge)) : 0);
                if (Math.Abs(u) > reach) continue;
                best = new Next { T = t, Kind = pole.Kind, Over = Math.Abs(u) < Feet, Left = u > 0, Turning = pole.Turning };
                found = true;
            }
            return found;
        }

        /// <summary>update: let the hinges work, and redraw the gates that moved.</summary>
        public void Update(double dt)
        {
            var h = Math.Min(dt, 1.0 / 30);
            Changed.Clear();
            foreach (var set in Sets) set.Awake = 0;
            foreach (var pole in Poles)
            {
                var still = pole.Tx == 0 && pole.Tz == 0 && pole.Wx == 0 && pole.Wz == 0;
                if (still && pole.Hold == 0) continue;
                for (var k = 0; k < 2; k++)
                {
                    var e = h / 2;
                    pole.Wx += (-Spring.Stiff * pole.Tx - Spring.Damp * pole.Wx) * e;
                    pole.Wz += (-Spring.Stiff * pole.Tz - Spring.Damp * pole.Wz) * e;
                    pole.Tx += pole.Wx * e;
                    pole.Tz += pole.Wz * e;
                }
                var angle = JsMath.Hypot(pole.Tx, pole.Tz);
                if (pole.Hold != 0)
                {
                    var along = pole.Tx * pole.Hx + pole.Tz * pole.Hz;
                    if (along < pole.Hold)
                    {
                        var next = Math.Min(pole.Hold, Math.Max(along, 0) + LayRate * h);
                        pole.Tx = pole.Hx * next; pole.Tz = pole.Hz * next;
                        if (next >= pole.Hold) pole.Wx = pole.Wz = 0;
                        angle = next;
                    }
                    pole.Hold = 0;
                }
                if (angle > 1e-6)
                {
                    double dx = pole.Tx / angle, dz = pole.Tz / angle, most = Flat(pole, dx, dz);
                    if (angle > most)
                    {
                        pole.Tx = dx * most; pole.Tz = dz * most;
                        var outward = pole.Wx * dx + pole.Wz * dz;
                        if (outward > 0) { pole.Wx -= dx * outward * 1.15; pole.Wz -= dz * outward * 1.15; }
                    }
                }
                if (JsMath.Hypot(pole.Tx, pole.Tz) < 2e-3 && JsMath.Hypot(pole.Wx, pole.Wz) < 2e-2) pole.Tx = pole.Tz = pole.Wx = pole.Wz = 0;
                pole.Set.Awake++;
            }
            foreach (var set in Sets)
            {
                if (set.Awake > 0 || set.Drawn) { Draw(set); Changed.Add(set); }
                set.Drawn = set.Awake > 0;
            }
        }

        static void Turn(Pole pole, double x, double y, double z, out double ox, out double oy, out double oz)
        {
            var ry = y - pole.Y;
            var angle = JsMath.Hypot(pole.Tx, pole.Tz);
            if (angle < 1e-6 || ry < .003) { ox = x; oy = y; oz = z; return; }
            double dx = pole.Tx / angle, dz = pole.Tz / angle, c = Math.Cos(angle), sn = Math.Sin(angle);
            double rx = x - pole.X, rz = z - pole.Z, rd = rx * dx + rz * dz;
            var nd = rd * c + ry * sn;
            ox = pole.X + rx + (nd - rd) * dx;
            oy = pole.Y + ry * c - rd * sn;
            oz = pole.Z + rz + (nd - rd) * dz;
        }

        void Draw(Set set)
        {
            var course = set.Course;
            var rest = course.Rest;
            var output = set.Out;
            for (int i = 0, j = 0; i < course.BindA.Count; i++, j += 3)
            {
                double x = rest[j], y = rest[j + 1], z = rest[j + 2];
                int a = course.BindA[i], b = course.BindB[i];
                if (a < 0) { output[j] = (float)x; output[j + 1] = (float)y; output[j + 2] = (float)z; continue; }
                Turn(Poles[set.First + a], x, y, z, out var ox, out var oy, out var oz);
                if (b != a)
                {
                    Turn(Poles[set.First + b], x, y, z, out var qx, out var qy, out var qz);
                    double k = course.BindT[i];
                    ox += (qx - ox) * k; oy += (qy - oy) * k; oz += (qz - oz) * k;
                }
                output[j] = (float)ox; output[j + 1] = (float)oy; output[j + 2] = (float)oz;
            }
        }
    }

    /// <summary>
    /// A gate hinge's spring (gates.mjs STIFF and DAMP): per radian of lean, and per radian a second. Less damping
    /// lets a struck pole whip further past upright and shiver longer before it stands still.
    /// </summary>
    public readonly struct GateSpring
    {
        public readonly double Stiff, Damp;
        public GateSpring(double stiff, double damp) { Stiff = stiff; Damp = damp; }

        /// <summary>The web game's hinge (damping ratio about 0.29).</summary>
        public static readonly GateSpring Web = new(190, 8);
        /// <summary>The port's: the owner asked for the gates to bounce more when skied through (damping ratio about 0.16).</summary>
        public static readonly GateSpring Bouncy = new(160, 4);

        /// <summary>How much of critical damping this is (1 stops without overshoot).</summary>
        public double DampingRatio => Damp / (2 * System.Math.Sqrt(Stiff));
    }
}
