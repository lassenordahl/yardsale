using System;
using System.Collections.Generic;
using Ski.Sim.Paint;

namespace Ski.Sim.World
{
    /// <summary>
    /// debris.mjs: what pokes out of the snow between the trees: buried spruce tops (forest trees sunk to their
    /// crowns), dead branches, willow brush and fallen logs. None of it is solid to a skier.
    /// </summary>
    public static class Debris
    {
        /// <summary>debris.mjs's three kinds, then the fine litter (playtest 2, not in the web): twigs, sprigs of brush
        /// and dark specks of needles and bark, drawn only.</summary>
        public enum Kind { Stick, Shrub, Log, Twig, Sprig, Speck }
        /// <summary>Fine: one of the fine litter, which throws no wash.</summary>
        public struct Item { public Kind Kind; public int Variant; public double X, Y, Z, Dx, Dz, Yaw, Scale; public bool Fine; }
        public static readonly int[] Variants = { 5, 4, 3, 3, 3, 3 };
        static readonly string[] Names = { "stick", "shrub", "log", "twig", "sprig", "speck" };
        static readonly uint[] Needles = { 0x2e3328, 0x3a3a2a, 0x2a2622, 0x463a2c };

        static readonly uint[] Bark = { 0x4b3832, 0x5c4334, 0x6b4c36, 0x43363a };
        static readonly uint[] Willow = { 0x8a4a2e, 0xa35a34, 0x70402c, 0x94503a };
        static readonly uint[] SnowLit = { 0xfffaf0, 0xfff6e2, 0xf6f1e4 }, SnowShade = { 0xa9c3e9, 0x96b3dc };

        static double Hash(double x, double z, double k)
        {
            var n = Math.Sin(x * 91.7 + z * 127.3 + k * 17.31) * 43758.5453;
            return n - Math.Floor(n);
        }

        /// <summary>debrisSites: (tips for the forest, items to draw).</summary>
        public static (List<Tree> tips, List<Item> items) Sites(Func<double, double, double> surface, Func<double, double, double> cover,
            Func<double, double, bool> closed, double reach = 24, double cell = .3)
        {
            var tips = new List<Tree>();
            var items = new List<Item>();
            var n = (int)Math.Floor(reach / cell);
            for (var j = -n; j < n; j++)
                for (var i = -n; i < n; i++)
                {
                    double x = (i + .15 + .7 * Hash(i, j, 1)) * cell, z = (j + .15 + .7 * Hash(i, j, 2)) * cell;
                    if (JsMath.Hypot(x, z) < 1.4) continue;
                    var drift = .5 + .25 * Math.Sin(.83 * x + Math.Cos(.61 * z)) + .25 * Math.Sin(1.37 * z - .7 * x + 2.0);
                    if (Hash(i, j, 3) > .05 + .42 * drift * drift) continue;
                    if (cover(x, z) < .03 || closed(x, z)) continue;
                    const double e = .07;
                    var y = surface(x, z);
                    double dx = (surface(x + e, z) - surface(x - e, z)) / (2 * e), dz = (surface(x, z + e) - surface(x, z - e)) / (2 * e);
                    if (JsMath.Hypot(dx, dz) > 1.15) continue;
                    double pick = Hash(i, j, 4), u = Hash(i, j, 5), yaw = 2 * Math.PI * Hash(i, j, 6);
                    if (pick < .4)
                    {
                        var light = Math.Min(1, .4 + .55 * Math.Max(0, (-.9 * dx + .81 + .44 * dz) / JsMath.Hypot(dx, 1, dz)));
                        var site = Trees.Site(x, y, z, .3, yaw, light, dx, dz);
                        if (site.Form == TreeForm.Larch) site.Form = TreeForm.Young;
                        site.H = .24 + .14 * u;
                        site.Sink = .42 + .22 * Hash(i, j, 7);
                        site.Debris = true;
                        tips.Add(site);
                    }
                    else
                    {
                        var kind = pick < .72 ? Kind.Stick : pick < .9 ? Kind.Shrub : Kind.Log;
                        items.Add(new Item { Kind = kind, Variant = (int)Math.Floor(Hash(i, j, 8) * Variants[(int)kind]), X = x, Y = y, Z = z, Dx = dx, Dz = dz, Yaw = yaw, Scale = .75 + .7 * u });
                    }
                }
            return (tips, items);
        }

        static double Smooth(double a, double b, double x) { var t = Math.Min(1, Math.Max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        /// <summary>How treed the ground round each point is (0 open, 1 in the forest), from the trees on a half-unit grid.</summary>
        public sealed class Woods
        {
            const double Cell = .5;
            readonly Dictionary<long, int> count = new();
            static long Key(long i, long j) => (i << 32) ^ (j & 0xffffffffL);

            public Woods(IEnumerable<(double x, double z)> trees)
            {
                foreach (var (x, z) in trees)
                {
                    var k = Key((long)Math.Floor(x / Cell), (long)Math.Floor(z / Cell));
                    count[k] = count.TryGetValue(k, out var c) ? c + 1 : 1;
                }
            }

            public double At(double x, double z)
            {
                long ci = (long)Math.Floor(x / Cell), cj = (long)Math.Floor(z / Cell);
                double n = 0;
                for (var dj = -2; dj <= 2; dj++)
                    for (var di = -2; di <= 2; di++)
                        if (count.TryGetValue(Key(ci + di, cj + dj), out var c)) n += c * (Math.Abs(di) + Math.Abs(dj) <= 2 ? 1 : .5);
                return Smooth(1, 9, n);
            }
        }

        /// <summary>
        /// The fine litter (playtest 2): twigs, sprigs and dark specks, thick under and round the trees and sparse in the
        /// open, kept off deep powder (it is buried there) and off whatever <paramref name="closed"/> says. Seeded by the
        /// lattice, so the same mountain always has the same litter. None of it is ever solid: it is only drawn.
        /// </summary>
        public static List<Item> Fine(Func<double, double, double> surface, Func<double, double, double> cover, Func<double, double, bool> closed,
            Woods woods, Func<double, double, double> powderDepth, double reach = 24, double cell = .11)
        {
            var items = new List<Item>();
            var n = (int)Math.Floor(reach / cell);
            for (var j = -n; j < n; j++)
                for (var i = -n; i < n; i++)
                {
                    double x = (i + .1 + .8 * Hash(i, j, 21)) * cell, z = (j + .1 + .8 * Hash(i, j, 22)) * cell;
                    if (JsMath.Hypot(x, z) < 1.4) continue;
                    var forest = woods.At(x, z);
                    var chance = .018 + .42 * forest;
                    if (powderDepth != null) chance *= 1 - .92 * Smooth(.42, .62, powderDepth(x, z));
                    var roll = Hash(i, j, 23);
                    if (roll > chance) continue;
                    if (cover(x, z) < .03 || closed(x, z)) continue;
                    const double e = .05;
                    var y = surface(x, z);
                    double dx = (surface(x + e, z) - surface(x - e, z)) / (2 * e), dz = (surface(x, z + e) - surface(x, z - e)) / (2 * e);
                    if (JsMath.Hypot(dx, dz) > 1.15) continue;
                    double pick = Hash(i, j, 24), u = Hash(i, j, 25);
                    // Under the trees it is mostly needles and twigs; out in the open, the odd sprig of brush.
                    var kind = pick < .3 + .2 * forest ? Kind.Speck : pick < .62 + .15 * forest ? Kind.Twig : Kind.Sprig;
                    items.Add(new Item
                    {
                        Kind = kind, Variant = (int)Math.Floor(Hash(i, j, 26) * Variants[(int)kind]), X = x, Y = y, Z = z, Dx = dx, Dz = dz,
                        Yaw = 2 * Math.PI * Hash(i, j, 27), Scale = 1.2 + 1.2 * u * u, Fine = true,
                    });
                }
            return items;
        }

        /// <summary>A fine piece by hand, a few triangles each. Sized to be seen from the chase camera,
        /// where a pixel is about .007 units (9 cm) of snow: a twig is two or three pixels thick.</summary>
        static Painted FinePiece(Kind kind, int variant)
        {
            var mesh = new Painted { Name = "debris/" + Names[(int)kind] + "/" + variant };
            var seed = 7000 * (variant + 1) + (int)kind;
            double Rand() => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            uint Choose(uint[] a) => a[(int)Math.Floor(Rand() * a.Length)];
            int Vertex(double x, double y, double z, uint ink)
            {
                var (r, g, b) = ThreeColor.Hex(ink);
                mesh.Pos.Add((float)x); mesh.Pos.Add((float)y); mesh.Pos.Add((float)z);
                mesh.Rgb.Add((float)r); mesh.Rgb.Add((float)g); mesh.Rgb.Add((float)b);
                return mesh.Count - 1;
            }
            void Tri(int a, int b, int c) { mesh.Idx.Add(a); mesh.Idx.Add(b); mesh.Idx.Add(c); }
            // A thin three-sided rod from a to b, tapering, its foot under the snow.
            void Rod(double ax, double ay, double az, double bx, double by, double bz, double w, uint ink)
            {
                double lx = bx - ax, lz = bz - az, l = Math.Max(1e-6, JsMath.Hypot(lx, lz));
                double sx = -lz / l * w, sz = lx / l * w;
                int a0 = Vertex(ax + sx, ay, az + sz, ink), a1 = Vertex(ax - sx, ay, az - sz, ink), a2 = Vertex(ax, ay + w * 1.4, az, ink);
                int b0 = Vertex(bx + sx * .4, by, bz + sz * .4, ink), b1 = Vertex(bx - sx * .4, by, bz - sz * .4, ink), b2 = Vertex(bx, by + w * .6, bz, ink);
                Tri(a0, b0, a2); Tri(b0, b2, a2); Tri(a1, a2, b1); Tri(b1, a2, b2); Tri(a0, a1, b0); Tri(a1, b1, b0);
            }
            switch (kind)
            {
                case Kind.Twig:
                {
                    var l = .018 + .016 * Rand();
                    var ink = Choose(Bark);
                    Rod(-l, -.002, 0, l, .005 + .005 * Rand(), (2 * Rand() - 1) * .006, .0034, ink);
                    var t = (2 * Rand() - 1) * l * .5;
                    Rod(t, .001, 0, t + (2 * Rand() - 1) * .009, .006 + .005 * Rand(), .011 * (Rand() < .5 ? -1 : 1), .0024, Choose(Bark));
                    break;
                }
                case Kind.Sprig:
                {
                    var blades = 4 + (int)Math.Floor(Rand() * 3);
                    for (var k = 0; k < blades; k++)
                    {
                        double a = 2 * Math.PI * (k + Rand() * .5) / blades, r = .006 + .01 * Rand(), h = .018 + .017 * Rand();
                        double c = Math.Cos(a), s = Math.Sin(a);
                        var ink = Choose(Willow);
                        int b0 = Vertex(-s * .0036, -.003, c * .0036, ink), b1 = Vertex(s * .0036, -.003, -c * .0036, ink);
                        int tip = Vertex(r * c, h, r * s, ink);
                        Tri(b0, b1, tip);
                    }
                    break;
                }
                default: // a speck: a few dark flakes of needles and bark lying on the snow
                {
                    var flakes = 2 + (int)Math.Floor(Rand() * 3);
                    for (var k = 0; k < flakes; k++)
                    {
                        double cx = (2 * Rand() - 1) * .012, cz = (2 * Rand() - 1) * .012, r = .006 + .005 * Rand(), a0 = Rand() * Math.PI;
                        var ink = Choose(Needles);
                        var centre = Vertex(cx, .0008, cz, ink);
                        var first = -1;
                        var prev = -1;
                        for (var q = 0; q < 5; q++)
                        {
                            var a = a0 + q * 2 * Math.PI / 5;
                            var rr = r * (.6 + .4 * Rand()) * (q % 2 == 0 ? 1 : .55);
                            var v = Vertex(cx + rr * Math.Cos(a), .0006, cz + rr * 1.6 * Math.Sin(a), ink);
                            if (prev >= 0) Tri(centre, prev, v);
                            else first = v;
                            prev = v;
                        }
                        Tri(centre, prev, first);
                    }
                    break;
                }
            }
            return mesh;
        }

        /// <summary>The painted piece for a kind and variant, in its own frame (debris.mjs stick, shrub, log).</summary>
        public static Painted Piece(Kind kind, int variant)
        {
            if (kind >= Kind.Twig) return FinePiece(kind, variant);
            var mesh = new Painted { Name = "debris/" + Names[(int)kind] + "/" + variant };
            var seed = 1000 * (variant + 1) + Names[(int)kind].Length;
            double Rand() => (uint)(seed = JsMath.Imul(seed, 1664525) + 1013904223) / 4294967296.0;
            double Jitter(double a) => (2 * Rand() - 1) * a;
            uint Choose(uint[] a) => a[(int)Math.Floor(Rand() * a.Length)];
            var brush = new Brush(Jitter, mesh.Pos, mesh.Rgb, mesh.Idx);
            void Mark(double[] a, double[] b, double[] across, double w, double d, uint ink, double taper) => brush.Mark(a, b, across, w, d, ink, taper);
            double[] Scale(double[] v, double t) => new[] { v[0] * t, v[1] * t, v[2] * t };
            switch (kind)
            {
                case Kind.Stick:
                {
                    var lean = new[] { Jitter(.03), .05 + .04 * Rand(), Jitter(.03) };
                    var ink = Choose(Bark);
                    Mark(new[] { 0, -.012, 0 }, lean, new double[] { 1, 0, 0 }, .0042, .0038, ink, .75);
                    for (var i = 0; i < 2 + (int)Math.Floor(Rand() * 2); i++)
                    {
                        var t = .35 + .5 * Rand();
                        var from = Scale(lean, t);
                        Mark(from, new[] { from[0] + Jitter(.03), from[1] + .012 + .02 * Rand(), from[2] + Jitter(.03) }, new double[] { 0, 0, 1 }, .0022, .002, Choose(Bark), .85);
                    }
                    if (Rand() < .6)
                        Mark(new[] { lean[0] * .42, lean[1] * .42 + .004, lean[2] * .42 }, new[] { lean[0] * .62, lean[1] * .62 + .004, lean[2] * .62 }, new double[] { 0, 1, 0 }, .0045, .0022, Choose(SnowLit), .6);
                    break;
                }
                case Kind.Shrub:
                {
                    var count = 5 + (int)Math.Floor(Rand() * 4);
                    for (var i = 0; i < count; i++)
                    {
                        double a = 2 * Math.PI * (i + Rand() * .6) / count, r = .012 + .028 * Rand(), h = .03 + .035 * Rand();
                        var tip = new[] { r * Math.Cos(a), h, r * Math.Sin(a) };
                        Mark(new[] { Jitter(.006), -.01, Jitter(.006) }, tip, new[] { Math.Sin(a), 0, -Math.Cos(a) }, .0024, .0022, Choose(Willow), .8);
                        if (Rand() < .5)
                        {
                            var from = Scale(tip, .6);
                            Mark(from, new[] { tip[0] * .6 + Jitter(.014), tip[1] * .6 + .014, tip[2] * .6 + Jitter(.014) }, new double[] { 1, 0, 0 }, .0015, .0014, Choose(Willow), .9);
                        }
                    }
                    Mark(new[] { -.012, .003, 0 }, new[] { .012, .004, Jitter(.01) }, new double[] { 0, 1, 0 }, .012, .004, Choose(SnowLit), .5);
                    break;
                }
                default:
                {
                    double l = .035 + .03 * Rand(), tilt = Jitter(.01), r = .006 + .003 * Rand();
                    Mark(new[] { -l, .002 - tilt, 0 }, new[] { l, .006 + tilt, Jitter(.01) }, new double[] { 0, 0, 1 }, r, r * .9, Choose(Bark), .3);
                    Mark(new[] { -l * .8, .002 - tilt * .8 + r * .85, 0 }, new[] { l * .72, .006 + tilt * .72 + r * .85, 0 }, new double[] { 0, 1, 0 }, r * .95, r * .45, Choose(SnowLit), .45);
                    Mark(new[] { -l * .7, .002 + r * .2, r * .8 }, new[] { l * .6, .005 + r * .2, r * .8 }, new double[] { 0, 1, 0 }, r * .4, r * .3, Choose(SnowShade), .6);
                    var at = l * (Rand() < .5 ? -.3 : .4);
                    Mark(new[] { at, .006, 0 }, new[] { at + Jitter(.012), .03 + .02 * Rand(), Jitter(.015) }, new double[] { 1, 0, 0 }, .003, .0028, Choose(Bark), .8);
                    break;
                }
            }
            return mesh;
        }

        /// <summary>The placement matrix (row-major 3x4) for an item: yaw and scale, then a shear so the foot follows
        /// the slope, then translate (debris.mjs place). three's makeRotationY(yaw).scale(s) premultiplied by the shear.</summary>
        public static void Place(in Item it, double yaw, double scale, double sy, double[] m)
        {
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            // R*S columns: x = (c, 0, -s)*scale, y = (0, 1, 0)*scale*sy, z = (s, 0, c)*scale
            double[] r = { c * scale, 0, s * scale, 0, scale * sy, 0, -s * scale, 0, c * scale };
            // Shear rows: [1 0 0; dx 1 dz; 0 0 1]
            for (var col = 0; col < 3; col++)
            {
                double a = r[col], b = r[3 + col], d = r[6 + col];
                m[col] = a;
                m[4 + col] = it.Dx * a + b + it.Dz * d;
                m[8 + col] = d;
            }
            m[3] = it.X; m[7] = it.Y; m[11] = it.Z;
        }
    }
}
