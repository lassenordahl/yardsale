using System;
using Ski.Sim.Mountain;

namespace Ski.BurstTerrain
{
    /// <summary>A landform site, by value (<see cref="Site"/>); <see cref="Key"/> is its (band, lane).</summary>
    public struct SiteB
    {
        public long Key;
        public int Id, Band, Lane;
        public uint Seed;
        public double Size, D, U, Tilt, X, Z, S, C, Base, Fall;
    }

    /// <summary>A site near a point, in its own frame (<see cref="Local"/>).</summary>
    public struct LocalB
    {
        public SiteB Site;
        public double T, Q, W, Climate;
    }

    /// <summary>The crowns of one shelved site, at most seven.</summary>
    public unsafe struct CrownSet
    {
        public const int Most = 7;
        public int Count;
        public fixed double A[Most], B[Most], Y[Most], Tilt[Most], Width[Most], Length[Most], Load[Most];
    }

    /// <summary>
    /// <see cref="Winter"/> as a blittable struct for Burst: the same functions, the same order of
    /// operations, with the memo caches in a <see cref="WinterCache"/> the caller owns (one per thread) instead of
    /// dictionaries. The managed <see cref="Winter"/> stays the spec; this one is checked against it point for point.
    /// Read-only once built, so one copy serves every thread.
    /// </summary>
    public unsafe partial struct WinterB
    {
        const double GHeight = 4.81, GRadius = 3.49, GSharp = 1.34, GRough = 0.46, GScale = 0.6;
        const int Octaves = 5, Roots = 7, BranchCount = 77, MostLocals = 8;
        const double Sector = Math.PI * 2 / 7;

        public double WorldSeed;
        int seed;
        double core, width;
        fixed double axes[Roots];
        fixed double branchX[BranchCount], branchZ[BranchCount], branchDx[BranchCount], branchDz[BranchCount], branchPenalty[BranchCount];
        int branches;
        /// <summary>The powder face's landmark site (surface.sites, id 2).</summary>
        public SiteB Powder;
        public int HasPowder;

        public double Core => core;

        /// <summary>The land's ridges (<see cref="Massif"/>), 0 segments for the baseline's cone.</summary>
        // Addresses rather than pointers: a job may not hold a pointer, and this assembly knows nothing of Unity's attributes.
        long land, landIndex;
        int landCount, landShown;

        double LandAt(double x, double z)
        {
            return Massif.At(new ReadOnlySpan<double>((double*)land, landCount * Massif.Stride), new ReadOnlySpan<int>((int*)landIndex, landShown), x, z);
        }

        public static WinterB Create(double worldSeed, bool ridges = false)
        {
            var w = new WinterB { WorldSeed = worldSeed, seed = MathsB.ToInt32(worldSeed) };
            if (ridges)
            {
                var (table, index, count, shown) = LandTables.Of(worldSeed);
                w.land = (long)table; w.landIndex = (long)index; w.landCount = count; w.landShown = shown;
            }
            w.core = .31 * GRadius;
            w.width = .38 * GRadius;
            for (var i = 0; i < Roots; i++) w.axes[i] = i * Sector + .16 * w.Fbm(i, 17);
            for (var i = 0; i < Roots; i++) w.BuildBranch(0, 0, w.axes[i], 0, i);
            // surface.sites: the first landmark of each type over bands 0 and 1; snowSurface's powder site is the id 2 one.
            for (var b = 0; b < 2 && w.HasPowder == 0; b++)
                for (var i = 0; i < Roots; i++)
                {
                    var site = w.ComputeSite(b, i * (b + 1));
                    if (site.Id == 2) { w.Powder = site; w.HasPowder = 1; break; }
                }
            return w;
        }

        // ---- hash, noise, fbm, original ----

        public double H32(int i, int j, int o)
        {
            unchecked
            {
                var h = i * 374761393 + j * 668265263 + (seed * 31 + o) * (int)2246822519u;
                h = (h ^ (int)((uint)h >> 13)) * 1274126177;
                return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296.0;
            }
        }

        public double Noise(double x, double y, int o)
        {
            double i = Math.Floor(x), j = Math.Floor(y), fx = x - i, fy = y - j, u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
            int ii = MathsB.ToInt32(i), jj = MathsB.ToInt32(j), i1 = MathsB.ToInt32(i + 1), j1 = MathsB.ToInt32(j + 1);
            double a = H32(ii, jj, o), b = H32(i1, jj, o), c = H32(ii, j1, o), d = H32(i1, j1, o);
            return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        }

        public double Fbm(double x, double y)
        {
            double s = 0, a = .5, f = 1, n = 0;
            for (var o = 0; o < Octaves; o++) { s += a * Noise(x * f, y * f, o); n += a; a *= .5; f *= 2; }
            return s / n * 2 - 1;
        }

        public double Original(double x, double z)
        {
            double r = MathsB.Hypot(x, z) / GRadius, shape = r < 1 ? MathsB.Pow(1 - r, GSharp) : 0;
            var h = GHeight * shape * (1 + GRough * Fbm(x * GScale + 7.3, z * GScale - 2.1));
            h = MathsB.Max(0, h);
            return h;
        }

        internal static double Ease(double v)
        {
            var t = MathsB.Min(1, MathsB.Max(0, v));
            return t * t * (3 - 2 * t);
        }

        static double G(double n) => MathsB.Exp(-n * n);

        // ---- extendSurface ----

        static readonly int[] typeIds = { 1, 2, 3, 4, 5, 6, 7, 8, 11, 12, 14 };
        static readonly double[] typeSizes = { .82, .79, .61, .41, .59, .94, .58, 1, .47, .73, .53 };

        static readonly int[] routes =
        {
            1, 6, 3, 8, 2, 12, 5, 14, 4, 2, 8, 12, 6, 1, 11, 2, 4, 12,
            3, 7, 3, 8, 2, 11, 11, 2, 8, 12, 14, 4, 14, 4, 2, 11, 5, 3, 8, 12, 2, 4, 14, 7,
        };

        static int Relative(int type) => type switch
        {
            1 => 6, 6 => 1, 2 => 8, 8 => 2, 3 => 7, 7 => 3, 4 => 14, 14 => 4, 11 => 1, 5 => 14, 12 => 2, _ => type,
        };

        static double SizeOf(int id)
        {
            for (var i = 0; i < typeIds.Length; i++) if (typeIds[i] == id) return typeSizes[i];
            return double.NaN;
        }

        public SiteB SiteAt(int band, int lane, ref WinterCache cache)
        {
            int count = band + 1, total = Roots * count;
            lane = (lane + total) % total;
            var key = ((long)band << 32) | (uint)lane;
            if (cache.Sites.TryGet(key, out var cached)) return cached;
            var site = ComputeSite(band, lane);
            cache.Sites.Set(key, site);
            return site;
        }

        SiteB ComputeSite(int band, int lane)
        {
            int count = band + 1, total = Roots * count;
            lane = (lane + total) % total;
            int root = lane / count, fork = lane % count;
            uint useed;
            unchecked
            {
                var s = (lane + 1) * (int)0x9e3779b1u ^ (band + 1) * 0x45d9f3b ^ seed;
                s = (s ^ (int)((uint)s >> 16)) * 0x45d9f3b;
                useed = (uint)(s ^ (int)((uint)s >> 16));
            }
            var next = (root + 1) % Roots;
            // New tributaries between main branches favor gullies and soft runouts.
            var routeIndex = fork == 0 ? root : ((root + fork) % 3) switch { 0 => 3, 1 => 4, _ => 6 };
            var phase = band % 6;
            var type = routes[routeIndex * 6 + phase];
            var variant = band >= 6 && (useed & 0x80000000u) != 0;
            var id = variant ? Relative(type) : type;
            var d = 8 + 7 * band + ((useed & 255) / 255.0 - .5) * .7;
            var angle = axes[root] + (axes[next] + (next != 0 ? 0 : Math.PI * 2) - axes[root]) * fork / count;
            double sn = MathsB.Cos(angle), c = MathsB.Sin(angle), u = (((useed >> 8) & 255) / 255.0 - .5) * .84;
            var tilt = (((useed >> 16) & 255) / 255.0 - .5) * .36;
            double x = d * sn + u * c, z = d * c - u * sn;
            var site = new SiteB
            {
                Key = ((long)band << 32) | (uint)lane, Band = band, Lane = lane,
                Id = id, Size = SizeOf(id), Seed = useed, D = d, U = u, Tilt = tilt, X = x, Z = z, S = sn, C = c,
            };
            site.Fall = .73;
site.Base = FlankAt(x, z, null, 0, true);
            if (landCount > 0)
            {
                // It faces down the slope it is on, wherever that is; its own frame is still measured from the summit.
                const double e = 1.5;
                double gx = (FlankAt(x - e, z, null, 0, true) - FlankAt(x + e, z, null, 0, true)) / (2 * e), gz = (FlankAt(x, z - e, null, 0, true) - FlankAt(x, z + e, null, 0, true)) / (2 * e);
                var fall = Math.Sqrt(gx * gx + gz * gz);
                if (fall > .05)
                {
                    site.S = gx / fall; site.C = gz / fall;
                    site.D = x * site.S + z * site.C; site.U = x * site.C - z * site.S;
                }
                site.Fall = fall < 1.05 ? fall : 1.05;
            }
            return site;
        }

        /// <summary>nearby(x, z) into <paramref name="list"/> (room for <see cref="MostLocals"/>); returns the count.</summary>
        public int Nearby(double x, double z, LocalB* list, ref WinterCache cache)
        {
            var count = 0;
            var r = MathsB.Hypot(x, z);
            if (r < 2.5) return 0;
            var a = MathsB.Atan2(z, x);
            if (a < axes[0]) a += Math.PI * 2;
            var root = 0;
            while (root < Roots - 1 && a >= axes[root + 1]) root++;
            var span = (root + 1 < Roots ? axes[root + 1] : axes[0] + Math.PI * 2) - axes[root];
            var f = root + (a - axes[root]) / span;
            for (var b = (int)MathsB.Max(0, Math.Ceiling((r - 13.5) / 7)); b <= Math.Floor((r - 2.5) / 7); b++)
            {
                var center = (int)MathsB.Round(f * (b + 1));
                for (var i = center - 1; i <= center + 1; i++)
                {
                    var site = SiteAt(b, i, ref cache);
                    double dx = x - site.X, dz = z - site.Z;
                    var radius = MathsB.Hypot(dx, dz);
                    if (radius >= 5) continue;
                    var t = (dx * site.S + dz * site.C) / site.Size;
                    var q = (dx * site.C - dz * site.S) / site.Size - site.Tilt * t;
                    var reach = MathsB.Min(4.5, 5.25 * site.Size);
                    var across = MathsB.Min(3.8, 4.9 * site.Size);
                    var edge = MathsB.Hypot(t * site.Size / reach, q * site.Size / across);
                    var w = Ease((1 - edge) / .71) * Ease((5 - radius) / 1.4);
                    if (count == MostLocals) return count; // cannot happen: two bands of three
                    list[count++] = new LocalB { Site = site, T = t, Q = q, W = w, Climate = Ease((5 - radius) / 3.8) };
                }
            }
            return count;
        }

        double Local(in SiteB site, double a, double b) => Fbm(a + (site.Seed & 65535), b + (site.Seed >> 16));

        static double BlendMax(double a, double b, double k) =>
            MathsB.Max(a, b) + k * .25 * MathsB.Square(MathsB.Max(0, 1 - Math.Abs(a - b) / k));

        // [cx, cy, rx, ry, H]
        static readonly double[] pillowMounds =
        {
            -2, -2.3, 1.2, .88, .45, .32, -1.8, 1.86, .94, .71, 2.33, -.55, 1.1, .95, .62,
            -1.57, -.22, 1.36, 1.08, .84, -.25, .62, .81, .96, .37, 1.2, 1.94, 1.62, 1.03, .88,
            -2, 2.28, 1.04, 1.44, .61, .11, 3.6, 1.02, .84, .44,
        };

        static readonly double[] pillowCaps =
        {
            -.08, -.16, .098, .094, .026, .19, -.24, .114, .078, .042, .06, .024, .088, .064, .035,
            -.21, .106, .108, .093, .032, .22, .198, .099, .071, .041, -.065, .25, .086, .082, .022,
        };

        static readonly double[] rockSteps =
        {
            -.69, -1.12, 1.43, .61, .18, .73, -.12, 1.74, .72, .36, -.34, 1.04, 1.36, .77, -.08,
        };

        double Landform(in SiteB site, double t, double q, double rock, double warp, double spur)
        {
            double size = site.Size, d = site.D + t * size;
            double n = Local(site, q * .6, t * .7), jag = Local(site, q * 2.4, t * 2.2);
            const double crest = 0;
            double v = q - .28 * n, fine = .12 * n + .055 * jag;
            var cross = q + .26 * warp + .14 * n;
            var snow = -.084 * q * q + .105 * MathsB.Sin(1.75 * q + .42 * t) + .06 * n + .02 * jag;
            double h = 0;
            switch (site.Id)
            {
                case 1:
                {
                    var l = q - .39 * MathsB.Sin(t * 1.1) - .23 * warp - .14 * n;
                    h = crest + .22 - (l < 0 ? -.94 * l : .38 * l + .12 * l * l) + .12 * rock + Ease(-l) * (.23 * spur + .18 * jag) + .13 * G(l / .39);
                    break;
                }
                case 2:
                    h = snow + .12 * Local(site, q * .36 + .08 * t, d * .15) + .055 * MathsB.Sin(q * 2.15 + .55 * t + .6 * warp);
                    break;
                case 3:
                {
                    double w = 1.16 + .32 * Local(site, d * .5, 3) + .35 * Ease(t / 2), l = q - .42 * MathsB.Sin(t * .91) + .11 * warp;
                    var wall = Ease((Math.Abs(l) - .36 * w) / (1.22 * w));
                    h = snow - .56 + wall * (1.21 + .25 * rock + .12 * spur + .19 * MathsB.Sign(l)) * G((t - .23 * l) / 3.27) + .05 * jag * wall;
                    break;
                }
                case 4:
                {
                    double mound = 0;
                    for (var k = 0; k < pillowMounds.Length; k += 5)
                    {
                        double cx = pillowMounds[k], cy = pillowMounds[k + 1], rx = pillowMounds[k + 2], ry = pillowMounds[k + 3], H = pillowMounds[k + 4];
                        double dx = (cross - cx + .11 * t) / rx, dy = (t - cy + .16 * n) / ry;
                        mound = BlendMax(mound, 1.13 * H * MathsB.Exp(-1.18 * dx * dx - dy * dy * (dy > 0 ? 3.6 : 1.25)), .056);
                    }
                    double cap = 0;
                    for (var k = 0; k < pillowCaps.Length; k += 5)
                    {
                        double cx = pillowCaps[k], cy = pillowCaps[k + 1], rx = pillowCaps[k + 2], ry = pillowCaps[k + 3], H = pillowCaps[k + 4];
                        var l = (t - cy + .014 * jag) / ry;
                        cap = BlendMax(cap, H * G((q - cx + .024 * jag) / rx) * G(l * (l > 0 ? 1.67 : .9)), .002);
                    }
                    h = snow - .12 + .52 * mound + .15 * cap;
                    break;
                }
                case 5:
                {
                    var l = t + .27 * rock + .24 * MathsB.Sin(1.9 * q) + .09 * jag + .16;
                    var cap = G((q + .26 * l) / 2.03);
                    h = snow + cap * (.11 * G(l / 1.23) - .22 * Ease((l + .04) / .08) * G(l / .87) + .04 * jag * G(l / .15)) + .08 * G((l - .78) / .57);
                    break;
                }
                case 6:
                {
                    double fork = Ease((t + 2.68) / 3.68), axis = q + .16 * t - .14 * n;
                    var left = axis + 1.88 * fork + .12 * MathsB.Sin(1.4 * t);
                    var right = axis - 1.63 * fork - .15 * MathsB.Sin(.86 * t);
                    var a = 1.19 * G(left / (.68 + .24 * fork));
                    var b = 1.02 * G(right / (.94 + .08 * fork)) * G((t - .53) / 2.12);
                    h = crest - .56 - .058 * q * q + BlendMax(a, b, .51) + .42 * G((t - .1) / 1.08) + .12 * G((t + 1) / .85) * G(q / .8) + fine + .1 * rock + .13 * spur * Ease(Math.Abs(q));
                    break;
                }
                case 7:
                {
                    var l = (cross - .96 * MathsB.Sin(t * .88)) / (.78 + .38 * Ease(Math.Abs(t) / 2));
                    h = snow + .11 - .91 * G(l) * G(t / 2.74) + .14 * rock * Ease(Math.Abs(l));
                    break;
                }
                case 8:
                {
                    var axis = q + .23 * t - .13 * MathsB.Sin(.92 * t);
                    var span = 1.99 + .4 * Ease((t + 1.9) / 2.5);
                    var l = axis / span;
                    var radius = MathsB.Hypot(l, MathsB.Min(0, t - .27 + .16 * axis) / 2.16);
                    var arch = G((radius - 1 + .044 * warp) / .45);
                    var walls = Ease((3.25 - t - .32 * axis) / 3.3);
                    var floor = -.51 * Ease((t + 2.65) / 2.54) + .29 * l * l;
                    h = crest + floor + .074 * n + .014 * jag + walls * arch * (.29 + .71 * Ease(Math.Abs(axis) / 2) - .043 * axis + .12 * rock + .14 * spur);
                    break;
                }
                case 11:
                {
                    var l = t + .34 * MathsB.Sin(q * 1.82) + .11 * warp + .28 * q;
                    h = snow + .14 * G(l / (l < 0 ? .93 : .18)) * G((v - .35) / 1.54) + .035 * G(l / (l < 0 ? .21 : .039)) * G(v / .58);
                    break;
                }
                case 12:
                {
                    var m = Ease((Local(site, q * .48, d * .31) + .31) / .9) * Ease(Math.Abs(q - .57 * MathsB.Sin(.94 * t)) / 1.23);
                    h = snow + m * (.27 + .018 * spur) - .12 + .14 * G((q - 1.78) / .86) * G(t / 1.24);
                    break;
                }
                case 14:
                {
                    h = snow;
                    for (var k = 0; k < rockSteps.Length; k += 5)
                    {
                        double cx = rockSteps[k], cy = rockSteps[k + 1], w = rockSteps[k + 2], drop = rockSteps[k + 3], angle = rockSteps[k + 4];
                        var l = t - cy + angle * (q - cx) + .21 * n + .058 * jag;
                        h += G((cross - cx) / (.68 * w)) * G(l / .51) * drop * .24 * (.58 - Ease((l + .039) / .078) + .12 * jag * G(l / .18));
                    }
                    break;
                }
            }
            return site.Base + size * (h - site.Fall * t);
        }

        // A seeded tree of rays in world space, independent of view direction (built once, managed or not).
        void BuildBranch(double x, double z, double angle, int depth, int key)
        {
            double dx = MathsB.Cos(angle), dz = MathsB.Sin(angle);
            var k = branches++;
            branchX[k] = x; branchZ[k] = z; branchDx[k] = dx; branchDz[k] = dz; branchPenalty[k] = .12 * depth;
            if (depth == 3) return;
            var length = (depth != 0 ? 3.2 : 1.9) + 3 * (.5 + .5 * Fbm(key, 83));
            var turn = (Fbm(key, 43) > 0 ? 1 : -1) * (.52 + .27 * Fbm(key, 66));
            BuildBranch(x + dx * length, z + dz * length, angle + turn, depth + 1, key + 377);
            if (depth < 2) BuildBranch(x + dx * (length + 1.3), z + dz * (length + 1.3), angle - turn * .77, depth + 1, key + 183);
        }

        /// <summary>The surface before landforms (null locals) or with them.</summary>
        double FlankAt(double x, double z, LocalB* locals, int count, bool noLocals)
        {
            var r = MathsB.Hypot(x, z);
            if (r <= core && landCount == 0) return Original(x, z);
            double warp = Fbm(.24 * x + 4, .24 * z + 7), spur = Fbm(.22 * x - 17, .22 * z + 6);
            var amp = Ease(r / 4);
            var X = x + amp * (1.66 * warp + 3.4 * Fbm(x * .069 + 13, z * .069));
            var Z = z + amp * (1.66 * spur + 3.4 * Fbm(x * .069, z * .069 + 12));
            var gap = double.PositiveInfinity;
            for (var k = 0; k < (landCount == 0 ? branches : 0); k++)
            {
                double u = X - branchX[k], v = Z - branchZ[k], along = u * branchDx[k] + v * branchDz[k];
                var distance = along < 0 ? Math.Sqrt(u * u + v * v) : Math.Abs(u * branchDz[k] - v * branchDx[k]);
                gap = MathsB.Min(gap, distance + branchPenalty[k]);
            }
            var rock = Fbm(x * GScale + 7.3, z * GScale - 2.1);
            var detail = 1.3 * warp + .99 * spur + .47 * rock - .65 * Math.Abs(Fbm(X * .61, Z * .61));
            double flank, rise = 1, w = 1;
            if (landCount == 0)
            {
                flank = .677 * GHeight - .73 * r - 1.05 * gap / (1 + .09 * gap) + GRough * detail;
                w = Ease((r - core) / width);
            }
            else
            {
                flank = LandAt(X - amp * 1.1 * warp, Z - amp * 1.1 * spur);
                rise = Massif.Rise(flank);
                flank += (.03 + .67 * rise) * GRough * detail;
            }
            if (w < 1) return Original(x, z) * (1 - w) + flank * w;
            if (noLocals) return flank;
            double delta = 0, total = 0;
            for (var i = 0; i < count; i++)
            {
                var local = locals + i;
                if (local->W == 0) continue;
                var change = Landform(local->Site, local->T, local->Q, rock, warp, spur) - flank;
                var limit = .78 + 1.65 * local->W;
                delta += rise * local->W * limit * MathsB.Tanh(change / limit);
                total += local->W;
            }
            return flank + delta / MathsB.Max(1, total);
        }

        /// <summary>H.grade(x, z).</summary>
        public double Grade(double x, double z, ref WinterCache cache)
        {
            var locals = stackalloc LocalB[MostLocals];
            var n = Nearby(x, z, locals, ref cache);
            return FlankAt(x, z, locals, n, false);
        }

        double Grade(double x, double z, LocalB* locals, int n) => FlankAt(x, z, locals, n, false);
    }

    /// <summary>The land's tables for <see cref="WinterB"/>, outside it: Burst reads that type's own statics when it compiles, and cannot read these.</summary>
    static class LandTables
    {
        // One copy outside the garbage collector for each seed met, kept: every thread reads it.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<double, (IntPtr table, IntPtr index, int count, int shown)> lands = new();

        public static (IntPtr table, IntPtr index, int count, int shown) Of(double seed) => lands.GetOrAdd(seed, key =>
        {
            var massif = new Massif(key);
            var table = System.Runtime.InteropServices.Marshal.AllocHGlobal(massif.Table.Length * sizeof(double));
            var index = System.Runtime.InteropServices.Marshal.AllocHGlobal(massif.Index.Length * sizeof(int));
            System.Runtime.InteropServices.Marshal.Copy(massif.Table, 0, table, massif.Table.Length);
            System.Runtime.InteropServices.Marshal.Copy(massif.Index, 0, index, massif.Index.Length);
            return (table, index, massif.Count, massif.Index.Length);
        });
    }
}
