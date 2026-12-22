using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>What a crag is shaped like: a tower, a cliff band along the contour, a dike's fin down the fall line, or a boulder field.</summary>
    public enum CragKind { Tower, Band, Fin, Boulders }

    /// <summary>
    /// The rock a crag is made of, each with its own procedural paint (Rock.shader). Kirkwood is volcanic: lahar
    /// breccia (clasts in a matrix), andesite faces and dikes, rusty altered bands; granite boulders for contrast.
    /// </summary>
    public enum RockType { Breccia, Andesite, Rusty, Granite }

    /// <summary>One block of a crag: a faceted prism standing out of the slope. Mountain units.</summary>
    public sealed class CragPiece
    {
        /// <summary>Centre on the ground, and its long axis (unit) in plan.</summary>
        public double X, Z, Ux, Uz;
        /// <summary>Half-extents along the long axis and across it.</summary>
        public double A, B;
        /// <summary>How far the top stands over the highest ground round its foot.</summary>
        public double Height;
        /// <summary>How much it narrows to its top (0 straight, 1 to a third), and how far its top leans downhill (units).</summary>
        public double Taper, Lean;
        /// <summary>How far the foot is sunk into the snow.</summary>
        public double Sink;
        public int Sides;
        /// <summary>A pointed top (towers) rather than a flat, broken one.</summary>
        public bool Peaked;
        public double Seed;
    }

    /// <summary>A rock outcrop: its pieces, what it is made of, and its footprint for keeping things off it.</summary>
    public sealed class Crag
    {
        public CragKind Kind;
        public RockType Type;
        public double X, Z, Dx, Dz, Grade;
        /// <summary>A circle round every piece's foot (units): what other placements keep clear of.</summary>
        public double Radius;
        public readonly List<CragPiece> Pieces = new();
    }

    /// <summary>
    /// Rock outcrops that stand out of the mountain (beyond the web game, the owner's ask: "more substantial rocks that
    /// come out of the mountain"). They go where the ground already shows rock: bare cover or steep, thin snow. They keep
    /// off everything built or groomed (runs, catwalks, lifts and their loading areas, cabins, guards, kickers, the
    /// pipe, ponds, cliff jumps, ice) and off every tree. The skier runs into them as into rock (<see cref="Mountain.SkierGround"/>):
    /// a crash with chips, as bare steep rock throws on the web.
    /// </summary>
    public static class Crags
    {
        /// <summary>Cover (0 to 0.08, coverAtJS) under which the ground shader shows rock.</summary>
        public const double BareCover = .012;
        public const int Most = 40;
        const double M = Units.Metre;

        /// <summary>Is (x, z) on a crag, within pad (units) of a piece's foot?</summary>
        public static bool Covers(List<Crag> crags, double x, double z, double pad = 0)
        {
            if (crags == null) return false;
            foreach (var c in crags)
            {
                if (JsMath.Hypot(x - c.X, z - c.Z) > c.Radius + pad) continue;
                foreach (var p in c.Pieces)
                    if (InPiece(p, x, z, pad)) return true;
            }
            return false;
        }

        /// <summary>Inside a piece's widest outline (the foot, 1.15 of its half-extents) grown by pad.</summary>
        public static bool InPiece(CragPiece p, double x, double z, double pad = 0)
        {
            double rx = x - p.X, rz = z - p.Z;
            double a = rx * p.Ux + rz * p.Uz, b = rx * p.Uz - rz * p.Ux;
            double ea = 1.15 * p.A + pad, eb = 1.15 * p.B + pad;
            return a * a / (ea * ea) + b * b / (eb * eb) < 1;
        }

        /// <summary>The share of points round (x, z) at radius r (and the centre) where rock shows.</summary>
        static double BareShare(Func<double, double, double> cover, double x, double z, double r)
        {
            var bare = cover(x, z) < BareCover ? 1 : 0;
            for (var k = 0; k < 6; k++)
            {
                double a = k * Math.PI / 3;
                if (cover(x + r * Math.Sin(a), z + r * Math.Cos(a)) < BareCover) bare++;
            }
            return bare / 7.0;
        }

        /// <summary>
        /// The crags of a world: seeded, the same every time for a seed. <paramref name="cover"/> is the snow cover the
        /// ground shader draws (coverAtJS); <paramref name="closed"/> says where nothing may stand (pad in units);
        /// <paramref name="trees"/> are kept outside every footprint.
        /// </summary>
        public static List<Crag> Plan(Func<double, double, double> surface, Func<double, double, double> cover, Placements.Blocked closed,
            IReadOnlyList<Tree> trees, double seed, double reach = 26, int most = Most)
        {
            var s = (uint)(JsMath.ToInt32(seed) ^ 0x0c4a9);
            double Rand() => (s = 1664525u * s + 1013904223u) / 4294967296.0;
            // Rock first: every open cell of the core is looked at once, scored by how much rock already shows and how steep.
            var found = new List<(double x, double z, double dx, double dz, double grade, double score)>();
            const double cell = .55;
            var n = (int)Math.Floor(reach / cell);
            for (var j = -n; j < n; j++)
                for (var i = -n; i < n; i++)
                {
                    double x = (i + .2 + .6 * Rand()) * cell, z = (j + .2 + .6 * Rand()) * cell;
                    var jitter = Rand();
                    if (JsMath.Hypot(x, z) < 3) continue; // the summit, where everyone drops in
                    const double e = .3;
                    double gx = surface(x - e, z) - surface(x + e, z), gz = surface(x, z - e) - surface(x, z + e);
                    var d = JsMath.Hypot(gx, gz);
                    if (d == 0) continue;
                    var grade = d / (2 * e);
                    var share = BareShare(cover, x, z, .3);
                    var steepThin = grade > .75 && cover(x, z) < .03;
                    if (share < .5 && !steepThin) continue;
                    found.Add((x, z, gx / d, gz / d, grade, share + .4 * Math.Min(1, grade) + .15 * jitter));
                }
            found.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            var crags = new List<Crag>();
            foreach (var f in found)
            {
                if (crags.Count >= most) break;
                var crag = Shape(surface, f.x, f.z, f.dx, f.dz, f.grade, Rand);
                if (crags.FindAll(c => c.Kind == crag.Kind).Count >= KindShare * most) continue;
                if (!Clear(crag, closed, trees)) continue;
                if (crags.Exists(c => JsMath.Hypot(c.X - crag.X, c.Z - crag.Z) < c.Radius + crag.Radius + .5)) continue;
                crags.Add(crag);
            }
            return crags;
        }

        /// <summary>
        /// Which rock: a slow field over the mountain makes zones (a rusty altered zone, a breccia zone), and each kind
        /// leans to its own: towers are breccia or andesite, dikes andesite or rusty, bands andesite faces or rusty
        /// layers, boulders granite or breccia.
        /// </summary>
        public static RockType TypeAt(CragKind kind, double x, double z, double pick)
        {
            var zone = .5 + .3 * Math.Sin(.23 * x + .9 + Math.Cos(.19 * z)) + .2 * Math.Sin(.31 * z - .4 * x);
            return kind switch
            {
                CragKind.Tower => pick < .6 ? RockType.Breccia : RockType.Andesite,
                CragKind.Band => zone > .62 ? RockType.Rusty : pick < .55 ? RockType.Andesite : RockType.Breccia,
                CragKind.Fin => zone > .5 || pick < .35 ? RockType.Rusty : RockType.Andesite,
                _ => zone < .4 || pick < .55 ? RockType.Granite : RockType.Breccia,
            };
        }

        /// <summary>The kind for a pitch: steep ground grows bands and towers, moderate fins and boulders, gentle boulders.</summary>
        public static CragKind KindAt(double grade, double pick) =>
            grade > 1.05 ? (pick < .55 ? CragKind.Band : CragKind.Tower)
            : grade > .62 ? (pick < .22 ? CragKind.Tower : pick < .5 ? CragKind.Fin : pick < .75 ? CragKind.Boulders : CragKind.Band)
            : pick < .65 ? CragKind.Boulders : CragKind.Fin;

        /// <summary>No one kind takes more than this share of a mountain's crags.</summary>
        public const double KindShare = .4;

        static Crag Shape(Func<double, double, double> surface, double x, double z, double dx, double dz, double grade, Func<double> rand)
        {
            var kind = KindAt(grade, rand());
            var crag = new Crag { Kind = kind, X = x, Z = z, Dx = dx, Dz = dz, Grade = grade, Type = TypeAt(kind, x, z, rand()) };
            // Across the fall line (the contour) and down it.
            double cx = dz, cz = -dx;
            CragPiece Piece(double px, double pz, double ux, double uz, double a, double b, double height, double taper, double lean, int sides, bool peaked, double sink) =>
                new() { X = px, Z = pz, Ux = ux, Uz = uz, A = a, B = b, Height = height, Taper = taper, Lean = lean, Sides = sides, Peaked = peaked, Sink = sink, Seed = rand() };
            switch (kind)
            {
                case CragKind.Tower:
                {
                    // A cluster of spires, 5 to 11 m (The Wall's towers, Thimble Peak, Glove Rock): a broad main block,
                    // two to four narrower pinnacles leaning off its shoulders at their own heights (one the summit), and a low buttress
                    // or two at the foot. Read together they make a lobed, broken skyline rather than one column.
                    // Broad at the foot (8 to 12 m across), so it is a mass coming out of the hill, not a post.
                    var r = .3 + .12 * rand();
                    var h = .38 + .3 * rand();
                    crag.Pieces.Add(Piece(x, z, cx, cz, r, r * (.72 + .22 * rand()), h * (.62 + .2 * rand()), .35 + .25 * rand(), .03 * rand(), 9, false, .05));
                    var spires = 2 + (int)Math.Floor(rand() * 3);
                    var a0 = 2 * Math.PI * rand();
                    for (var k = 0; k < spires; k++)
                    {
                        var a = a0 + 2 * Math.PI * (k + .3 * rand()) / spires;
                        double d = r * (.62 + .38 * rand()), sr = r * (.32 + .22 * rand());
                        crag.Pieces.Add(Piece(x + d * Math.Sin(a), z + d * Math.Cos(a), Math.Cos(a), -Math.Sin(a), sr, sr * (.7 + .25 * rand()),
                            h * (k == 0 ? 1 + .2 * rand() : .5 + .5 * rand()), .3 + .25 * rand(), .02 + .03 * rand(), 7, rand() < .4, .05));
                    }
                    var buttresses = 1 + (int)Math.Floor(rand() * 2);
                    for (var k = 0; k < buttresses; k++)
                    {
                        // Downhill of the tower, where the slope falls away from its foot.
                        var a = Math.Atan2(dx, dz) + (rand() - .5) * 1.6;
                        double d = r * (.9 + .4 * rand()), sr = r * (.45 + .25 * rand());
                        crag.Pieces.Add(Piece(x + d * Math.Sin(a), z + d * Math.Cos(a), Math.Cos(a), -Math.Sin(a), sr, sr * .75, .1 + .12 * rand(), .45, 0, 7, false, .04));
                    }
                    break;
                }
                case CragKind.Band:
                {
                    // A cliff band along the contour (The Wall, the Palisades): blocks side by side and overlapping, their
                    // faces downhill, at uneven heights with a taller buttress or two, and low aprons of rock below.
                    var count = 4 + (int)Math.Floor(rand() * 3);
                    var spacing = .2 + .06 * rand();
                    var tall = (int)Math.Floor(rand() * count);
                    for (var k = 0; k < count; k++)
                    {
                        var t = (k - (count - 1) / 2.0) * spacing + (rand() - .5) * .06;
                        var back = (rand() - .5) * .12;
                        var height = k == tall ? .32 + .14 * rand() : .14 + .2 * rand();
                        crag.Pieces.Add(Piece(x + t * cx + back * dx, z + t * cz + back * dz, cx, cz, .16 + .09 * rand(), .12 + .07 * rand(),
                            height, .2 + .25 * rand(), .03 * rand(), 8, false, .05));
                    }
                    var aprons = 1 + (int)Math.Floor(rand() * 2);
                    for (var k = 0; k < aprons; k++)
                    {
                        var t = (rand() - .5) * spacing * (count - 1);
                        var down = .2 + .08 * rand();
                        crag.Pieces.Add(Piece(x + t * cx + down * dx, z + t * cz + down * dz, cx, cz, .11 + .06 * rand(), .07 + .04 * rand(),
                            .06 + .07 * rand(), .45, 0, 7, false, .04));
                    }
                    break;
                }
                case CragKind.Fin:
                {
                    // A dike: a thin wall stepping down the fall line.
                    var count = 2 + (int)Math.Floor(rand() * 3);
                    for (var k = 0; k < count; k++)
                    {
                        var t = k * (.3 + .06 * rand());
                        var side = (rand() - .5) * .05;
                        crag.Pieces.Add(Piece(x + t * dx + side * cx, z + t * dz + side * cz, dx, dz, .18 + .1 * rand(), .05 + .03 * rand(),
                            .1 + .15 * rand(), .35, 0, 8, rand() < .4, .04));
                    }
                    break;
                }
                default:
                {
                    // A boulder field: rounded blocks of half a metre to a metre and a half.
                    var count = 4 + (int)Math.Floor(rand() * 6);
                    for (var k = 0; k < count; k++)
                    {
                        double a = 2 * Math.PI * rand(), d = .45 * Math.Sqrt(rand()), r = .04 + .075 * rand();
                        var turn = 2 * Math.PI * rand();
                        crag.Pieces.Add(Piece(x + d * Math.Sin(a), z + d * Math.Cos(a), Math.Cos(turn), Math.Sin(turn), r, r * (.7 + .3 * rand()),
                            r * (.9 + .5 * rand()), .9, 0, 7, false, r * .35));
                    }
                    break;
                }
            }
            double radius = 0;
            foreach (var p in crag.Pieces) radius = Math.Max(radius, JsMath.Hypot(p.X - x, p.Z - z) + 1.15 * Math.Max(p.A, p.B));
            crag.Radius = radius;
            return crag;
        }

        static bool Clear(Crag crag, Placements.Blocked closed, IReadOnlyList<Tree> trees)
        {
            foreach (var p in crag.Pieces)
            {
                if (closed(p.X, p.Z, .1 + Math.Max(p.A, p.B))) return false;
                for (var k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4, ca = Math.Cos(a), sa = Math.Sin(a);
                    double u = 1.15 * p.A * ca, v = 1.15 * p.B * sa;
                    double x = p.X + u * p.Ux + v * p.Uz, z = p.Z + u * p.Uz - v * p.Ux;
                    if (closed(x, z, .08)) return false;
                }
            }
            if (trees != null)
                foreach (var t in trees)
                {
                    if (JsMath.Hypot(t.X - crag.X, t.Z - crag.Z) > crag.Radius + .1) continue;
                    foreach (var p in crag.Pieces)
                        if (InPiece(p, t.X, t.Z, .06)) return false;
                }
            return true;
        }

        /// <summary>The faceted mesh of crags: flat-shaded triangles (no index), each vertex with its face normal and paint data.</summary>
        public sealed class Mesh
        {
            /// <summary>Positions and face normals, mountain units, three per vertex.</summary>
            public readonly List<float> Pos = new(), Nrm = new();
            /// <summary>Per vertex: rock type, the piece's seed (0..1), height over the snow (units), the facet's own seed (0..1).</summary>
            public readonly List<float> Attr = new();
            public int Count => Pos.Count / 3;
        }

        /// <summary>A piece's footprint just over the snow and the top of its rock: what the solids grid marks.</summary>
        public struct Column
        {
            public (double x, double z)[] Ring;
            public double Top;
        }


        /// <summary>Builds every piece of the crags into <paramref name="mesh"/> and lists their columns for the solids.</summary>
        public static void Build(List<Crag> crags, Func<double, double, double> surface, Mesh mesh, List<Column> columns = null)
        {
            foreach (var crag in crags)
                foreach (var piece in crag.Pieces)
                    BuildPiece(crag, piece, surface, mesh, columns);
        }

        /// <summary>
        /// A piece's rings, foot to top: the share of the way up and how wide. Beds of rock between them, each a little
        /// bulged or undercut, and here and there a ledge (a ring stepped in at nearly the same height), so snow has
        /// somewhere to lie in uneven amounts and the outline steps. Boulders are rounded instead.
        /// </summary>
        static (List<double> t, List<double> w) Rings(CragPiece p, bool rounded, Func<double> rand)
        {
            var t = new List<double> { 0 };
            var w = new List<double> { 1.12 };
            if (rounded)
            {
                foreach (var s in new[] { .18, .42, .66, .86, 1.0 })
                {
                    t.Add(s);
                    w.Add((.5 + .58 * Math.Cos(s * 1.25)) * (1 + .08 * (rand() - .5)));
                }
                return (t, w);
            }
            var beds = 3 + (int)Math.Floor(rand() * 3);
            var at = 0.0;
            var width = 1.0;
            for (var b = 0; b < beds; b++)
            {
                // Uneven beds: a thick one, then thin ones.
                var step = (1 - at) / (beds - b) * (.65 + .7 * rand());
                if (b == beds - 1) step = 1 - at;
                at = Math.Min(1, at + step);
                var narrow = 1 - .62 * p.Taper * Math.Pow(at, 1.3);
                width = narrow * (.9 + .2 * rand());
                if (b < beds - 1 && rand() < .5)
                {
                    // A ledge: the bed's top, then the next bed set back from it, a hair higher.
                    t.Add(at);
                    w.Add(width);
                    at = Math.Min(1, at + .015 + .02 * rand());
                    width *= .74 + .12 * rand();
                }
                t.Add(at);
                w.Add(width);
            }
            return (t, w);
        }

        static void BuildPiece(Crag crag, CragPiece p, Func<double, double, double> surface, Mesh mesh, List<Column> columns)
        {
            var s = (uint)(p.Seed * 4294967295.0);
            double Rand() => (s = 1664525u * s + 1013904223u) / 4294967296.0;
            var rounded = crag.Kind == CragKind.Boulders;
            var (levels, widths) = Rings(p, rounded, Rand);
            int k = p.Sides, L = levels.Count;
            var ring = new (double x, double y, double z)[L, k];
            var angle = new double[k];
            var reach = new double[k];
            for (var i = 0; i < k; i++)
            {
                angle[i] = 2 * Math.PI * (i + .4 * (Rand() - .5)) / k;
                // Jointed: some corners stand well out and some cut back, the same all the way up (vertical arêtes).
                reach[i] = rounded ? .85 + .25 * Rand() : .7 + .5 * Rand();
            }
            // The foot follows the snow; the top stands over the highest of it, so the downhill face is the tall one.
            double high = surface(p.X, p.Z);
            var foot = new double[k];
            for (var i = 0; i < k; i++)
            {
                double ca = Math.Cos(angle[i]), sa = Math.Sin(angle[i]);
                double u = p.A * reach[i] * ca, v = p.B * reach[i] * sa;
                double x = p.X + u * p.Ux + v * p.Uz, z = p.Z + u * p.Uz - v * p.Ux;
                foot[i] = surface(x, z);
                high = Math.Max(high, foot[i]);
            }
            // A broken top: each corner its own height, so the top tilts and steps.
            var tops = new double[k];
            for (var i = 0; i < k; i++) tops[i] = high + p.Height * (p.Peaked ? .7 + .25 * Rand() : rounded ? .9 + .15 * Rand() : .74 + .36 * Rand());
            // Each bed's tilt: its rings rise a little to one side.
            var tilts = new double[L];
            var tiltA = new double[L];
            for (var j = 0; j < L; j++) { tilts[j] = j == 0 || j == L - 1 ? 0 : .05 * Rand(); tiltA[j] = 2 * Math.PI * Rand(); }
            for (var j = 0; j < L; j++)
            {
                var t = levels[j];
                double lx = p.Lean * t * t * crag.Dx, lz = p.Lean * t * t * crag.Dz;
                for (var i = 0; i < k; i++)
                {
                    var w = widths[j] * reach[i] * (j == 0 ? 1 : .9 + .18 * Rand());
                    var turn = j == 0 ? 0 : .1 * (Rand() - .5);
                    double ca = Math.Cos(angle[i] + turn), sa = Math.Sin(angle[i] + turn);
                    double u = p.A * w * ca, v = p.B * w * sa;
                    double x = p.X + u * p.Ux + v * p.Uz + lx, z = p.Z + u * p.Uz - v * p.Ux + lz;
                    var bottom = Math.Min(foot[i], surface(x, z)) - p.Sink;
                    var tilt = tilts[j] * Math.Cos(angle[i] - tiltA[j]);
                    var y = j == 0 ? bottom : bottom + (tops[i] - bottom) * Math.Min(1, t + tilt);
                    ring[j, i] = (x, y, z);
                }
                // Keep every ring above the one below it, corner by corner, so no facet folds back.
                if (j > 0)
                    for (var i = 0; i < k; i++)
                        if (ring[j, i].y < ring[j - 1, i].y + 1e-4) ring[j, i].y = ring[j - 1, i].y + 1e-4;
            }
            double capY = 0;
            for (var i = 0; i < k; i++) capY += ring[L - 1, i].y / k;
            capY += p.Height * (p.Peaked ? .18 : rounded ? .06 : .02 * Rand());
            var axis = (p.X + p.Lean * crag.Dx, capY, p.Z + p.Lean * crag.Dz);
            var type = (float)(int)crag.Type;
            var pieceSeed = (float)p.Seed;
            void Tri((double x, double y, double z) a, (double x, double y, double z) b, (double x, double y, double z) c, double ax, double ay, double az, float facet)
            {
                double ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                var l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (l < 1e-12) return;
                nx /= l; ny /= l; nz /= l;
                // Outward: away from the piece's axis at the facet's height.
                double mx = (a.x + b.x + c.x) / 3 - ax, my = (a.y + b.y + c.y) / 3 - ay, mz = (a.z + b.z + c.z) / 3 - az;
                if (nx * mx + ny * my + nz * mz < 0) { (b, c) = (c, b); nx = -nx; ny = -ny; nz = -nz; }
                foreach (var q in new[] { a, b, c })
                {
                    mesh.Pos.Add((float)q.x); mesh.Pos.Add((float)q.y); mesh.Pos.Add((float)q.z);
                    mesh.Nrm.Add((float)nx); mesh.Nrm.Add((float)ny); mesh.Nrm.Add((float)nz);
                    mesh.Attr.Add(type); mesh.Attr.Add(pieceSeed); mesh.Attr.Add((float)(q.y - surface(q.x, q.z))); mesh.Attr.Add(facet);
                }
            }
            for (var j = 0; j < L - 1; j++)
            {
                var my = 0.0;
                for (var i = 0; i < k; i++) my += ring[j, i].y + ring[j + 1, i].y;
                my /= 2 * k;
                double ax = p.X + p.Lean * crag.Dx * levels[j], az = p.Z + p.Lean * crag.Dz * levels[j];
                for (var i = 0; i < k; i++)
                {
                    var i2 = (i + 1) % k;
                    // One painted plane a side of a bed: both its triangles take the same tone.
                    var facet = (float)Rand();
                    // Split each side along one diagonal or the other, so the facets do not read as a regular prism.
                    if (((i + j) & 1) == 0)
                    {
                        Tri(ring[j, i], ring[j, i2], ring[j + 1, i2], ax, my, az, facet);
                        Tri(ring[j, i], ring[j + 1, i2], ring[j + 1, i], ax, my, az, facet);
                    }
                    else
                    {
                        Tri(ring[j, i], ring[j, i2], ring[j + 1, i], ax, my, az, facet);
                        Tri(ring[j, i2], ring[j + 1, i2], ring[j + 1, i], ax, my, az, facet);
                    }
                }
            }
            for (var i = 0; i < k; i++)
                Tri(ring[L - 1, i], ring[L - 1, (i + 1) % k], axis, axis.Item1, axis.Item2 - p.Height, axis.Item3, (float)Rand());
            if (columns != null)
            {
                var foot1 = new (double x, double z)[k];
                double top = capY;
                for (var i = 0; i < k; i++)
                {
                    foot1[i] = (ring[1, i].x, ring[1, i].z);
                    top = Math.Max(top, ring[L - 1, i].y);
                }
                columns.Add(new Column { Ring = foot1, Top = top });
            }
        }
    }
}
