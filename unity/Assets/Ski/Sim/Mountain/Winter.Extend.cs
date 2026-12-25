using System;
using System.Collections.Generic;

namespace Ski.Sim.Mountain
{
    /// <summary>winter.mjs extendSurface: flanks warped by a branching ray tree, and 11 landform types.</summary>
    public sealed partial class Winter
    {
        readonly double core, width;

        struct LandType
        {
            public int Id; public string Name; public double Size, Zoom;
            public LandType(int id, string name, double size, double zoom) { Id = id; Name = name; Size = size; Zoom = zoom; }
        }

        static readonly LandType[] types =
        {
            new(1, "Knife-edge spine", .82, 4.3), new(2, "Powder face", .79, 3.7),
            new(3, "Ice chute", .61, 3.5), new(4, "Snow pillows", .41, 2.15),
            new(5, "Ice cliff", .59, 2.35), new(6, "Split ridge", .94, 6.3),
            new(7, "Tunnel approach", .58, 3.4), new(8, "Open bowl", 1, 8.6),
            new(11, "Wind lip", .47, 1.45), new(12, "Glade terrain", .73, 3.8),
            new(14, "Rock steps", .53, 2.35),
        };

        // Downhill progressions: exposed forks, drainage lines and lee slopes.
        static readonly int[][] routes =
        {
            new[] { 1, 6, 3, 8, 2, 12 }, new[] { 5, 14, 4, 2, 8, 12 }, new[] { 6, 1, 11, 2, 4, 12 },
            new[] { 3, 7, 3, 8, 2, 11 }, new[] { 11, 2, 8, 12, 14, 4 }, new[] { 14, 4, 2, 11, 5, 3 }, new[] { 8, 12, 2, 4, 14, 7 },
        };

        static int Relative(int type) => type switch
        {
            1 => 6, 6 => 1, 2 => 8, 8 => 2, 3 => 7, 7 => 3, 4 => 14, 14 => 4, 11 => 1, 5 => 14, 12 => 2,
            _ => throw new ArgumentException("no relative for " + type),
        };

        static LandType Profile(int id)
        {
            foreach (var t in types) if (t.Id == id) return t;
            throw new ArgumentException("no profile " + id);
        }

        readonly Dictionary<long, Site> sites = new();
        double[] axes;
        const double sector = Math.PI * 2 / 7;

        struct Branch { public double X, Z, Dx, Dz, Penalty; }
        readonly List<Branch> branches = new();

        /// <summary>The landmark site of each landform type, in the order of <c>types</c> (surface.sites).</summary>
        public Site[] Sites { get; private set; }
        public double Core => core;

        void ExtendSurfaceInit()
        {
            axes = new double[routes.Length];
            for (var i = 0; i < routes.Length; i++) axes[i] = i * sector + .16 * Fbm(i, 17);
            for (var i = 0; i < 7; i++) BuildBranch(0, 0, axes[i], 0, i);
            var landmarks = new Dictionary<int, Site>();
            for (var b = 0; b < 2; b++)
                for (var i = 0; i < routes.Length; i++)
                {
                    var site = SiteAt(b, i * (b + 1));
                    if (!landmarks.ContainsKey(site.Id)) landmarks[site.Id] = site;
                }
            Sites = new Site[types.Length];
            for (var i = 0; i < types.Length; i++) Sites[i] = landmarks.TryGetValue(types[i].Id, out var s) ? s : null;
        }

        public Site SiteAt(int band, int lane)
        {
            int count = band + 1, total = routes.Length * count;
            lane = (lane + total) % total;
            var key = ((long)band << 32) | (uint)lane;
            if (sites.TryGetValue(key, out var cached)) return cached;
            int root = lane / count, fork = lane % count;
            uint useed;
            unchecked
            {
                var s = (lane + 1) * (int)0x9e3779b1u ^ (band + 1) * 0x45d9f3b ^ gSeed;
                s = (s ^ (int)((uint)s >> 16)) * 0x45d9f3b;
                useed = (uint)(s ^ (int)((uint)s >> 16));
            }
            int[] path = routes[root];
            var next = (root + 1) % routes.Length;
            // New tributaries between main branches favor gullies and soft runouts.
            var route = fork == 0 ? path : routes[new[] { 3, 4, 6 }[(root + fork) % 3]];
            var phase = band % route.Length;
            var type = route[phase];
            var variant = band >= route.Length && (useed & 0x80000000u) != 0;
            var profile = Profile(variant ? Relative(type) : type);
            var d = 8 + 7 * band + ((useed & 255) / 255.0 - .5) * .7;
            var angle = axes[root] + (axes[next] + (next != 0 ? 0 : Math.PI * 2) - axes[root]) * fork / count;
            double sn = JsMath.Cos(angle), c = JsMath.Sin(angle), u = (((useed >> 8) & 255) / 255.0 - .5) * .84;
            var tilt = (((useed >> 16) & 255) / 255.0 - .5) * .36;
            double x = d * sn + u * c, z = d * c - u * sn;
            var site = new Site
            {
                Id = profile.Id, Name = profile.Name, Size = profile.Size, Zoom = profile.Zoom, Seed = useed,
                D = d, U = u, Tilt = tilt, X = x, Z = z, S = sn, C = c,
            };
            site.Base = FlankAt(x, z, null);
            if (Land != null)
            {
                // It faces down the slope it is on, wherever that is; its own frame is still measured from the summit.
                const double e = 1.5;
                double gx = (FlankAt(x - e, z, null) - FlankAt(x + e, z, null)) / (2 * e), gz = (FlankAt(x, z - e, null) - FlankAt(x, z + e, null)) / (2 * e);
                var fall = Math.Sqrt(gx * gx + gz * gz);
                if (fall > .05)
                {
                    site.S = gx / fall; site.C = gz / fall;
                    site.D = x * site.S + z * site.C; site.U = x * site.C - z * site.S;
                }
                site.Fall = fall < 1.05 ? fall : 1.05;
            }
            if (sites.Count >= 512) sites.Clear();
            sites[key] = site;
            return site;
        }

        /// <summary>winter.mjs nearby(x, z): the sites whose landforms reach (x, z), with their weights.</summary>
        public List<Local> Nearby(double x, double z)
        {
            var list = new List<Local>(6);
            NearbyInto(x, z, list);
            return list;
        }

        // Scratch lists for nearby() inside the surface functions, one per nesting level (layers → raw layers →
        // powder knots → raw layers ...), so a sample makes no garbage. A Winter is used by one thread at a time.
        readonly List<Local>[] localPool = new List<Local>[16];
        int localDepth;

        List<Local> RentNearby(double x, double z)
        {
            var list = localPool[localDepth] ??= new List<Local>(8);
            localDepth++;
            NearbyInto(x, z, list);
            return list;
        }

        void ReturnNearby() => localDepth--;

        public void NearbyInto(double x, double z, List<Local> list)
        {
            list.Clear();
            var r = JsMath.Hypot(x, z);
            if (r < 2.5) return;
            var a = JsMath.Atan2(z, x);
            if (a < axes[0]) a += Math.PI * 2;
            var root = 0;
            while (root < axes.Length - 1 && a >= axes[root + 1]) root++;
            var span = (root + 1 < axes.Length ? axes[root + 1] : axes[0] + Math.PI * 2) - axes[root];
            var f = root + (a - axes[root]) / span;
            for (var b = (int)JsMath.Max(0, Math.Ceiling((r - 13.5) / 7)); b <= Math.Floor((r - 2.5) / 7); b++)
            {
                var center = (int)JsMath.Round(f * (b + 1));
                for (var i = center - 1; i <= center + 1; i++)
                {
                    var site = SiteAt(b, i);
                    double dx = x - site.X, dz = z - site.Z;
                    var radius = JsMath.Hypot(dx, dz);
                    if (radius >= 5) continue;
                    var t = (dx * site.S + dz * site.C) / site.Size;
                    var q = (dx * site.C - dz * site.S) / site.Size - site.Tilt * t;
                    var reach = JsMath.Min(4.5, 5.25 * site.Size);
                    var across = JsMath.Min(3.8, 4.9 * site.Size);
                    var edge = JsMath.Hypot(t * site.Size / reach, q * site.Size / across);
                    var w = Ease((1 - edge) / .71) * Ease((5 - radius) / 1.4);
                    list.Add(new Local { Site = site, T = t, Q = q, W = w, Climate = Ease((5 - radius) / 3.8) });
                }
            }
        }

        double Local(Site site, double a, double b) => Fbm(a + (site.Seed & 65535), b + (site.Seed >> 16));

        static double BlendMax(double a, double b, double k) =>
            JsMath.Max(a, b) + k * .25 * JsMath.Pow(JsMath.Max(0, 1 - Math.Abs(a - b) / k), 2);

        static readonly double[][] pillowMounds =
        {
            new[] { -2, -2.3, 1.2, .88, .45 }, new[] { .32, -1.8, 1.86, .94, .71 }, new[] { 2.33, -.55, 1.1, .95, .62 },
            new[] { -1.57, -.22, 1.36, 1.08, .84 }, new[] { -.25, .62, .81, .96, .37 }, new[] { 1.2, 1.94, 1.62, 1.03, .88 },
            new[] { -2, 2.28, 1.04, 1.44, .61 }, new[] { .11, 3.6, 1.02, .84, .44 },
        };

        static readonly double[][] pillowCaps =
        {
            new[] { -.08, -.16, .098, .094, .026 }, new[] { .19, -.24, .114, .078, .042 }, new[] { .06, .024, .088, .064, .035 },
            new[] { -.21, .106, .108, .093, .032 }, new[] { .22, .198, .099, .071, .041 }, new[] { -.065, .25, .086, .082, .022 },
        };

        static readonly double[][] rockSteps =
        {
            new[] { -.69, -1.12, 1.43, .61, .18 }, new[] { .73, -.12, 1.74, .72, .36 }, new[] { -.34, 1.04, 1.36, .77, -.08 },
        };

        double Landform(Site site, double t, double q, double rock, double warp, double spur)
        {
            double size = site.Size, d = site.D + t * size;
            double n = Local(site, q * .6, t * .7), jag = Local(site, q * 2.4, t * 2.2);
            const double crest = 0;
            double v = q - .28 * n, fine = .12 * n + .055 * jag;
            var cross = q + .26 * warp + .14 * n;
            var snow = -.084 * q * q + .105 * JsMath.Sin(1.75 * q + .42 * t) + .06 * n + .02 * jag;
            double h = 0;
            switch (site.Id)
            {
                case 1:
                {
                    var l = q - .39 * JsMath.Sin(t * 1.1) - .23 * warp - .14 * n;
                    h = crest + .22 - (l < 0 ? -.94 * l : .38 * l + .12 * l * l) + .12 * rock + Ease(-l) * (.23 * spur + .18 * jag) + .13 * G(l / .39);
                    break;
                }
                case 2:
                    h = snow + .12 * Local(site, q * .36 + .08 * t, d * .15) + .055 * JsMath.Sin(q * 2.15 + .55 * t + .6 * warp);
                    break;
                case 3:
                {
                    double w = 1.16 + .32 * Local(site, d * .5, 3) + .35 * Ease(t / 2), l = q - .42 * JsMath.Sin(t * .91) + .11 * warp;
                    var wall = Ease((Math.Abs(l) - .36 * w) / (1.22 * w));
                    h = snow - .56 + wall * (1.21 + .25 * rock + .12 * spur + .19 * JsMath.Sign(l)) * G((t - .23 * l) / 3.27) + .05 * jag * wall;
                    break;
                }
                case 4:
                {
                    double mound = 0;
                    foreach (var m in pillowMounds)
                    {
                        double cx = m[0], cy = m[1], rx = m[2], ry = m[3], H = m[4];
                        double dx = (cross - cx + .11 * t) / rx, dy = (t - cy + .16 * n) / ry;
                        mound = BlendMax(mound, 1.13 * H * JsMath.Exp(-1.18 * dx * dx - dy * dy * (dy > 0 ? 3.6 : 1.25)), .056);
                    }
                    double cap = 0;
                    foreach (var m in pillowCaps)
                    {
                        double cx = m[0], cy = m[1], rx = m[2], ry = m[3], H = m[4];
                        var l = (t - cy + .014 * jag) / ry;
                        cap = BlendMax(cap, H * G((q - cx + .024 * jag) / rx) * G(l * (l > 0 ? 1.67 : .9)), .002);
                    }
                    h = snow - .12 + .52 * mound + .15 * cap;
                    break;
                }
                case 5:
                {
                    var l = t + .27 * rock + .24 * JsMath.Sin(1.9 * q) + .09 * jag + .16;
                    var cap = G((q + .26 * l) / 2.03);
                    h = snow + cap * (.11 * G(l / 1.23) - .22 * Ease((l + .04) / .08) * G(l / .87) + .04 * jag * G(l / .15)) + .08 * G((l - .78) / .57);
                    break;
                }
                case 6:
                {
                    // A common crown fans out into unequal buttresses, leaving a low traverse.
                    double fork = Ease((t + 2.68) / 3.68), axis = q + .16 * t - .14 * n;
                    var left = axis + 1.88 * fork + .12 * JsMath.Sin(1.4 * t);
                    var right = axis - 1.63 * fork - .15 * JsMath.Sin(.86 * t);
                    var a = 1.19 * G(left / (.68 + .24 * fork));
                    var b = 1.02 * G(right / (.94 + .08 * fork)) * G((t - .53) / 2.12);
                    h = crest - .56 - .058 * q * q + BlendMax(a, b, .51) + .42 * G((t - .1) / 1.08) + .12 * G((t + 1) / .85) * G(q / .8) + fine + .1 * rock + .13 * spur * Ease(Math.Abs(q));
                    break;
                }
                case 7:
                {
                    var l = (cross - .96 * JsMath.Sin(t * .88)) / (.78 + .38 * Ease(Math.Abs(t) / 2));
                    h = snow + .11 - .91 * G(l) * G(t / 2.74) + .14 * rock * Ease(Math.Abs(l));
                    break;
                }
                case 8:
                {
                    // Unequal cirque walls fade into an open, downhill-running outlet.
                    var axis = q + .23 * t - .13 * JsMath.Sin(.92 * t);
                    var span = 1.99 + .4 * Ease((t + 1.9) / 2.5);
                    var l = axis / span;
                    var radius = JsMath.Hypot(l, JsMath.Min(0, t - .27 + .16 * axis) / 2.16);
                    var arch = G((radius - 1 + .044 * warp) / .45);
                    var walls = Ease((3.25 - t - .32 * axis) / 3.3);
                    var floor = -.51 * Ease((t + 2.65) / 2.54) + .29 * l * l;
                    h = crest + floor + .074 * n + .014 * jag + walls * arch * (.29 + .71 * Ease(Math.Abs(axis) / 2) - .043 * axis + .12 * rock + .14 * spur);
                    break;
                }
                case 11:
                {
                    var l = t + .34 * JsMath.Sin(q * 1.82) + .11 * warp + .28 * q;
                    h = snow + .14 * G(l / (l < 0 ? .93 : .18)) * G((v - .35) / 1.54) + .035 * G(l / (l < 0 ? .21 : .039)) * G(v / .58);
                    break;
                }
                case 12:
                {
                    var m = Ease((Local(site, q * .48, d * .31) + .31) / .9) * Ease(Math.Abs(q - .57 * JsMath.Sin(.94 * t)) / 1.23);
                    h = snow + m * (.27 + .018 * spur) - .12 + .14 * G((q - 1.78) / .86) * G(t / 1.24);
                    break;
                }
                case 14:
                {
                    h = snow;
                    foreach (var s in rockSteps)
                    {
                        double cx = s[0], cy = s[1], w = s[2], drop = s[3], angle = s[4];
                        var l = t - cy + angle * (q - cx) + .21 * n + .058 * jag;
                        h += G((cross - cx) / (.68 * w)) * G(l / .51) * drop * .24 * (.58 - Ease((l + .039) / .078) + .12 * jag * G(l / .18));
                    }
                    break;
                }
            }
            return site.Base + size * (h - site.Fall * t);
        }

        // A seeded tree of rays in world space, independent of view direction.
        void BuildBranch(double x, double z, double angle, int depth, int key)
        {
            double dx = JsMath.Cos(angle), dz = JsMath.Sin(angle);
            branches.Add(new Branch { X = x, Z = z, Dx = dx, Dz = dz, Penalty = .12 * depth });
            if (depth == 3) return;
            var length = (depth != 0 ? 3.2 : 1.9) + 3 * (.5 + .5 * Fbm(key, 83));
            var turn = (Fbm(key, 43) > 0 ? 1 : -1) * (.52 + .27 * Fbm(key, 66));
            BuildBranch(x + dx * length, z + dz * length, angle + turn, depth + 1, key + 377);
            if (depth < 2) BuildBranch(x + dx * (length + 1.3), z + dz * (length + 1.3), angle - turn * .77, depth + 1, key + 183);
        }

        double FlankAt(double x, double z, List<Local> locals)
        {
            var r = JsMath.Hypot(x, z);
            if (r <= core && Land == null) return Original(x, z);
            double warp = Fbm(.24 * x + 4, .24 * z + 7), spur = Fbm(.22 * x - 17, .22 * z + 6);
            var amp = Ease(r / 4);
            var X = x + amp * (1.66 * warp + 3.4 * Fbm(x * .069 + 13, z * .069));
            var Z = z + amp * (1.66 * spur + 3.4 * Fbm(x * .069, z * .069 + 12));
            var gap = double.PositiveInfinity;
            for (var k = 0; k < (Land == null ? branches.Count : 0); k++)
            {
                var b = branches[k];
                double u = X - b.X, v = Z - b.Z, along = u * b.Dx + v * b.Dz;
                var distance = along < 0 ? Math.Sqrt(u * u + v * v) : Math.Abs(u * b.Dz - v * b.Dx);
                gap = JsMath.Min(gap, distance + b.Penalty);
            }
            var rock = Fbm(x * GScale + 7.3, z * GScale - 2.1);
            var detail = 1.3 * warp + .99 * spur + .47 * rock - .65 * Math.Abs(Fbm(X * .61, Z * .61));
            double flank, rise = 1, w = 1;
            if (Land == null)
            {
                flank = .677 * GHeight - .73 * r - 1.05 * gap / (1 + .09 * gap) + GRough * detail;
                w = Ease((r - core) / width);
            }
            else
            {
                flank = Land.At(X - amp * 1.1 * warp, Z - amp * 1.1 * spur);
                rise = Massif.Rise(flank);
                flank += (.03 + .67 * rise) * GRough * detail;
            }
            if (w < 1) return Original(x, z) * (1 - w) + flank * w;
            if (locals == null) return flank;
            double delta = 0, total = 0;
            foreach (var local in locals)
            {
                if (local.W == 0) continue;
                var change = Landform(local.Site, local.T, local.Q, rock, warp, spur) - flank;
                // Limit the grade introduced where a shoulder meets an existing gully.
                var limit = .78 + 1.65 * local.W;
                delta += rise * local.W * limit * JsMath.Tanh(change / limit);
                total += local.W;
            }
            return flank + delta / JsMath.Max(1, total);
        }

        /// <summary>extendSurface's surface(x, z, locals): the graded ground before snow (H.grade).</summary>
        public double Grade(double x, double z, List<Local> locals = null)
        {
            if (locals != null) return FlankAt(x, z, locals);
            try { return FlankAt(x, z, RentNearby(x, z)); }
            finally { ReturnNearby(); }
        }

        public static double Datum(double x, double z)
        {
            var drop = .73 * JsMath.Hypot(x, z);
            return -drop * drop / (drop + .6 * GHeight + .001);
        }
    }
}
