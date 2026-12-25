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

    /// <summary>One block of a crag: a chiselled block standing out of the slope. Mountain units.</summary>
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

        /// <summary>A crag of a given kind, <paramref name="size"/> times as big: what the lower mountain's places are set with (<see cref="Country"/>).</summary>
        public static Crag Make(CragKind kind, double x, double z, double dx, double dz, double grade, double size, Func<double> rand)
        {
            var crag = Shape(null, x, z, dx, dz, grade, rand, kind);
            foreach (var p in crag.Pieces)
            {
                p.X = x + (p.X - x) * size;
                p.Z = z + (p.Z - z) * size;
                p.A *= size; p.B *= size; p.Height *= size; p.Sink *= size; p.Lean *= size;
            }
            crag.Radius *= size;
            return crag;
        }

        static Crag Shape(Func<double, double, double> surface, double x, double z, double dx, double dz, double grade, Func<double> rand, CragKind? only = null)
        {
            var kind = only ?? KindAt(grade, rand());
            var crag = new Crag { Kind = kind, X = x, Z = z, Dx = dx, Dz = dz, Grade = grade, Type = TypeAt(kind, x, z, rand()) };
            // Across the fall line (the contour) and down it.
            double cx = dz, cz = -dx;
            CragPiece Piece(double px, double pz, double ux, double uz, double a, double b, double height, double taper, double lean, int sides, bool peaked, double sink) =>
                new() { X = px, Z = pz, Ux = ux, Uz = uz, A = a, B = b, Height = height, Taper = taper, Lean = lean, Sides = sides, Peaked = peaked, Sink = sink, Seed = rand() };
            switch (kind)
            {
                case CragKind.Tower:
                {
                    // A tor, 5 to 10 m (Thimble Peak, Glove Rock): a broad main block that is the summit, two to four lower
                    // blocks shouldering against it (never much taller than they are wide, or they read as posts), and a low buttress
                    // or two at the foot. Read together they make a lobed, broken skyline rather than one column.
                    // Broad at the foot (8 to 12 m across), so it is a mass coming out of the hill, not a post.
                    var r = .3 + .12 * rand();
                    var h = .38 + .3 * rand();
                    crag.Pieces.Add(Piece(x, z, cx, cz, r, r * (.72 + .22 * rand()), h * (.98 + .2 * rand()), .5 + .4 * rand(), .03 * rand(), 9, false, .05));
                    var spires = 2 + (int)Math.Floor(rand() * 3);
                    var a0 = 2 * Math.PI * rand();
                    for (var k = 0; k < spires; k++)
                    {
                        var a = a0 + 2 * Math.PI * (k + .3 * rand()) / spires;
                        double d = r * (.62 + .38 * rand()), sr = r * (.32 + .22 * rand());
                        crag.Pieces.Add(Piece(x + d * Math.Sin(a), z + d * Math.Cos(a), Math.Cos(a), -Math.Sin(a), sr, sr * (.7 + .25 * rand()),
                            Math.Min(1.7 * sr, h * (k == 0 ? 1 + .2 * rand() : .5 + .5 * rand())), .3 + .25 * rand(), .02 + .03 * rand(), 7, rand() < .4, .05));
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
            /// <summary>Per vertex: metres to the nearest edge of its facet.</summary>
            public readonly List<float> Edge = new();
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

        /// <summary>One flat cut: what is inside has N·p at most D (local metres-free units: u, height, v).</summary>
        readonly struct Cut
        {
            public readonly double U, Y, V, D;
            public Cut(double u, double y, double v, double d) { var l = Math.Sqrt(u * u + y * y + v * v); (U, Y, V, D) = (u / l, y / l, v / l, d / l); }
            public static Cut Through(double u, double y, double v, double pu, double py, double pv) => new(u, y, v, u * pu + y * py + v * pv);
            public double Out((double u, double y, double v) p) => U * p.u + Y * p.y + V * p.v - D;
        }

        /// <summary>
        /// A piece as a mason would rough it out: a block cut from flat planes. Seven to nine slanting sides round its
        /// foot, a top of two or three planes tipped the way the hill falls, and the corners between struck off at odd
        /// angles, so its planes are few, large and all different.
        /// </summary>
        static List<Cut> Cuts(Crag crag, CragPiece p, double ground, double low, double top, Func<double> rand)
        {
            var cuts = new List<Cut> { new(0, -1, 0, -low) };
            var rounded = crag.Kind == CragKind.Boulders;
            var tall = top - ground;
            // Downhill, in the piece's own frame.
            double du = crag.Dx * p.Ux + crag.Dz * p.Uz, dv = crag.Dx * p.Uz - crag.Dz * p.Ux;
            (double u, double v, double reach) Side(double a)
            {
                double u = Math.Cos(a) / p.A, v = Math.Sin(a) / p.B, l = Math.Sqrt(u * u + v * v);
                (u, v) = (u / l, v / l);
                return (u, v, Math.Sqrt(p.A * p.A * u * u + p.B * p.B * v * v));
            }
            var sides = Math.Max(7, p.Sides);
            for (var i = 0; i < sides; i++)
            {
                var (u, v, reach) = Side(2 * Math.PI * (i + .5 * (rand() - .5)) / sides);
                var lean = (rounded ? .30 : .10) + (.10 + .45 * p.Taper) * rand();
                var at = reach * (.80 + .14 * rand());
                cuts.Add(Cut.Through(u, lean, v, u * at, ground, v * at));
            }
            var tops = p.Peaked ? 3 : 2 + (int)Math.Floor(rand() * 2);
            var turn = 2 * Math.PI * rand();
            for (var i = 0; i < tops; i++)
            {
                var a = turn + 2 * Math.PI * (i + .5 * rand()) / tops;
                var tip = p.Peaked ? .7 + .6 * rand() : .12 + .38 * rand();
                cuts.Add(Cut.Through(tip * Math.Cos(a) + .22 * du, 1, tip * Math.Sin(a) + .22 * dv, 0, top, 0));
            }
            var chips = rounded ? 7 : 4 + (int)Math.Floor(rand() * 3);
            for (var i = 0; i < chips; i++)
            {
                var (u, v, reach) = Side(turn + 2 * Math.PI * (i + .7 * rand()) / chips);
                double rise = .55 + 1.1 * rand(), up = ground + tall * (.45 + .4 * rand()), at = reach * (.62 + .22 * rand());
                cuts.Add(Cut.Through(u, rise, v, u * at, up, v * at));
            }
            return cuts;
        }

        /// <summary>The faces of what is inside every cut: each its corners in order round it, and which cut it lies on.</summary>
        static List<(int cut, List<(double u, double y, double v)> ring)> Faces(List<Cut> cuts, double reach, double low, double high)
        {
            var faces = new List<(int, List<(double u, double y, double v)>)>();
            for (var f = 0; f < cuts.Count; f++)
            {
                var c = cuts[f];
                // A big square on the cut, then trimmed by all the others.
                double au = c.V, av = -c.U, al = Math.Sqrt(au * au + av * av);
                if (al < 1e-6) (au, av, al) = (1, 0, 1);
                (double u, double y, double v) a = (au / al, 0, av / al);
                (double u, double y, double v) b = (c.Y * a.v - c.V * a.y, c.V * a.u - c.U * a.v, c.U * a.y - c.Y * a.u);
                var s = 4 * (reach + high - low);
                double mid = (low + high) / 2, off = c.D - c.Y * mid;
                (double u, double y, double v) o = (c.U * off, mid + c.Y * off, c.V * off);
                (double u, double y, double v) At(double i, double j) => (o.u + a.u * i + b.u * j, o.y + a.y * i + b.y * j, o.v + a.v * i + b.v * j);
                var ring = new List<(double u, double y, double v)> { At(-s, -s), At(s, -s), At(s, s), At(-s, s) };
                for (var k = 0; k < cuts.Count && ring.Count > 0; k++)
                {
                    if (k == f) continue;
                    var kept = new List<(double u, double y, double v)>(ring.Count + 1);
                    for (var i = 0; i < ring.Count; i++)
                    {
                        var p = ring[i];
                        var q = ring[(i + 1) % ring.Count];
                        double dp = cuts[k].Out(p), dq = cuts[k].Out(q);
                        if (dp <= 0) kept.Add(p);
                        if (dp < 0 != dq < 0 && Math.Abs(dp - dq) > 1e-12)
                        {
                            var t = dp / (dp - dq);
                            kept.Add((p.u + t * (q.u - p.u), p.y + t * (q.y - p.y), p.v + t * (q.v - p.v)));
                        }
                    }
                    ring = kept;
                }
                if (ring.Count >= 3) faces.Add((f, ring));
            }
            return faces;
        }

        static void BuildPiece(Crag crag, CragPiece p, Func<double, double, double> surface, Mesh mesh, List<Column> columns)
        {
            var s = (uint)(p.Seed * 4294967295.0);
            double Rand() => (s = 1664525u * s + 1013904223u) / 4294967296.0;
            (double x, double z) Plan(double u, double v) => (p.X + u * p.Ux + v * p.Uz, p.Z + u * p.Uz - v * p.Ux);
            double ground = surface(p.X, p.Z), high = ground, low = ground;
            for (var i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6;
                var (x, z) = Plan(p.A * Math.Cos(a), p.B * Math.Sin(a));
                var y = surface(x, z);
                high = Math.Max(high, y);
                low = Math.Min(low, y);
            }
            // It sits in the slope rather than standing up from its uphill edge, so a steep pitch does not make a post of it.
            var top = ground + .3 * (high - ground) + p.Height;
            low -= p.Sink + .02;
            var cuts = Cuts(crag, p, ground, low, top, Rand);
            var type = (float)(int)crag.Type;
            var pieceSeed = (float)p.Seed;
            var peak = double.MinValue;
            foreach (var (cut, ring) in Faces(cuts, Math.Max(p.A, p.B), low, top))
            {
                var facet = (float)Rand();
                foreach (var q in ring) peak = Math.Max(peak, q.y);
                if (cut == 0) continue; // the underside is in the snow
                var c = cuts[cut];
                double nx = c.U * p.Ux + c.V * p.Uz, nz = c.U * p.Uz - c.V * p.Ux;
                (double u, double y, double v) mid = (0, 0, 0);
                foreach (var q in ring) mid = (mid.u + q.u / ring.Count, mid.y + q.y / ring.Count, mid.v + q.v / ring.Count);
                // How far the middle is from the nearest edge: what the paint measures an arris by.
                var inner = double.MaxValue;
                for (var i = 0; i < ring.Count; i++)
                {
                    var a = ring[i];
                    var b = ring[(i + 1) % ring.Count];
                    double eu = b.u - a.u, ey = b.y - a.y, ev = b.v - a.v, el = Math.Sqrt(eu * eu + ey * ey + ev * ev);
                    if (el < 1e-9) continue;
                    double mu = mid.u - a.u, my = mid.y - a.y, mv = mid.v - a.v;
                    double cu = ey * mv - ev * my, cy = ev * mu - eu * mv, cv = eu * my - ey * mu;
                    inner = Math.Min(inner, Math.Sqrt(cu * cu + cy * cy + cv * cv) / el);
                }
                void Corner((double u, double y, double v) q, double edge)
                {
                    var (x, z) = Plan(q.u, q.v);
                    mesh.Pos.Add((float)x); mesh.Pos.Add((float)q.y); mesh.Pos.Add((float)z);
                    mesh.Nrm.Add((float)nx); mesh.Nrm.Add((float)c.Y); mesh.Nrm.Add((float)nz);
                    mesh.Attr.Add(type); mesh.Attr.Add(pieceSeed); mesh.Attr.Add((float)(q.y - surface(x, z))); mesh.Attr.Add(facet);
                    mesh.Edge.Add((float)(edge / M));
                }
                for (var i = 0; i < ring.Count; i++)
                {
                    var a = ring[i];
                    var b = ring[(i + 1) % ring.Count];
                    var (ax, az) = Plan(a.u, a.v);
                    var (bx, bz) = Plan(b.u, b.v);
                    var (mx, mz) = Plan(mid.u, mid.v);
                    double ux = bx - ax, uy = b.y - a.y, uz = bz - az, vx = mx - ax, vy = mid.y - a.y, vz = mz - az;
                    var turn = (uy * vz - uz * vy) * nx + (uz * vx - ux * vz) * c.Y + (ux * vy - uy * vx) * nz;
                    if (Math.Abs(turn) < 1e-9) continue;
                    if (turn > 0) { Corner(a, 0); Corner(b, 0); }
                    else { Corner(b, 0); Corner(a, 0); }
                    Corner(mid, inner);
                }
            }
            if (columns == null) return;
            // Its outline where it leaves the snow.
            var foot = new (double x, double z)[16];
            for (var i = 0; i < foot.Length; i++)
            {
                double a = 2 * Math.PI * i / foot.Length, r = 1.15;
                for (; r > .3; r -= .05)
                {
                    double u = r * p.A * Math.Cos(a), v = r * p.B * Math.Sin(a), roof = double.MaxValue;
                    foreach (var c in cuts) if (c.Y > 1e-6) roof = Math.Min(roof, (c.D - c.U * u - c.V * v) / c.Y);
                    var (x, z) = Plan(u, v);
                    if (roof > surface(x, z) + .3 * M) break;
                }
                foot[i] = Plan(r * p.A * Math.Cos(a), r * p.B * Math.Sin(a));
            }
            columns.Add(new Column { Ring = foot, Top = peak });
        }
    }
}
