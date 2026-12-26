using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    /// <summary>What a place on the lower mountain is.</summary>
    public enum PlaceKind
    {
        Peak, Spine, Cliffs, Lake, Village, Canyon, Jumps, Moguls, Powder, Boulders, Forest, Aspens,
        // Small ones, by the hundred, between the rest.
        Kicker, Huck, Hut, Tower, Yurts, Patrol, Igloos, Snowmen, Log, Fences, Camp,
        /// <summary>A village at the foot of the mountain, with its lifts, car parks and road.</summary>
        Base,
    }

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
        /// <summary>How much the ground falls over the first sixty metres from where it is come into (rise over run), for a kind that is a start.</summary>
        internal double Away;
        /// <summary>How big a base village is: 2 the main one, 1 the others.</summary>
        public int Rank;
        /// <summary>A small thing among the big ones.</summary>
        public bool Small => Kind >= PlaceKind.Kicker && Kind < PlaceKind.Base;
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
            PlaceKind.Powder => "Powder field", PlaceKind.Boulders => "Boulder field", PlaceKind.Forest => "Old forest", PlaceKind.Aspens => "Aspen grove",
            PlaceKind.Kicker => "Kicker", PlaceKind.Huck => "Cliff drop", PlaceKind.Hut => "Warming hut", PlaceKind.Tower => "Rock tower", PlaceKind.Yurts => "Yurt camp",
            PlaceKind.Patrol => "Ski patrol", PlaceKind.Igloos => "Igloos", PlaceKind.Snowmen => "Snowmen", PlaceKind.Log => "Log jump", PlaceKind.Fences => "Snow fences",
            PlaceKind.Camp => "Campfire", _ => "Base village",
        };

        /// <summary>The middle of the way through it, metres across at s: what its rocks and trees keep off.</summary>
        internal double Way(double s) => Kind switch
        {
            PlaceKind.Canyon => 9 * Math.Sin(s / 21 + Phase),
            PlaceKind.Peak => -11 * Hand * Size, // the gully between its horns
            PlaceKind.Spine => 18, // down one side of it
            PlaceKind.Boulders => 11 * Math.Sin(s / 24 + Phase),
            PlaceKind.Forest or PlaceKind.Aspens => 13 * Math.Sin(s / 27 + Phase),
            _ => 0,
        };
    }

    /// <summary>
    /// Asked for by the owner ("once I get below the summit line all the biomes and activities and
    /// things disappear"): the mountain below the resort. It stopped at 400 m of the 1300 to the bottom; past it is
    /// one long slope with small bumps and the odd groomed run. This lays places over all of the rest: rock peaks and
    /// spines like the summit's, cliff bands, lakes, villages, canyons, jump lines, moguls, powder, boulders and woods, each kind
    /// spread evenly round and down the mountain, and chairlifts between them. All of it comes from the seed.
    /// The tiles' ground, the skier's ground and the signposts read the same <see cref="Shape"/>.
    /// </summary>
    public sealed class Country
    {
        const double M = Units.Metre;
        /// <summary>Places stay out of the core's square, and end where the mountain does.</summary>
        const double Core = 30.4;
        const double Cell = 4;

        public readonly double Seed;
        public readonly List<Place> Places = new();
        public readonly List<List<LiftPoint>> Lifts = new();
        /// <summary>The groomed trails down to the villages, and the road round the foot.</summary>
        public readonly Trails Trails = new();
        /// <summary>The villages at the foot, the main one first.</summary>
        public readonly List<Place> Bases = new();
        public readonly Massif Land;
        /// <summary>The race courses on the trails (<see cref="Races"/>) and the runs they are set on.</summary>
        public List<Run> RaceRuns = new();
        public List<Ski.Sim.Paint.RaceCourse> Courses = new();
        /// <summary>Sets the courses' gates on the finished snow.</summary>
        public void SetCourses(Func<double, double, double> snow, Func<Func<double, double, double>> another = null)
        {
            RaceRuns = Races.Plan(this);
            if (another == null)
            {
                Courses = RaceRuns.ConvertAll(run => Ski.Sim.Paint.RaceCourse.Build(snow, run));
                return;
            }
            // Each course hangs on its own run and the snow alone. A ground keeps memos, so every worker has one to itself.
            var set = new Ski.Sim.Paint.RaceCourse[RaceRuns.Count];
            System.Threading.Tasks.Parallel.For(0, set.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, another,
                (k, _, mine) => { set[k] = Ski.Sim.Paint.RaceCourse.Build(mine, RaceRuns[k]); return mine; }, _ => { });
            Courses = new List<Ski.Sim.Paint.RaceCourse>(set);
        }
        /// <summary>Every place's lake, asked as the core's are.</summary>
        public readonly Ponds Ponds = new(new List<PondSite>());
        readonly Dictionary<long, Place[]> cells = new();

        Country(double seed, Massif land) { Seed = seed; Land = land; }

        static double Smooth(double t)
        {
            var c = t <= 0 ? 0 : t >= 1 ? 1 : t;
            return c * c * (3 - 2 * c);
        }

        static double Mix(double a, double b, double t) => a + (b - a) * t;
        static double Bell(double t) => Math.Exp(-t * t);

        /// <summary>Smooth value noise, -1 to 1, on cells of <paramref name="cell"/> metres.</summary>
        internal static double Noise(double x, double z, double cell, uint salt)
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

        /// <summary>How many of each at most, how far out each reaches (metres), how far apart two of a kind stay (units), and the pitch it wants.</summary>
        static readonly (PlaceKind kind, int count, double radius, double apart, double pitch)[] Wanted =
        {
            (PlaceKind.Peak, 26, 56, 15, .75), (PlaceKind.Lake, 24, 58, 15, .45), (PlaceKind.Village, 16, 56, 17, .45), (PlaceKind.Canyon, 22, 60, 14, .7),
            (PlaceKind.Cliffs, 34, 48, 12.5, .7), (PlaceKind.Jumps, 26, 54, 14, .5), (PlaceKind.Spine, 20, 56, 15, .75), (PlaceKind.Forest, 22, 46, 13, .5),
            (PlaceKind.Aspens, 22, 46, 13, .5), (PlaceKind.Moguls, 22, 44, 14, .6), (PlaceKind.Boulders, 26, 42, 13, .65), (PlaceKind.Powder, 28, 42, 12.5, .55),
            (PlaceKind.Kicker, 80, 28, 6, .5), (PlaceKind.Huck, 80, 25, 6, .75), (PlaceKind.Tower, 70, 15, 5.5, .6), (PlaceKind.Hut, 45, 16, 8, .4), (PlaceKind.Log, 60, 19, 6, .5),
            (PlaceKind.Fences, 36, 19, 8, .75), (PlaceKind.Yurts, 22, 18, 12, .35), (PlaceKind.Patrol, 20, 16, 13, .4), (PlaceKind.Igloos, 24, 15, 10, .4),
            (PlaceKind.Snowmen, 40, 11, 7, .4), (PlaceKind.Camp, 36, 12, 8, .4),
        };

        /// <summary>How low a place goes: it is on the mountain, not on the floor it stands on (units over the floor).</summary>
        const double LeastUp = 4.5;

        /// <summary>The country of a seed over the ungroomed snow <paramref name="h"/> (units) on the ridges of <paramref name="land"/>.</summary>
        public static Action<string> Trace;
        /// <summary><paramref name="express"/>: <see cref="SummitLines"/> of the same snow, where the caller has them already (they are dear).</summary>
        public static Country Plan(Func<double, double, double> h, double seed, Massif land, List<List<LiftPoint>> express = null)
        {
            var c = new Country(seed, land);
            var s = (uint)(Maths.ToInt32(seed) ^ 0x5c1f);
            double Rand() => (s = 1664525u * s + 1013904223u) / 4294967296.0;
            // As a resort is: villages where the valleys come out, a road between them, lifts up from each, trails back down, and then all the rest.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            void Mark(string what) { Trace?.Invoke($"{watch.ElapsedMilliseconds} ms {what}"); }
            c.PlanBases(h, Rand); Mark("villages");
            c.PlanLifts(h, Rand, express); Mark("lifts");
            c.PlanTrails(h, Rand); Mark("trails");
            const double coarse = 8, edge = 168;
            const int squares = (int)(2 * edge / coarse);
            var near = new List<Place>[squares * squares];
            int Square(double v) => Math.Min(squares - 1, Math.Max(0, (int)((v + edge) / coarse)));
            foreach (var (kind, count, radius, apart, pitch) in Wanted)
                for (var n = 0; n < count; n++)
                {
                    var size = kind == PlaceKind.Peak ? (n < 7 ? 1.45 + .3 * Rand() : .85 + .4 * Rand()) : 1;
                    var reach = radius * size * M;
                    (double x, double z) best = default;
                    var bestScore = double.NegativeInfinity;
                    var found = 0;
                    var small = kind >= PlaceKind.Kicker;
                    for (var trial = 0; trial < 500 && found < (small ? 4 : 7); trial++)
                    {
                        double x, z;
                        if (kind == PlaceKind.Peak && trial < 200)
                        {
                            // On a crest first: a peak is where ridges meet.
                            var at = land.Points[(int)(Rand() * land.Points.Count)];
                            x = at.X + 3 * (Rand() - .5); z = at.Z + 3 * (Rand() - .5);
                        }
                        else { x = (2 * Rand() - 1) * 142; z = (2 * Rand() - 1) * 142; }
                        if (Math.Max(Math.Abs(x), Math.Abs(z)) < Core + reach) continue;
                        if (x > -6 && x < 15 && z < -27 + reach && z > -42 - reach) continue; // the north face's fine ledge keeps its ground
                        var up = land.At(x, z) - Massif.Floor;
                        if (up < (small ? LeastUp - 1.5 : LeastUp)) continue;
                        var free = true;
                        var empty = 5.0;
                        int ci = Square(x), cj = Square(z);
                        for (var j = Math.Max(0, cj - 2); j <= Math.Min(squares - 1, cj + 2) && free; j++)
                            for (var i = Math.Max(0, ci - 2); i <= Math.Min(squares - 1, ci + 2) && free; i++)
                            {
                                if (near[j * squares + i] is not { } list) continue;
                                foreach (var p in list)
                                {
                                    var d = Maths.Hypot(p.X - x, p.Z - z);
                                    empty = Math.Min(empty, d - p.Reach - reach);
                                    if (d < p.Reach + reach + (small ? .1 : .3) || (p.Kind == kind && d < apart)) { free = false; break; }
                                }
                            }
                        if (!free) continue;
                        foreach (var b in c.Bases) if (Maths.Hypot(b.X - x, b.Z - z) < b.Reach + reach + .3) free = false;
                        if (!free || c.NearLift(x, z, reach * (small ? 1 : .9)) || c.NearTrail(x, z, reach)) continue;
                        found++;
                        var (dx, dz, grade) = Pitch(land.At, x, z); // the lie of the land; its bumps are dear to ask for
                        var score = (small ? -.02 : .06) * empty - Math.Abs(grade - pitch); // where it suits the slope, and where there is least
                        if (kind is PlaceKind.Forest or PlaceKind.Aspens)
                        {
                            var l = Math.Sqrt(1 + grade * grade);
                            var thick = Woods.At(x, z, land.At(x, z), grade * dx / l, 1 / l, grade * dz / l, out var gold, out _);
                            score += 2 * thick * (kind == PlaceKind.Aspens ? gold : 1 - gold);
                        }
                        if (score > bestScore) { bestScore = score; best = (x, z); }
                    }
                    if (found == 0) break;
                    var added = c.Add(h, kind, best.x, best.z, radius * size, size, Rand);
                    (near[Square(best.z) * squares + Square(best.x)] ??= new List<Place>()).Add(added);
                }
            Mark("places");
            c.Index();
            foreach (var p in c.Places) c.Dress(p, h, Rand);
            Mark("dressed");
            return c;
        }

        // How far each unit square's middle is from the nearest trail's edge, while planning.
        const int Wide = 172;
        float[] clear;

        void MeasureTrails()
        {
            clear = new float[4 * Wide * Wide];
            Array.Fill(clear, 99);
            foreach (var t in Trails.List)
                foreach (var a in t.Line)
                {
                    int ci = (int)Math.Floor(a.X) + Wide, cj = (int)Math.Floor(a.Z) + Wide;
                    for (var j = Math.Max(0, cj - 8); j < Math.Min(2 * Wide, cj + 9); j++)
                        for (var i = Math.Max(0, ci - 8); i < Math.Min(2 * Wide, ci + 9); i++)
                        {
                            var d = (float)(Maths.Hypot(i - Wide + .5 - a.X, j - Wide + .5 - a.Z) - t.Half);
                            if (d < clear[2 * Wide * j + i]) clear[2 * Wide * j + i] = d;
                        }
                }
        }

        bool NearTrail(double x, double z, double pad) => clear[2 * Wide * ((int)Math.Floor(z) + Wide) + (int)Math.Floor(x) + Wide] < pad + .75;

        // --- the foot of the mountain ---

        /// <summary>From a village's middle to the road in front of it, metres.</summary>
        public const double ToRoad = 118;
        static readonly string[] BaseNames = { "Yardsale Village", "Bear Flats", "Backside Base", "East Lot", "Hollow Base" };

        /// <summary>The run is over here: the flat of the valley (units).</summary>
        public const double Bottom = Massif.Floor + 1.15;

        void PlanBases(Func<double, double, double> h, Func<double> rand)
        {
            const int n = 180;
            var foot = new double[n];
            for (var k = 0; k < n; k++)
            {
                double a = 2 * Math.PI * k / n, u = Math.Cos(a), v = Math.Sin(a), r = 160;
                while (r > 40 && Land.At(r * u, r * v) < Massif.Floor + 1.3) r -= 1;
                foot[k] = r;
            }
            // The road goes round outside every spur, on an easy curve.
            var ring = new double[n];
            for (var k = 0; k < n; k++)
            {
                double sum = 0, all = 0;
                for (var j = -14; j <= 14; j++)
                {
                    // Outside what is near, so it passes round the ends of the ridges and not through them.
                    double most = 0, w = Bell(j / 7.0);
                    for (var i = -7; i <= 7; i++) most = Math.Max(most, foot[(k + j + i + 2 * n) % n]);
                    sum += w * most; all += w;
                }
                ring[k] = sum / all;
            }
            var out_ = 0.0;
            for (var k = 0; k < n; k++) out_ = Math.Max(out_, foot[k] - ring[k]);
            for (var k = 0; k < n; k++) ring[k] = ring[k] + Math.Min(out_, 4) + 3;
            // The main village on the open side; the rest where a valley comes out, well apart.
            // A village wants the foot of the slope just behind its snow front, and the road in front of it.
            double Fit(int k)
            {
                k = (k + n) % n;
                double a = 2 * Math.PI * k / n, u = Math.Cos(a), v = Math.Sin(a), r = ring[k] - ToRoad * M, off = 0;
                for (var s = -170; s <= 40; s += 30)
                    for (var q = -100; q <= 100; q += 25)
                    {
                        // Level to the lifts, then easily up; a bank to dig into is worse than a walk on the flat.
                        var y = Land.At((r + s * M) * u + q * M * v, (r + s * M) * v - q * M * u) - Massif.Floor - .3;
                        double want = Math.Max(0, (-90 - s) * .28) * M;
                        off += y > want ? 2.2 * (y - want) : s < -120 ? .8 * (want - y) : 0;
                    }
                return off;
            }
            var first = 225 / 2;
            for (var k = 225 / 2 - 17; k <= 225 / 2 + 17; k++) if (Fit(k) < Fit(first)) first = k;
            var at = new List<int> { first };
            while (at.Count < BaseNames.Length)
            {
                var best = -1;
                var least = double.PositiveInfinity;
                for (var k = 0; k < n; k++)
                {
                    var apart = n;
                    foreach (var o in at) apart = Math.Min(apart, Math.Min((k - o + n) % n, (o - k + n) % n));
                    if (apart < 28) continue;
                    var mouth = Fit(k);
                    if (mouth < least) { least = mouth; best = k; }
                }
                if (best < 0) break;
                at.Add(best);
            }
            for (var b = 0; b < at.Count; b++)
            {
                double a = 2 * Math.PI * at[b] / n, u = Math.Cos(a), v = Math.Sin(a), r = ring[at[b]] - ToRoad * M;
                var p = new Place
                {
                    Kind = PlaceKind.Base, Index = Places.Count, X = r * u, Z = r * v, Dx = u, Dz = v, Radius = b == 0 ? 172 : 150, Rank = b == 0 ? 2 : 1,
                    Phase = 2 * Math.PI * rand(), Seed = (uint)(rand() * 4294967295.0),
                };
                // Level with the valley it stands in.
                double y = 0;
                foreach (var (s, q) in new[] { (20.0, -60.0), (20, 0), (20, 60), (70, -60), (70, 0), (70, 60), (110, 0) }) { var (x, z) = p.At(s, q); y += h(x, z) / 7; }
                p.Y = Math.Max(y, Massif.Floor + .2);
                Places.Add(p);
                Bases.Add(p);
            }
            var way = new List<(double x, double z)>();
            for (var k = 0; k <= n; k += 3) { var a = 2 * Math.PI * (k % n) / n; way.Add((ring[k % n] * Math.Cos(a), ring[k % n] * Math.Sin(a))); }
            var road = global::Ski.Sim.World.Trails.Lay(way, h, 5.5 * M, road: true);
            road.Name = "Mountain Road";
            // Up to each village's level as it comes to it.
            for (var k = 0; k < road.Line.Length; k++)
                foreach (var b in Bases)
                {
                    var w = 1 - Smooth((Maths.Hypot(road.Line[k].X - b.X, road.Line[k].Z - b.Z) / M - 175) / 70);
                    if (w > 0) road.Line[k].Y = Mix(road.Line[k].Y, b.Y, w);
                }
            Trails.List.Add(road);
            // Asked for by the owner: a road away from it all, from the main village out through a forest, as far as anyone sees.
            var home = Bases[0];
            var away = new List<(double x, double z)>();
            for (var s = ToRoad; s <= ToRoad + AwayM; s += 14)
            {
                var t = s - ToRoad;
                away.Add(home.At(s, Smooth(t / 120) * (46 * Math.Sin(t / 118) + 19 * Math.Sin(t / 61 + 1.1) - 17)));
            }
            Away = global::Ski.Sim.World.Trails.Lay(away, h, 4.6 * M, road: true);
            Away.Name = "The way home";
            for (var k = 0; k < Away.Line.Length; k++) Away.Line[k].Y = Mix(Away.Line[k].Y, home.Y, 1 - Smooth((Away.Line[k].S / M - 40) / 90));
            Trails.List.Add(Away);
        }

        /// <summary>The road out, and how long it is (metres).</summary>
        public Trail Away { get; private set; }
        const double AwayM = 1300;

        /// <summary>How thick the forest along the road out is at a place, 0 to 1: ragged, and up to 130 m deep either side.</summary>
        public double Roadside(double x, double z)
        {
            var (s, q) = Bases[0].Frame(x, z);
            if (s < ToRoad + 20 || s > ToRoad + AwayM + 160 || Math.Abs(q) > 260) return 0;
            var least = double.PositiveInfinity;
            foreach (var p in Away.Line) least = Math.Min(least, (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z));
            var off = Math.Sqrt(least) / M;
            return Smooth((off - 8) / 5) * Smooth((118 + 45 * Noise(x / M, z / M, 60, 31) - off) / 40) * Smooth((s - ToRoad - 20) / 40) * Smooth((Noise(x / M, z / M, 34, 32) + .55) / .3);
        }

        // --- the trails ---

        // Yard-sale names for the resort's own runs. Off-piste has none: that is for the players to name.
        static readonly string[][] TrailNames =
        {
            new[] { "Slow Browse", "Lemonade Stand", "Free To Good Home", "Early Bird", "Sunday Drive", "Porch Swing", "Hand-Me-Down" },
            new[] { "Garage Sale", "Best Offer", "Half Off", "Estate Sale", "Cash Only", "Lost & Found", "Bear Trap", "Second Hand", "Bargain Bin" },
            new[] { "Everything Must Go", "No Refunds", "As Is", "Final Sale", "Going Going Gone", "Buyer Beware", "All Sales Final", "Total Loss" },
        };

        /// <summary>The steepest 90 m a green and a blue may have, as rise over run: for this mountain, as every resort grades by its own.</summary>
        const double Easy = .5, Middling = .67;

        void PlanTrails(Func<double, double, double> h, Func<double> rand)
        {
            var router = new Trails.Router(Land.At, (x, z) => Math.Max(Math.Abs(x), Math.Abs(z)) < Core + 1.2);
            // They start where the lifts let off, and round the edge of the resort above.
            var starts = new List<(double x, double z)>();
            foreach (var l in Lifts) starts.Add((l[^1].X, l[^1].Z));
            for (var k = 0; k < 16; k++)
            {
                double a = 2 * Math.PI * (k + .5 * rand()) / 16, u = Math.Cos(a), v = Math.Sin(a), r = (Core + 2.2) / Math.Max(Math.Abs(u), Math.Abs(v));
                starts.Add((r * u, r * v));
            }
            var tracks = 0;
            foreach (var way in links)
            {
                var walk = global::Ski.Sim.World.Trails.Lay(way, h, 4 * M);
                walk.Name = $"Cat Track {++tracks}";
                walk.Grade = global::Ski.Sim.World.Trails.Steepest(walk) is var fall && fall < Easy ? TrailGrade.Green : fall < Middling ? TrailGrade.Blue : TrailGrade.Black;
                walk.Catwalk = true;
                Trails.List.Add(walk);
                router.Crowd(walk);
            }
            var used = new HashSet<int>();
            for (var k = 0; k < Lifts.Count; k++) if (Climbs[k] == -1) used.Add(k); // the summit's own runs start there
            var plans = new List<(int b, TrailGrade grade)>();
            foreach (var grade in new[] { TrailGrade.Blue, TrailGrade.Black, TrailGrade.Green })
                for (var b = 0; b < Bases.Count; b++) plans.Add((b, grade));
            plans.Add((0, TrailGrade.Blue)); plans.Add((0, TrailGrade.Black)); plans.Add((0, TrailGrade.Green));
            var at = -1;
            foreach (var (b, grade) in plans)
            {
                at++;
                var home = Bases[b];
                // In at the top of the village, each to its own side of the snow front.
                var into = home.At(-86, 34 * ((int)grade - 1) + 8 * (rand() - .5));
                router.To(into.x, into.z, grade == TrailGrade.Green ? .24 : grade == TrailGrade.Blue ? .40 : .60);
                List<(double x, double z)> best = null;
                var least = double.PositiveInfinity;
                var from = -1;
                for (var k = 0; k < starts.Count; k++)
                {
                    // The easy way down may share the top of a lift, and take its time: it goes back and forth.
                    var easy = grade == TrailGrade.Green;
                    if (used.Contains(k) && !(easy && k < Lifts.Count)) continue;
                    var way = router.From(starts[k].x, starts[k].z, out var price);
                    if (way == null) continue;
                    // The fairest line, and the longer of two as fair; the top of one of its own lifts before any. Not the long way round the mountain.
                    double straight = Maths.Hypot(starts[k].x - into.x, starts[k].z - into.z), run = 0;
                    for (var i = 1; i < way.Count; i++) run += Maths.Hypot(way[i].x - way[i - 1].x, way[i].z - way[i - 1].z);
                    if (straight < (easy ? 18 : 26) || run > (easy ? 2.8 : 1.7) * straight || run > (easy ? 230 : 170)) continue;
                    var own = k < Lifts.Count && Maths.Hypot(Lifts[k][0].X - home.X, Lifts[k][0].Z - home.Z) < home.Reach + 2;
                    price = price - .02 * Math.Min(110, straight) - (own ? 1.2 : 0);
                    if (easy) price = 100 * Math.Max(Easy - .04, global::Ski.Sim.World.Trails.Steepest(global::Ski.Sim.World.Trails.Lay(way, Land.At, 11 * M))) + .1 * price;
                    if (price < least) { least = price; best = way; from = k; }
                }
                if (best == null) continue;
                used.Add(from);
                // Every village has a course on each grade of its own; the main one's second three are left as they are.
                var raced = Trails.List.FindAll(t => t.Race != null).Count < 3 * Bases.Count && plans.IndexOf((b, grade)) == at;
                var trail = global::Ski.Sim.World.Trails.Lay(best, h, (raced ? Races.HalfM(grade) : grade == TrailGrade.Green ? 11 : grade == TrailGrade.Blue ? 10 : 8.5) * M);
                if (raced) trail.Race = Races.KindFor(grade);
                // Marked for what it turned out to be, as patrol would.
                var steep = global::Ski.Sim.World.Trails.Steepest(trail);
                trail.Grade = steep < Easy ? TrailGrade.Green : steep < Middling ? TrailGrade.Blue : TrailGrade.Black;
                var names = TrailNames[(int)trail.Grade];
                var taken = Trails.List.FindAll(t => !t.Road && !t.Catwalk && t.Grade == trail.Grade).Count;
                trail.Name = names[taken % names.Length] + (taken >= names.Length ? " II" : "");
                Trails.List.Add(trail);
                router.Crowd(trail);
            }
            Trails.Index();
            MeasureTrails();
        }

        /// <summary>The fall line over a place's breadth, not over its bumps.</summary>
        static (double dx, double dz, double grade) Pitch(Func<double, double, double> h, double x, double z)
        {
            const double e = 1.8;
            double gx = h(x - e, z) - h(x + e, z), gz = h(x, z - e) - h(x, z + e), d = Maths.Hypot(gx, gz);
            var r = Maths.Hypot(x, z);
            if (d < 1e-6) return (x / r, z / r, 0);
            return (gx / d, gz / d, d / (2 * e));
        }

        Place Add(Func<double, double, double> h, PlaceKind kind, double x, double z, double radius, double size, Func<double> rand)
        {
            var (dx, dz, grade) = Pitch(h, x, z);
            var p = new Place
            {
                Kind = kind, Index = Places.Count, X = x, Z = z, Y = h(x, z), Dx = dx, Dz = dz, Grade = grade, Radius = radius, Size = size,
                Phase = 2 * Math.PI * rand(), Seed = (uint)(rand() * 4294967295.0),
            };
            Places.Add(p);
            // Read now: the ground is only lent for as long as the country is planned.
            if (Named.ContainsKey(kind))
            {
                var (sx, sz) = StartOf(p);
                var (ex, ez) = p.At(-Start(p) * radius + 60, p.Way(-Start(p) * radius + 60));
                p.Away = (h(sx, sz) - h(ex, ez)) / (60 * M);
            }
            switch (kind)
            {
                case PlaceKind.Peak: Horns(p, rand); break;
                case PlaceKind.Spine: SpineOf(p, rand); break;
                case PlaceKind.Jumps: p.Lane = 11; break;
                case PlaceKind.Moguls: p.Lane = 17; break;
                case PlaceKind.Village: p.Lane = 9; break;
                case PlaceKind.Kicker: p.Lane = 5.5; break;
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
            if (p.Lane <= 0) return p;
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
            return p;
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

        /// <summary>Tries that hang on nothing but their own numbers, over the cores: the caller draws the numbers first and reads the answers in order.</summary>
        static T[] Each<T>(int count, Func<int, T> attempt)
        {
            const int batch = 25;
            var answers = new T[count];
            System.Threading.Tasks.Parallel.For(0, (count + batch - 1) / batch, b =>
            {
                for (var k = b * batch; k < Math.Min(count, (b + 1) * batch); k++) answers[k] = attempt(k);
            });
            return answers;
        }

        void PlanLifts(Func<double, double, double> h, Func<double> rand, List<List<LiftPoint>> express)
        {
            // The ones to the summit first: all the others lead to these.
            // Points of its own: the resort keeps the ones it was given.
            var summit = express?.ConvertAll(line => line.ConvertAll(p => new LiftPoint(p.X, p.Y, p.Z) { Extension = p.Extension })) ?? SummitLines(h, Land, Seed);
            foreach (var line in summit) { Lifts.Add(line); Climbs.Add(-1); }
            var router = new Trails.Router(Land.At, (x, z) => Math.Max(Math.Abs(x), Math.Abs(z)) < Core + 1.2);
            var feet = new List<(double x, double z)>();
            for (var k = 0; k < Lifts.Count; k++) feet.Add((Lifts[k][0].X, Lifts[k][0].Z));
            router.To(feet, .09, true);
            // Then two or three up from every village, and between them what it takes to get from each to the summit.
            foreach (var b in Bases)
            {
                var toward = Math.Atan2(-b.Dx, -b.Dz);
                // The ground as it is once it is levelled for the village.
                double Smoothed(double px, double pz) => Shape(b, px, pz, Land.At(px, pz)).Y;
                double Finished(double px, double pz) => Shape(b, px, pz, h(px, pz)).Y;
                var linked = false;
                foreach (var q in b.Rank == 2 ? new[] { 0.0, -52, 52 } : new[] { -38.0, 38, 0 })
                {
                    if (b.Rank < 2 && q == 0 && linked) continue; // a third only where neither of its two goes on up
                    var (x, z) = b.At(-78, q);
                    var drawn = new List<(double score, double bearing, int spans)>();
                    var tries = new (double bearing, int spans)[500];
                    for (var trial = 0; trial < tries.Length; trial++)
                    {
                        var way = toward + (rand() - .5) * 1.9;
                        tries[trial] = (way, 13 + (int)(rand() * 17));
                    }
                    var stood = Each(tries.Length, k => Route(Smoothed, x, z, tries[k].bearing, tries[k].spans, 2.25, b.Y));
                    for (var trial = 0; trial < tries.Length; trial++)
                    {
                        if (stood[trial] is not { } r) continue;
                        var (bearing, spans) = tries[trial];
                        var on = !double.IsInfinity(router.Cost(r[^1].X, r[^1].Z));
                        drawn.Add((r[^1].Y - r[0].Y + .15 * spans + (on ? linked ? 6 : 60 : 0), bearing, spans));
                    }
                    // The best of them on the smooth land that can also stand on its bumps.
                    drawn.Sort((l, r) => r.score.CompareTo(l.score));
                    List<LiftPoint> best = null;
                    for (var k = 0; k < drawn.Count && k < 60 && best == null; k++) best = Route(Finished, x, z, drawn[k].bearing, drawn[k].spans, 2.25, b.Y);
                    Trace?.Invoke($"  village {b.Index} at {q}: {drawn.Count} lines{(best == null ? ", none stands" : "")}");
                    if (best == null) continue;
                    if (linked && double.IsInfinity(router.Cost(best[^1].X, best[^1].Z))) { Lifts.Add(best); Climbs.Add(-2); continue; }
                    linked |= Connect(best, h, router, feet, rand, 3);
                }
                Trace?.Invoke($"  village {b.Index} {(linked ? "reaches the summit" : "is cut off")}");
            }
            for (var trial = 0; trial < 6000 && Lifts.Count < 24; trial++)
            {
                double x0 = (2 * rand() - 1) * 105, z0 = (2 * rand() - 1) * 105, bearing = Math.Atan2(-x0, -z0) + (rand() - .5) * 1.4;
                if (Math.Max(Math.Abs(x0), Math.Abs(z0)) < Core + 14 || Land.At(x0, z0) < Massif.Floor + 9) continue;
                var spans = 12 + (int)(rand() * 11);
                if (Route(Land.At, x0, z0, bearing, spans, 1.9, double.NaN) is not { } rough || rough[^1].Y - rough[0].Y < 8) continue;
                var route = Route(h, x0, z0, bearing, spans, 1.9, double.NaN);
                if (route != null && route[^1].Y - route[0].Y > 8) { Lifts.Add(route); Climbs.Add(-2); }
            }
        }

        /// <summary>For each lift, the one its catwalk leads on to: -1 it goes to the summit itself, -2 it leads nowhere further up.</summary>
        public readonly List<int> Climbs = new();
        /// <summary>The catwalks from one lift's top to another's foot.</summary>
        readonly List<List<(double x, double z)>> links = new();

        /// <summary>Whether lift <paramref name="k"/> gets you to the summit, by however many more.</summary>
        public bool ReachesSummit(int k)
        {
            for (var hops = 0; hops <= Lifts.Count; hops++) { if (k == -1) return true; if (k < 0) return false; k = Climbs[k]; }
            return false;
        }

        /// <summary>
        /// Puts up a lift and joins its top to one that goes on to the summit: by a catwalk if one runs down to its foot, or
        /// else by another lift, from somewhere below the top, that has one. False if it could not (the lift stands even so).
        /// </summary>
        bool Connect(List<LiftPoint> lift, Func<double, double, double> h, Trails.Router router, List<(double x, double z)> feet, Func<double> rand, int more)
        {
            var me = Lifts.Count;
            Lifts.Add(lift);
            Climbs.Add(-2);
            var top = lift[^1];
            bool Link()
            {
                if (double.IsInfinity(router.Cost(top.X, top.Z)) || router.From(top.X, top.Z, out _) is not { Count: > 1 } way) return false;
                for (var k = 0; k < feet.Count; k++)
                {
                    if (Maths.Hypot(feet[k].x - way[^1].x, feet[k].z - way[^1].z) > 1.6) continue;
                    way[^1] = feet[k];
                    links.Add(way);
                    Climbs[me] = Joined[k];
                    // Others may come to this one from now on, but not down to a village: each has its own way up.
                    if (lift[0].Y < Massif.Floor + 6) return true;
                    feet.Add((lift[0].X, lift[0].Z)); Joined.Add(me);
                    router.To(feet, .09, true);
                    return true;
                }
                return false;
            }
            while (Joined.Count < feet.Count) Joined.Add(Joined.Count);
            if (Link()) return true;
            if (more == 0) return false;
            var below = router.Below(top.X, top.Z, 55);
            var drawn = new List<(double score, double x, double z, double bearing, int spans)>();
            var tries = new List<(double x, double z, double bearing, int spans)>();
            for (var trial = 0; trial < 3000 && below.Count > 0; trial++)
            {
                var (x, z) = below[(int)(rand() * below.Count)];
                if (Land.At(x, z) < Massif.Floor + 5) continue;
                var bearing = Math.Atan2(-x, -z) + (rand() - .5) * 2.4;
                tries.Add((x, z, bearing, 9 + (int)(rand() * 18)));
            }
            var stood = Each(tries.Count, k => Route(Land.At, tries[k].x, tries[k].z, tries[k].bearing, tries[k].spans, 2.1, double.NaN));
            for (var trial = 0; trial < stood.Length; trial++)
            {
                if (stood[trial] is not { } r) continue;
                var (x, z, bearing, spans) = tries[trial];
                var on = router.Cost(r[^1].X, r[^1].Z);
                drawn.Add(((double.IsInfinity(on) ? -200 : -.3 * on) + 1.2 * (r[^1].Y - top.Y) - .25 * Maths.Hypot(x - top.X, z - top.Z), x, z, bearing, spans));
            }
            drawn.Sort((l, r) => r.score.CompareTo(l.score));
            for (var k = 0; k < drawn.Count && k < 80; k++)
            {
                var (_, x, z, bearing, spans) = drawn[k];
                if (Route(h, x, z, bearing, spans, 2.1, double.NaN) is not { } next) continue;
                if (!Connect(next, h, router, feet, rand, more - 1)) return false;
                return Link();
            }
            return false;
        }
        readonly List<int> Joined = new();

        /// <summary>
        /// The lifts to the summit, one up each side that takes one. They stand in the resort, which is laid out round them, so
        /// they are planned before everything (<see cref="WorldResult"/> keeps clear of what it is given).
        /// </summary>
        public static List<List<LiftPoint>> SummitLines(Func<double, double, double> h, Massif land, double seed)
        {
            var state = (uint)((int)seed * 48271 ^ 0x51f7);
            double Rand() { state = unchecked(state * 1664525u + 1013904223u); return state / 4294967296.0; }
            var plan = new Country(seed, land);
            // The open side first, where the main village is.
            foreach (var side in new[] { 225.0, 345, 105, 45, 165, 285 })
            {
                if (plan.Lifts.Count == 3) break;
                var drawn = new List<(double score, double x, double z, double bearing, int spans, double step)>();
                var tries = new (double x, double z, double bearing, int spans, double step, double top, double far)[1500];
                for (var trial = 0; trial < tries.Length; trial++)
                {
                    double a = (side + (Rand() - .5) * 56) * Math.PI / 180, r1 = SummitTop + 2.2 * Rand(), r0 = Core * 1.42 + 3 + 9 * Rand(), b = a + (Rand() - .5) * .5;
                    double x1 = r1 * Math.Cos(b), z1 = r1 * Math.Sin(b), x0 = r0 * Math.Cos(a), z0 = r0 * Math.Sin(a), far = Maths.Hypot(x1 - x0, z1 - z0);
                    var spans = (int)Math.Round(far / 2.1);
                    var bearing = Math.Atan2(x1 - x0, z1 - z0);
                    tries[trial] = (x0, z0, bearing, spans, far / spans, r1, far);
                }
                var stood = Each(tries.Length, k => plan.Route(land.At, tries[k].x, tries[k].z, tries[k].bearing, tries[k].spans, tries[k].step, double.NaN, true));
                for (var trial = 0; trial < tries.Length; trial++)
                {
                    if (stood[trial] is not { } r) continue;
                    var t = tries[trial];
                    drawn.Add((r[^1].Y - .3 * t.top - .1 * t.far, t.x, t.z, t.bearing, t.spans, t.step));
                }
                drawn.Sort((l, r) => r.score.CompareTo(l.score));
                for (var k = 0; k < drawn.Count && k < 120; k++)
                {
                    var d = drawn[k];
                    if (plan.Route(h, d.x, d.z, d.bearing, d.spans, d.step, double.NaN, true) is not { } line) continue;
                    plan.Lifts.Add(line);
                    break;
                }
                Trace?.Invoke($"  summit from {side}: {drawn.Count} lines, {plan.Lifts.Count} up");
            }
            return plan.Lifts;
        }

        /// <summary>How near the very top its lifts let off (units): beside the ridge, not on it.</summary>
        const double SummitTop = 4.2;

        /// <summary>A lift from (x0, z0) along a bearing, or null where it cannot stand. Its foot is on level <paramref name="level"/> ground, if that is a number.</summary>
        List<LiftPoint> Route(Func<double, double, double> h, double x0, double z0, double bearing, int spans, double step, double level, bool summit = false)
        {
            double u = Math.Sin(bearing), v = Math.Cos(bearing), x1 = x0 + spans * step * u, z1 = z0 + spans * step * v;
            var village = !double.IsNaN(level);
            foreach (var line in Lifts)
                if (Apart(x0, z0, x1, z1, line[0].X, line[0].Z, line[^1].X, line[^1].Z) < (village ? 2.2 : 5)) return null;
            foreach (var b in Bases) if (!village && Maths.Hypot(b.X - x0, b.Z - z0) < b.Reach + 4) return null;
            var route = new List<LiftPoint>();
            for (var i = 0; i <= spans; i++)
            {
                double x = x0 + i * step * u, z = z0 + i * step * v;
                if (!summit && Math.Max(Math.Abs(x), Math.Abs(z)) < Core + 1.4) return null;
                route.Add(new LiftPoint(x, i == 0 && village ? level : Math.Max(h(x, z), village ? level : -1e9), z));
                if (i == 0) continue;
                var grade = (TopOf(route, i, i == spans) - TopOf(route, i - 1, false)) / step;
                if (grade < (village && i < 9 ? -.1 : village ? 0 : .05) || grade > 1.25) return null;
            }
            double stand = 0;
            foreach (var end in village ? new[] { spans } : new[] { 0, spans })
                foreach (var d in new[] { -.18, .18 })
                    stand = Math.Max(stand, Math.Abs(h(route[end].X + d * u, route[end].Z + d * v) - route[end].Y));
            if (stand > .24) return null;
            var tall = Raise(route, h);
            foreach (var p in route) p.Extension = 0;
            return tall > (village ? .9 : summit ? .8 : .6) ? null : route;
        }

        /// <summary>How near two straight lines come.</summary>
        static double Apart(double ax, double az, double bx, double bz, double cx, double cz, double dx, double dz)
        {
            static double Side(double ax, double az, double bx, double bz, double x, double z) => (bx - ax) * (z - az) - (bz - az) * (x - ax);
            if (Side(ax, az, bx, bz, cx, cz) * Side(ax, az, bx, bz, dx, dz) < 0 && Side(cx, cz, dx, dz, ax, az) * Side(cx, cz, dx, dz, bx, bz) < 0) return 0;
            static double To(double x, double z, double ax, double az, double bx, double bz)
            {
                double ux = bx - ax, uz = bz - az, t = Math.Min(1, Math.Max(0, ((x - ax) * ux + (z - az) * uz) / (ux * ux + uz * uz)));
                return Maths.Hypot(x - ax - t * ux, z - az - t * uz);
            }
            return Math.Min(Math.Min(To(ax, az, cx, cz, dx, dz), To(bx, bz, cx, cz, dx, dz)), Math.Min(To(cx, cz, ax, az, bx, bz), To(dx, dz, ax, az, bx, bz)));
        }

        /// <summary>Where the rope hangs at a tower (<c>Lifts.Top</c>), of a route still being drawn.</summary>
        static double TopOf(List<LiftPoint> route, int i, bool last) => route[i].Y + (i == 0 || last ? .215 : .47);

        /// <summary>Makes each tower as much taller as the chairs need to clear the ground either side of it; the tallest addition.</summary>
        static double Raise(List<LiftPoint> route, Func<double, double, double> h)
        {
            var n = route.Count;
            var need = new double[9 * n];
            for (var i = 0; i + 1 < n; i++)
                for (var k = 0; k <= 8; k++)
                {
                    var t = k / 8.0;
                    need[9 * i + k] = h(route[i].X + (route[i + 1].X - route[i].X) * t, route[i].Z + (route[i + 1].Z - route[i].Z) * t) + .17;
                }
            for (var pass = 0; pass < 12; pass++)
            {
                double worst = 0;
                for (var i = 0; i + 1 < n; i++)
                    for (var k = 0; k <= 8; k++)
                    {
                        var t = k / 8.0;
                        var low = need[9 * i + k] - global::Ski.Sim.World.Lifts.Cable(route, i, t);
                        if (low <= 0) continue;
                        worst = Math.Max(worst, low);
                        // The nearer tower takes most of it; the stations stay low while they can.
                        double a = i == 0 ? .04 * (1 - t) : 1 - t, b = i + 2 == n ? .04 * t : t, sum = a * (1 - t) + b * t;
                        route[i].Extension += low * a / sum; route[i + 1].Extension += low * b / sum;
                    }
                if (worst < 1e-3) break;
            }
            double most = 0;
            foreach (var p in route) most = Math.Max(most, p.Extension);
            return most;
        }

        /// <summary>Stands a lift on the finished ground.</summary>
        public static void Settle(List<LiftPoint> route, Func<double, double, double> ground)
        {
            foreach (var p in route) { p.Y = ground(p.X, p.Z); p.Extension = 0; }
            Raise(route, ground);
        }

        public bool NearLift(double x, double z, double pad)
        {
            foreach (var line in Lifts)
            {
                var a = line[0];
                var b = line[line.Count - 1];
                double dx = b.X - a.X, dz = b.Z - a.Z, t = Math.Min(1, Math.Max(0, ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz)));
                if (Maths.Hypot(x - a.X - t * dx, z - a.Z - t * dz) < pad + .3) return true;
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
            /// <summary>Where groomed: how far across the lane and how far along it (units), for the corduroy.</summary>
            public double Across, Along;
        }

        /// <summary>Whether the country does anything to the ground there.</summary>
        public bool Touches(double x, double z) => PlaceAt(x, z) != null || Trails.Touches(x, z);

        /// <summary>The ground at (x, z), which without the country is <paramref name="y"/> high: its place, then the trails over it.</summary>
        public Ground GroundAt(double x, double z, double y)
        {
            var p = PlaceAt(x, z);
            var g = new Ground { Y = y, Keep = 1 };
            if (p != null)
            {
                g = Shape(p, x, z, y);
                var (s, q) = p.Frame(x, z);
                g.Across = q * M; g.Along = s * M;
            }
            Trails.Shape(x, z, ref g);
            return g;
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
                case PlaceKind.Base:
                {
                    // The valley floor made level, from the foot of the runs to the road.
                    var w = Smooth(1.6 * here) * Smooth((s + p.Radius - 14) / 44);
                    g.Y = Mix(y, p.Y, w);
                    g.Hard = w;
                    g.Pack = w * Smooth((26 - s) / 4) * Smooth((104 - Math.Abs(q)) / 6);
                    g.Keep = 1 - w;
                    return g;
                }
                case PlaceKind.Hut:
                case PlaceKind.Yurts:
                case PlaceKind.Patrol:
                case PlaceKind.Igloos:
                case PlaceKind.Camp:
                {
                    // A shelf cut for it.
                    var w = 1 - Smooth((from - .45 * p.Radius) / (.5 * p.Radius));
                    g.Y = Mix(y, p.Y - Math.Min(.16, p.Grade) * s * M, w);
                    g.Hard = w;
                    g.Keep = 1 - w;
                    return g;
                }
                case PlaceKind.Huck:
                {
                    // One step of rock with a snow shelf to go off it from.
                    var wide = Smooth((15 + 2 * Noise(q, 1, 6, p.Seed) - Math.Abs(q)) / 6);
                    var high = (3.2 + 3.4 * (p.Seed % 97) / 97.0) * wide * here;
                    var t = s + 1 - 2 * Math.Sin(q / 7 + p.Phase);
                    const double shelf = 14, wall = 3.6;
                    if (t <= -shelf || t >= wall + 5) return g;
                    g.Y += high * M * (t < 0 ? Smooth(1 + t / shelf) : Math.Max(0, 1 - t / wall));
                    g.Rock = Edge(Math.Min(t + 2, wall + 1.4 - t) + 1.2 * Noise(s, q, 6, p.Seed + 6)) * Smooth((high - .8) / 1.4);
                    g.Keep = 1 - wide;
                    return g;
                }
                case PlaceKind.Log:
                {
                    // Snow drifted up behind a fallen trunk.
                    var wide = Smooth((10.5 - Math.Abs(q)) / 3) * here;
                    g.Y += 1.7 * M * wide * (s < 0 ? Smooth(1 + s / 11) : Math.Max(0, 1 - s / 3.2));
                    g.Keep = 1 - wide;
                    return g;
                }
                case PlaceKind.Kicker:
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
        /// Shapes a streamed tile and fills in <paramref name="rim"/>, its border's normals, from
        /// <paramref name="before"/>, the ground without the country; <paramref name="own"/> is 1 where a place is. True when any of it is in a place.
        /// </summary>
        public bool ShapeTile(float[] pos, float[] snow, float[] groom, float[] rim, float[] own, Func<double, double, double> before)
        {
            var any = false;
            for (var i = 0; i < snow.Length; i++)
            {
                double x = pos[3 * i], z = pos[3 * i + 2];
                own[i] = 0;
                if (!Touches(x, z)) continue;
                own[i] = 1;
                any = true;
                var g = GroundAt(x, z, pos[3 * i + 1]);
                pos[3 * i + 1] = (float)g.Y;
                snow[i] = (float)CoverOf(g, snow[i]);
                var kept = groom[4 * i + 2] * g.Keep;
                if (g.Pack > kept)
                {
                    groom[4 * i] = (float)g.Across;
                    groom[4 * i + 1] = (float)g.Along;
                    groom[4 * i + 2] = (float)g.Pack;
                    groom[4 * i + 3] = PlaceAt(x, z)?.Kind == PlaceKind.Moguls ? 2 : 4; // moguls keep their own normals, as the baseline's run 2 does
                }
                else groom[4 * i + 2] = (float)kept;
                if (rim[3 * i] == 0 && rim[3 * i + 1] == 0 && rim[3 * i + 2] == 0) continue;
                const double e = Tiles.Width / (double)Tiles.Subdivisions;
                double At(double u, double v) { var y = before(u, v); return Touches(u, v) ? GroundAt(u, v, y).Y : y; }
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
            if (NearLift(x, z, .12) || Trails.Near(x, z, 2.5 * M)) return true;
            var p = PlaceAt(x, z);
            if (p == null) return false;
            var (s, q) = p.Frame(x, z);
            switch (p.Kind)
            {
                case PlaceKind.Forest:
                case PlaceKind.Aspens: return Math.Abs(q - p.Way(s)) < 4.6 || Math.Abs(q + p.Way(s + 20)) < 3.4; // two ways through that cross
                case PlaceKind.Base: return s < 34 ? Math.Abs(q) < 122 : s < ToRoad + 12 && Math.Abs(q) < 132;
                case PlaceKind.Kicker: return Math.Abs(q) < p.Lane + 3;
                case PlaceKind.Huck: return Math.Abs(q) < 17 && s > -18;
                case PlaceKind.Log: return Math.Abs(q) < 13;
                case PlaceKind.Tower: return Math.Abs(q - 9) < 4;
                case PlaceKind.Fences: return true;
                case PlaceKind.Hut or PlaceKind.Yurts or PlaceKind.Patrol or PlaceKind.Igloos or PlaceKind.Camp or PlaceKind.Snowmen: return Maths.Hypot(s, q) < .72 * p.Radius;
                case PlaceKind.Jumps:
                case PlaceKind.Moguls: return Math.Abs(q) < p.Lane + 4;
                case PlaceKind.Village: return Math.Abs(q) < 40 && Math.Abs(s) < 38;
                case PlaceKind.Lake: return Ponds.ShoreDistance(p.Lake, x, z) < 1.5;
                case PlaceKind.Canyon: return Math.Abs(q - p.Way(s)) < 22;
                case PlaceKind.Cliffs: return Math.Abs(q) < 40 && s > -34 && s < 40;
                case PlaceKind.Boulders: return Math.Abs(q - p.Way(s)) < 7;
                case PlaceKind.Powder: return Maths.Hypot(s, q) < 34;
                default: return Maths.Hypot(s, q) < .8 * p.Radius && Shape(p, x, z, 0).Y > .5 * M;
            }
        }

        /// <summary>One of each kind to start from by name, facing the way the trail map is seen from (north of south, +z), not far down.</summary>
        public void Starts(WorldResult w)
        {
            var drops = w.Drops;
            Dry(w, "Powder", -13.17, -7.1);
            foreach (PlaceKind kind in Enum.GetValues(typeof(PlaceKind)))
            {
                if (!Named.TryGetValue(kind, out var name)) continue;
                Place best = null;
                var least = double.PositiveInfinity;
                foreach (var p in Places)
                {
                    if (p.Kind != kind) continue;
                    // On the side of the main village: that is the side the trail map is painted from.
                    double u = Bases[0].X, v = Bases[0].Z, cost = 40 * Math.Abs(Math.Atan2(p.X * v - p.Z * u, p.X * u + p.Z * v)) + Maths.Hypot(p.X, p.Z);
                    // And one that goes somewhere from the start: a fall of one in three over the first sixty metres.
                    cost += 600 * Math.Max(0, .33 - p.Away);
                    if (cost < least) { least = cost; best = p; }
                }
                if (best == null) continue;
                var (x, z) = StartOf(best);
                drops[name] = new Drop(x, z, Math.Atan2(best.Dx, best.Dz), 4.5);
            }
        }

        /// <summary>
        /// The baseline's own start at (x, z) for this land: the nearest snow to it whose fall line stays out of the lakes for the
        /// first 90 m, with room to either side.
        /// </summary>
        static void Dry(WorldResult w, string name, double x, double z)
        {
            const double M = Units.Metre;
            if (w.Ponds == null) return;
            bool Runs(double px, double pz)
            {
                for (var s = 0; s < 45; s++)
                {
                    foreach (var q in w.Ponds.List) if (Maths.Hypot(px - q.X, pz - q.Z) < 1.6 * q.R + 12 * M) return false;
                    var (dx, dz) = KeepClear.FallLine(w.Surface, px, pz);
                    px += 2 * M * dx;
                    pz += 2 * M * dz;
                }
                return true;
            }
            for (var ring = 0; ring < 30; ring++)
                for (var k = 0; k < 16; k++)
                {
                    double a = k * Math.PI / 8, px = x + ring * 5 * M * Math.Sin(a), pz = z + ring * 5 * M * Math.Cos(a);
                    if (!Runs(px, pz)) continue;
                    var (dx, dz) = KeepClear.FallLine(w.Surface, px, pz);
                    w.Drops[name] = new Drop(px, pz, Math.Atan2(dx, dz), 4.8);
                    return;
                }
        }

        static readonly Dictionary<PlaceKind, string> Named = new()
        {
            [PlaceKind.Peak] = "LowerPeak", [PlaceKind.Cliffs] = "Cliffs", [PlaceKind.Village] = "Village", [PlaceKind.Canyon] = "Canyon",
            [PlaceKind.Jumps] = "JumpLine", [PlaceKind.Aspens] = "OldForest",
        };

        /// <summary>Where to come into a place from: the snow above it, on its line.</summary>
        public static (double x, double z) StartOf(Place p) => p.At(-Start(p) * p.Radius, p.Way(-Start(p) * p.Radius));

        /// <summary>How far above its middle, in its radii: a canyon from over its mouth, with room for a turn before the walls.</summary>
        static double Start(Place p) => p.Kind == PlaceKind.Peak ? .72 : p.Kind == PlaceKind.Canyon ? 1.12 : .86;

        // --- what stands in each ---

        void Dress(Place p, Func<double, double, double> h, Func<double> rand)
        {
            double J(double a) => a * (2 * rand() - 1);
            void Rock(CragKind kind, double s, double q, double size)
            {
                var aside = double.IsNaN(q);
                var (x, z) = p.At(s, aside ? -5 : q);
                var crag = global::Ski.Sim.World.Crags.Make(kind, x, z, p.Dx, p.Dz, Math.Max(.3, p.Grade), size, rand);
                if (aside)
                {
                    var (ax, az) = p.At(s, 2.5 - crag.Radius / M);
                    foreach (var piece in crag.Pieces) { piece.X += ax - x; piece.Z += az - z; }
                    (crag.X, crag.Z) = (x, z) = (ax, az);
                }
                if (p.Crags.Exists(o => Maths.Hypot(o.X - x, o.Z - z) < o.Radius + crag.Radius + .25)) return;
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
                        for (var row = 0; row < 4; row++)
                        {
                            Hut(-25 + 16 * row + J(1.5), hand * (15 + 2 * rand()), -hand * Math.PI / 2 + J(.3));
                            if (rand() < .75) Hut(-22 + 15 * row + J(1.5), hand * (28 + 3 * rand()), -hand * Math.PI / 2 + J(.6));
                        }
                    foreach (var s in new[] { -25.0, -8.5, 8.5, 25 }) Mast(s, (s < -10 || s > 0 && s < 10 ? 1 : -1) * 9.6, s + 3, 0);
                    for (var k = 0; k < 12; k++) { var hand = rand() < .5 ? -1 : 1; Tree(J(28), hand * (39 + 5 * rand()), .3 + .2 * rand(), TreeForm.Mature); }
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
                        p.Ramps.Add(new RampSite { X = x, Z = z, Dx = p.Dx, Dz = p.Dz, Y = BedAt(p, s), Grade = (BedAt(p, s - 5) - BedAt(p, s + 1)) / (6 * M), Size = Ramps.Bigger, Swing = true, Park = true });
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
                    Rock(CragKind.Boulders, J(20), p.Way(0) + 16, 1.3);
                    break;
                case PlaceKind.Kicker:
                    p.Ramps.Add(new RampSite { X = p.X, Z = p.Z, Dx = p.Dx, Dz = p.Dz, Y = BedAt(p, 0), Grade = (BedAt(p, -5) - BedAt(p, 1)) / (6 * M), Size = Ramps.Bigger, Swing = true, Park = true });
                    break;
                case PlaceKind.Huck:
                    Rock(CragKind.Band, 1, (rand() < .5 ? -1 : 1) * 17, 1 + .5 * rand());
                    break;
                case PlaceKind.Tower:
                    // To one side of its middle, by its own breadth; the other is the way by.
                    Rock(rand() < .6 ? CragKind.Tower : CragKind.Fin, J(3), double.NaN, 1.5 + 1.1 * rand());
                    for (var k = 0; k < 2; k++) Rock(CragKind.Boulders, J(9), double.NaN, .7 + .5 * rand());
                    break;
                case PlaceKind.Hut:
                    Hut(0, 0, J(.5));
                    if (rand() < .4) Hut(4, 6.5, J(.8));
                    Mast(-3, 7.5, 0, 0);
                    break;
                case PlaceKind.Powder:
                    for (var k = 0; k < 7; k++) { var a = 2 * Math.PI * rand(); Tree(37 * Math.Cos(a), 37 * Math.Sin(a), .2 + .2 * rand(), TreeForm.Wind); }
                    break;
            }
        }
    }
}
