using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    /// <summary>What a place on the lower mountain is.</summary>
    public enum PlaceKind { Peak, Spine, Cliffs, Lake, Village, Canyon, Jumps, Moguls, Powder, Boulders, Forest, Larches }

    /// <summary>
    /// One place on the lower mountain. Its own frame is in metres from its middle: s down the fall line, q across it.
    /// </summary>
    public sealed class Place
    {
        const double M = Units.Metre;
        public PlaceKind Kind;
        public int Index;
        /// <summary>Its middle (units), the ground's height there before it was shaped, which way is down, and how steep.</summary>
        public double X, Z, Y, Dx, Dz, Grade;
        /// <summary>How far out it reaches, metres, and how big it is (peaks: 1 is a 24 m horn).</summary>
        public double Radius, Size = 1;
        public uint Seed;
        /// <summary>A number of its own from 0 to 2 pi, that sets where its bends and gaps fall.</summary>
        public double Phase;
        public double Reach => Radius * M;

        /// <summary>Rock crests: points (s, q, metres over the slope).</summary>
        internal readonly List<(double s, double q, double up)[]> Ribs = new();
        /// <summary>A smoothed bed down its middle, every <see cref="BedStep"/> metres from -Radius: what a lane is graded to (units).</summary>
        internal double[] Bed;
        internal const double BedStep = 4;
        /// <summary>Half a graded lane's width, metres; 0 without one.</summary>
        internal double Lane;
        internal (double s, double q, double r, double up)[] Mounds;
        /// <summary>Which side a peak's higher horn is on, 1 or -1.</summary>
        internal double Hand = 1;

        public PondSite Lake;
        public readonly List<RampSite> Ramps = new();
        /// <summary>Huts: x, z, yaw, seed (as the cabins).</summary>
        public readonly List<double[]> Huts = new();
        public readonly List<(double x, double z, double tx, double tz)> Masts = new();
        public readonly List<Crag> Crags = new();
        /// <summary>Its own trees (x, z, height in units, form), stood on the ground by whoever has it.</summary>
        public readonly List<(double x, double z, double h, TreeForm form)> Trees = new();

        public (double x, double z) At(double s, double q) => (X + (s * Dx + q * Dz) * M, Z + (s * Dz - q * Dx) * M);

        public (double s, double q) Frame(double x, double z)
        {
            double rx = (x - X) / M, rz = (z - Z) / M;
            return (rx * Dx + rz * Dz, rx * Dz - rz * Dx);
        }

        /// <summary>What the signposts call it.</summary>
        public string Name => Kind switch
        {
            PlaceKind.Peak => "Rock peak", PlaceKind.Spine => "Rock spine", PlaceKind.Cliffs => "Cliff drop", PlaceKind.Lake => "Frozen lake",
            PlaceKind.Village => "Village", PlaceKind.Canyon => "Canyon", PlaceKind.Jumps => "Terrain park", PlaceKind.Moguls => "Moguls",
            PlaceKind.Powder => "Powder field", PlaceKind.Boulders => "Boulder field", PlaceKind.Forest => "Old forest", _ => "Larch grove",
        };

        /// <summary>The middle of the way through it, metres across at s: what its rocks and trees keep off.</summary>
        internal double Way(double s) => Kind switch
        {
            PlaceKind.Canyon => 9 * Math.Sin(s / 21 + Phase),
            PlaceKind.Peak => -11 * Hand * Size, // the gully between its horns
            PlaceKind.Spine => 18, // down one side of it
            PlaceKind.Boulders => 11 * Math.Sin(s / 24 + Phase),
            PlaceKind.Forest or PlaceKind.Larches => 13 * Math.Sin(s / 27 + Phase),
            _ => 0,
        };
    }

    /// <summary>
    /// Beyond the web game, asked for by the owner ("once I get below the summit line all the biomes and activities and
    /// things disappear"): the mountain below the resort. The web's stops at 400 m of the 1300 to the bottom; past it is
    /// one long slope with small bumps and the odd groomed run. This lays places over all of the rest: rock peaks and
    /// spines like the summit's, cliff bands, lakes, villages, canyons, jump lines, moguls, powder, boulders and woods, each kind
    /// spread evenly round and down the mountain, and chairlifts between them. All of it comes from the seed.
    /// The tiles' ground, the skier's ground and the signposts read the same <see cref="Shape"/>.
    /// </summary>
    public sealed class Country
    {
        const double M = Units.Metre;
        /// <summary>Places stay out of the core's square, and end where the runs do.</summary>
        const double Core = 30.4, Far = 97;
        const double Cell = 4;

        public readonly double Seed;
        public readonly List<Place> Places = new();
        public readonly List<List<LiftPoint>> Lifts = new();
        /// <summary>Every place's lake, asked as the core's are.</summary>
        public readonly Ponds Ponds = new(new List<PondSite>());
        readonly Dictionary<long, Place[]> cells = new();

        Country(double seed) { Seed = seed; }

        static double Smooth(double t)
        {
            var c = t <= 0 ? 0 : t >= 1 ? 1 : t;
            return c * c * (3 - 2 * c);
        }

        static double Mix(double a, double b, double t) => a + (b - a) * t;
        static double Bell(double t) => Math.Exp(-t * t);

        /// <summary>Smooth value noise, -1 to 1, on cells of <paramref name="cell"/> metres.</summary>
        static double Noise(double x, double z, double cell, uint salt)
        {
            double u = x / cell, v = z / cell, i = Math.Floor(u), j = Math.Floor(v);
            double fu = Smooth(u - i), fv = Smooth(v - j);
            static double At(double a, double b, uint salt)
            {
                unchecked
                {
                    var h = (uint)(int)a * 374761393u + (uint)(int)b * 668265263u + salt * 2246822519u;
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return (h ^ (h >> 16)) / 2147483647.5 - 1;
                }
            }
            return (At(i, j, salt) * (1 - fu) + At(i + 1, j, salt) * fu) * (1 - fv) + (At(i, j + 1, salt) * (1 - fu) + At(i + 1, j + 1, salt) * fu) * fv;
        }

        // --- where everything goes ---

        /// <summary>How many of each, how far out each reaches (metres), how far apart two of a kind stay (units), and the pitch it wants.</summary>
        static readonly (PlaceKind kind, int count, double radius, double apart, double pitch)[] Wanted =
        {
            (PlaceKind.Peak, 24, 56, 14, .75), (PlaceKind.Lake, 17, 58, 15, .45), (PlaceKind.Village, 15, 56, 16, .5), (PlaceKind.Canyon, 18, 60, 14, .7),
            (PlaceKind.Cliffs, 25, 48, 12.5, .65), (PlaceKind.Jumps, 20, 54, 14, .6), (PlaceKind.Spine, 17, 56, 14, .75), (PlaceKind.Forest, 21, 46, 13, .6),
            (PlaceKind.Moguls, 17, 44, 14, .65), (PlaceKind.Boulders, 24, 42, 12.5, .65), (PlaceKind.Larches, 16, 44, 14, .6), (PlaceKind.Powder, 22, 42, 12.5, .6),
        };

        /// <summary>The country of a seed over the ungroomed snow <paramref name="h"/> (units).</summary>
        public static Country Plan(Func<double, double, double> h, double seed)
        {
            var c = new Country(seed);
            var s = (uint)(JsMath.ToInt32(seed) ^ 0x5c1f);
            double Rand() => (s = 1664525u * s + 1013904223u) / 4294967296.0;
            c.PlanLifts(h, Rand);
            foreach (var (kind, count, radius, apart, pitch) in Wanted)
                for (var n = 0; n < count; n++)
                {
                    var size = kind == PlaceKind.Peak ? (n < 6 ? 1.45 + .3 * Rand() : .85 + .4 * Rand()) : 1;
                    var reach = radius * size * M;
                    (double x, double z) best = default;
                    var bestScore = double.NegativeInfinity;
                    var found = 0;
                    for (var trial = 0; trial < 400 && found < 7; trial++)
                    {
                        // A third of the tries even over the snow, the rest even down the hill, so the first of it is met just below the resort.
                        double r = trial % 3 == 0 ? Math.Sqrt(Mix(32 * 32, Far * Far, Rand())) : Mix(32, Far, Rand()), a = Rand() * 2 * Math.PI;
                        double x = r * Math.Sin(a), z = r * Math.Cos(a);
                        if (Math.Max(Math.Abs(x), Math.Abs(z)) < Core + reach || r > Far - .4 * reach) continue;
                        if (x > -6 && x < 15 && z < -27 + reach && z > -42 - reach) continue; // the north face's fine ledge keeps its ground
                        var free = true;
                        var empty = 5.0;
                        foreach (var p in c.Places)
                        {
                            var d = JsMath.Hypot(p.X - x, p.Z - z);
                            empty = Math.Min(empty, d - p.Reach - reach);
                            if (d < p.Reach + reach + .3 || (p.Kind == kind && d < apart)) { free = false; break; }
                        }
                        if (!free || c.NearLift(x, z, reach * .9)) continue;
                        found++;
                        var (_, _, grade) = Pitch(h, x, z);
                        var score = .06 * empty - Math.Abs(grade - pitch); // where it suits the slope, and where there is least
                        if (score > bestScore) { bestScore = score; best = (x, z); }
                    }
                    if (found == 0) break;
                    c.Add(h, kind, best.x, best.z, radius * size, size, Rand);
                }
            c.Index();
            foreach (var p in c.Places) c.Dress(p, h, Rand);
            return c;
        }

        /// <summary>The fall line over a place's breadth, not over its bumps.</summary>
        static (double dx, double dz, double grade) Pitch(Func<double, double, double> h, double x, double z)
        {
            const double e = 1.8;
            double gx = h(x - e, z) - h(x + e, z), gz = h(x, z - e) - h(x, z + e), d = JsMath.Hypot(gx, gz);
            var r = JsMath.Hypot(x, z);
            if (d < 1e-6) return (x / r, z / r, 0);
            return (gx / d, gz / d, d / (2 * e));
        }

        void Add(Func<double, double, double> h, PlaceKind kind, double x, double z, double radius, double size, Func<double> rand)
        {
            var (dx, dz, grade) = Pitch(h, x, z);
            var p = new Place
            {
                Kind = kind, Index = Places.Count, X = x, Z = z, Y = h(x, z), Dx = dx, Dz = dz, Grade = grade, Radius = radius, Size = size,
                Phase = 2 * Math.PI * rand(), Seed = (uint)(rand() * 4294967295.0),
            };
            Places.Add(p);
            switch (kind)
            {
                case PlaceKind.Peak: Horns(p, rand); break;
                case PlaceKind.Spine: SpineOf(p, rand); break;
                case PlaceKind.Jumps: p.Lane = 11; break;
                case PlaceKind.Moguls: p.Lane = 17; break;
                case PlaceKind.Village: p.Lane = 9; break;
                case PlaceKind.Powder:
                {
                    p.Mounds = new (double, double, double, double)[15];
                    for (var k = 0; k < p.Mounds.Length; k++)
                    {
                        double a = 2 * Math.PI * rand(), r = 33 * Math.Sqrt(rand()), wide = 5 + 4.5 * rand();
                        p.Mounds[k] = (r * Math.Cos(a), r * Math.Sin(a), wide, wide * (.17 + .11 * rand()));
                    }
                    break;
                }
                case PlaceKind.Lake:
                {
                    var site = new PondSite { X = x, Z = z, R = 1.1 + .4 * rand(), Phase = 2 * Math.PI * rand(), Kind = new[] { "frozen", "half", "frozen", "open" }[(int)(rand() * 4)] };
                    double sum = 0;
                    for (var k = 0; k < 24; k++) sum += h(x + site.R * Math.Cos(k * Math.PI / 12), z + site.R * Math.Sin(k * Math.PI / 12));
                    site.L = sum / 24 - .1;
                    p.Lake = site;
                    Ponds.List.Add(site);
                    break;
                }
            }
            if (p.Lane <= 0) return;
            var n = 2 * (int)Math.Ceiling(radius / Place.BedStep) + 1;
            var raw = new double[n];
            for (var k = 0; k < n; k++)
            {
                double y = 0;
                foreach (var q in new[] { -6.0, 0, 6 })
                {
                    var (u, v) = p.At((k - n / 2) * Place.BedStep, q);
                    y += h(u, v) / 3;
                }
                raw[k] = y;
            }
            p.Bed = new double[n];
            for (var k = 0; k < n; k++)
            {
                double y = 0, sum = 0;
                for (var j = -4; j <= 4; j++)
                {
                    // Past the ends the line runs on as it was going, or the smoothing would level it.
                    int a = Math.Min(n - 1, Math.Max(0, k + j)), b = Math.Min(n - 1, Math.Max(0, k - j));
                    var t = k + j == a ? raw[a] : 2 * raw[k] - raw[b];
                    var w = Bell(j / 2.4);
                    y += w * t; sum += w;
                }
                p.Bed[k] = y / sum;
            }
            for (var k = 1; k < n; k++) p.Bed[k] = Math.Min(p.Bed[k], p.Bed[k - 1] - .12 * Place.BedStep * M);
        }

        static double BedAt(Place p, double s)
        {
            var u = s / Place.BedStep + p.Bed.Length / 2;
            u = Math.Min(p.Bed.Length - 1.001, Math.Max(0, u));
            var i = (int)u;
            return p.Bed[i] + (p.Bed[i + 1] - p.Bed[i]) * (u - i);
        }

        /// <summary>A peak as the summit is one: a main horn with ribs running down from it, and a lower one beside it with a snow gully between.</summary>
        static void Horns(Place p, Func<double> rand)
        {
            var k = p.Size;
            double side = p.Hand = rand() < .5 ? -1 : 1;
            double J(double a) => a * (2 * rand() - 1);
            (double, double, double)[] Rib(params (double s, double q, double up)[] pts)
            {
                var a = new (double, double, double)[pts.Length];
                for (var i = 0; i < a.Length; i++)
                {
                    var loose = i == 0 ? 0 : 3.0;
                    a[i] = ((pts[i].s + J(loose)) * k, (pts[i].q + J(loose)) * side * k, pts[i].up * k * (i == 0 ? 1 : .9 + .2 * rand()));
                }
                return a;
            }
            var top = 23 + 5 * rand();
            p.Ribs.Add(Rib((-4, 16, top), (9, 13, .56 * top), (25, 12, 6), (41, 14, 0)));
            p.Ribs.Add(Rib((-4, 16, top), (6, 27, .5 * top), (18, 35, 6), (29, 40, 0)));
            p.Ribs.Add(Rib((-4, 16, top), (-15, 19, .42 * top), (-27, 21, 0)));
            p.Ribs.Add(Rib((-4, 16, top), (-9, 31, .36 * top), (-9, 43, 0)));
            var low = 12 + 4 * rand();
            p.Ribs.Add(Rib((8, -29, low), (20, -33, .5 * low), (36, -34, 0)));
            p.Ribs.Add(Rib((8, -29, low), (0, -38, .4 * low), (-6, -47, 0)));
            p.Ribs.Add(Rib((8, -29, low), (-6, -30, .35 * low), (-18, -32, 0)));
        }

        /// <summary>A spine: one long crest down the hill, higher and lower, with a snow face to ride either side.</summary>
        static void SpineOf(Place p, Func<double> rand)
        {
            var line = new (double, double, double)[7];
            for (var i = 0; i < line.Length; i++)
            {
                var s = -48 + 16.0 * i;
                line[i] = (s, 6 * Math.Sin(s / 17 + p.Phase) + 2 * (rand() - .5), i == 0 || i == line.Length - 1 ? 0 : 7.5 + 7 * rand());
            }
            p.Ribs.Add(line);
            // A buttress to one side of its highest part.
            var (s0, q0, u0) = line[3];
            var hand = rand() < .5 ? -1 : 1;
            p.Ribs.Add(new[] { (s0, q0, u0), (s0 + 9, q0 + hand * 11, .45 * u0), (s0 + 17, q0 + hand * 20, 0) });
        }

        // --- the lifts ---

        void PlanLifts(Func<double, double, double> h, Func<double> rand)
        {
            const double step = 1.9;
            for (var trial = 0; trial < 3000 && Lifts.Count < 6; trial++)
            {
                double a = 2 * Math.PI * rand(), bearing = a + (rand() - .5) * .3, radius = Mix(66, 92, rand());
                double u = Math.Sin(bearing), v = Math.Cos(bearing), x0 = radius * Math.Sin(a), z0 = radius * Math.Cos(a);
                var spans = 13 + (int)(rand() * 7);
                var route = new List<LiftPoint>();
                var ok = true;
                for (var i = 0; i <= spans && ok; i++)
                {
                    double x = x0 - i * step * u, z = z0 - i * step * v;
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) < Core + 1.2) { ok = false; break; }
                    route.Add(new LiftPoint(x, h(x, z), z));
                    foreach (var line in Lifts)
                    {
                        // A good way round the mountain from every other.
                        var t = line[line.Count / 2];
                        var turn = Math.Abs(Math.IEEERemainder(Math.Atan2(t.X, t.Z) - Math.Atan2(x, z), 2 * Math.PI));
                        if (turn < .78) { ok = false; break; }
                    }
                    if (i > 0)
                    {
                        var grade = (TopOf(route, i, i == spans) - TopOf(route, i - 1, false)) / step;
                        if (grade < .05 || grade > 1.15) ok = false;
                    }
                }
                if (!ok) continue;
                double stand = 0;
                foreach (var end in new[] { 0, spans })
                    foreach (var d in new[] { -.18, .18 })
                        stand = Math.Max(stand, Math.Abs(h(route[end].X + d * u, route[end].Z + d * v) - route[end].Y));
                if (stand > .22 || Clearance(route, h) > .3) continue;
                Lifts.Add(route);
            }
        }

        /// <summary>Where the rope hangs at a tower (<c>Lifts.Top</c>), of a route still being drawn.</summary>
        static double TopOf(List<LiftPoint> route, int i, bool last) => route[i].Y + (i == 0 || last ? .215 : .47);

        /// <summary>How much taller every tower has to be for the chairs to clear the ground <paramref name="h"/> between them.</summary>
        static double Clearance(List<LiftPoint> route, Func<double, double, double> h)
        {
            double most = 0;
            for (var i = 0; i + 1 < route.Count; i++)
                for (var k = 0; k <= 8; k++)
                {
                    var t = k / 8.0;
                    var cable = global::Ski.Sim.World.Lifts.Cable(route, i, t);
                    var ground = h(route[i].X + (route[i + 1].X - route[i].X) * t, route[i].Z + (route[i + 1].Z - route[i].Z) * t);
                    most = Math.Max(most, ground + .17 - cable);
                }
            return most;
        }

        /// <summary>Stands a lift on the finished ground.</summary>
        public static void Settle(List<LiftPoint> route, Func<double, double, double> ground)
        {
            foreach (var p in route) { p.Y = ground(p.X, p.Z); p.Extension = 0; }
            var up = Clearance(route, ground);
            foreach (var p in route) p.Extension = up;
        }

        public bool NearLift(double x, double z, double pad)
        {
            foreach (var line in Lifts)
            {
                var a = line[0];
                var b = line[line.Count - 1];
                double dx = b.X - a.X, dz = b.Z - a.Z, t = Math.Min(1, Math.Max(0, ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz)));
                if (JsMath.Hypot(x - a.X - t * dx, z - a.Z - t * dz) < pad + .3) return true;
            }
            return false;
        }

        // --- what is there at a point ---

        static long Key(int i, int j) => ((long)i << 32) | (uint)j;

        void Index()
        {
            var lists = new Dictionary<long, List<Place>>();
            foreach (var p in Places)
                for (var i = (int)Math.Floor((p.X - p.Reach) / Cell); i <= (int)Math.Floor((p.X + p.Reach) / Cell); i++)
                    for (var j = (int)Math.Floor((p.Z - p.Reach) / Cell); j <= (int)Math.Floor((p.Z + p.Reach) / Cell); j++)
                    {
                        if (!lists.TryGetValue(Key(i, j), out var list)) lists[Key(i, j)] = list = new List<Place>();
                        list.Add(p);
                    }
            foreach (var pair in lists) cells[pair.Key] = pair.Value.ToArray();
        }

        /// <summary>The place (x, z) is in, or null: no two overlap.</summary>
        public Place PlaceAt(double x, double z)
        {
            if (!cells.TryGetValue(Key((int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell)), out var list)) return null;
            foreach (var p in list)
            {
                double dx = x - p.X, dz = z - p.Z;
                if (dx * dx + dz * dz < p.Reach * p.Reach) return p;
            }
            return null;
        }

        /// <summary>What a place does to one point of the ground.</summary>
        public struct Ground
        {
            /// <summary>The height (units), how much of it is bare rock, how groomed, and how far built (ridden just as it is drawn), 0 to 1.</summary>
            public double Y, Rock, Pack, Hard;
            /// <summary>How far the place's own snow lies over what rock was here before.</summary>
            public double Fill;
            /// <summary>How much of what the ground was groomed to before is left.</summary>
            public double Keep;
        }

        /// <summary>The ground of <paramref name="p"/> at (x, z), which without it is <paramref name="y"/> high (units).</summary>
        public static Ground Shape(Place p, double x, double z, double y)
        {
            var g = new Ground { Y = y, Keep = 1 };
            var (s, q) = p.Frame(x, z);
            var from = Math.Sqrt(s * s + q * q);
            // Everything has run out into the mountain's own slope by the edge.
            var here = Smooth((p.Radius - from) / (.22 * p.Radius));
            if (here <= 0) return g;
            g.Fill = Smooth(2 * here);
            switch (p.Kind)
            {
                case PlaceKind.Peak:
                case PlaceKind.Spine:
                {
                    double face = p.Kind == PlaceKind.Peak ? 1.02 : .92, up = double.NegativeInfinity;
                    double ws = s + 2.4 * Noise(s, q, 11, p.Seed), wq = q + 2.4 * Noise(s, q, 11, p.Seed + 1);
                    foreach (var line in p.Ribs)
                        for (var k = 0; k + 1 < line.Length; k++)
                        {
                            var (s0, q0, u0) = line[k];
                            var (s1, q1, u1) = line[k + 1];
                            double ds = s1 - s0, dq = q1 - q0, t = Math.Min(1, Math.Max(0, ((ws - s0) * ds + (wq - q0) * dq) / (ds * ds + dq * dq)));
                            double es = ws - s0 - t * ds, eq = wq - q0 - t * dq;
                            up = Math.Max(up, u0 + (u1 - u0) * t - face * Math.Sqrt(es * es + eq * eq));
                        }
                    if (up < -8) return g;
                    // Broken as rock breaks, where it stands out of the snow; the wind has filled in the side it is come at from.
                    var over = Smooth(up / 5);
                    up += over * (2.8 * (1 - 2 * Math.Abs(Noise(s, q, 8.5, p.Seed + 2))) + 1.6 * (1 - 2 * Math.Abs(Noise(s, q, 4.4, p.Seed + 3))));
                    const double soft = 1.1;
                    var lift = Math.Max(up, 0) + soft * Math.Log(1 + Math.Exp(-Math.Abs(up) / soft));
                    g.Y = y + here * lift * M;
                    var drift = p.Kind == PlaceKind.Peak ? Smooth((s / p.Size + 21) / 12) : Smooth((s + 40) / 12);
                    g.Rock = here * drift * Edge((up - 2.2) / face + 2.4 * Noise(s, q, 8, p.Seed + 4));
                    g.Keep = 1 - Smooth(up + 1);
                    return g;
                }
                case PlaceKind.Cliffs:
                {
                    // Two steps, one below the other, each a snow shelf that ends in rock, with ways down through the gaps.
                    foreach (var (at, turn, tall) in new Steps(p))
                    {
                        var edge = at + 4 * Math.Sin(q / 12 + p.Phase + turn) + 1.6 * Noise(q, turn, 6, p.Seed);
                        var gaps = Smooth((Math.Abs(Math.Sin(Math.PI * (q / 31 + turn))) - .30) / .28);
                        var high = tall * gaps * here * (1 + .18 * Noise(q, turn, 9, p.Seed + 5));
                        var t = s - edge;
                        const double shelf = 26, wall = 4.6;
                        if (t <= -shelf || t >= wall + 6) continue;
                        g.Y += high * M * (t < 0 ? Smooth(1 + t / shelf) : Math.Max(0, 1 - t / wall));
                        g.Rock = Math.Max(g.Rock, Edge(Math.Min(t + 2.2, wall + 1.6 - t) + 1.2 * Noise(s, q, 7, p.Seed + 6)) * Smooth((high - .8) / 1.6));
                        g.Keep = Math.Min(g.Keep, 1 - gaps);
                    }
                    return g;
                }
                case PlaceKind.Lake:
                {
                    var lake = p.Lake;
                    var d = Ponds.ShoreDistance(lake, x, z);
                    var target = d < 1 ? lake.L - .006 - .13 * lake.R * (1 - d * d) : lake.L + .045 * Math.Sin(Math.PI * Math.Min(1, Math.Max(0, (d - 1) / .5))) + .03 * (d - 1);
                    var end = p.Reach / lake.R;
                    var w = (1 - Smooth((d - 1.35) / (.95 * end - 1.35))) * Smooth(2 * here);
                    // The headwall it was scooped from: rock in ribs, with snow between them to come down.
                    var wall = w * (1 - w) * 4 * Smooth((-s - 17) / 13);
                    var ribs = Smooth((Noise(q, 0, 11, p.Seed) + .45 * Noise(s, q, 7, p.Seed + 1) + .1) / .5);
                    g.Y = Mix(y, target, w) + wall * ribs * 2.6 * M * here;
                    g.Rock = Smooth((wall - .25) / .5) * ribs;
                    g.Keep = 1 - Smooth(3 * w);
                    return g;
                }
                case PlaceKind.Village:
                {
                    // Terraces: easier ground than the hill's, cut in above and built out below.
                    var level = p.Bed[p.Bed.Length / 2] - Math.Min(.34, p.Grade) * s * M;
                    var w = (1 - Smooth((Math.Abs(q) - 26) / 24)) * (1 - Smooth((Math.Abs(s) - 22) / 26)) * Smooth(here * 2);
                    g.Y = Mix(y, level, w);
                    var street = (1 - Smooth((Math.Abs(q) - 7) / 1.6)) * Smooth((46 - Math.Abs(s)) / 6);
                    g.Pack = street * Smooth(1.5 * w);
                    g.Hard = Smooth(1.2 * w);
                    g.Keep = 1 - w;
                    return g;
                }
                case PlaceKind.Canyon:
                {
                    var ends = Smooth((p.Radius - 4 - Math.Abs(s)) / 20);
                    var off = Math.Abs(q - p.Way(s) + .9 * Noise(s, q, 8, p.Seed));
                    double floor = -3.6 * (1 - Smooth((off - 5) / 8)), rim = 8.5 + 3 * Noise(s, 3, 17, p.Seed + 1);
                    // Steep on the inside, easy down the back.
                    var wall = off < 18 ? rim * Smooth((off - 9.5) / 7.5) : rim * (1 - Smooth((off - 20) / 17));
                    var jag = Smooth((off - 12) / 3) * (1 - Smooth((off - 22) / 5));
                    g.Y = y + ends * here * (floor + wall + jag * 1.3 * (1 - 2 * Math.Abs(Noise(s, q, 6, p.Seed + 2)))) * M;
                    g.Rock = Smooth((ends * here - .3) / .4) * Edge(Math.Min(off - 12.5, 20.5 - off) + 2.2 * Noise(s, q, 9, p.Seed + 3));
                    g.Keep = 1 - ends;
                    return g;
                }
                case PlaceKind.Jumps:
                case PlaceKind.Moguls:
                {
                    var along = Smooth((p.Radius - 3 - Math.Abs(s)) / 14);
                    var w = along * Smooth(2 * here) * (1 - Smooth((Math.Abs(q) - p.Lane) / 12));
                    var bed = BedAt(p, s);
                    if (p.Kind == PlaceKind.Moguls)
                        bed += .85 * M * Math.Cos(Math.PI * (s / 8.4 + q / 7.6)) * Math.Cos(Math.PI * (s / 8.4 - q / 7.6)) * Smooth((p.Lane + 1 - Math.Abs(q)) / 3) * Smooth((p.Radius - 12 - Math.Abs(s)) / 8);
                    g.Y = Mix(y, bed, w);
                    g.Pack = along * (1 - Smooth((Math.Abs(q) - p.Lane + .6) / 1.6)) * (p.Kind == PlaceKind.Moguls ? .55 : 1);
                    g.Hard = w;
                    g.Keep = 1 - w;
                    return g;
                }
                case PlaceKind.Powder:
                {
                    double up = 0;
                    foreach (var (ms, mq, r, high) in p.Mounds)
                    {
                        double ds = (s - ms) / r, dq = (q - mq) / r, d = ds * ds + dq * dq;
                        if (d < 1) up = Math.Max(up, high * (1 - d) * (1 - d) * (1 + .5 * d));
                    }
                    g.Y = y + here * up * M;
                    return g;
                }
                default:
                    return g;
            }
        }

        /// <summary>
        /// Shapes a streamed tile (after groom.mjs gradeTile) and fills in <paramref name="rim"/>, its border's normals, from
        /// <paramref name="before"/>, the ground without the country; <paramref name="own"/> is 1 where a place is. True when any of it is in a place.
        /// </summary>
        public bool ShapeTile(float[] pos, float[] snow, float[] groom, float[] rim, float[] own, Func<double, double, double> before)
        {
            var any = false;
            for (var i = 0; i < snow.Length; i++)
            {
                double x = pos[3 * i], z = pos[3 * i + 2];
                var p = PlaceAt(x, z);
                own[i] = p == null ? 0 : 1;
                if (p == null) continue;
                any = true;
                var g = Shape(p, x, z, pos[3 * i + 1]);
                pos[3 * i + 1] = (float)g.Y;
                snow[i] = (float)CoverOf(g, snow[i]);
                var kept = groom[4 * i + 2] * g.Keep;
                if (g.Pack > kept)
                {
                    var (s, q) = p.Frame(x, z);
                    groom[4 * i] = (float)(q * M);
                    groom[4 * i + 1] = (float)(s * M);
                    groom[4 * i + 2] = (float)g.Pack;
                    groom[4 * i + 3] = p.Kind == PlaceKind.Moguls ? 2 : 4; // moguls keep their own normals, as the web's run 2 does
                }
                else groom[4 * i + 2] = (float)kept;
                if (rim[3 * i] == 0 && rim[3 * i + 1] == 0 && rim[3 * i + 2] == 0) continue;
                const double e = Tiles.Width / (double)Tiles.Subdivisions;
                double At(double u, double v) { var y = before(u, v); var o = PlaceAt(u, v); return o == null ? y : Shape(o, u, v, y).Y; }
                double nx = At(x - e, z) - At(x + e, z), nz = At(x, z - e) - At(x, z + e), ny = 2 * e, l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                rim[3 * i] = (float)(nx / l); rim[3 * i + 1] = (float)(ny / l); rim[3 * i + 2] = (float)(nz / l);
            }
            return any;
        }

        /// <summary>A tile's share of the places' own trees, stood on its ground (<paramref name="nx"/> by <paramref name="nz"/> points).</summary>
        public void Plant(float[] pos, float[] normal, float[] snow, int nx, int nz, List<Tree> into)
        {
            double x0 = pos[0], x1 = pos[3 * (nx - 1)], z0 = pos[2], z1 = pos[3 * (nz - 1) * nx + 2];
            foreach (var p in Places)
            {
                if (p.Trees.Count == 0 || p.X + p.Reach < x0 || p.X - p.Reach > x1 || p.Z + p.Reach < z0 || p.Z - p.Reach > z1) continue;
                foreach (var t in p.Trees)
                {
                    if (t.x < x0 || t.x >= x1 || t.z < z0 || t.z >= z1) continue;
                    int i = 0, j = 0;
                    while (i + 2 < nx && pos[3 * (i + 1)] <= t.x) i++;
                    while (j + 2 < nz && pos[3 * (j + 1) * nx + 2] <= t.z) j++;
                    int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
                    double u = (t.x - pos[3 * a]) / (pos[3 * b] - pos[3 * a]), v = (t.z - pos[3 * a + 2]) / (pos[3 * c + 2] - pos[3 * a + 2]);
                    var y = u + v < 1 ? pos[3 * a + 1] * (1 - u - v) + pos[3 * b + 1] * u + pos[3 * c + 1] * v
                        : pos[3 * d + 1] * (u + v - 1) + pos[3 * c + 1] * (1 - u) + pos[3 * b + 1] * (1 - v);
                    if (snow[a] < .03) continue;
                    double nX = normal[3 * a], nY = normal[3 * a + 1], nZ = normal[3 * a + 2], light = .4 + .55 * Math.Max(0, .9 * nX + .81 * nY - .44 * nZ);
                    var vary = Math.Sin(85 * t.x + 37 * t.z);
                    into.Add(new Tree
                    {
                        X = t.x, Y = y, Z = t.z, H = t.h, Yaw = 40 * vary, Light = Math.Min(1, light), Dx = -nX / nY, Dz = -nZ / nY, Form = t.form,
                        Width = t.form == TreeForm.Mature ? 1.1 + .16 * vary : 1 + .1 * vary, Sink = t.form == TreeForm.Larch ? .045 : .085,
                    });
                }
            }
        }

        /// <summary>The snow lying where there was <paramref name="snow"/> (units deep): none on rock, a good layer on anything built.</summary>
        public static double CoverOf(in Ground g, double snow)
        {
            var lying = Math.Max(snow, .06 * Math.Max(g.Fill, Math.Max(g.Pack, g.Hard)));
            // Thinner toward rock before it stops, so the edge falls between the mesh's points and not along them in steps.
            return g.Rock <= 0 ? lying : (lying + (Math.Min(lying, .03) - lying) * Math.Min(1, 4 * g.Rock)) * (1 - g.Rock);
        }

        /// <summary>How far onto rock, from metres inside its edge: over two of the mesh's cells, for the same reason.</summary>
        static double Edge(double inside) => Smooth((inside + 2.6) / 5.2);

        /// <summary>A cliff place's steps, without garbage: (metres down the hill, turn, height).</summary>
        struct Steps
        {
            readonly Place p;
            int k;
            public Steps(Place p) { this.p = p; k = -1; }
            public Steps GetEnumerator() => this;
            public bool MoveNext() => ++k < 2;
            public (double at, double turn, double tall) Current => k == 0 ? (-9, p.Phase, 5.6 + 2.2 * (p.Seed % 97) / 97.0) : (21, p.Phase + .47, 4.6 + 2 * (p.Seed % 89) / 89.0);
        }

        /// <summary>Nothing grows here: a way through, a lane, a shore, a street, a lift line.</summary>
        public bool Clear(double x, double z)
        {
            if (NearLift(x, z, .12)) return true;
            var p = PlaceAt(x, z);
            if (p == null) return false;
            var (s, q) = p.Frame(x, z);
            switch (p.Kind)
            {
                case PlaceKind.Forest:
                case PlaceKind.Larches: return JsMath.Hypot(s, q) < p.Radius - 3; // it has its own
                case PlaceKind.Jumps:
                case PlaceKind.Moguls: return Math.Abs(q) < p.Lane + 4;
                case PlaceKind.Village: return Math.Abs(q) < 34 && Math.Abs(s) < 34;
                case PlaceKind.Lake: return Ponds.ShoreDistance(p.Lake, x, z) < 1.5;
                case PlaceKind.Canyon: return Math.Abs(q - p.Way(s)) < 22;
                case PlaceKind.Cliffs: return Math.Abs(q) < 40 && s > -34 && s < 40;
                case PlaceKind.Boulders: return Math.Abs(q - p.Way(s)) < 7;
                case PlaceKind.Powder: return JsMath.Hypot(s, q) < 34;
                default: return JsMath.Hypot(s, q) < .8 * p.Radius && Shape(p, x, z, 0).Y > .5 * M;
            }
        }

        /// <summary>One of each kind to start from by name, facing the way the trail map is seen from (north of south, +z), not far down.</summary>
        public void Starts(Dictionary<string, Drop> drops)
        {
            foreach (PlaceKind kind in Enum.GetValues(typeof(PlaceKind)))
            {
                if (!Named.TryGetValue(kind, out var name)) continue;
                Place best = null;
                var least = double.PositiveInfinity;
                foreach (var p in Places)
                {
                    if (p.Kind != kind) continue;
                    var cost = 40 * Math.Abs(Math.Atan2(p.X, p.Z)) + JsMath.Hypot(p.X, p.Z);
                    if (cost < least) { least = cost; best = p; }
                }
                if (best == null) continue;
                var (x, z) = StartOf(best);
                drops[name] = new Drop(x, z, Math.Atan2(best.Dx, best.Dz), 4.5);
            }
        }

        static readonly Dictionary<PlaceKind, string> Named = new()
        {
            [PlaceKind.Peak] = "LowerPeak", [PlaceKind.Cliffs] = "Cliffs", [PlaceKind.Village] = "Village", [PlaceKind.Canyon] = "Canyon",
            [PlaceKind.Jumps] = "JumpLine", [PlaceKind.Forest] = "OldForest",
        };

        /// <summary>Where to come into a place from: the snow above it, on its line.</summary>
        public static (double x, double z) StartOf(Place p) =>
            p.At(-(p.Kind == PlaceKind.Peak ? .72 : .86) * p.Radius, p.Way(-.86 * p.Radius));

        // --- what stands in each ---

        void Dress(Place p, Func<double, double, double> h, Func<double> rand)
        {
            double J(double a) => a * (2 * rand() - 1);
            void Rock(CragKind kind, double s, double q, double size)
            {
                var (x, z) = p.At(s, q);
                var crag = global::Ski.Sim.World.Crags.Make(kind, x, z, p.Dx, p.Dz, Math.Max(.3, p.Grade), size, rand);
                if (p.Crags.Exists(o => JsMath.Hypot(o.X - x, o.Z - z) < o.Radius + crag.Radius + .25)) return;
                p.Crags.Add(crag);
            }
            void Tree(double s, double q, double high, TreeForm form) { var (x, z) = p.At(s, q); p.Trees.Add((x, z, high, form)); }
            void Mast(double s, double q, double ts, double tq) { var (x, z) = p.At(s, q); var (tx, tz) = p.At(ts, tq); p.Masts.Add((x, z, tx, tz)); }
            void Hut(double s, double q, double turn)
            {
                var (x, z) = p.At(s, q);
                p.Huts.Add(new[] { x, z, Math.Atan2(p.Dx, p.Dz) + turn, 178 + Math.Floor(rand() * 9) });
            }
            switch (p.Kind)
            {
                case PlaceKind.Peak:
                    // Blocks fallen from it, off the foot of the lower horn and beside the gully's mouth.
                    for (var k = 0; k < 4; k++)
                    {
                        double s = (28 + J(9)) * p.Size, q = J(38) * p.Size;
                        if (Math.Abs(q - p.Way(s)) > 11) Rock(k == 0 ? CragKind.Tower : CragKind.Boulders, s, q, 1 + .7 * rand());
                    }
                    break;
                case PlaceKind.Spine:
                    for (var k = 0; k < 3; k++) { var hand = rand() < .5 ? -1 : 1; Rock(CragKind.Boulders, J(38), hand * (26 + 8 * rand()), .9 + .5 * rand()); }
                    break;
                case PlaceKind.Cliffs:
                    foreach (var hand in new[] { -1, 1 }) Rock(CragKind.Band, -8 + J(5), hand * (39 + J(2)), 1.3 + .5 * rand());
                    break;
                case PlaceKind.Lake:
                {
                    var hand = rand() < .5 ? -1 : 1;
                    var r = p.Lake.R / M;
                    Hut(3 + J(4), hand * (1.62 * r + 2), -hand * Math.PI / 2 + J(.4));
                    if (rand() < .6) Hut(12 + J(2), hand * (1.62 * r + 5), -hand * Math.PI / 2 + J(.4));
                    Mast(9, hand * 1.6 * r, 0, 0);
                    Mast(-6, -hand * 1.6 * r, 0, 0);
                    for (var k = 0; k < 9; k++) Tree(J(16), -hand * (1.7 * r + 3 + 12 * rand()), .3 + .16 * rand(), rand() < .7 ? TreeForm.Mature : TreeForm.Young);
                    break;
                }
                case PlaceKind.Village:
                    // Two rows of huts either side of a street that is skied straight through.
                    foreach (var hand in new[] { -1, 1 })
                        for (var row = 0; row < 3; row++)
                        {
                            Hut(-17 + 17 * row + J(2), hand * (14 + 2.5 * rand()), -hand * Math.PI / 2 + J(.35));
                            if (rand() < .65) Hut(-15 + 16 * row + J(2), hand * (24.5 + 3 * rand()), J(1.2));
                        }
                    foreach (var s in new[] { -25.0, -8.5, 8.5, 25 }) Mast(s, (s < -10 || s > 0 && s < 10 ? 1 : -1) * 9.6, s + 3, 0);
                    for (var k = 0; k < 12; k++) { var hand = rand() < .5 ? -1 : 1; Tree(J(28), hand * (32 + 7 * rand()), .3 + .2 * rand(), TreeForm.Mature); }
                    break;
                case PlaceKind.Canyon:
                    for (var k = 0; k < 4; k++) { double s = J(38), hand = rand() < .5 ? -1 : 1; Rock(rand() < .5 ? CragKind.Tower : CragKind.Fin, s, p.Way(s) + hand * (25 + 4 * rand()), 1 + .6 * rand()); }
                    break;
                case PlaceKind.Jumps:
                    // Two, with room between them for the speed the hill gives.
                    for (var k = 0; k < 2; k++)
                    {
                        double s = -30 + 56 * k, q = k == 1 ? (p.Seed % 2 == 0 ? 3.2 : -3.2) : 0;
                        var (x, z) = p.At(s, q);
                        p.Ramps.Add(new RampSite { X = x, Z = z, Dx = p.Dx, Dz = p.Dz, Y = BedAt(p, s), Grade = (BedAt(p, s - 5) - BedAt(p, s + 1)) / (6 * M), Size = Ramps.Bigger, Park = true });
                    }
                    foreach (var s in new[] { -38.0, -9, 20 }) Mast(s, s == -9 ? -p.Lane - 2 : p.Lane + 2, s + 6, 0);
                    break;
                case PlaceKind.Moguls:
                    Mast(-22, p.Lane + 2.5, -14, 0);
                    Mast(14, -p.Lane - 2.5, 20, 0);
                    break;
                case PlaceKind.Boulders:
                    for (var k = 0; k < 40 && p.Crags.Count < 13; k++)
                    {
                        double a = 2 * Math.PI * rand(), r = 36 * Math.Sqrt(rand()), s = r * Math.Cos(a), q = r * Math.Sin(a);
                        var pick = rand();
                        var kind = pick < .3 ? CragKind.Tower : pick < .5 ? CragKind.Fin : CragKind.Boulders;
                        // Two sure ways through, and a body's width round everything else.
                        if (Math.Abs(q - p.Way(s)) < 8.5) continue;
                        Rock(kind, s, q, 1.1 + 1.1 * rand());
                    }
                    break;
                case PlaceKind.Forest:
                case PlaceKind.Larches:
                {
                    var larch = p.Kind == PlaceKind.Larches;
                    var gap = larch ? 6.2 : 5.4;
                    for (var i = -8; i <= 8; i++)
                        for (var j = -8; j <= 8; j++)
                        {
                            double s = (i + .42 * J(1)) * gap, q = (j + .5 * (i & 1) + .42 * J(1)) * gap, pick = rand(), tall = rand();
                            if (JsMath.Hypot(s, q) > p.Radius - 5) continue;
                            // Two ways through that cross, wide enough to link turns in.
                            if (Math.Abs(q - p.Way(s)) < 4.6 || Math.Abs(q + p.Way(s + 20)) < 3.6) continue;
                            if (Noise(s, q, 15, p.Seed) < -.45) continue; // glades
                            var form = larch ? (pick < .85 ? TreeForm.Larch : TreeForm.Young) : pick < .72 ? TreeForm.Mature : pick < .87 ? TreeForm.Pine : TreeForm.Young;
                            Tree(s, q, form == TreeForm.Young ? .17 + .1 * tall : larch ? .36 + .2 * tall : .44 + .28 * tall, form);
                        }
                    if (!larch) Rock(CragKind.Boulders, J(20), p.Way(0) + 16, 1.3);
                    break;
                }
                case PlaceKind.Powder:
                    for (var k = 0; k < 7; k++) { var a = 2 * Math.PI * rand(); Tree(37 * Math.Cos(a), 37 * Math.Sin(a), .2 + .2 * rand(), TreeForm.Wind); }
                    break;
            }
        }
    }
}
