using System;
using System.Collections.Generic;

namespace Ski.Sim.Mountain
{
    /// <summary>SnowSurface in 'winter' mode: rock ribs and shelves, the snow envelope, wind loading and
    /// stripping, shelf caps, the ice chute fill, and the smoothed powder face.</summary>
    public sealed partial class Winter
    {
        static readonly double S67 = Math.Sin(67 * Math.PI / 180), C67 = Math.Cos(67 * Math.PI / 180);

        // Local bedding: inclined crowns end at steep broken scarps. [cx, cy, w, r, rise, tilt]
        static readonly double[][] shelves4 =
        {
            new[] { -1.5, -1, 1.03, .94, .67, .31 }, new[] { -.26, -.84, .52, .67, .48, -.14 }, new[] { 1.21, -.16, .94, .86, .79, -.38 },
            new[] { -.64, .94, 1.09, .77, .81, .21 }, new[] { .05, 1.53, .44, .42, .43, .63 },
        };

        static readonly double[][] shelves14 =
        {
            new[] { -1.44, -1.03, .94, .74, .67, .28 }, new[] { .52, -.71, 1.14, .62, .77, .45 }, new[] { 1.66, -.95, .67, .53, .51, .22 },
            new[] { -.64, .37, .79, .87, .86, -.29 }, new[] { .48, .88, .59, .73, .47, -.12 }, new[] { 1.91, 1.45, .96, .62, .64, .18 },
            new[] { -1.17, 1.82, 1.33, .57, .72, .41 },
        };

        static double[][] Shelves(int id) => id == 4 ? shelves4 : id == 14 ? shelves14 : null;

        readonly Dictionary<Site, Dictionary<(double, double), double>> foundationCache = new();
        readonly Dictionary<long, double> knots = new();
        readonly Dictionary<Site, Crown[]> crowns = new();
        readonly Dictionary<(double, double), double> powderKnots = new();
        Site powderSite;
        public const double KnotStep = .095;

        struct Crown { public double A, B, Y, Tilt, Width, Length, Load; }

        public Site PowderSite => powderSite;

        /// <summary>
        /// The memo caches (foundation, knots, powder knots) only ever grow; the tile workers bound them by making a fresh
        /// generator per tile. A Winter kept for many tiles calls this between them instead: past
        /// <paramref name="max"/> entries the caches are emptied, keeping their capacity. They are memoization only, so
        /// nothing sampled changes.
        /// </summary>
        public void TrimCaches(int max = 250_000)
        {
            var count = knots.Count + powderKnots.Count;
            foreach (var grid in foundationCache.Values) count += grid.Count;
            if (count <= max) return;
            knots.Clear();
            powderKnots.Clear();
            foreach (var grid in foundationCache.Values) grid.Clear();
        }

        /// <summary>Room for this many knots at once: a run over new ground then grows the cache without garbage.</summary>
        public void Reserve(int count)
        {
            knots.EnsureCapacity(count);
            powderKnots.EnsureCapacity(count);
            sites.EnsureCapacity(count);
        }

        void SnowSurfaceInit()
        {
            foreach (var site in Sites)
                if (site != null && site.Id == 2) { powderSite = site; break; }
        }

        // The gap between the nearest two joint sites tapers to zero at a fracture.
        double Joint(double u, double v, int seedOffset)
        {
            double first = 1.12, second = 1.12;
            for (var j = Math.Floor(v) - 1; j <= Math.Floor(v) + 1; j++)
                for (var i = Math.Floor(u) - 1; i <= Math.Floor(u) + 1; i++)
                {
                    int ii = Maths.ToInt32(i), jj = Maths.ToInt32(j);
                    var a = u - i - .06 - .88 * Noise(ii, jj, seedOffset);
                    var b = v - j - .06 - .88 * Noise(ii, jj, seedOffset + 1);
                    var r = a * a + b * b;
                    if (r < first) { second = first; first = r; }
                    else if (r < second) second = r;
                }
            return Math.Sqrt(second) - Math.Sqrt(first);
        }

        double Ribs(double q, double d)
        {
            var fold = Fbm(q * .79 + 18, d * .62);
            var bend = Fbm(q * 3.6, d * 2.6);
            var u = q + .29 * d + .35 * fold + .041 * bend;
            var v = d - .21 * q + .052 * bend;
            var seam = Joint(u * 1.18, v * .54, 51);
            var belt = Ease((seam + .12 * fold - .022) / .34);
            if (belt == 0) return 0;
            var block = Joint(2.4 * u - 1.04 * v + .44 * fold, 1.51 * v + .53 * u, 55);
            var chip = Joint(12 * q + 3 * v + fold, 8.3 * d - 2 * u, 59);
            var mass = Maths.Min(.26, .31 * seam + .065);
            return belt * mass * (.17 + .53 * Ease(block / .39) + .20 * chip + .37 * bend + .13 * Fbm(q * 11, d * 7));
        }

        static void Kernel(double s, Span<double> k)
        {
            k[0] = Maths.Pow(1 - s, 3) / 6;
            k[1] = (4 - 6 * s * s + 3 * s * s * s) / 6;
            k[2] = (1 + 3 * s + 3 * s * s - 3 * s * s * s) / 6;
            k[3] = s * s * s / 6;
        }

        static void Weights(double t, Span<double> w)
        {
            w[0] = Maths.Pow(1 - t, 3) / 6;
            w[1] = (4 - 6 * t * t + 3 * Maths.Pow(t, 3)) / 6;
            w[2] = (1 + 3 * t + 3 * t * t - 3 * Maths.Pow(t, 3)) / 6;
            w[3] = Maths.Pow(t, 3) / 6;
        }

        double FoundationSample(Site site, Dictionary<(double, double), double> grid, double t, double u)
        {
            if (grid.TryGetValue((t, u), out var value)) return value;
            double d = site.D + t * site.Size, q = site.U + (u + site.Tilt * t) * site.Size;
            value = Grade(d * site.S + q * site.C, d * site.C - q * site.S);
            grid[(t, u)] = value;
            return value;
        }

        double Foundation(Site site, double t, double u)
        {
            if (!foundationCache.TryGetValue(site, out var grid)) foundationCache[site] = grid = new Dictionary<(double, double), double>();
            double i = Math.Floor(t * 2), j = Math.Floor(u * 2);
            Span<double> a = stackalloc double[4], b = stackalloc double[4];
            Kernel(t * 2 - i, a);
            Kernel(u * 2 - j, b);
            double h = 0;
            for (var k = 0; k < 4; k++)
                for (var l = 0; l < 4; l++)
                    h += a[k] * b[l] * FoundationSample(site, grid, (i + k - 1) / 2, (j + l - 1) / 2);
            var fault = Fbm(u * 1.3 + 14, t * 2.3);
            var split = Joint(2.2 * u + .43 * t, 1.84 * t - .9 * u, 69);
            foreach (var shelf in Shelves(site.Id))
            {
                double cx = shelf[0], cy = shelf[1], w = shelf[2], r = shelf[3], rise = shelf[4], tilt = shelf[5];
                double x = (u - cx + .19 * fault) / w, y = (t - cy + tilt * (u - cx) + .24 * fault + .05 * Fbm(u * 7, t * 6)) / r;
                if (Math.Abs(x) > 1.55 || Math.Abs(y) > 1.5) continue;
                var top = rise + .13 * x - .22 * y - .14 * Math.Abs(x + .43 * y);
                var cut = Maths.Min(Maths.Min(Maths.Min(Maths.Min(top, 2.75 * (.65 - y - .16 * x)), 1.82 * (.98 + y)),
                    2.33 * (1 - Math.Abs(x + .28 * y))), 2.28 * (1.04 - Math.Abs(.77 * x - .93 * y)));
                var slab = FoundationSample(site, grid, cy, cx) + site.Size * (cut - .28 + .17 * fault + .11 * split);
                var margin = Ease((1.55 - Math.Abs(x)) / .52) * Ease((1.5 - Math.Abs(y)) / .57);
                h += margin * Maths.Max(0, slab - h);
            }
            return h;
        }

        /// <summary>The bed with shelves and ribs.</summary>
        public double Rock(double x, double z, List<Local> locals = null, double? baseHeight = null)
        {
            if (locals == null)
            {
                try { return Rock(x, z, RentNearby(x, z), baseHeight); }
                finally { ReturnNearby(); }
            }
            var @base = baseHeight ?? Grade(x, z, locals);
            var amount = Ease((Maths.Hypot(x, z) - 3.5) / 3);
            if (Land != null) amount *= Massif.Rise(@base);
            if (amount == 0) return @base;
            double d = S67 * x + C67 * z, q = C67 * x - S67 * z;
            var strength = .82;
            foreach (var local in locals)
            {
                var w = local.W;
                if (w == 0) continue;
                var site = local.Site;
                double t = local.T, u = local.Q;
                double factor = 1;
                if (Shelves(site.Id) != null)
                {
                    var l = w * Ease((5.3 - Math.Abs(u)) / 1.8);
                    if (l > 0) @base += l * (Foundation(site, t, u) - @base);
                    factor = 1 - .25 * l;
                }
                if (site.Id == 8) factor = Ease((Math.Abs(u + .23 * t - .13 * Maths.Sin(.92 * t)) - .76) / 1.34);
                if (site.Id == 3) factor = Ease((Math.Abs(u - .42 * Maths.Sin(.91 * t)) - .38) / .78);
                if (site.Id == 6) factor = Ease(Math.Abs(u) / 1.65);
                if (site.Id == 2 || site.Id == 11) factor = .26;
                strength += w * (factor - strength);
            }
            return @base + amount * strength * Ribs(q, d);
        }

        // Smooth the bed at snow-drift scale, independent of the render grid.
        double Knot(int i, int j)
        {
            var key = ((long)j << 32) | (uint)i;
            if (knots.TryGetValue(key, out var value)) return value;
            value = Rock(i * KnotStep, j * KnotStep);
            knots[key] = value;
            return value;
        }

        public double Envelope(double x, double z)
        {
            double u = x / KnotStep, v = z / KnotStep, fi = Math.Floor(u), fj = Math.Floor(v);
            Span<double> a = stackalloc double[4], b = stackalloc double[4];
            Weights(u - fi, a);
            Weights(v - fj, b);
            int i = Maths.ToInt32(fi), j = Maths.ToInt32(fj);
            double h = 0;
            for (var l = 0; l < 4; l++)
                for (var k = 0; k < 4; k++)
                    h += a[k] * b[l] * Knot(i + k - 1, j + l - 1);
            return h;
        }

        double CapHeight(Site site, double q, double d, double h, double snow)
        {
            double S = site.S, C = site.C;
            if (!crowns.TryGetValue(site, out var list))
            {
                var shelves = Shelves(site.Id);
                list = new Crown[shelves.Length];
                for (var i = 0; i < shelves.Length; i++)
                {
                    double cx = shelves[i][0], cy = shelves[i][1], w = shelves[i][2], r = shelves[i][3], tilt = shelves[i][5];
                    double a = site.U + (cx + site.Tilt * cy) * site.Size, b = site.D + (cy - .18 * r) * site.Size;
                    var y = Envelope(S * b + C * a, C * b - S * a);
                    list[i] = new Crown
                    {
                        A = a, B = b, Y = y, Tilt = tilt, Width = w * site.Size * (.74 + .22 * Noise(i, site.Id, 96)),
                        Length = r * site.Size * .83, Load = .09 + .068 * Noise(i, site.Id, 95),
                    };
                }
                crowns[site] = list;
            }
            var cap = snow;
            foreach (var c in list)
            {
                double u = (q - c.A) / c.Width, v = (d - c.B + c.Tilt * (q - c.A)) / c.Length;
                var radius = Maths.Pow(u + .16 * v, 2) + v * v;
                if (radius >= 1.6) continue;
                var edge = radius + .27 * Fbm(q * 3, d * 4);
                var crown = c.Y - .38 * (d - c.B) + .035 * u + c.Load - .086 * edge;
                var supported = crown - .04 * Maths.Log1p(Maths.Exp((crown - h - .19) / .04));
                var weight = Ease((1.44 - edge) / 1.07) * Ease((1.6 - radius) / .4);
                cap = Maths.Max(cap, snow + weight * (supported - snow));
            }
            return cap;
        }

        // Snow at the same point can be fed by both a chute and its runout.
        static double StrippingByBiome(int id) => id switch
        {
            1 => .69, 3 => .83, 4 => .58, 5 => 1, 6 => .69, 14 => .94, _ => 0,
        };

        static double Bell(double v) => Maths.Exp(-v * v);

        static double Accumulation(int id, double t, double q) => id switch
        {
            1 => -.11 * Bell(q) + .055 * Bell(q - 1.2),
            6 => -.06 + .14 * Bell(q) * Ease((t + 1) / 2),
            11 => .12 * Bell(t + .55 + .28 * q) - .07 * Bell(t - .4 + .28 * q),
            3 => -.08 + .20 * Bell((q - .42 * Maths.Sin(.91 * t)) / .8) + .06 * Ease(t / 3),
            7 => .12 * Bell(q - .96 * Maths.Sin(t * .88)),
            5 => -.14 * Bell(t / .6) + .08 * Bell(t - 1.4),
            14 => -.064 + .033 * Maths.Cos(t * 5 + q),
            4 => .075 + .035 * Maths.Cos(q * 3 + t),
            8 => .16 * Bell((q + .23 * t) / 2.3),
            2 => .14,
            12 => .054 + .044 * Maths.Cos(q * 2 - .6 * t),
            _ => double.NaN,
        };

        // Coarse snow knots follow the long grade but bridge short ripples.
        // Sample the unfiltered surface, never the output of another filter pass.
        double PowderHeight(Site site, double t, double q)
        {
            const double along = 1.65, across = 1.65;
            double a = t / along, b = q / across, i = Math.Floor(a), j = Math.Floor(b);
            Span<double> A = stackalloc double[4], B = stackalloc double[4];
            Weights(a - i, A);
            Weights(b - j, B);
            double y = 0;
            for (var k = 0; k < 4; k++)
                for (var l = 0; l < 4; l++)
                {
                    double u = (i + k - 1) * along, v = (j + l - 1) * across + site.Tilt * u;
                    if (!powderKnots.TryGetValue((u, v), out var value))
                    {
                        var x = site.X + site.Size * (u * site.S + v * site.C);
                        var z = site.Z + site.Size * (u * site.C - v * site.S);
                        var sample = RawLayers(x, z);
                        value = sample.Bed + sample.Depth;
                        powderKnots[(u, v)] = value;
                    }
                    y += A[k] * B[l] * value;
                }
            return y;
        }

        public static double PowderWeight(double t, double q) =>
            Ease((4.9 - Math.Abs(t)) / 1.9) * Ease((3.85 - Math.Abs(q)) / 2.05);

        /// <summary>H.layers(x, z): the raw layers with the powder face smoothed in.</summary>
        public Layers LayersAt(double x, double z)
        {
            var book = Fresh ? null : Book;
            var land = Land != null ? WorldSeed + .5 : WorldSeed;
            if (book != null && book.Read(land, x, z, out var known)) return known;
            Layers layers;
            try { layers = LayersAt(x, z, RentNearby(x, z)); }
            finally { ReturnNearby(); }
            book?.Write(land, x, z, layers);
            return layers;
        }

        /// <summary>Answers kept from one test process to the next (tools/fast-tests/LayerBook.cs); null in the game.</summary>
        public static ILayerBook Book;
        /// <summary>Works everything out itself, whatever is in the book: for the tests of this function.</summary>
        public bool Fresh;

        Layers LayersAt(double x, double z, List<Local> locals)
        {
            var sample = RawLayers(x, z, locals);
            if (sample.Depth < .025) return sample;
            foreach (var local in locals)
            {
                var site = local.Site;
                if (site.Id != 2 || site.Seed != powderSite.Seed) continue;
                var w = PowderWeight(local.T, local.Q) * Ease(local.Climate / .12) * Ease((sample.Depth - .025) / .12);
                if (w == 0) continue;
                var target = Maths.Max(.025, PowderHeight(site, local.T, local.Q) - sample.Bed);
                sample.Depth += .98 * w * (target - sample.Depth);
            }
            return sample;
        }

        /// <summary>H(x, z): the snow surface height.</summary>
        public double Surface(double x, double z)
        {
            var l = LayersAt(x, z);
            return l.Bed + l.Depth;
        }

        /// <summary>H.rawLayers(x, z, locals).</summary>
        public Layers RawLayers(double x, double z, List<Local> locals = null)
        {
            if (locals == null)
            {
                try { return RawLayers(x, z, RentNearby(x, z)); }
                finally { ReturnNearby(); }
            }
            var @base = Grade(x, z, locals);
            var bed = Rock(x, z, locals, @base);
            var amount = Ease((Maths.Hypot(x, z) - core) / 1.6);
            if (amount == 0) return new Layers(bed, 0, 1);
            double h = Envelope(x, z);
            const double r = .135;
            double east = Envelope(x + r, z), west = Envelope(x - r, z);
            double north = Envelope(x, z + r), south = Envelope(x, z - r);
            var slope = Maths.Hypot(east - west, north - south) / (2 * r);
            double d = x * S67 + z * C67, q = x * C67 - z * S67;
            double dry = 0;
            foreach (var local in locals)
            {
                var id = local.Site.Id;
                if (id == 14) dry += local.W * .57;
                if (id == 4) dry += local.W * .4;
                if (id == 3) dry += local.W * .96 * Ease((Math.Abs(local.Q - .42 * Maths.Sin(.91 * local.T)) - .4) / .52);
            }
            dry = Maths.Min(1, dry);
            var scour = Ease((slope - .62 + .24 * dry) / (.92 - .27 * dry));
            var lee = (west - east) * C67 + (north - south) * S67;
            var pocket = (east + west + north + south) * .25 - h;
            var load = .132 + .118 * (Noise(x * 2, z * 2, 86) - .5) + .25 * lee + .68 * pocket;
            var deposit = load;
            if (dry > 0)
            {
                var seam = Noise((q + .24 * d) * 2.4, (d - .39 * q) * 3.8, 55);
                var uphill = Envelope(x - .23 * S67, z - .23 * C67);
                var downhill = Envelope(x + .23 * S67, z + .23 * C67);
                var shoulder = Ease((h - .5 * (uphill + downhill) + .025) / .105);
                deposit += dry * (.12 * (seam - .5) - .085 + .21 * shoulder);
            }
            var snow = h + deposit * (1 - scour) - .115 * scour;
            foreach (var local in locals)
            {
                var exposure = local.W;
                if (exposure == 0) continue;
                var site = local.Site;
                double S = site.S, C = site.C, sq = x * C - z * S, sd = x * S + z * C;
                if (site.Id == 14 || site.Id == 4) snow += exposure * (CapHeight(site, sq, sd, h, snow) - snow);
                if (site.Id == 3)
                {
                    var axis = site.U + site.Size * (site.Tilt * local.T + .42 * Maths.Sin(.91 * local.T));
                    double cross = sq - axis, side = cross < 0 ? -1 : 1;
                    var floor = Envelope(S * sd + C * axis, C * sd - S * axis);
                    var drift = Noise(sd * 1.65 + side * .28, side * 13, 57);
                    var bank = Ease((Math.Abs(cross) - .08) / .45);
                    var fan = bank * (.36 * drift - .09 + .1 * Fbm(sq * 2, sd * 3));
                    var fill = floor + .15 + fan + .028 * Fbm(sq * 1.3, sd * .9);
                    var blend = Ease((1 - Math.Abs(cross)) / .46) * exposure;
                    snow += blend * (Maths.Max(fill, snow - .14 * bank) - snow);
                }
            }
            {
                var normalY = 1 / Math.Sqrt(1 + slope * slope);
                var shelter = Ease((lee + .18) / .36);
                var basin = Ease((pocket + .025) / .065);
                var storm = Noise(q * .79, d * .53, 110);
                var hold = Ease((normalY - .50 + .07 * shelter + .06 * basin) / .32);
                var pack = .105 + .06 * storm + .075 * shelter + .085 * basin;
                var blanket = h + pack * hold - .095 * (1 - hold);
                const double across = .52, along = .34;
                var upwind = Envelope(x - across * C67, z + across * S67);
                var downwind = Envelope(x + across * C67, z - across * S67);
                var above = Envelope(x - along * S67, z - along * C67);
                var below = Envelope(x + along * S67, z + along * C67);
                var crest = Ease((h - (upwind + downwind + above + below) * .25 - .025) / .18);
                var windward = Ease(((downwind - upwind) / (2 * across) - .04) / .58);
                var gradeLoss = Ease((.87 - normalY) / .34);
                var stripping = (.17 * windward + .15 * crest + .055 * gradeLoss) * (1 - .72 * basin);
                var protectedToe = Ease((above - h - .19) / .31);
                blanket -= stripping * .75 * (1 - .70 * protectedToe);
                snow = Maths.Max(snow, blanket);
            }
            {
                var region = Noise(x * .18, z * .18, 113);
                var up = 1 / Math.Sqrt(1 + slope * slope);
                double drift = 0, weight = 0, scarp = 0;
                foreach (var local in locals)
                {
                    drift += local.Climate * Accumulation(local.Site.Id, local.T, local.Q);
                    weight += local.Climate;
                    scarp += local.Climate * StrippingByBiome(local.Site.Id);
                }
                drift /= Maths.Max(1, weight);
                var hold = Ease((up - .35 + .19 * (region - .5) + .07 * Ease(pocket / .08) + drift) / .32);
                var winterLoad = .175 + .16 * region + .075 * Ease((lee + .15) / .3) + drift;
                snow = Maths.Max(snow, h + winterLoad * hold - .095 * (1 - hold));
                // Break the deep winter blanket only on steep, exposed shoulders.
                var exposure = Ease((slope - .83 + .32 * (Noise(x * 2, z * 2, 86) - .5)) / .83);
                snow -= .45 * exposure * Maths.Min(1, scarp) * (1 - .74 * Ease(pocket / .06));
            }
            var depth = amount * Maths.Max(0, snow - bed);
            var tone = 1 + amount * (-.87 + 1.10 * Ease(depth / .025));
            return new Layers(bed, depth, tone);
        }
    }
}
