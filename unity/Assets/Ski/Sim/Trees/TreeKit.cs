using System;
using System.Collections.Generic;
using Ski.Sim.Paint;

namespace Ski.Sim.Trees
{
    /// <summary>What a piece of a tree is painted with; the Canopy shader's <c>kind</c> (TEXCOORD4.z).</summary>
    public enum Stuff
    {
        /// <summary>A flat knife facet, lit by its own lie.</summary>
        Facet,
        /// <summary>A solid with a soft, painted light.</summary>
        Soft,
        /// <summary>A spray of needles cut out of a card.</summary>
        Needles,
        /// <summary>One loaded dab with bristle ends.</summary>
        Dab,
        /// <summary>A pool of watercolour, dark at its rim.</summary>
        Wash,
        /// <summary>A dry brush dragged along the card, broken into streaks.</summary>
        Dry,
        /// <summary>Trunk and limbs: solid, and still there when the foliage before the skier fades (Canopy.shader).</summary>
        Bark,
    }

    /// <summary>
    /// The pieces the tree options are put together from: solids (lumps, skirts, slabs, limbs) and brushed cards. Two ideas
    /// come from TreeGen (github.com/SamG-Coder/treegen-native, MIT; no code of it is used): foliage as drooping sprays,
    /// dark at the socket and light at the tip, and a whole cluster lit as one round cushion, whatever way its cards lie.
    /// </summary>
    sealed class TreeKit
    {
        public readonly Lcg Rand;
        public Func<V, V> Bend = p => p;
        readonly TreeShape shape = new() { Cluster = new List<int>(), Extra = new List<float>(), Lead = true };
        readonly List<float> normal = new();
        static readonly V Up = new(0, 1, 0);

        public TreeKit(double seed) => Rand = new Lcg(seed);
        public double R() => Rand.Next();
        public double J(double a) => Rand.Jitter(a);
        public uint Pick(uint[] inks) => Rand.Pick(inks);

        int Add(V p, V n, (double r, double g, double b) c, double u, double v, Stuff stuff, double snow, double seed)
        {
            p = Bend(p);
            n = n.Normalize();
            shape.Pos.Add((float)p.X); shape.Pos.Add((float)p.Y); shape.Pos.Add((float)p.Z);
            normal.Add((float)n.X); normal.Add((float)n.Y); normal.Add((float)n.Z);
            shape.Paint.Add((float)c.r); shape.Paint.Add((float)c.g); shape.Paint.Add((float)c.b);
            shape.Extra.Add((float)u); shape.Extra.Add((float)v); shape.Extra.Add((float)((int)stuff + .1 + .8 * seed)); shape.Extra.Add((float)snow);
            shape.Cluster.Add(shape.Count - 1);
            return shape.Count - 1;
        }

        void Tri(int a, int b, int c) { shape.Idx.Add(a); shape.Idx.Add(b); shape.Idx.Add(c); }
        void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        static (double, double, double) Mix(uint a, uint b, double t, double value = 1)
        {
            var (r, g, bl) = ThreeColor.Hex(a);
            var (r2, g2, b2) = ThreeColor.Hex(b);
            return (Math.Min(1.2, (r + (r2 - r) * t) * value), Math.Min(1.2, (g + (g2 - g) * t) * value), Math.Min(1.2, (bl + (b2 - bl) * t) * value));
        }

        /// <summary>The light of the whole crown at a point: out from the trunk, a little up.</summary>
        public static V Cushion(V p, double up = .5)
        {
            var r = Math.Sqrt(p.X * p.X + p.Z * p.Z);
            return r < 1e-6 ? Up : new V(p.X / r, up, p.Z / r).Normalize();
        }

        // --- Solids -------------------------------------------------------------------

        static readonly (V[] at, int[] idx, int[] parent)[] Balls = { Ball(1), Ball(2) };

        static (V[], int[], int[]) Ball(int level)
        {
            var g = (1 + Math.Sqrt(5)) / 2;
            var at = new List<V>();
            foreach (var (a, b) in new[] { (-1.0, g), (1.0, g), (-1.0, -g), (1.0, -g) }) at.Add(new V(a, b, 0).Normalize());
            foreach (var (a, b) in new[] { (-1.0, g), (1.0, g), (-1.0, -g), (1.0, -g) }) at.Add(new V(0, a, b).Normalize());
            foreach (var (a, b) in new[] { (g, -1.0), (g, 1.0), (-g, -1.0), (-g, 1.0) }) at.Add(new V(a, 0, b).Normalize());
            var idx = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            var parent = new List<int>();
            for (var i = 0; i < 12; i++) parent.Add(i);
            for (var l = 0; l < level; l++)
            {
                for (var i = 0; i < parent.Count; i++) parent[i] = i;
                var middle = new Dictionary<(int, int), int>();
                int Half(int a, int b)
                {
                    var key = (Math.Min(a, b), Math.Max(a, b));
                    if (middle.TryGetValue(key, out var m)) return m;
                    at.Add(at[a].Lerp(at[b], .5).Normalize());
                    parent.Add(key.Item1);
                    return middle[key] = at.Count - 1;
                }
                var next = new List<int>();
                for (var t = 0; t < idx.Count; t += 3)
                {
                    int a = idx[t], b = idx[t + 1], c = idx[t + 2], ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                idx = next;
            }
            return (at.ToArray(), idx.ToArray(), parent.ToArray());
        }

        /// <summary>A lump of foliage or snow: a ball pushed in and out, darker underneath.</summary>
        public void Lump(V c, double rx, double ry, double rz, uint ink, uint under, double snow, double rough = .12, int level = 1, double round = .6, bool keep = true)
        {
            var (at, idx, parent) = Balls[level - 1];
            var first = shape.Count;
            double seed = R(), a = R() * 9, b = R() * 9, d = R() * 9;
            foreach (var p in at)
            {
                var k = 1 + rough * (Math.Sin(3.1 * p.X + a) * Math.Cos(2.7 * p.Z + b) + .8 * Math.Sin(5.3 * p.Y + 4.1 * p.X + d));
                var q = new V(c.X + p.X * rx * k, c.Y + p.Y * ry * k, c.Z + p.Z * rz * k);
                var n = new V(p.X / rx, p.Y / ry, p.Z / rz).Normalize();
                n = n.Lerp(Cushion(q), 1 - round);
                var up = .5 + .5 * p.Y;
                Add(q, n, Mix(under, ink, Math.Min(1, 1.5 * up), .92 + .16 * up), p.X, up, Stuff.Soft, snow, seed);
            }
            for (var i = 0; i < at.Length; i++) shape.Cluster[first + i] = keep ? first + parent[i] : first;
            for (var t = 0; t < idx.Length; t += 3) Tri(first + idx[t], first + idx[t + 1], first + idx[t + 2]);
        }

        /// <summary>A heap of snow lying on a slope that falls away from the trunk: fat in the middle, thin at its uneven
        /// edge, blue underneath. <paramref name="along"/> is half its length down the slope, <paramref name="wide"/> half its width.</summary>
        public void Heap(V c, double angle, double fall, double along, double wide, double thick, uint ink, uint under, int level = 1)
        {
            var (at, idx, parent) = Balls[level - 1];
            var first = shape.Count;
            double seed = R(), a = R() * 9, b = R() * 9;
            V down = new V(Math.Cos(angle), -fall, Math.Sin(angle)).Normalize(), side = new(-Math.Sin(angle), 0, Math.Cos(angle));
            var up = side.Cross(down);
            if (up.Y < 0) up = new V(-up.X, -up.Y, -up.Z);
            foreach (var p in at)
            {
                var edge = 1 + .16 * Math.Sin(3 * Math.Atan2(p.Z, p.X) + a) + .09 * Math.Sin(5 * Math.Atan2(p.Z, p.X) + b);
                var lift = p.Y > 0 ? p.Y : .35 * p.Y;
                var q = c.AddScaled(down, p.X * along * edge).AddScaled(side, p.Z * wide * edge).AddScaled(up, lift * thick);
                var n = new V(0, 0, 0).AddScaled(down, p.X * .55).AddScaled(side, p.Z * .55).AddScaled(up, .25 + p.Y);
                Add(q, n, Mix(under, ink, Math.Min(1, Math.Max(0, .75 + 1.4 * p.Y))), p.X, .5 + .5 * p.Y, Stuff.Soft, 1, seed);
            }
            for (var i = 0; i < at.Length; i++) shape.Cluster[first + i] = first + parent[i];
            for (var t = 0; t < idx.Length; t += 3) Tri(first + idx[t], first + idx[t + 1], first + idx[t + 2]);
        }

        /// <summary>A skirt round the trunk from one ring down to a scalloped hem, turned under in the dark.</summary>
        public void Skirt(double y0, double r0, double y1, double r1, uint ink, uint hem, uint under, double snow, int lobes = 7, double scallop = .14, double flare = .25, int sides = 28, double lift = 0)
        {
            var first = shape.Count;
            double seed = R(), turn = R() * 6, lean = R() * 6;
            var rows = new[] { 0, .45, .85, 1 };
            for (var j = 0; j < 5; j++)
                for (var i = 0; i < sides; i++)
                {
                    var a = 2 * Math.PI * i / sides;
                    var wave = Math.Abs(Math.Sin(lobes * a / 2 + turn));
                    var uneven = 1 + .07 * Math.Sin(2 * a + lean);
                    double c = Math.Cos(a), s = Math.Sin(a), slope = (r1 - r0) / Math.Max(.01, y0 - y1);
                    if (j == 4)
                    {
                        var ru = r1 * .5;
                        Add(new V(c * ru, y1 + (y0 - y1) * .3 + lift, s * ru), new V(c, -.6, s), Mix(under, under, 0), 0, 0, Stuff.Soft, 0, seed);
                        continue;
                    }
                    var t = rows[j];
                    var r = (r0 + (r1 - r0) * (t * (1 - flare) + flare * t * t)) * uneven * (1 + scallop * t * t * (wave - .5));
                    var y = y0 + (y1 - y0) * t - scallop * .38 * r1 * t * t * (wave - .5) + lift;
                    // The folds between the scallops catch light and shade of their own.
                    var fold = .5 * t * Math.Cos(lobes * a / 2 + turn) * Math.Sign(Math.Sin(lobes * a / 2 + turn));
                    Add(new V(c * r, y, s * r), new V(c - s * fold, slope * .8, s + c * fold), Mix(ink, hem, t), a, t, Stuff.Soft, snow * (1 - .35 * t), seed);
                }
            for (var j = 0; j < 4; j++)
                for (var i = 0; i < sides; i++)
                {
                    var k = (i + 1) % sides;
                    Quad(first + j * sides + i, first + (j + 1) * sides + i, first + (j + 1) * sides + k, first + j * sides + k);
                }
            for (var j = 0; j < 5; j++)
                for (var i = 0; i < sides; i++) shape.Cluster[first + j * sides + i] = first + (j == 1 ? 0 : j) * sides + i - i % 2;
        }

        /// <summary>One stroke of a palette knife: a flat wedge with hard edges, square where it lands and thin where it lifts.</summary>
        public void Slab(V a, V b, V across, double width, double depth, uint ink, double end = .7, double skew = .25)
        {
            var axis = b.Sub(a);
            var up = axis.Normalize().Cross(across).Normalize();
            if (up.Y < 0) up = new V(-up.X, -up.Y, -up.Z);
            double seed = R(), s0 = J(skew), s1 = J(skew), value = .9 + .2 * R();
            var at = new List<V>();
            foreach (var (t, w, d, s) in new[] { (0.0, .8, .9, s0), (1.0, end, .35, s1) })
                foreach (var (x, y) in new[] { (-1.0, 0.0), (1.0, 0.0), (.86, 1.0), (-.86, 1.0) })
                    at.Add(a.AddScaled(axis, t + x * s * .4).AddScaled(across, x * width * w).AddScaled(up, y * depth * d));
            void Face(int p, int q, int r, int s, double v)
            {
                var c = Mix(ink, ink, 0, v * value);
                var n = at[q].Sub(at[p]).Cross(at[r].Sub(at[p]));
                Quad(Add(at[p], n, c, 0, 0, Stuff.Facet, 0, seed), Add(at[q], n, c, 1, 0, Stuff.Facet, 0, seed), Add(at[r], n, c, 1, 1, Stuff.Facet, 0, seed), Add(at[s], n, c, 0, 1, Stuff.Facet, 0, seed));
            }
            Face(3, 2, 6, 7, 1); Face(0, 1, 5, 4, .7); Face(4, 5, 6, 7, 1.12); Face(0, 4, 7, 3, .86); Face(1, 5, 6, 2, .86);
        }

        public void Limb(V a, V b, double ra, double rb, uint ink, double snow = 0)
        {
            const int sides = 6;
            var axis = b.Sub(a).Normalize();
            var side = axis.Cross(Math.Abs(axis.Y) > .9 ? new V(1, 0, 0) : Up).Normalize();
            var front = axis.Cross(side);
            var first = shape.Count;
            var seed = R();
            for (var j = 0; j < 2; j++)
                for (var i = 0; i < sides; i++)
                {
                    var t = 2 * Math.PI * i / sides;
                    var n = new V(0, 0, 0).AddScaled(side, Math.Cos(t)).AddScaled(front, Math.Sin(t));
                    Add((j == 0 ? a : b).AddScaled(n, j == 0 ? ra : rb), n, Mix(ink, ink, 0, .9 + .2 * R()), 0, j, Stuff.Bark, snow, seed);
                    shape.Cluster[shape.Count - 1] = first + j * sides + i - i % 2;
                }
            for (var i = 0; i < sides; i++) Quad(first + i, first + sides + i, first + sides + (i + 1) % sides, first + (i + 1) % sides);
        }

        // --- Brushwork ----------------------------------------------------------------

        /// <summary>A brushed card from a along dir, sagging as it goes. Colour runs from the socket to the tip.</summary>
        public void Card(V a, V dir, V side, double length, double half, double sag, Stuff stuff, uint root, uint tip, double snow, V light, bool keep = true)
        {
            var first = shape.Count;
            dir = dir.Normalize();
            side = side.Normalize();
            double seed = R(), value = .9 + .2 * R();
            for (var j = 0; j < 4; j++)
            {
                var t = j / 3.0;
                var p = a.AddScaled(dir, length * t).AddScaled(Up, -sag * length * t * t);
                for (var i = -1; i <= 1; i += 2)
                    Add(p.AddScaled(side, half * i), light.AddScaled(side, .25 * i), Mix(root, tip, t, value), i, t, stuff, snow, seed);
            }
            for (var j = 0; j < 3; j++) Quad(first + 2 * j, first + 2 * j + 1, first + 2 * j + 3, first + 2 * j + 2);
            for (var i = 0; i < 8; i++) shape.Cluster[first + i] = !keep ? first : i < 4 ? first + i % 2 : first + 6 + i % 2;
        }

        /// <summary>A long stroke along a path, its width around the given side at each point.</summary>
        public void Ribbon(int points, Func<double, V> path, Func<double, V> side, Func<double, double> half, Stuff stuff, uint root, uint tip, double snow, Func<double, V> light, double from = 0, double to = 1)
        {
            var first = shape.Count;
            double seed = R(), value = .9 + .2 * R();
            for (var j = 0; j < points; j++)
            {
                var t = j / (points - 1.0);
                var p = path(t);
                var s = side(t);
                for (var i = -1; i <= 1; i += 2)
                    Add(p.AddScaled(s, half(t) * i), light(t).AddScaled(s, .35 * i), Mix(root, tip, t, value), i, from + (to - from) * t, stuff, snow, seed);
                if (j > 0) Quad(first + 2 * j - 2, first + 2 * j - 1, first + 2 * j + 1, first + 2 * j);
            }
            for (var j = 0; j < points; j++)
                for (var i = 0; i < 2; i++) shape.Cluster[first + 2 * j + i] = first + 2 * (j == points - 1 ? j : j - j % 2) + i;
        }

        public TreeShape Shape()
        {
            shape.Normal = normal.ToArray();
            return shape;
        }
    }
}
