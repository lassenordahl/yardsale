using System.Collections.Generic;
using System;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// skier.mjs createMountainSkier's ground: the snow surface the skier is drawn on (visualSurfaceAt), the softened
    /// surface the rider rides (rideHeight), its normal, the snow under the skis (snowAt) and the solids (collide).
    /// The rider works in metres; the mountain in its own units (<see cref="Units.Metre"/> to a metre): this is where
    /// the two meet for the rider.
    /// </summary>
    public sealed class SkierGround : IRideTerrain, IAirGuide
    {
        const double M = Units.Metre;
        public const double GroomedDepth = 0.03; // loose snow left on a groomed run, metres
        const double Soak = 1.8; // metres either side that the legs average over
        const double Sapling = 3.4; // only big trees are hit: anything shorter than this (metres) is skied straight through
        public const double CoverScale = .08;

        readonly Winter outer;
        readonly double seed;
        readonly Func<double, double, double> wildLift, winterH;
        readonly Wild wild;
        readonly Func<double, double, double> coreSurface;
        readonly double axisMin, axisMax;
        readonly float[] axis;
        public readonly Powder Powder;
        /// <summary>The prepared world, or null for a bare core (tests).</summary>
        public readonly WorldResult World;
        readonly float[] coverSnow;
        readonly Chute.Site chuteSite;
        readonly RunLookup runLookup;

        /// <summary>Trees anyone can run into, per group (the core, each streamed tile).</summary>
        public readonly Groves Groves;
        int builtVersion = -1;
        readonly Dictionary<long, List<Solid>> solidCells = new();
        /// <summary>Built things (cabins, towers, fences): the solids grid, or null until one is attached.</summary>
        public ISolids Built;
        /// <summary>The snowfield's look ahead (compaction, rut height) for the rider's snow, or null.</summary>
        public Func<double, double, (double compaction, double heightM)> TracksAt;
        /// <summary>The rider's current velocity, for reading the tracks ahead of the tips.</summary>
        public Func<V3> Velocity;

        struct Solid { public double X, Z, R, Reach, Y, H; }

        // outerAt: asked for the same point several times over (height, then pack, then the slope round it).
        // A small direct-mapped cache instead of the JS Map, so lookups do not allocate.
        const int MemoSize = 4096;
        readonly double[] memoX = new double[MemoSize], memoZ = new double[MemoSize], memoY = new double[MemoSize], memoPack = new double[MemoSize], memoHard = new double[MemoSize];
        readonly double[] memoRock = new double[MemoSize], memoFill = new double[MemoSize];
        readonly bool[] memoSet = new bool[MemoSize];
        // What a place of the country does at a corner of the tiles' grid: the skis stay on the drawn snow, as with the wild lift.
        readonly Country country;
        struct Corner { public bool Set; public double X, Z, Raise, Rock, Pack, Hard, Keep, Fill; }
        readonly Corner[] corners = new Corner[MemoSize];

        public SkierGround(CoreGrid grid, double seed = 178, Powder powder = null)
        {
            this.seed = seed;
            outer = new Winter(seed);
            outer.Reserve(20000);
            winterH = outer.Surface;
            axis = grid.AxisCopy();
            wild = new Wild(outer);
            wildLift = wild.Drawn(axis);
            var core = new CoreSurface(grid);
            coreSurface = core.At;
            axisMin = axis[0];
            axisMax = axis[axis.Length - 1];
            Powder = powder ?? new Powder((x, z) => InCore(x, z) ? core.At(x, z) : outer.Surface(x, z), axisMin, axisMax, (int)seed);
        }

        /// <summary>The skier on the prepared world (skier.mjs createMountainSkier): its surface, runs, ramps, lakes and trees.</summary>
        public SkierGround(WorldResult world, float[] axis, Groves groves = null, Powder powder = null)
        {
            Groves = groves ?? new Groves();
            World = world;
            country = world.Country;
            seed = world.Seed;
            outer = new Winter(seed, ridges: country != null || world.Ridges);
            outer.Reserve(20000);
            winterH = outer.Surface;
            this.axis = axis;
            wild = new Wild(outer);
            wildLift = wild.Drawn(axis);
            coreSurface = world.Surface;
            axisMin = axis[0];
            axisMax = axis[axis.Length - 1];
            coverSnow = world.Mesh.Snow;
            chuteSite = world.Original ? null : world.Chute;
            runLookup = new RunLookup(world.Runs, world.Links);
            Powder = powder ?? new Powder((x, z) => InCore(x, z) ? world.Surface(x, z) : outer.Surface(x, z), axisMin, axisMax, (int)seed);
            if (world.Berms != null) Berm = world.Berms.HeightAt;
            if (!Groves.Map.ContainsKey("core")) Groves.Set("core", world.Trees.ToArray());
        }

        /// <summary>Which survey of the outer runs this ground is cut by (<see cref="Massif.Key"/>).</summary>
        public double SurveyKey => country != null ? Massif.Key(seed) : seed;

        public bool InCore(double mx, double mz) => mx >= axisMin && mx < axisMax && mz >= axisMin && mz < axisMax;

        /// <summary>outerAt(mx, mz): Winter plus the wild lift, then the districts' cut and pack (groom.mjs districtField).</summary>
        int OuterSlot(double mx, double mz)
        {
            var key = MemoKey(mx, mz);
            if (memoSet[key] && memoX[key] == mx && memoZ[key] == mz) return key;
            var d = Uncountried(mx, mz);
            memoY[key] = d.Y; memoPack[key] = d.Pack; memoHard[key] = d.Hard; memoRock[key] = 0; memoFill[key] = 0;
            if (country != null && country.Touches(mx, mz))
            {
                const double step = Tiles.Width / (double)Tiles.Subdivisions;
                double x0 = Line(mx, step), z0 = Line(mz, step), x1 = Line(mx, step, 1), z1 = Line(mz, step, 1), u = (mx - x0) / (x1 - x0), v = (mz - z0) / (z1 - z0);
                double wa = Math.Max(0, 1 - u - v), wd = Math.Max(0, u + v - 1), wb = u + v < 1 ? u : 1 - v, wc = u + v < 1 ? v : 1 - u;
                double raise = 0, rock = 0, pack = 0, hard = 0, keep = 0, fill = 0;
                void Take(double x, double z, double w)
                {
                    if (w <= 0) return;
                    ref readonly var c = ref CornerAt(x, z);
                    raise += w * c.Raise; rock += w * c.Rock; pack += w * c.Pack; hard += w * c.Hard; keep += w * c.Keep; fill += w * c.Fill;
                }
                Take(x0, z0, wa); Take(x1, z0, wb); Take(x0, z1, wc); Take(x1, z1, wd);
                memoY[key] += raise; memoRock[key] = rock; memoFill[key] = fill;
                memoPack[key] = Math.Max(d.Pack * keep, pack); memoHard[key] = Math.Max(d.Hard * keep, hard);
            }
            memoSet[key] = true; memoX[key] = mx; memoZ[key] = mz;
            return key;
        }

        static int MemoKey(double x, double z) => (int)(((ulong)BitConverter.DoubleToInt64Bits(x * 7919.13 + z) * 0x9E3779B97F4A7C15UL) >> 52) & (MemoSize - 1);

        // The land of the ridged mountain, worked out once at each point of a fine grid and curved through between them (playtest 15).
        // The rider asks for its height a couple of hundred times a frame, never twice at one point; from scratch each time that
        // was most of a frame, and on a phone several of them.
        const double Fine = .04;
        const int FineBits = 14;
        struct Post { public int I, J; public bool Set; public double Y; }
        readonly Post[] posts = new Post[1 << FineBits];

        double PostAt(int i, int j)
        {
            ref var p = ref posts[(int)(((uint)i * 73856093u ^ (uint)j * 19349663u) * 2654435769u >> (32 - FineBits))];
            if (p.Set && p.I == i && p.J == j) return p.Y;
            double x = i * Fine, z = j * Fine;
            p = new Post { I = i, J = j, Set = true, Y = Exactly(x, z) };
            return p.Y;
        }

        double Exactly(double x, double z) => outer.Surface(x, z) + wildLift(x, z);

        /// <summary>Through the four values a quarter of the way along, and smooth from one cell to the next (Catmull-Rom).</summary>
        static double Curve(double a, double b, double c, double d, double t) =>
            b + .5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

        double Curved(double x, double z)
        {
            double fx = x / Fine, fz = z / Fine;
            int i = (int)Math.Floor(fx), j = (int)Math.Floor(fz);
            double u = fx - i, v = fz - j;
            double Row(int n) => Curve(PostAt(i - 1, n), PostAt(i, n), PostAt(i + 1, n), PostAt(i + 2, n), u);
            return Curve(Row(j - 1), Row(j), Row(j + 1), Row(j + 2), v);
        }

        /// <summary>The snow's height at one far-off point (metres): for a look ahead or around, where the grid under the skis is no help.</summary>
        public double Rough(double x, double z)
        {
            double mx = x * M, mz = z * M;
            if (country == null || InCore(mx, mz)) return Height(x, z);
            var y = Exactly(mx, mz);
            return (country.Touches(mx, mz) ? country.Ponds.Cap(country.GroundAt(mx, mz, y).Y, mx, mz) : y) / M;
        }

        /// <summary>The outer ground without the country's places.</summary>
        Groom.DistrictAt Uncountried(double mx, double mz)
        {
            if (country != null) return new Groom.DistrictAt { Y = Curved(mx, mz) };
            var y = outer.Surface(mx, mz) + wildLift(mx, mz);
            return World != null && country == null && !World.Ridges ? Groom.DistrictField(winterH, SurveyKey, mx, mz, y) : new Groom.DistrictAt { Y = y };
        }

        /// <summary>The tiles' grid line at or below v, or the one after it (tiles.mjs axisStrip, both sides of the core).</summary>
        double Line(double v, double step, int next = 0)
        {
            if (v >= axisMax) return axisMax + (Math.Floor((v - axisMax) / step) + next) * step;
            if (v < axisMin) return axisMin - (Math.Ceiling((axisMin - v) / step) - next) * step;
            int i = 0, j = axis.Length - 1;
            while (j - i > 1) { var m = (i + j) >> 1; if (axis[m] <= v) i = m; else j = m; }
            return axis[i + next];
        }

        ref readonly Corner CornerAt(double x, double z)
        {
            ref var c = ref corners[MemoKey(x, z)];
            if (c.Set && c.X == x && c.Z == z) return ref c;
            c = new Corner { Set = true, X = x, Z = z, Keep = 1 };
            if (!country.Touches(x, z)) return ref c;
            var y = Uncountried(x, z).Y;
            var g = country.GroundAt(x, z, y);
            c.Raise = g.Y - y; c.Rock = g.Rock; c.Pack = g.Pack; c.Hard = g.Hard; c.Keep = g.Keep; c.Fill = g.Fill;
            return ref c;
        }

        double OuterY(double mx, double mz) => memoY[OuterSlot(mx, mz)];

        /// <summary>Keep the outer generator's memo caches bounded on a long session (they are memoization only).</summary>
        public void TrimCaches() { outer.TrimCaches(60_000); wild.TrimCaches(); }

        public double GroomWeightAt(double mx, double mz) =>
            InCore(mx, mz) ? (runLookup?.At(mx, mz) ?? 0) : World != null ? memoPack[OuterSlot(mx, mz)] : 0;

        /// <summary>skier.mjs visualSurfaceAt: the snow as drawn (mountain units), and how much of it is a built ramp.</summary>
        public double VisualSurface(double mx, double mz, out bool onRamp, out double hard)
        {
            var y = InCore(mx, mz) ? coreSurface(mx, mz) + (Berm?.Invoke(mx, mz) ?? 0) : OuterY(mx, mz);
            onRamp = false;
            hard = 0;
            // Beyond the web game: the superpipe, cut into the snow and built up out of it, is the snow in its footprint.
            var pipe = World?.Pipe;
            if (pipe != null && pipe.Surface(mx, mz, out var py, out _, out _))
            {
                y = py;
                hard = pipe.PackAt(mx, mz);
                onRamp = hard > 0.15;
            }
            var ramps = World?.Ramps;
            if (ramps == null) return y;
            if (country != null && !InCore(mx, mz))
            {
                y = country.Ponds.Cap(y, mx, mz);
                ramps = country.PlaceAt(mx, mz)?.Ramps;
                // Between the places, the kickers the tiles are drawn with (playtest 15: they were only drawn, and skied through).
                if (ramps == null || ramps.Count == 0) ramps = Groves?.Kickers;
                if (ramps == null) return y;
            }
            var ground = y;
            for (var i = 0; i < ramps.Count; i++)
            {
                var site = ramps[i];
                double rx = mx - site.X, rz = mz - site.Z;
                if (rx * rx + rz * rz > 9) continue;
                var d = Ramps.DeckAt(site, mx, mz, ground);
                if (d == null) continue;
                var deck = d.Value;
                if (deck.Y > y) y = deck.Y;
                hard = Math.Max(hard, Math.Max(deck.Blend, deck.Lane));
                if (deck.Blend > 0.15) onRamp = true;
            }
            return y;
        }

        /// <summary>The snowcat's berm along a run edge (berms.mjs), mountain units; null until it is built.</summary>
        public Func<double, double, double> Berm;

        /// <summary>visualSurfaceAt(mx, mz).y: the snow as drawn, in mountain units.</summary>
        /// <summary>The outer mountain's knolls, drops and kickers (skier.mjs wild), for the signposts. M9 shell.</summary>
        public Wild Wild => wild;
        /// <summary>A look-out for the wild features of this ground, on a thread of its own.</summary>
        public WildScout Scout(double reach) => new(() => new Winter(seed, ridges: country != null || World is { Ridges: true }), wild, reach);

        /// <summary>The drawn snow of the outer mountain round a point, on the tiles' own lines and triangles: what light is laid on.</summary>
        public (float[] pos, int[] index) Patch(double mx, double mz, double reach)
        {
            const double step = Tiles.Width / (double)Tiles.Subdivisions;
            var xs = new List<double>();
            var zs = new List<double>();
            for (var v = Line(mx - reach, step); v < mx + reach + step; v = Line(v + 1e-9, step, 1)) xs.Add(v);
            for (var v = Line(mz - reach, step); v < mz + reach + step; v = Line(v + 1e-9, step, 1)) zs.Add(v);
            var pos = new float[3 * xs.Count * zs.Count];
            var index = new List<int>();
            for (var j = 0; j < zs.Count; j++)
                for (var i = 0; i < xs.Count; i++)
                {
                    var k = j * xs.Count + i;
                    pos[3 * k] = (float)xs[i]; pos[3 * k + 1] = (float)(Bare(xs[i], zs[j]) + .004); pos[3 * k + 2] = (float)zs[j];
                    if (i + 1 == xs.Count || j + 1 == zs.Count) continue;
                    index.AddRange(new[] { k, k + 1, k + xs.Count, k + 1, k + xs.Count + 1, k + xs.Count });
                }
            return (pos, index.ToArray());
        }

        /// <summary>The outer mountain's snow as it is drawn, without the kickers on it or the ice of its lakes.</summary>
        public double Bare(double mx, double mz) => InCore(mx, mz) ? coreSurface(mx, mz) : OuterY(mx, mz);

        public double SurfaceY(double mx, double mz) => VisualSurface(mx, mz, out _, out _);

        /// <summary>height(x, z): the drawn surface in metres.</summary>
        public double Height(double x, double z) => SurfaceY(x * M, z * M) / M;

        static double Smoothstep(double t)
        {
            var c = Math.Min(1, Math.Max(0, t));
            return c * c * (3 - 2 * c);
        }

        /// <summary>rideHeight: the hill with its bumps rounded off over <see cref="Soak"/> metres, as legs take them.</summary>
        public double RideHeight(double x, double z)
        {
            var y = VisualSurface(x * M, z * M, out _, out var rampHard);
            if (World != null && Cliffs.OnCliff(World.Cliffs, x * M, z * M, .2)) return y / M;
            var built = InCore(x * M, z * M) || World == null ? 0 : memoHard[OuterSlot(x * M, z * M)];
            if (built > 0.98) return y / M;
            var soaked = 0.3 * y / M + 0.175 * (Height(x - Soak, z) + Height(x + Soak, z) + Height(x, z - Soak) + Height(x, z + Soak));
            var hard = Math.Max(rampHard, built);
            return hard > 0 ? Lerp(soaked, y / M, Smoothstep(hard * 1.5)) : soaked;
        }

        double IRideTerrain.Height(double x, double z) => RideHeight(x, z);

        public V3 Normal(double x, double z)
        {
            // On the superpipe its own slope: the wall is too steep and too tight for the soaked differences below.
            var pipe = World?.Pipe;
            if (pipe != null && pipe.Surface(x * M, z * M, out var py, out var gx, out var gz) && py >= VisualSurface(x * M, z * M, out _, out _) - 1e-9)
                return V3.Unit(new V3(-gx, 1, -gz));
            const double e = 0.8;
            return V3.Unit(new V3((RideHeight(x - e, z) - RideHeight(x + e, z)) / (2 * e), 1, (RideHeight(x, z - e) - RideHeight(x, z + e)) / (2 * e)));
        }

        // --- cover: the mountain's snow cover as the ground shader reads it ---

        /// <summary>world.mjs coverAtJS: the cover (0 to <see cref="CoverScale"/>) smoothed as the shader smooths it.</summary>
        public double Cover(double x, double z) =>
            coverSnow == null ? 1 : CoverAt(axis, coverSnow, outer, x, z) * (country == null || InCore(x, z) ? 1 : 1 - memoRock[OuterSlot(x, z)]);

        static double AxisAt(float[] axis, double v)
        {
            var n = axis.Length;
            if (v <= axis[0]) return 0;
            if (v >= axis[n - 1]) return n - 1;
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                if (axis[mid] <= v) lo = mid; else hi = mid;
            }
            return lo + (v - axis[lo]) / ((double)axis[hi] - axis[lo]);
        }

        static void Bs(double t, Span<double> w)
        {
            w[0] = JsMath.Pow(1 - t, 3) / 6;
            w[1] = (3 * JsMath.Pow(t, 3) - 6 * t * t + 4) / 6;
            w[2] = (-3 * JsMath.Pow(t, 3) + 3 * t * t + 3 * t + 1) / 6;
            w[3] = JsMath.Pow(t, 3) / 6;
        }

        /// <summary>coverAtJS over any core: its axis, its vertex snow, and the generator for outside it.</summary>
        public static double CoverAt(float[] axis, float[] snow, Winter outer, double x, double z)
        {
            var n = axis.Length;
            if (x < axis[0] || x > axis[n - 1] || z < axis[0] || z > axis[n - 1]) return Math.Min(CoverScale, outer.LayersAt(x, z).Depth);
            double fx = AxisAt(axis, x), fz = AxisAt(axis, z);
            int i = (int)Math.Floor(fx), j = (int)Math.Floor(fz);
            Span<double> wx = stackalloc double[4], wz = stackalloc double[4];
            Bs(fx - i, wx);
            Bs(fz - j, wz);
            double v = 0;
            for (var a = 0; a < 4; a++)
                for (var b = 0; b < 4; b++)
                {
                    int ci = Math.Min(n - 1, Math.Max(0, i + a - 1)), cj = Math.Min(n - 1, Math.Max(0, j + b - 1));
                    v += wx[a] * wz[b] * Math.Min(CoverScale, Math.Max(0, (double)snow[cj * n + ci]));
                }
            return v;
        }

        bool BareAt(double mx, double mz, double under)
        {
            var c = Cover(mx, mz);
            if (c >= under + 0.01) return false;
            const double e = 3 * M;
            var ny = 1 / JsMath.Hypot((SurfaceY(mx + e, mz) - SurfaceY(mx - e, mz)) / (2 * e), 1, (SurfaceY(mx, mz + e) - SurfaceY(mx, mz - e)) / (2 * e));
            var t = 1 - Math.Min(1, Math.Max(0, (ny - 0.55) / 0.35));
            var hold = Math.Min(1, Math.Max(0, (ny - 0.6) / 0.18));
            return c - 0.01 * t * t * (3 - 2 * t) + 0.03 * hold * hold * (3 - 2 * hold) < under;
        }

        /// <summary>features.at: a park box, lake ice or open water there.</summary>
        public Ponds.Water WaterAt(double mx, double mz, out bool box)
        {
            box = World?.Parks != null && World.Parks.OnBox(mx, mz);
            if (box || World == null) return Ponds.Water.None;
            return country != null && !InCore(mx, mz) ? country.Ponds.At(mx, mz) : World.Ponds.At(mx, mz);
        }

        /// <summary>The nearest dry ground to a point in a lake.</summary>
        public (double x, double z) OutOfWater(double mx, double mz) =>
            country != null && !InCore(mx, mz) ? country.Ponds.Exit(mx, mz) : World.Ponds.Exit(mx, mz);

        /// <summary>skier.mjs snowAt: depth (m), firm, ice, rock.</summary>
        public SnowAt SnowAtMountain(double mx, double mz)
        {
            VisualSurface(mx, mz, out var onRamp, out var hard);
            var firm = Math.Max(hard, GroomWeightAt(mx, mz));
            double ice = 0, rock = 0;
            if (World != null)
            {
                var slick = WaterAt(mx, mz, out var box) != Ponds.Water.None || box;
                ice = slick || (!onRamp && firm < 0.3 && Chute.InIce(mx, mz, chuteSite)) ? 1 : 0;
                rock = !onRamp && firm < 0.3 && (World.Ridge != null || JsMath.Hypot(mx, mz) > 1.9) && !(wildLift(mx, mz) > 0.004) && BareAt(mx, mz, 0.009) ? 1 : 0;
                if (country != null && !InCore(mx, mz))
                {
                    // A place has its own snow and its own rock.
                    var slot = OuterSlot(mx, mz);
                    if (memoRock[slot] > .72) rock = 1;
                    else if (memoFill[slot] > .3) rock = 0;
                }
            }
            var depth = ice != 0 || rock != 0 ? 0 : Lerp(Powder.DepthAt(mx, mz), GroomedDepth, firm);
            return new SnowAt(depth, firm, ice, 0, rock);
        }

        public SnowAt Snow(double x, double z)
        {
            var s = SnowAtMountain(x * M, z * M);
            if (TracksAt != null && Velocity != null)
            {
                var v = Velocity();
                var vh = JsMath.Hypot(v.X, v.Z);
                if (vh > 1)
                {
                    var a = TracksAt((x + v.X / vh * 1.5) * M, (z + v.Z / vh * 1.5) * M);
                    s.Depth *= 1 - 0.6 * a.compaction;
                    s.Rough = Math.Min(1, Math.Max(0, Math.Abs(a.heightM) / 0.12));
                }
            }
            return s;
        }

        public bool HasSolids => World != null;

        static long CellKey(long ix, long iz) => ix * 65536 + iz;

        /// <summary>skier.mjs rebuildSolids: tree trunks hashed on a 4 m grid, when the groves have changed.</summary>
        public void RebuildSolids()
        {
            if (Groves == null || builtVersion == Groves.Version) return;
            builtVersion = Groves.Version;
            foreach (var list in solidCells.Values) list.Clear();
            foreach (var group in Groves.Map.Values)
                foreach (var t in group)
                {
                    if (t.Debris) continue;
                    var o = new Solid
                    {
                        X = t.X / M, Z = t.Z / M, R = Math.Min(0.2, Math.Max(0.07, t.H * 0.022 / M)), Reach = Math.Min(0.9, Math.Max(0.3, t.H * 0.1 / M)), Y = t.Y, H = t.H,
                    };
                    var k = CellKey((long)Math.Floor(o.X / 4), (long)Math.Floor(o.Z / 4));
                    if (!solidCells.TryGetValue(k, out var cell)) solidCells[k] = cell = new List<Solid>();
                    cell.Add(o);
                }
        }

        public bool Collide(V3 p, double r, out SolidHit hit)
        {
            hit = default;
            if (World == null) return false;
            if (Built != null && Built.Hit(p.X * M, p.Y * M, p.Z * M, r * M, out var b))
            {
                hit = b.Soft ? new SolidHit { Kind = "rope", Soft = true, Keep = 0.97, Nx = b.Nx, Nz = b.Nz } : new SolidHit { Kind = b.Rock ? "rock" : "wall", Nx = b.Nx, Nz = b.Nz, Depth = b.Depth / M, Keep = 1, Top = Math.Max(.05, b.Top / M - p.Y) };
                return true;
            }
            long ix = (long)Math.Floor(p.X / 4), iz = (long)Math.Floor(p.Z / 4);
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (!solidCells.TryGetValue(CellKey(ix + dx, iz + dz), out var list)) continue;
                    foreach (var o in list)
                    {
                        double ex = p.X - o.X, ez = p.Z - o.Z, d = JsMath.Hypot(ex, ez);
                        if (p.Y * M >= o.Y + o.H * 0.8) continue;
                        var small = o.H < Sapling * M;
                        var dd = d == 0 ? 1 : d;
                        if (d < o.R + r * 0.6)
                        {
                            hit = new SolidHit { Kind = "tree", Soft = small, Keep = 1, Nx = ex / dd, Nz = ez / dd, Depth = o.R + r * 0.6 - d };
                            return true;
                        }
                        if (d < o.Reach + r)
                        {
                            hit = new SolidHit { Kind = "tree", Soft = true, Keep = small ? 1 : 0.96, Nx = ex / dd, Nz = ez / dd };
                            return true;
                        }
                    }
                }
            return false;
        }

        /// <summary>skier.mjs downhillHeadingAt: the yaw straight down the drawn snow at (mx, mz).</summary>
        public double DownhillHeadingAt(double mx, double mz)
        {
            const double e = 0.04;
            var gx = SurfaceY(mx - e, mz) - SurfaceY(mx + e, mz);
            var gz = SurfaceY(mx, mz - e) - SurfaceY(mx, mz + e);
            if (JsMath.Hypot(gx, gz) > 1e-4) return Math.Atan2(gx, gz);
            return Math.Atan2(mx, mz);
        }

        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        // --- the superpipe's hold on a flight (beyond the web game) ---

        public bool Launch(RiderState s, V3 v) => World?.Pipe != null && World.Pipe.Launch(s, v);

        public void GuideAir(RiderState s, double h) => World?.Pipe?.GuideAir(s, h);
    }

    /// <summary>solids.mjs hit: what a sphere at (x, y, z) radius r (mountain units) runs into among built things.</summary>
    public interface ISolids
    {
        bool Hit(double x, double y, double z, double r, out BuiltHit hit);
    }

    public struct BuiltHit
    {
        public double Nx, Nz, Depth;
        /// <summary>The height of its top (units).</summary>
        public double Top;
        public bool Soft;
        /// <summary>A crag (beyond the web game): the skier hits it as rock.</summary>
        public bool Rock;
    }

    /// <summary>skier.mjs buildRunLookup: how groomed a point is, from run stations every 0.1 units.</summary>
    public sealed class RunLookup
    {
        sealed class Item
        {
            public RunAt[] Pts;
            public double X0, X1, Z0, Z1;
        }

        readonly List<Item> items = new();

        public RunLookup(List<Run> runs, List<Catwalk> links)
        {
            void Add(double length, Func<double, RunAt> at)
            {
                var n = Math.Max(8, (int)Math.Ceiling(length / 0.1));
                var pts = new List<RunAt>();
                double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity, z0 = double.PositiveInfinity, z1 = double.NegativeInfinity;
                for (var i = 0; i <= n; i++)
                {
                    var p = at(i * length / n);
                    if (p.Weight <= 0.02) continue;
                    pts.Add(p);
                    var pad = p.HalfWidth + 0.4;
                    x0 = Math.Min(x0, p.X - pad); x1 = Math.Max(x1, p.X + pad);
                    z0 = Math.Min(z0, p.Z - pad); z1 = Math.Max(z1, p.Z + pad);
                }
                if (pts.Count > 0) items.Add(new Item { Pts = pts.ToArray(), X0 = x0, X1 = x1, Z0 = z0, Z1 = z1 });
            }
            foreach (var run in runs ?? new List<Run>()) if (run != null && run.Length > 0) Add(run.Length, run.At);
            foreach (var link in links ?? new List<Catwalk>()) if (link != null && link.Length > 0) Add(link.Length, link.At);
        }

        public double At(double mx, double mz)
        {
            double best = 0;
            foreach (var item in items)
            {
                if (mx < item.X0 || mx > item.X1 || mz < item.Z0 || mz > item.Z1) continue;
                var pts = item.Pts;
                for (var i = 0; i < pts.Length; i++)
                {
                    var p = pts[i];
                    var d = JsMath.Hypot(mx - p.X, mz - p.Z);
                    var t = Math.Min(1, Math.Max(0, (d - p.HalfWidth) / 0.16));
                    var w = p.Weight * (1 - t * t * (3 - 2 * t));
                    if (w > best) best = w;
                    if (best >= 0.99) return 1;
                }
            }
            return best;
        }
    }
}
