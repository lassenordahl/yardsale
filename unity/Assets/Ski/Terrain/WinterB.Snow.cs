using System;
using Ski.Sim.Mountain;

namespace Ski.BurstTerrain
{
    /// <summary>snowSurface in 'winter' mode, as <see cref="Winter"/>'s Winter.Snow.cs.</summary>
    public unsafe partial struct WinterB
    {
        // Math.Sin/Cos(67 * Math.PI / 180) as .NET computes them, written out so no compiler folds them another way.
        const double S67 = 0.9205048534524403, C67 = 0.39073112848927394;
        public const double KnotStep = .095;

        // [cx, cy, w, r, rise, tilt]
        static readonly double[] shelves4 =
        {
            -1.5, -1, 1.03, .94, .67, .31, -.26, -.84, .52, .67, .48, -.14, 1.21, -.16, .94, .86, .79, -.38,
            -.64, .94, 1.09, .77, .81, .21, .05, 1.53, .44, .42, .43, .63,
        };

        static readonly double[] shelves14 =
        {
            -1.44, -1.03, .94, .74, .67, .28, .52, -.71, 1.14, .62, .77, .45, 1.66, -.95, .67, .53, .51, .22,
            -.64, .37, .79, .87, .86, -.29, .48, .88, .59, .73, .47, -.12, 1.91, 1.45, .96, .62, .64, .18,
            -1.17, 1.82, 1.33, .57, .72, .41,
        };

        static int ShelfCount(int id) => id == 4 ? 5 : id == 14 ? 7 : 0;
        static double Shelf(int id, int k, int field) => id == 4 ? shelves4[k * 6 + field] : shelves14[k * 6 + field];

        double Joint(double u, double v, int seedOffset)
        {
            double first = 1.12, second = 1.12;
            for (var j = Math.Floor(v) - 1; j <= Math.Floor(v) + 1; j++)
                for (var i = Math.Floor(u) - 1; i <= Math.Floor(u) + 1; i++)
                {
                    int ii = MathsB.ToInt32(i), jj = MathsB.ToInt32(j);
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
            var mass = MathsB.Min(.26, .31 * seam + .065);
            return belt * mass * (.17 + .53 * Ease(block / .39) + .20 * chip + .37 * bend + .13 * Fbm(q * 11, d * 7));
        }

        static void Kernel(double s, double* k)
        {
            k[0] = MathsB.Cube(1 - s) / 6;
            k[1] = (4 - 6 * s * s + 3 * s * s * s) / 6;
            k[2] = (1 + 3 * s + 3 * s * s - 3 * s * s * s) / 6;
            k[3] = s * s * s / 6;
        }

        static void Weights(double t, double* w)
        {
            var t3 = MathsB.Cube(t);
            w[0] = MathsB.Cube(1 - t) / 6;
            w[1] = (4 - 6 * t * t + 3 * t3) / 6;
            w[2] = (1 + 3 * t + 3 * t * t - 3 * t3) / 6;
            w[3] = t3 / 6;
        }

        // Foundation keys: the site's band and lane, then the grid point in half units (or a shelf's own point).
        static long FoundationKey(in SiteB site, long a, long b) =>
            ((long)(site.Band & 0x7ff) << 52) | ((long)(site.Lane & 0xffff) << 36) | ((a & 0x3ffff) << 18) | (b & 0x3ffff);

        const long ShelfMark = 0x1f000;

        double FoundationSample(in SiteB site, long key, double t, double u, ref WinterCache cache)
        {
            if (cache.Foundation.TryGet(key, out var value)) return value;
            double d = site.D + t * site.Size, q = site.U + (u + site.Tilt * t) * site.Size;
            value = Grade(d * site.S + q * site.C, d * site.C - q * site.S, ref cache);
            cache.Foundation.Set(key, value);
            return value;
        }

        double Foundation(in SiteB site, double t, double u, ref WinterCache cache)
        {
            double i = Math.Floor(t * 2), j = Math.Floor(u * 2);
            double* a = stackalloc double[4], b = stackalloc double[4];
            Kernel(t * 2 - i, a);
            Kernel(u * 2 - j, b);
            double h = 0;
            for (var k = 0; k < 4; k++)
                for (var l = 0; l < 4; l++)
                {
                    double ti = i + k - 1, uj = j + l - 1;
                    h += a[k] * b[l] * FoundationSample(site, FoundationKey(site, (long)ti, (long)uj), ti / 2, uj / 2, ref cache);
                }
            var fault = Fbm(u * 1.3 + 14, t * 2.3);
            var split = Joint(2.2 * u + .43 * t, 1.84 * t - .9 * u, 69);
            var shelves = ShelfCount(site.Id);
            for (var s = 0; s < shelves; s++)
            {
                double cx = Shelf(site.Id, s, 0), cy = Shelf(site.Id, s, 1), w = Shelf(site.Id, s, 2), r = Shelf(site.Id, s, 3),
                    rise = Shelf(site.Id, s, 4), tilt = Shelf(site.Id, s, 5);
                double x = (u - cx + .19 * fault) / w, y = (t - cy + tilt * (u - cx) + .24 * fault + .05 * Fbm(u * 7, t * 6)) / r;
                if (Math.Abs(x) > 1.55 || Math.Abs(y) > 1.5) continue;
                var top = rise + .13 * x - .22 * y - .14 * Math.Abs(x + .43 * y);
                var cut = MathsB.Min(MathsB.Min(MathsB.Min(MathsB.Min(top, 2.75 * (.65 - y - .16 * x)), 1.82 * (.98 + y)),
                    2.33 * (1 - Math.Abs(x + .28 * y))), 2.28 * (1.04 - Math.Abs(.77 * x - .93 * y)));
                var slab = FoundationSample(site, FoundationKey(site, ShelfMark + s, 0), cy, cx, ref cache) + site.Size * (cut - .28 + .17 * fault + .11 * split);
                var margin = Ease((1.55 - Math.Abs(x)) / .52) * Ease((1.5 - Math.Abs(y)) / .57);
                h += margin * MathsB.Max(0, slab - h);
            }
            return h;
        }

        /// <summary>rock(x, z, locals, base).</summary>
        double Rock(double x, double z, LocalB* locals, int n, double @base, ref WinterCache cache)
        {
            var amount = Ease((MathsB.Hypot(x, z) - 3.5) / 3);
            if (landCount > 0) amount *= Massif.Rise(@base);
            if (amount == 0) return @base;
            double d = S67 * x + C67 * z, q = C67 * x - S67 * z;
            var strength = .82;
            for (var k = 0; k < n; k++)
            {
                var local = locals + k;
                var w = local->W;
                if (w == 0) continue;
                double t = local->T, u = local->Q;
                var id = local->Site.Id;
                double factor = 1;
                if (ShelfCount(id) != 0)
                {
                    var l = w * Ease((5.3 - Math.Abs(u)) / 1.8);
                    if (l > 0) @base += l * (Foundation(local->Site, t, u, ref cache) - @base);
                    factor = 1 - .25 * l;
                }
                if (id == 8) factor = Ease((Math.Abs(u + .23 * t - .13 * MathsB.Sin(.92 * t)) - .76) / 1.34);
                if (id == 3) factor = Ease((Math.Abs(u - .42 * MathsB.Sin(.91 * t)) - .38) / .78);
                if (id == 6) factor = Ease(Math.Abs(u) / 1.65);
                if (id == 2 || id == 11) factor = .26;
                strength += w * (factor - strength);
            }
            return @base + amount * strength * Ribs(q, d);
        }

        public double Rock(double x, double z, ref WinterCache cache)
        {
            var locals = stackalloc LocalB[MostLocals];
            var n = Nearby(x, z, locals, ref cache);
            return Rock(x, z, locals, n, Grade(x, z, locals, n), ref cache);
        }

        double Knot(int i, int j, ref WinterCache cache)
        {
            if (cache.Window != null && cache.Window->Knot(i, j, out var known)) return known;
            var key = ((long)j << 32) | (uint)i;
            if (cache.Knots.TryGet(key, out var value)) return value;
            value = Rock(i * KnotStep, j * KnotStep, ref cache);
            cache.Knots.Set(key, value);
            return value;
        }

        public double Envelope(double x, double z, ref WinterCache cache)
        {
            double u = x / KnotStep, v = z / KnotStep, fi = Math.Floor(u), fj = Math.Floor(v);
            double* a = stackalloc double[4], b = stackalloc double[4];
            Weights(u - fi, a);
            Weights(v - fj, b);
            int i = MathsB.ToInt32(fi), j = MathsB.ToInt32(fj);
            double h = 0;
            for (var l = 0; l < 4; l++)
                for (var k = 0; k < 4; k++)
                    h += a[k] * b[l] * Knot(i + k - 1, j + l - 1, ref cache);
            return h;
        }

        CrownSet Crowns(in SiteB site, ref WinterCache cache)
        {
            if (cache.Crowns.TryGet(site.Key, out var set)) return set;
            double S = site.S, C = site.C;
            set.Count = ShelfCount(site.Id);
            for (var i = 0; i < set.Count; i++)
            {
                double cx = Shelf(site.Id, i, 0), cy = Shelf(site.Id, i, 1), w = Shelf(site.Id, i, 2), r = Shelf(site.Id, i, 3), tilt = Shelf(site.Id, i, 5);
                double a = site.U + (cx + site.Tilt * cy) * site.Size, b = site.D + (cy - .18 * r) * site.Size;
                var y = Envelope(S * b + C * a, C * b - S * a, ref cache);
                set.A[i] = a; set.B[i] = b; set.Y[i] = y; set.Tilt[i] = tilt;
                set.Width[i] = w * site.Size * (.74 + .22 * Noise(i, site.Id, 96));
                set.Length[i] = r * site.Size * .83;
                set.Load[i] = .09 + .068 * Noise(i, site.Id, 95);
            }
            cache.Crowns.Set(site.Key, set);
            return set;
        }

        double CapHeight(in SiteB site, double q, double d, double h, double snow, ref WinterCache cache)
        {
            var list = Crowns(site, ref cache);
            var cap = snow;
            for (var i = 0; i < list.Count; i++)
            {
                double u = (q - list.A[i]) / list.Width[i], v = (d - list.B[i] + list.Tilt[i] * (q - list.A[i])) / list.Length[i];
                var radius = MathsB.Square(u + .16 * v) + v * v;
                if (radius >= 1.6) continue;
                var edge = radius + .27 * Fbm(q * 3, d * 4);
                var crown = list.Y[i] - .38 * (d - list.B[i]) + .035 * u + list.Load[i] - .086 * edge;
                var supported = crown - .04 * MathsB.Log1p(MathsB.Exp((crown - h - .19) / .04));
                var weight = Ease((1.44 - edge) / 1.07) * Ease((1.6 - radius) / .4);
                cap = MathsB.Max(cap, snow + weight * (supported - snow));
            }
            return cap;
        }

        static double StrippingByBiome(int id) => id switch
        {
            1 => .69, 3 => .83, 4 => .58, 5 => 1, 6 => .69, 14 => .94, _ => 0,
        };

        static double Bell(double v) => MathsB.Exp(-v * v);

        static double Accumulation(int id, double t, double q) => id switch
        {
            1 => -.11 * Bell(q) + .055 * Bell(q - 1.2),
            6 => -.06 + .14 * Bell(q) * Ease((t + 1) / 2),
            11 => .12 * Bell(t + .55 + .28 * q) - .07 * Bell(t - .4 + .28 * q),
            3 => -.08 + .20 * Bell((q - .42 * MathsB.Sin(.91 * t)) / .8) + .06 * Ease(t / 3),
            7 => .12 * Bell(q - .96 * MathsB.Sin(t * .88)),
            5 => -.14 * Bell(t / .6) + .08 * Bell(t - 1.4),
            14 => -.064 + .033 * MathsB.Cos(t * 5 + q),
            4 => .075 + .035 * MathsB.Cos(q * 3 + t),
            8 => .16 * Bell((q + .23 * t) / 2.3),
            2 => .14,
            12 => .054 + .044 * MathsB.Cos(q * 2 - .6 * t),
            _ => double.NaN,
        };

        double PowderHeight(in SiteB site, double t, double q, ref WinterCache cache)
        {
            const double along = 1.65, across = 1.65;
            double a = t / along, b = q / across, i = Math.Floor(a), j = Math.Floor(b);
            double* A = stackalloc double[4], B = stackalloc double[4];
            Weights(a - i, A);
            Weights(b - j, B);
            double y = 0;
            for (var k = 0; k < 4; k++)
                for (var l = 0; l < 4; l++)
                {
                    double ik = i + k - 1, jl = j + l - 1;
                    double u = ik * along, v = jl * across + site.Tilt * u;
                    var key = ((long)ik << 32) | (uint)(long)jl;
                    if (!cache.Powder.TryGet(key, out var value))
                    {
                        var x = site.X + site.Size * (u * site.S + v * site.C);
                        var z = site.Z + site.Size * (u * site.C - v * site.S);
                        var sample = RawLayers(x, z, ref cache);
                        value = sample.Bed + sample.Depth;
                        cache.Powder.Set(key, value);
                    }
                    y += A[k] * B[l] * value;
                }
            return y;
        }

        public static double PowderWeight(double t, double q) =>
            Ease((4.9 - Math.Abs(t)) / 1.9) * Ease((3.85 - Math.Abs(q)) / 2.05);

        /// <summary>H.layers(x, z).</summary>
        public Layers LayersAt(double x, double z, ref WinterCache cache)
        {
            var locals = stackalloc LocalB[MostLocals];
            var n = Nearby(x, z, locals, ref cache);
            var sample = RawLayers(x, z, locals, n, ref cache);
            if (sample.Depth < .025) return sample;
            for (var k = 0; k < n; k++)
            {
                var local = locals + k;
                if (local->Site.Id != 2 || HasPowder == 0 || local->Site.Seed != Powder.Seed) continue;
                var w = PowderWeight(local->T, local->Q) * Ease(local->Climate / .12) * Ease((sample.Depth - .025) / .12);
                if (w == 0) continue;
                var target = MathsB.Max(.025, PowderHeight(local->Site, local->T, local->Q, ref cache) - sample.Bed);
                sample.Depth += .98 * w * (target - sample.Depth);
            }
            return sample;
        }

        /// <summary>H(x, z).</summary>
        public double Surface(double x, double z, ref WinterCache cache)
        {
            var l = LayersAt(x, z, ref cache);
            return l.Bed + l.Depth;
        }

        /// <summary>H.rawLayers(x, z).</summary>
        public Layers RawLayers(double x, double z, ref WinterCache cache)
        {
            var locals = stackalloc LocalB[MostLocals];
            var n = Nearby(x, z, locals, ref cache);
            return RawLayers(x, z, locals, n, ref cache);
        }

        Layers RawLayers(double x, double z, LocalB* locals, int n, ref WinterCache cache)
        {
            var @base = Grade(x, z, locals, n);
            var bed = Rock(x, z, locals, n, @base, ref cache);
            var amount = Ease((MathsB.Hypot(x, z) - core) / 1.6);
            if (amount == 0) return new Layers(bed, 0, 1);
            double h = Envelope(x, z, ref cache);
            const double r = .135;
            double east = Envelope(x + r, z, ref cache), west = Envelope(x - r, z, ref cache);
            double north = Envelope(x, z + r, ref cache), south = Envelope(x, z - r, ref cache);
            var slope = MathsB.Hypot(east - west, north - south) / (2 * r);
            double d = x * S67 + z * C67, q = x * C67 - z * S67;
            double dry = 0;
            for (var k = 0; k < n; k++)
            {
                var local = locals + k;
                var id = local->Site.Id;
                if (id == 14) dry += local->W * .57;
                if (id == 4) dry += local->W * .4;
                if (id == 3) dry += local->W * .96 * Ease((Math.Abs(local->Q - .42 * MathsB.Sin(.91 * local->T)) - .4) / .52);
            }
            dry = MathsB.Min(1, dry);
            var scour = Ease((slope - .62 + .24 * dry) / (.92 - .27 * dry));
            var lee = (west - east) * C67 + (north - south) * S67;
            var pocket = (east + west + north + south) * .25 - h;
            var load = .132 + .118 * (Noise(x * 2, z * 2, 86) - .5) + .25 * lee + .68 * pocket;
            var deposit = load;
            if (dry > 0)
            {
                var seam = Noise((q + .24 * d) * 2.4, (d - .39 * q) * 3.8, 55);
                var uphill = Envelope(x - .23 * S67, z - .23 * C67, ref cache);
                var downhill = Envelope(x + .23 * S67, z + .23 * C67, ref cache);
                var shoulder = Ease((h - .5 * (uphill + downhill) + .025) / .105);
                deposit += dry * (.12 * (seam - .5) - .085 + .21 * shoulder);
            }
            var snow = h + deposit * (1 - scour) - .115 * scour;
            for (var k = 0; k < n; k++)
            {
                var local = locals + k;
                var exposure = local->W;
                if (exposure == 0) continue;
                double S = local->Site.S, C = local->Site.C, sq = x * C - z * S, sd = x * S + z * C;
                var id = local->Site.Id;
                if (id == 14 || id == 4) snow += exposure * (CapHeight(local->Site, sq, sd, h, snow, ref cache) - snow);
                if (id == 3)
                {
                    var axis = local->Site.U + local->Site.Size * (local->Site.Tilt * local->T + .42 * MathsB.Sin(.91 * local->T));
                    double cross = sq - axis, side = cross < 0 ? -1 : 1;
                    var floor = Envelope(S * sd + C * axis, C * sd - S * axis, ref cache);
                    var drift = Noise(sd * 1.65 + side * .28, side * 13, 57);
                    var bank = Ease((Math.Abs(cross) - .08) / .45);
                    var fan = bank * (.36 * drift - .09 + .1 * Fbm(sq * 2, sd * 3));
                    var fill = floor + .15 + fan + .028 * Fbm(sq * 1.3, sd * .9);
                    var blend = Ease((1 - Math.Abs(cross)) / .46) * exposure;
                    snow += blend * (MathsB.Max(fill, snow - .14 * bank) - snow);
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
                var upwind = Envelope(x - across * C67, z + across * S67, ref cache);
                var downwind = Envelope(x + across * C67, z - across * S67, ref cache);
                var above = Envelope(x - along * S67, z - along * C67, ref cache);
                var below = Envelope(x + along * S67, z + along * C67, ref cache);
                var crest = Ease((h - (upwind + downwind + above + below) * .25 - .025) / .18);
                var windward = Ease(((downwind - upwind) / (2 * across) - .04) / .58);
                var gradeLoss = Ease((.87 - normalY) / .34);
                var stripping = (.17 * windward + .15 * crest + .055 * gradeLoss) * (1 - .72 * basin);
                var protectedToe = Ease((above - h - .19) / .31);
                blanket -= stripping * .75 * (1 - .70 * protectedToe);
                snow = MathsB.Max(snow, blanket);
            }
            {
                var region = Noise(x * .18, z * .18, 113);
                var up = 1 / Math.Sqrt(1 + slope * slope);
                double drift = 0, weight = 0, scarp = 0;
                for (var k = 0; k < n; k++)
                {
                    var local = locals + k;
                    drift += local->Climate * Accumulation(local->Site.Id, local->T, local->Q);
                    weight += local->Climate;
                    scarp += local->Climate * StrippingByBiome(local->Site.Id);
                }
                drift /= MathsB.Max(1, weight);
                var hold = Ease((up - .35 + .19 * (region - .5) + .07 * Ease(pocket / .08) + drift) / .32);
                var winterLoad = .175 + .16 * region + .075 * Ease((lee + .15) / .3) + drift;
                snow = MathsB.Max(snow, h + winterLoad * hold - .095 * (1 - hold));
                var exposure = Ease((slope - .83 + .32 * (Noise(x * 2, z * 2, 86) - .5)) / .83);
                snow -= .45 * exposure * MathsB.Min(1, scarp) * (1 - .74 * Ease(pocket / .06));
            }
            var depth = amount * MathsB.Max(0, snow - bed);
            var tone = 1 + amount * (-.87 + 1.10 * Ease(depth / .025));
            return new Layers(bed, depth, tone);
        }
    }
}
