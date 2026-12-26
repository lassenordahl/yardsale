using System;
using System.Collections.Generic;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Sim.Trees
{
    /// <summary>How the forest is painted. Web is the faithful port (<see cref="TreeShapes"/>); the rest are playtest 3's.</summary>
    public enum TreeStyle
    {
        /// <summary>Tiers of drooping boughs, each an ink stroke, a green one and a load of snow: built as the cabins are.</summary>
        Boughs,
        /// <summary>The trail map's forest: slim spires of short downward dabs, dark at the heart, a little snow.</summary>
        Spires,
        /// <summary>Snow ghosts: rime-loaded, rounded, with green only underneath.</summary>
        Ghosts,
        Web,
        // 10 to 33: TreeOptions, eight ways to make a tree in three breeds each.
        /// <summary>The owner's pick of those: 3B's fringed skirts laden with 5A's heaped snow.</summary>
        Laden = 40,
        /// <summary>The forest the game plants: 7C's dry brush grown unevenly (<see cref="WildTrees"/>).</summary>
        Wild = 41,
    }

    /// <summary>
    /// Trees beyond the web game (the owner's third playtest: the trees "don't feel as good as the cabins and lifts").
    /// The cabins are strokes of a loaded brush (<see cref="Brush"/>): ink first, then pigment, then snow, each stroke
    /// its own colour and its own facet for the light. These are the same strokes, hung on a trunk. The paint attribute
    /// carries each vertex's linear colour here, not the web's (snow, value, wind); the Canopy shader's _Painted reads it.
    /// </summary>
    public static class PaintedTrees
    {
        static readonly uint[] Ink = { 0x14263a, 0x1a2c44, 0x122a34, 0x20284a };
        static readonly uint[] Fir = { 0x2b5a58, 0x33685f, 0x255052, 0x3c7566, 0x2a4f63 };
        static readonly uint[] FirLit = { 0x4f8a70, 0x5b9474, 0x46806f };
        static readonly uint[] Gold = { 0xb8702f, 0xd08d3c, 0xa55c2c, 0xdca24e };
        static readonly uint[] GoldInk = { 0x5a2f2c, 0x6b3a2c, 0x4a2a34 };
        static readonly uint[] Snow = { 0xfff7e2, 0xfffbee, 0xf4f1e4, 0xe9eef4 };
        static readonly uint[] Bark = { 0x4a2b2c, 0x5b3530, 0x38263a };

        /// <summary>Vertices <see cref="Brush.Mark(V, V, V, double, double, uint, double)"/> lays down: a tip, four rings of seven, a tip.</summary>
        const int Stroke = 30;

        sealed class Tree
        {
            public readonly Lcg Rand;
            readonly List<float> pos = new(), rgb = new();
            readonly List<int> idx = new();
            readonly Brush brush;
            /// <summary>Bends the whole tree (the wind form): a point in, where it goes out.</summary>
            public Func<V, V> Bend = p => p;

            public Tree(double seed)
            {
                Rand = new Lcg(seed);
                brush = new Brush(Rand.Jitter, pos, rgb, idx, p =>
                {
                    var q = Bend(p);
                    pos.Add((float)q.X); pos.Add((float)q.Y); pos.Add((float)q.Z);
                });
            }

            public double R() => Rand.Next();
            public double J(double a) => Rand.Jitter(a);

            public void Mark(V a, V b, V across, double width, double depth, uint[] inks, double taper = .5) =>
                brush.Mark(a, b, across, width, depth, Rand.Pick(inks), taper);

            /// <summary>A stroke hanging out from the trunk: from (angle, radius, height) to another, its width around the tree.</summary>
            public void Bough(double angle, double r0, double y0, double r1, double y1, double width, double depth, uint[] inks, double taper = .5, double swing = 0)
            {
                double c = Math.Cos(angle), s = Math.Sin(angle), c1 = Math.Cos(angle + swing), s1 = Math.Sin(angle + swing);
                Mark(new V(c * r0, y0, s * r0), new V(c1 * r1, y1, s1 * r1), new V(-s, 0, c), width, depth, inks, taper);
            }

            public TreeShape Shape()
            {
                var shape = new TreeShape { Cluster = new List<int>(pos.Count / 3) };
                shape.Pos.AddRange(pos);
                shape.Paint.AddRange(rgb);
                shape.Idx.AddRange(idx);
                // The far level: each stroke's blunt ends close to a point and its two middle rings go from seven sides
                // to three, so a stroke keeps its place, its colour and its lie with a quarter of the vertices.
                for (var i = 0; i < shape.Count; i++)
                {
                    int k = i % Stroke, first = i - k;
                    if (k <= 7) shape.Cluster.Add(first);
                    else if (k >= 22) shape.Cluster.Add(first + 29);
                    else
                    {
                        int ring = (k - 1) / 7, side = (k - 1) % 7;
                        shape.Cluster.Add(first + 1 + 7 * ring + (side < 2 ? 0 : side < 4 ? 2 : 4));
                    }
                }
                shape.ComputeNormals();
                return shape;
            }
        }

        public static TreeShape Form(TreeStyle style, TreeForm form, int variant = 0)
        {
            if (style == TreeStyle.Web) return TreeShapes.Form(form);
            if (form == TreeForm.Aspen) return TreeOptions.Aspen();
            if (TreeOptions.Has(style)) return TreeOptions.Form(style, form, variant);
            var t = new Tree(178 + 97 * (int)form + 1009 * (int)style);
            if (form == TreeForm.Wind)
                // Flagged by the prevailing wind: leaning, its boughs streaming off one side.
                t.Bend = p => { var y = Math.Max(0, p.Y); return new V(p.X * (p.X < 0 ? .62 : 1.22) + .19 * y * y, p.Y - .05 * y * y, p.Z * .9); };
            if (form == TreeForm.Pine) Clumps(t, style);
            else if (form == TreeForm.Larch) Larch(t, style);
            else
                switch (style)
                {
                    case TreeStyle.Spires: Spire(t, form); break;
                    case TreeStyle.Ghosts: Ghost(t, form); break;
                    default: Boughs(t, form); break;
                }
            return t.Shape();
        }

        static void Trunk(Tree t, double top, double width)
        {
            for (var i = 0; i < 2; i++)
                t.Mark(new V(t.J(.006), -.09, t.J(.006)), new V(t.J(.004), top, t.J(.004)), new V(i, 0, 1 - i), width, width * .9, Bark, .6);
        }

        /// <summary>The cabin's way: under every tier a dark stroke, over it a green one, and snow lying along the top.</summary>
        static void Boughs(Tree t, TreeForm form)
        {
            var young = form == TreeForm.Young;
            var tiers = young ? 6 : 8;
            Trunk(t, .55, .017);
            var turn = t.R() * 6;
            for (var i = 0; i < tiers; i++)
            {
                var u = i / (tiers - 1.0);
                var y = .15 + .72 * Math.Pow(u, .92);
                var reach = (young ? .17 : .205) * Math.Pow(1 - .86 * u, .82);
                var count = u < .35 ? 6 : u < .75 ? 5 : 4;
                turn += .55 + t.J(.2);
                for (var k = 0; k < count; k++)
                {
                    var a = turn + 2 * Math.PI * k / count + t.J(.16);
                    var r = reach * (1 + t.J(.16));
                    var drop = .5 * r + .022 + t.J(.012);
                    var wide = 1.08 * reach * Math.PI / count;
                    t.Bough(a, .008, y + .035, r, y - drop, wide, .021 + .05 * reach, Ink, .42);
                    t.Bough(a + t.J(.07), .012, y + .052, r * .97, y - drop * .80, wide * .84, .02 + .05 * reach, k % 3 == 0 ? FirLit : Fir, .5);
                    if (t.R() < .86)
                        t.Bough(a + t.J(.1), r * (.16 + .1 * t.R()), y + .054 - drop * .1, r * (.80 + .14 * t.R()), y - drop * .52, wide * (.42 + .2 * t.R()), .019 + .05 * reach, Snow, .38);
                }
            }
            // The leader, with its cap.
            t.Mark(new V(0, .83, 0), new V(t.J(.004), 1, t.J(.004)), new V(1, 0, 0), .017, .016, Fir, .7);
            t.Mark(new V(.003, .90, 0), new V(.004, 1.006, 0), new V(1, 0, 0), .015, .014, Snow, .5);
        }

        /// <summary>Niehues's firs: each a slim dark spire flicked in with short downward dabs, lighter ones on top.</summary>
        static void Spire(Tree t, TreeForm form)
        {
            var broad = form == TreeForm.Young ? .8 : 1;
            Trunk(t, .3, .015);
            t.Mark(new V(0, .06, 0), new V(0, .95, 0), new V(1, 0, 0), .058 * broad, .058 * broad, Ink, .8);
            const int dabs = 92;
            for (var i = 0; i < dabs; i++)
            {
                var u = (i + t.R()) / dabs;
                var y = .13 + .83 * u;
                var r = .150 * broad * Math.Pow(1 - .95 * u, .78) * (.86 + .28 * t.R());
                var a = 2.39996 * i + t.J(.3);
                var fall = .075 + .045 * (1 - u) + t.J(.018);
                var wide = .013 + .021 * (1 - u);
                var pigment = i % 5 == 0 ? Ink : i % 3 == 0 ? FirLit : Fir;
                t.Bough(a, r * .34, y + .035, r, y - fall, wide, wide * .8, pigment, .72, t.J(.14));
                if (i % 4 == 1) t.Bough(a, r * .42, y + .037, r * .92, y - fall * .52, wide * .72, wide * .6, Snow, .7, t.J(.1));
            }
            t.Mark(new V(0, .88, 0), new V(0, 1.01, 0), new V(1, 0, 0), .011, .011, Fir, .8);
        }

        /// <summary>A snow ghost: rime over everything in fat overlapping strokes, green and ink only in the skirts.</summary>
        static void Ghost(Tree t, TreeForm form)
        {
            var broad = form == TreeForm.Young ? .84 : 1;
            Trunk(t, .3, .018);
            t.Mark(new V(0, .06, 0), new V(0, .92, 0), new V(1, 0, 0), .07 * broad, .07 * broad, Ink, .8);
            const int tiers = 8;
            var turn = t.R() * 6;
            for (var i = 0; i < tiers; i++)
            {
                var u = i / (tiers - 1.0);
                var y = .17 + .70 * u;
                var reach = .172 * broad * Math.Pow(1 - .84 * u, .74);
                var count = u < .5 ? 6 : 4;
                turn += .5;
                for (var k = 0; k < count; k++)
                {
                    var a = turn + 2 * Math.PI * k / count + t.J(.2);
                    var r = reach * (1 + t.J(.2));
                    var drop = .072 + .3 * r + t.J(.015);
                    var wide = 1.05 * reach * Math.PI / count;
                    t.Bough(a, .02, y + .01, r * .98, y - drop - .012, wide * .95, .025, k % 2 == 0 ? Ink : Fir, .45);
                    t.Bough(a + t.J(.08), .012, y + .05, r, y - drop * .62, wide, .030 + .09 * reach, Snow, .16);
                }
            }
            t.Mark(new V(0, .80, 0), new V(t.J(.02), 1.0, t.J(.02)), new V(1, 0, 0), .034, .032, Snow, .3);
        }

        /// <summary>The stone pine: a few rising limbs, each holding a rounded clump of strokes.</summary>
        static void Clumps(Tree t, TreeStyle style)
        {
            for (var i = 0; i < 3; i++) t.Mark(new V(t.J(.006), -.09 + i * .28, t.J(.006)), new V(t.J(.02), .26 + i * .28, t.J(.02)), new V(1, 0, 0), .026 - .005 * i, .025 - .005 * i, Bark, .35);
            var snowy = style == TreeStyle.Ghosts ? 1.0 : style == TreeStyle.Spires ? .45 : .8;
            const int clumps = 12;
            for (var i = 0; i < clumps; i++)
            {
                var u = i / (clumps - 1.0);
                var a = 2.39996 * i + t.J(.3);
                var y = .33 + .56 * u;
                var r = (.155 - .10 * u * u) * (.75 + .4 * t.R()) * (i == clumps - 1 ? 0 : 1);
                t.Bough(a, 0, y - .07, r, y, .010, .010, Bark, .4);
                double cx = Math.Cos(a) * r, cz = Math.Sin(a) * r, size = .075 + .03 * t.R();
                for (var k = 0; k < 5; k++)
                {
                    var b = a + 2 * Math.PI * k / 5 + t.J(.3);
                    var out_ = new V(Math.Cos(b), 0, Math.Sin(b));
                    var from = new V(cx, y + .035, cz);
                    t.Mark(from, from.AddScaled(out_, size).AddScaled(new V(0, 1, 0), -.040 + t.J(.012)), new V(-out_.Z, 0, out_.X), size * .56, .026, k % 2 == 0 ? Ink : Fir, .3);
                }
                t.Mark(new V(cx - size * .5, y + .042, cz), new V(cx + size * .5, y + .046, cz), new V(0, 0, 1), size * .52, .026, FirLit, .3);
                if (t.R() < snowy)
                    t.Mark(new V(cx - size * .55, y + .062, cz + t.J(.02)), new V(cx + size * .5, y + .058, cz + t.J(.02)), new V(0, 0, 1), size * .56, .024, Snow, .3);
            }
        }

        /// <summary>The larch in its last gold: open whorls of thin upswept boughs with needles hanging off them.</summary>
        static void Larch(Tree t, TreeStyle style)
        {
            Trunk(t, .97, .014);
            var snowy = style == TreeStyle.Ghosts ? .8 : style == TreeStyle.Spires ? .2 : .4;
            const int boughs = 34;
            for (var i = 0; i < boughs; i++)
            {
                var u = (i + .5) / boughs;
                var y = .20 + .74 * u;
                var a = 2.39996 * i + t.J(.25);
                var r = .165 * Math.Pow(1 - .93 * u, .8) * (.8 + .35 * t.R());
                t.Bough(a, 0, y, r, y + .012 - .12 * r, .0065, .0065, GoldInk, .6);
                t.Bough(a, r * .22, y - .006, r * 1.02, y - .045 - .16 * r, .014 + .13 * r, .010 + .03 * r, i % 4 == 0 ? GoldInk : Gold, .6);
                if (t.R() < snowy) t.Bough(a, r * .18, y + .014, r * .9, y + .012 - .11 * r, .010 + .06 * r, .010, Snow, .5);
            }
        }
    }
}
