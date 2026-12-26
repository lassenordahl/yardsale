using System;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Sim.Trees
{
    /// <summary>
    /// Eight ways to make a tree, three breeds of each (the owner's twelfth playtest: solid, but fluffy and painted too).
    /// Every one grows all five forms. A style's number is <see cref="First"/> + 3 * option + breed (<c>-ski-trees 10..33</c>).
    /// </summary>
    public static class TreeOptions
    {
        public const int First = 10, Options = 8, Breeds = 3;
        public static readonly string[] Names = { "Puffs", "Sprays", "Skirts", "Feathered", "Shelves", "Knife", "Washes", "Swirls" };
        public static readonly string[][] BreedNames =
        {
            new[] { "Cloud", "Scoops", "Popcorn" }, new[] { "Blue spruce", "Weeping", "Alpine spire" }, new[] { "Paper", "Fringed", "Heaped" },
            new[] { "Bristle", "Plume", "Frosted" }, new[] { "Cedar", "Bonsai", "Tables" }, new[] { "Chisel", "Shard", "Slab" },
            new[] { "Watercolour", "Ink", "Dry brush" }, new[] { "Flame", "Corkscrew", "Combed" },
        };

        public static bool Has(TreeStyle style) => style is TreeStyle.Laden or TreeStyle.Wild || (int)style >= First && (int)style < First + Options * Breeds;
        public static string NameOf(TreeStyle style) => style == TreeStyle.Laden ? "Laden" : style == TreeStyle.Wild ? "Wild" : $"{Names[((int)style - First) / Breeds]} / {BreedNames[((int)style - First) / Breeds][((int)style - First) % Breeds]}";
        public static TreeStyle Style(int option, int breed) => (TreeStyle)(First + Breeds * option + breed);

        /// <summary>The forest the game plants: option 7's dry brush, laden with a little more snow (the owner's pick), grown unevenly.</summary>
        public static readonly TreeStyle Picked = TreeStyle.Wild;

        sealed class Inks
        {
            public uint[] Deep, Mid, Lit, Snow = { 0xfff8e8, 0xfffcf2, 0xf1f3f2 }, Bark = { 0x4f3230, 0x5e3b34 };
        }

        static readonly Inks Blue = new() { Deep = new uint[] { 0x173346, 0x1b3a50, 0x142d42 }, Mid = new uint[] { 0x2f6672, 0x35707a, 0x2a5a6b }, Lit = new uint[] { 0x6fa5a2, 0x7fb3ab, 0x5f9799 } };
        static readonly Inks Fir = new() { Deep = new uint[] { 0x14312f, 0x183a34, 0x122b30 }, Mid = new uint[] { 0x2c5f4c, 0x346a50, 0x27564a }, Lit = new uint[] { 0x5f8f68, 0x6c9a70, 0x528062 } };
        static readonly Inks Sage = new() { Deep = new uint[] { 0x2a4340, 0x304a44, 0x263c40 }, Mid = new uint[] { 0x57806a, 0x628b70, 0x4d7566 }, Lit = new uint[] { 0x9cb592, 0xa9bf9b, 0x8aa888 } };
        static readonly Inks Violet = new() { Deep = new uint[] { 0x232a4c, 0x2a2f54, 0x1f2a44 }, Mid = new uint[] { 0x2f5c66, 0x39666a, 0x3a5a72 }, Lit = new uint[] { 0x7fa77f, 0xc09a62, 0x6f9c8c } };
        static readonly Inks Sumi = new() { Deep = new uint[] { 0x14233a, 0x192a42, 0x101d30 }, Mid = new uint[] { 0x2a4258, 0x334c60, 0x243a50 }, Lit = new uint[] { 0x6d8795, 0x7d95a0, 0x5d7888 } };
        static readonly Inks Gold = new() { Deep = new uint[] { 0x5f3426, 0x6d3d28, 0x54302c }, Mid = new uint[] { 0xb06a2c, 0xc07a32, 0x9f5c2a }, Lit = new uint[] { 0xd9a857, 0xe2b768, 0xcb964a } };

        /// <summary>How a form stands: where its crown starts and how far it reaches, up the tree.</summary>
        sealed class Tree
        {
            public TreeKit K;
            public Inks P;
            public double Low = .13, Reach = .205;
            public bool Dome, Slim;
            public double Y(double u) => Low + (.95 - Low) * u;
            public double Radius(double u) => Dome ? Reach * Math.Sqrt(Math.Max(0, 1 - Math.Pow(1.7 * u - .7, 2))) * (1 - .25 * u) + .012 : Reach * Math.Pow(Math.Max(0, 1 - u), .82) + .012;
            public uint Deep => K.Pick(P.Deep);
            public uint Mid => K.Pick(P.Mid);
            public uint Lit => K.Pick(P.Lit);
            public uint Snow => K.Pick(P.Snow);
            public uint Bark => K.Pick(P.Bark);
            public double R() => K.R();
            public double J(double a) => K.J(a);
            public void Trunk(double top, double width) => K.Limb(new V(0, -.09, 0), new V(0, top, 0), width, width * (1 - .75 * top), Bark, .1);

            /// <summary>The leader: a point, not a knob.</summary>
            public void Tip(uint ink, double from = .84, double wide = .034) => K.Skirt(1.01, .001, from, wide, Lit, ink, Deep, .5, 5, .1, .3, 12);

            /// <summary>The solid heart a brushed crown is laid over, so no light comes through it.</summary>
            public void Heart(double part, double rough = .1, double snow = 0)
            {
                for (var i = 0; i < 5; i++)
                {
                    var u = i / 5.0;
                    var r = Radius(u + .06) * part;
                    var y = Y(u + .08);
                    K.Lump(new V(0, y, 0), r, Math.Max(.09, r * .8), r, Mid, Deep, snow, rough, 1, .4);
                }
                Tip(Mid);
            }
        }

        static V Out(double a) => new(Math.Cos(a), 0, Math.Sin(a));
        static V Round(double a) => new(-Math.Sin(a), 0, Math.Cos(a));
        static V On(double a, double r, double y) => new(Math.Cos(a) * r, y, Math.Sin(a) * r);
        static V Tilt(double a, double fall) => new V(Math.Cos(a), -fall, Math.Sin(a)).Normalize();
        const double Golden = 2.39996;

        /// <summary>How many different trees a style has of a form.</summary>
        public static int VariantsOf(TreeStyle style, TreeForm form) => style == TreeStyle.Wild && form != TreeForm.Aspen ? WildTrees.Variants : 1;

        public static TreeShape Form(TreeStyle style, TreeForm form, int variant = 0)
        {
            if (style == TreeStyle.Wild) return Wild(form, variant);
            var laden = style == TreeStyle.Laden;
            int n = (int)style - First, option = laden ? 2 : n / Breeds, breed = laden ? 1 : n % Breeds;
            var k = new TreeKit(4211 + 131 * n + 17 * (int)form);
            var t = new Tree { K = k, P = Palette(option, breed) };
            Stand(t, form);
            if (form == TreeForm.Wind) k.Bend = Blown;
            if (laden) Laden(t);
            else switch (option)
            {
                case 0: Puffs(t, breed); break;
                case 1: Sprays(t, breed); break;
                case 2: Skirts(t, breed); break;
                case 3: Feathered(t, breed); break;
                case 4: Shelves(t, breed); break;
                case 5: Knife(t, breed); break;
                case 6: Washes(t, breed); break;
                default: Swirls(t, breed); break;
            }
            return k.Shape();
        }

        static void Stand(Tree t, TreeForm form)
        {
            if (form == TreeForm.Young) { t.Low = .07; t.Reach = .175; }
            if (form == TreeForm.Larch) { t.P = Gold; t.Low = .16; t.Reach = .175; }
            if (form == TreeForm.Pine) { t.Low = .34; t.Reach = .20; t.Dome = true; }
        }

        static V Blown(V p)
        {
            var y = Math.Max(0, p.Y);
            return new V(p.X * (p.X < 0 ? .66 : 1.2) + .17 * y * y, p.Y - .05 * y * y, p.Z * .92);
        }

        /// <summary>7C's dry brush on an uneven frame (<see cref="WildTrees"/>), at 7C's price in triangles.</summary>
        static TreeShape Wild(TreeForm form, int variant)
        {
            var k = new TreeKit(9203 + 389 * variant + 17 * (int)form);
            var t = new Tree { K = k, P = Palette(6, 2) };
            Stand(t, form);
            var young = form == TreeForm.Young;
            var wander = WildTrees.Wander(k, form == TreeForm.Wind ? .04 : young ? .06 : .085);
            if (form == TreeForm.Wind) k.Bend = p => Blown(wander(p)); else k.Bend = wander;
            var crown = new WildTrees.Crown(k, young ? 2 : 4);
            double Reach(double u, double a) => t.Radius(u) * crown.At(u, a);
            t.Trunk(t.Dome ? .9 : .94, .021);

            // The dark heart, off centre where the crown is.
            for (var i = 0; i < 4; i++)
            {
                double u = .03 + i * .235, r = t.Radius(u + .06) * .60, a = k.R() * 2 * Math.PI;
                var off = r * .30 * k.R();
                k.Lump(On(a, off, t.Y(u + .07)), r, Math.Max(.09, r * .8), r * (.85 + .2 * k.R()), t.Mid, t.Deep, 0, .16, 1, .4);
            }
            t.Tip(t.Mid, .86, .028);

            void Stroke(double a, double u, double from, double r, double fall, double length, double half, bool white, int i)
            {
                var at = On(a, from, t.Y(u) + .075 - .07 * u * u);
                if (white) at = at.AddScaled(Out(a), .006).AddScaled(new V(0, 1, 0), .010);
                k.Card(at, Tilt(a + t.J(.18), fall), Round(a), length, half, .05, Stuff.Dry, white ? 0xc3d2e4u : i % 3 == 0 ? t.Mid : t.Deep, white ? t.Snow : i % 2 == 0 ? t.Lit : t.Mid, white ? 1 : .46, TreeKit.Cushion(at, .5), i % 2 == 0);
            }

            // The brushed coat, close over the heart and as uneven as the crown.
            const int coat = 112;
            for (var i = 0; i < coat; i++)
            {
                double u = Math.Pow((i + k.R()) / coat, 1.15), a = Golden * i + t.J(.25), r = Reach(u, a);
                var white = k.R() < .16 + .42 * (.5 + .5 * Math.Sin(u * 36));
                Stroke(a, u, r * .46, r, white ? 1.25 : 1.5, .06 + .40 * r, .016 + .14 * r, white, i);
            }

            // Then the boughs, each at its own height and length, its strokes hung along it: the ragged edge.
            var boughs = young ? 21 : 26;
            var turn = k.R() * 6;
            for (var b = 0; b < boughs; b++)
            {
                double u = .90 * Math.Pow((b + .9 * k.R()) / boughs, 1.12);
                turn += Golden + t.J(.5);
                var a = turn;
                var r = Math.Min(1.28 * t.Radius(u), Reach(u, a) * (k.R() < .22 ? 1.18 + .14 * k.R() : .82 + .30 * k.R()));
                double y = t.Y(u) + .075 - .07 * u * u, droop = .55 + .35 * k.R();
                if (b % 3 == 0) k.Limb(On(a, .004, y + .02), On(a, r * .72, y + .02 - r * .72 * droop * .6), .006, .002, t.Bark);
                var loaded = k.R() < .80;
                for (var s = 0; s < 5; s++)
                {
                    // Two at the root, two further out, one at the tip, spread like a hand; the snow lies on top of them.
                    double along = s < 2 ? .42 : s < 4 ? .58 : .70, spread = s == 4 ? 0 : s % 2 == 0 ? -.5 : .5;
                    var side = a + spread * (.80 - .45 * along) + t.J(.08);
                    var white = loaded && (s == 4 ? b % 2 == 0 : s % 2 == b % 2);
                    var at = On(side, r * along, y + (white ? .012 : 0) - r * along * droop * .42);
                    k.Card(at, Tilt(side + t.J(.2), droop + (white ? .12 : .35)), Round(side), .040 + r * (.36 + .10 * k.R()), .011 + (white ? .125 : .095) * r, .16, Stuff.Dry, white ? 0xc3d2e4u : s % 3 == 0 ? t.Mid : t.Deep, white ? t.Snow : s % 2 == 0 ? t.Lit : t.Mid, white ? 1 : .46, TreeKit.Cushion(at, .6), s % 2 == 0);
                }
            }

            for (var j = 0; j < 4; j++)
                k.Card(On(j * 1.6, .008, .965 - .02 * (j % 2)), Tilt(j * 1.6, 2.6), Round(j * 1.6), .10, .015, 0, Stuff.Dry, t.Deep, j == 1 ? t.Snow : t.Mid, j == 1 ? 1 : .1, TreeKit.Cushion(Out(j * 1.6)));
            return k.Shape();
        }

        /// <summary>
        /// Asked for by the owner: the golden aspens of Colorado and Utah, under snow. A pale trunk with black eyes, bare for
        /// its lower third, forking into a round, airy crown of small dry dabs of gold, with snow caught along its top.
        /// </summary>
        public static TreeShape Aspen()
        {
            var k = new TreeKit(9071);
            uint[] pale = { 0xf1ead8, 0xe6dfd0, 0xf7f1e2 }, scar = { 0x2e2a30, 0x3b3438 }, deep = { 0xa85f1c, 0xb86c1f, 0x97541f }, mid = { 0xe09a22, 0xe8a92c, 0xd68a1e }, lit = { 0xffd55c, 0xffcb45, 0xffe07a }, snow = { 0xfff8e8, 0xfffcf2 };
            V lean = new(.035, 1, -.02);
            V Up(double y) => new(lean.X * y * y, y, lean.Z * y * y);
            k.Limb(new V(0, -.06, 0), Up(.52), .020, .014, k.Pick(pale), .05);
            k.Limb(Up(.50), Up(.90), .014, .004, k.Pick(pale), .05);
            for (var i = 0; i < 9; i++)
            {
                // The eyes: short black dashes across the bark, all round it.
                double a = Golden * i, y = .05 + .05 * i, r = .0215 - .010 * y;
                k.Limb(Up(y).AddScaled(Out(a), r).AddScaled(Round(a), -.010), Up(y + .004).AddScaled(Out(a), r).AddScaled(Round(a), .010), .0042, .0022, k.Pick(scar));
            }
            var tips = new System.Collections.Generic.List<V>();
            for (var i = 0; i < 8; i++)
            {
                double a = Golden * i + k.J(.2), y = .36 + .055 * i, l = .19 - .012 * i;
                V from = Up(y), tip = from.AddScaled(new V(Math.Cos(a), 1.05, Math.Sin(a)).Normalize(), l);
                k.Limb(from, tip, .0075, .003, k.Pick(pale));
                tips.Add(tip);
            }
            tips.Add(Up(.86));
            // The crown: loose clouds of leaves round every limb's end, with sky between them.
            for (var c = 0; c < tips.Count; c++)
            {
                double size = c == tips.Count - 1 ? .105 : .125 - .004 * c;
                k.Lump(tips[c], size * .58, size * .52, size * .58, k.Pick(mid), k.Pick(deep), .10, .22, 1, .8);
                for (var i = 0; i < 22; i++)
                {
                    double a = Golden * i + c, v = 1 - 2 * (i + .5) / 22, r = Math.Sqrt(1 - v * v);
                    var dir = new V(r * Math.Cos(a), v, r * Math.Sin(a));
                    var at = tips[c].AddScaled(dir, size * (.55 + .2 * k.R()));
                    var white = v > .35 && k.R() < .42;
                    if (white) at = at.AddScaled(new V(0, 1, 0), .008);
                    var way = new V(dir.X + k.J(.6), dir.Y * .4 - .35 + k.J(.4), dir.Z + k.J(.6)).Normalize();
                    k.Card(at, way, Round(a + k.J(.6)), size * (.55 + .3 * k.R()), size * (.20 + .1 * k.R()), .08, Stuff.Dry, white ? 0xc3d2e4u : k.Pick(v > 0 ? mid : deep), white ? k.Pick(snow) : k.Pick(i % 3 == 0 ? mid : lit), white ? 1 : .05, new V(dir.X, dir.Y + .5, dir.Z).Normalize(), i % 2 == 0);
                }
            }
            return k.Shape();
        }

        static Inks Palette(int option, int breed) => new[,]
        {
            { Fir, Sage, Blue }, { Blue, Fir, Violet }, { Sage, Fir, Blue }, { Fir, Violet, Blue },
            { Fir, Sage, Violet }, { Blue, Violet, Fir }, { Sage, Sumi, Fir }, { Violet, Blue, Fir },
        }[option, breed];

        /// <summary>1. Solid clouds of foliage.</summary>
        static void Puffs(Tree t, int breed)
        {
            t.Trunk(.6, .02);
            if (breed == 0)
            {
                // Rings of round puffs, smaller as they climb.
                t.Heart(.7);
                var turn = 0.0;
                for (var i = 0; i < 7; i++)
                {
                    double u = i / 7.0, r = t.Radius(u), puff = r * .50 + .012;
                    var count = i < 2 ? 7 : i < 4 ? 6 : 5;
                    turn += .5;
                    for (var j = 0; j < count; j++)
                    {
                        var a = turn + 2 * Math.PI * j / count + t.J(.15);
                        var s = puff * (1 + t.J(.18));
                        t.K.Lump(On(a, r - s * .55, t.Y(u) + .02 + t.J(.012)), s, s * .82, s, j % 3 == 0 ? t.Lit : t.Mid, t.Deep, .50, .13, i < 2 ? 2 : 1, .75);
                    }
                }
                t.Tip(t.Lit, .86, .046);
            }
            else if (breed == 1)
            {
                // A few big soft scoops, one on the other, each with its helping of snow.
                const int scoops = 5;
                for (var i = 0; i < scoops; i++)
                {
                    double u = i / (double)scoops, r = t.Radius(u) * 1.02, y = t.Y(u) + .075;
                    t.K.Lump(new V(t.J(.012), y, t.J(.012)), r, .115 - .035 * u, r, i % 2 == 0 ? t.Mid : t.Lit, t.Deep, .30, .10, 2, .85);
                    t.K.Lump(new V(t.J(.02), y + .068 - .02 * u, t.J(.02)), r * .74, .056 - .016 * u, r * .74, t.Snow, 0xb9cbe0, 1, .13, 2, .9);
                }
                t.Tip(t.Lit, .88, .04);
            }
            else
            {
                // Popped all over: small balls, one in four of them snow.
                t.Heart(.84);
                for (var i = 0; i < 92; i++)
                {
                    var u = Math.Pow((i + .5) / 92, 1.18);
                    double r = t.Radius(u), s = .020 + .16 * r + .008 * t.R();
                    var white = t.R() < .27;
                    t.K.Lump(On(Golden * i, r - s * .5, t.Y(u) + t.J(.012)), s, s * .9, s, white ? t.Snow : i % 3 == 0 ? t.Lit : t.Mid, white ? 0xaebfdau : t.Deep, white ? 1 : .22, .08, 1, .75);
                }
                t.K.Lump(new V(0, .955, 0), .025, .045, .025, t.Snow, t.Lit, 1);
            }
        }

        /// <summary>2. Real boughs hung with needle sprays, nearest to TreeGen's own.</summary>
        static void Sprays(Tree t, int breed)
        {
            t.Trunk(.95, .018);
            t.Heart(breed == 2 ? .55 : .5);
            int whorls = breed == 0 ? 11 : breed == 1 ? 10 : 15;
            if (breed == 2) t.Reach *= .74;
            var turn = 0.0;
            for (var i = 0; i < whorls; i++)
            {
                double u = i / (double)whorls, r = t.Radius(u), y = t.Y(u) + .03;
                var count = u < .4 ? 8 : u < .75 ? 7 : 5;
                turn += .42;
                for (var j = 0; j < count; j++)
                {
                    var a = turn + 2 * Math.PI * j / count + t.J(.13);
                    var l = r * (1 + t.J(.13));
                    double fall = breed == 0 ? .28 : breed == 1 ? .55 : .45, sag = breed == 1 ? .38 : .16;
                    V dir = Tilt(a, fall), from = On(a, .006, y);
                    var tip = from.AddScaled(dir, l * .8);
                    t.K.Limb(from, tip, .0055, .002, t.Bark);
                    var light = TreeKit.Cushion(tip, .75);
                    var snow = breed == 0 ? .58 : breed == 1 ? .52 : .72;
                    // The bough's own spray, then two swept back from it.
                    t.K.Card(from.AddScaled(dir, l * .12), dir, Round(a), l * .98, l * .30 + .012, sag, Stuff.Needles, t.Deep, t.Lit, snow, light);
                    for (var s = -1; s <= 1; s += 2)
                        t.K.Card(from.AddScaled(dir, l * .22), Tilt(a + s * .55, fall + .08), Round(a + s * .55), l * .72, l * .21 + .01, sag, Stuff.Needles, t.Deep, s < 0 ? t.Mid : t.Lit, snow, light, breed != 2 || s < 0);
                    // Weeping: curtains hang off the bough.
                    if (breed == 1 && u < .85)
                        for (var h = 0; h < 2; h++)
                            t.K.Card(from.AddScaled(dir, l * (.45 + .33 * h)), new V(Math.Cos(a) * .22, -1, Math.Sin(a) * .22), Round(a), .05 + .22 * r, .016 + .10 * r, 0, Stuff.Needles, t.Mid, t.Deep, .05, TreeKit.Cushion(tip, .1), h == 0);
                }
            }
            for (var j = 0; j < 4; j++) t.K.Card(new V(0, .86, 0), new V(Math.Cos(j * 1.57) * .1, 1, Math.Sin(j * 1.57) * .1), Round(j * 1.57), .15, .022, 0, Stuff.Needles, t.Mid, t.Lit, .3, TreeKit.Cushion(Out(j * 1.57)));
        }

        /// <summary>3. Solid skirts, one over the other.</summary>
        static void Skirts(Tree t, int breed)
        {
            t.Trunk(.5, .021);
            var skirts = breed == 0 ? 6 : 5;
            for (var i = 0; i < skirts; i++)
            {
                double u = i / (double)skirts, r = t.Radius(u), step = (.95 - t.Low) / skirts;
                double top = t.Y(u) + step * 1.42, hem = t.Y(u) - .012;
                top = Math.Min(top, .985);
                // Dark where the skirt above hangs over it.
                var shade = i == skirts - 1 ? t.Mid : t.Deep;
                var inner = i == skirts - 1 ? .004 : t.Radius(u + .25) * .35;
                if (breed == 0) t.K.Skirt(top, inner, hem, r, shade, t.Mid, t.Deep, .90, 7 - i / 2, .20, .3);
                else if (breed == 1)
                {
                    t.K.Skirt(top, inner, hem + .012, r * .88, shade, t.Mid, t.Deep, .30, 6, .10, .2);
                    var tufts = 22 - 3 * i;
                    for (var row = 0; row < 2; row++)
                        for (var j = 0; j < tufts; j++)
                        {
                            var a = 2 * Math.PI * (j + .5 * row) / tufts + t.J(.09);
                            var at = On(a, r * (.62 - .16 * row), hem + .055 + .045 * row);
                            t.K.Card(at, Tilt(a, 1.05), Round(a), .055 + r * (.34 + .1 * t.R()), .012 + r * .15, .12, Stuff.Dab, t.Deep, row == 1 ? t.Lit : t.Mid, row == 1 ? .62 : .2, TreeKit.Cushion(at, .6), j % 2 == 0);
                        }
                }
                else
                {
                    // Snow in a second skirt over the green, fat, hanging lower between the boughs.
                    t.K.Skirt(top - .01, inner, hem - .012, r, t.Mid, t.Lit, t.Deep, .04, 8, .13, .3);
                    t.K.Skirt(top + .006, inner + .008, hem + .042, r * .84, t.Snow, t.Snow, 0x9fb4d2, 1, 5, .34, -.25, 28);
                }
            }
            t.K.Lump(new V(0, .97, 0), .016, .035, .016, breed == 0 ? t.Lit : t.Snow, t.Mid, breed == 0 ? .3 : 1);
        }

        /// <summary>The owner's first combination: 3B's skirts and brushed fringe, with 5A's snow heaped on every tier and
        /// needle sprays showing from under it.</summary>
        static void Laden(Tree t)
        {
            t.Trunk(.5, .021);
            const int skirts = 5;
            var turn = t.R() * 6;
            for (var i = 0; i < skirts; i++)
            {
                double u = i / (double)skirts, r = t.Radius(u), step = (.95 - t.Low) / skirts;
                double top = Math.Min(t.Y(u) + step * 1.42, .985), hem = t.Y(u) - .012;
                var last = i == skirts - 1;
                var inner = last ? .004 : t.Radius(u + .25) * .35;
                double fall = (top - hem) / (r - inner);
                // Where the skirt's cloth is, k of the way from its top to its hem.
                V On_(double a, double k, double lift) => On(a, inner + (r * .88 - inner) * k, top + (hem + .012 - top) * k + lift);
                t.K.Skirt(top, inner, hem + .012, r * .88, last ? t.Mid : t.Deep, t.Mid, t.Deep, 0, 6, .10, .2);
                var tufts = 24 - 3 * i;
                for (var j = 0; j < tufts; j++)
                {
                    var a = 2 * Math.PI * j / tufts + t.J(.09);
                    t.K.Card(On_(a, .62, .012), Tilt(a, 1.05), Round(a), .055 + r * (.36 + .1 * t.R()), .012 + r * .15, .12, Stuff.Dab, t.Deep, j % 3 == 0 ? t.Lit : t.Mid, 0, TreeKit.Cushion(On(a, 1, 0), .6), j % 2 == 0);
                }
                // Heaps between the boughs: uneven, a gap here and there where one has slid off.
                var heaps = i < 2 ? 6 : i < 4 ? 5 : 3;
                turn += .5;
                for (var j = 0; j < heaps; j++)
                {
                    var a = turn + 2 * Math.PI * j / heaps + t.J(.16);
                    var wide = Math.PI * r * .66 / heaps * (1.0 + t.J(.16));
                    var k = last ? .5 : .60 + t.J(.05);
                    for (var s = -1; s <= 1; s++)
                        t.K.Card(On_(a + s * .75 * wide / (r * .7), k + .10, .020), Tilt(a + s * .4, .72 * fall), Round(a + s * .4), .040 + .42 * r, .012 + .13 * r, .16, Stuff.Needles, t.Mid, t.Lit, .2, TreeKit.Cushion(On(a, 1, 0), .8), s == 0);
                    if (t.R() < .13 && !last) continue;
                    t.K.Heap(On_(a, k, .020), a, fall * .8, .026 + .30 * r, wide, .020 + .13 * r, t.Snow, 0x9db3d3, i < 2 ? 2 : 1);
                }
            }
            t.Tip(t.Mid, .87, .036);
            t.K.Heap(new V(.004, .955, 0), 0, .3, .020, .020, .022, t.Snow, 0x9db3d3);
        }

        /// <summary>4. A solid heart under brushed feathers: the two together.</summary>
        static void Feathered(Tree t, int breed)
        {
            t.Trunk(.5, .021);
            t.Heart(breed == 1 ? .74 : .84, .12, breed == 2 ? .35 : .12);
            var strokes = breed == 0 ? 330 : breed == 1 ? 190 : 250;
            for (var i = 0; i < strokes; i++)
            {
                var u = Math.Pow((i + t.R()) / strokes, 1.12);
                double r = t.Radius(u), a = Golden * i + t.J(.2), y = t.Y(u) + .035;
                var at = On(a, r * (breed == 1 ? .42 : .62), y);
                // Every third tier steps out, so the crown keeps its boughs.
                var bough = .5 + .5 * Math.Sin(u * 34);
                if (breed == 0)
                    t.K.Card(at, Tilt(a + t.J(.25), .75 + .25 * t.R()), Round(a), .038 + r * (.32 + .16 * bough), .011 + .062 * r, .2, Stuff.Dab, bough > .5 ? t.Mid : t.Deep, i % 4 == 0 ? t.Lit : t.Mid, .10 + .36 * bough, TreeKit.Cushion(at, .3 + .6 * bough), i % 2 == 0);
                else if (breed == 1)
                    t.K.Card(at, Tilt(a + t.J(.2), .42 + .2 * t.R()), Round(a), .045 + r * (.62 + .16 * bough), .018 + .17 * r, .42, Stuff.Needles, t.Deep, i % 3 == 0 ? t.Lit : t.Mid, .06 + .32 * bough, TreeKit.Cushion(at, .3 + .6 * bough), i % 2 == 0);
                else
                {
                    var white = bough > .42 && t.R() < .72;
                    t.K.Card(at.AddScaled(new V(0, 1, 0), white ? .014 : 0), Tilt(a + t.J(.2), white ? .5 : .85), Round(a), .042 + r * (.36 + .12 * bough), .014 + .10 * r, .25, Stuff.Dab, white ? 0xc7d6e8u : t.Deep, white ? t.Snow : i % 3 == 0 ? t.Lit : t.Mid, white ? 1 : .05, TreeKit.Cushion(at, white ? 1.0 : .3), i % 2 == 0);
                }
            }
            for (var j = 0; j < 4; j++) t.K.Card(new V(0, 1.0, 0), new V(Math.Cos(j * 1.57) * .16, -1, Math.Sin(j * 1.57) * .16), Round(j * 1.57), .14, .02, 0, Stuff.Dab, breed == 2 ? t.Snow : t.Lit, t.Mid, .3, TreeKit.Cushion(Out(j * 1.57)));
        }

        /// <summary>5. Flat shelves of foliage held out on bare limbs.</summary>
        static void Shelves(Tree t, int breed)
        {
            t.Trunk(.93, .024);
            if (breed == 2)
            {
                // Tables: wide thin plates right round the trunk, a slab of snow on each.
                for (var i = 0; i < 7; i++)
                {
                    double u = i / 7.0, r = t.Radius(u) * 1.12, y = t.Y(u) + .03;
                    double ox = t.J(.18) * r, oz = t.J(.18) * r;
                    t.K.Lump(new V(ox, y, oz), r, .026, r * .94, t.Mid, t.Deep, 0, .10, 2, .9);
                    t.K.Lump(new V(ox, y + .024, oz), r * .90, .021, r * .84, t.Snow, 0xa9bedb, 1, .12, 2, .9);
                }
                t.K.Lump(new V(0, .955, 0), .026, .045, .026, t.Snow, t.Mid, 1);
                return;
            }
            var pads = breed == 0 ? 17 : 8;
            for (var i = 0; i < pads; i++)
            {
                double u = i / (double)pads, a = (breed == 0 ? Golden : 2.7) * i + t.J(.3);
                double r = t.Radius(u), y = t.Y(u) + .04, size = breed == 0 ? .042 + .40 * r : .055 + .46 * r;
                var reach = i == pads - 1 ? 0 : Math.Max(0, 1.12 * r - size * (breed == 0 ? .75 : .72));
                var c = On(a, reach, y);
                t.K.Limb(new V(0, y - .055, 0), c.AddScaled(new V(0, 1, 0), -.008), .009, .005, t.Bark);
                if (breed == 0)
                {
                    t.K.Lump(c, size, .024 + .10 * size, size * .8, t.Mid, t.Deep, .40, .14, 2, .9);
                    for (var j = 0; j < 13; j++)
                    {
                        var b = 2 * Math.PI * j / 13 + t.J(.15);
                        var at = c.AddScaled(Out(b), size * .55).AddScaled(new V(0, 1, 0), .012);
                        t.K.Card(at, Tilt(b, .22), Round(b), size * .72, size * .24, .22, Stuff.Needles, t.Mid, t.Lit, .34, Out(b).AddScaled(new V(0, 1, 0), 1.3), j % 2 == 0);
                    }
                }
                else
                {
                    // Clipped domes, flat underneath.
                    t.K.Lump(c.AddScaled(new V(0, 1, 0), .012), size, .062 + .12 * size, size * .92, i % 2 == 0 ? t.Mid : t.Lit, t.Deep, .36, .07, 2, .95);
                    for (var j = 0; j < 3; j++) t.K.Lump(c.AddScaled(Out(j * 2.1 + a), size * .55).AddScaled(new V(0, 1, 0), -.004), size * .55, .045, size * .5, t.Mid, t.Deep, .3, .08, 1, .9);
                }
            }
            if (breed == 0) for (var j = 0; j < 6; j++) t.K.Card(new V(0, .90, 0), Tilt(j * 1.05, -.8), Round(j * 1.05), .10, .025, .2, Stuff.Needles, t.Mid, t.Lit, .3, TreeKit.Cushion(Out(j * 1.05), 1));
            else t.Tip(t.Lit, .87, .055);
        }

        /// <summary>6. Laid on with a palette knife: hard flat planes.</summary>
        static void Knife(Tree t, int breed)
        {
            t.Trunk(.5, .021);
            var turn = 0.0;
            int tiers = breed == 0 ? 9 : breed == 1 ? 7 : 6;
            t.Heart(.55);
            for (var i = 0; i < tiers; i++)
            {
                double u = i / (double)tiers, r = t.Radius(u), y = t.Y(u);
                var count = breed == 0 ? (u < .5 ? 9 : 7) : breed == 1 ? 9 : 6;
                turn += .37;
                for (var j = 0; j < count; j++)
                {
                    var a = turn + 2 * Math.PI * j / count + t.J(.12);
                    var wide = Math.PI * r / count;
                    if (breed == 0)
                    {
                        t.K.Slab(On(a, r * .12, y + .075), On(a, r * (1 + t.J(.1)), y - .035), Round(a), wide * 1.05, .020, j % 3 == 0 ? t.Lit : t.Mid);
                        if (t.R() < .62) t.K.Slab(On(a, r * .22, y + .088), On(a + t.J(.1), r * .78, y + .012), Round(a), wide * .72, .018, t.Snow);
                    }
                    else if (breed == 1)
                    {
                        // Upright splinters, leaning in, like a crown of slate.
                        var tall = .20 - .07 * u;
                        t.K.Slab(On(a, r * 1.02, y - .03 + t.J(.015)), On(a, r * .30, y + tall), Round(a), wide * 1.15, .026, j % 4 == 0 ? t.Lit : j % 4 == 2 ? t.Deep : t.Mid, .25, .12);
                        if (j % 2 == 0) t.K.Slab(On(a + .1, r * .82, y + tall * .30), On(a + .1, r * .36, y + tall * .92), Round(a), wide * .62, .022, t.Snow, .2, .12);
                    }
                    else
                    {
                        // A handful of big pulls, each dragging its snow behind it.
                        t.K.Slab(On(a, r * .05, y + .115), On(a, r * 1.06, y - .025), Round(a), wide * 1.0, .032, j % 2 == 0 ? t.Mid : t.Lit, .92, .3);
                        t.K.Slab(On(a, r * .08, y + .140), On(a + t.J(.12), r * (.66 + .2 * t.R()), y + .036), Round(a), wide * .84, .026, t.Snow, .8, .4);
                    }
                }
            }
            t.K.Slab(new V(0, .84, 0), new V(0, 1.0, 0), new V(1, 0, 0), .022, .022, t.Lit, .2, 0);
            t.K.Slab(new V(0, .84, 0), new V(0, 1.0, 0), new V(0, 0, 1), .022, .022, t.Snow, .2, 0);
        }

        /// <summary>7. Laid on wet, or nearly dry.</summary>
        static void Washes(Tree t, int breed)
        {
            t.Trunk(breed == 1 ? .97 : .5, breed == 1 ? .015 : .019);
            if (breed != 1) t.Heart(.74, .06, breed == 0 ? .1 : 0);
            var pools = breed == 0 ? 118 : breed == 1 ? 74 : 240;
            for (var i = 0; i < pools; i++)
            {
                var u = Math.Pow((i + t.R()) / pools, 1.15);
                double r = t.Radius(u), a = Golden * i + t.J(.2), y = t.Y(u);
                if (breed == 0)
                {
                    // Pools lying on the slope of the crown, pale ones over dark.
                    var white = t.R() < .22;
                    var at = On(a, r * .62, y + .075 - .07 * u * u);
                    var size = .70 + .65 * t.R();
                    t.K.Card(at, Tilt(a + t.J(.4), 1.15 + t.J(.45)), Round(a + t.J(.35)), (.085 + .55 * r) * size, (.030 + .28 * r) * size, .1, Stuff.Wash, white ? t.Snow : i % 3 == 0 ? t.Deep : t.Mid, white ? 0xdfe8f0u : i % 4 == 1 ? 0x5f8aa6u : i % 2 == 0 ? t.Lit : t.Mid, white ? 1 : .10, TreeKit.Cushion(at, .6), i % 2 == 0);
                }
                else if (breed == 1)
                {
                    // A few flat pulls of ink to each side with the paper left between them.
                    var at = On(a, r * .04, y + .03);
                    t.K.Card(at, Tilt(a, .42), Round(a), r * (1.02 + t.J(.12)), .014 + .22 * r, .16, Stuff.Dry, t.Deep, i % 3 == 1 ? t.Mid : t.Lit, 0, TreeKit.Cushion(On(a, 1, 0), .4));
                    if (i % 3 == 0) t.K.Card(at.AddScaled(new V(0, 1, 0), .022), Tilt(a, .36), Round(a), r * .92, .012 + .24 * r, .16, Stuff.Dry, t.Snow, t.Snow, 1, TreeKit.Cushion(On(a, 1, 0), 1));
                }
                else
                {
                    var at = On(a, r * .52, y + .075 - .07 * u * u);
                    // Snow gathers on every other ledge of boughs, and lies a little proud of the green.
                    var ledge = .5 + .5 * Math.Sin(u * 36);
                    var white = t.R() < .14 + .40 * ledge;
                    if (white) at = at.AddScaled(Out(a), .006).AddScaled(new V(0, 1, 0), .010);
                    t.K.Card(at, Tilt(a + t.J(.15), white ? 1.25 : 1.45), Round(a), .07 + (white ? .40 : .46) * r, .016 + (white ? .155 : .13) * r, .05, Stuff.Dry, white ? 0xc3d2e4u : i % 3 == 0 ? t.Mid : t.Deep, white ? t.Snow : i % 2 == 0 ? t.Lit : t.Mid, white ? 1 : .46, TreeKit.Cushion(at, .5), i % 2 == 0);
                }
            }
            // The leader: a point under the last few strokes.
            t.Tip(breed == 1 ? t.Deep : t.Mid, breed == 1 ? .90 : .85, breed == 1 ? .018 : .034);
            for (var j = 0; j < 4; j++)
                t.K.Card(On(j * 1.6, .010, .965 - .02 * (j % 2)), Tilt(j * 1.6, 2.6), Round(j * 1.6), .10, .017, 0, breed == 0 ? Stuff.Wash : Stuff.Dry, t.Deep, j == 1 ? t.Snow : t.Mid, j == 1 ? 1 : .1, TreeKit.Cushion(Out(j * 1.6)));
        }

        /// <summary>8. Drawn in long turning strokes, after Van Gogh's cypresses.</summary>
        static void Swirls(Tree t, int breed)
        {
            t.Trunk(.5, .021);
            if (breed == 1)
            {
                // One broad solid ramp winding up to the tip, the snow lying on it.
                t.Heart(.55);
                const double turns = 5.5;
                foreach (var snow in new[] { false, true })
                {
                    var white = snow;
                    double At(double s) => 2 * Math.PI * turns * s;
                    double Out_(double s) => t.Radius(s * .97);
                    t.K.Ribbon(110, s => On(At(s), Out_(s) * (white ? .52 : .56), t.Y(s * .97) + (white ? .046 : .03)),
                        s => Tilt(At(s), white ? .52 : .62), s => Out_(s) * (white ? .34 : .50) * Math.Min(1, 14 * s + .2), Stuff.Soft,
                        white ? t.Snow : t.Mid, white ? t.Snow : t.Lit, white ? 1 : .05, s => new V(Math.Cos(At(s)), 1.1, Math.Sin(At(s))));
                }
                t.K.Lump(new V(0, .95, 0), .018, .05, .018, t.Snow, t.Lit, 1);
                return;
            }
            t.Heart(.78, .08);
            var strands = breed == 0 ? 74 : 66;
            for (var i = 0; i < strands; i++)
            {
                double u0 = .78 * Math.Pow((i + .5) / strands, 1.05), a0 = Golden * i, rise = .24 + .12 * t.R();
                double turn = breed == 0 ? 1.15 + t.J(.3) : 0, wave = breed == 0 ? .10 : .20, phase = t.R() * 6;
                double U(double s) => Math.Min(.99, u0 + rise * s);
                double A(double s) => a0 + turn * s + wave * Math.Sin(7 * s + phase);
                // A flame swells at the hip and licks off the crown at the end of each stroke.
                double Rr(double s) => t.Radius(U(s)) * (breed == 0 ? .92 + .26 * s * s : .90 + .10 * Math.Sin(6 * s + phase)) + .006;
                var white = t.R() < .2;
                double wide = (breed == 0 ? .010 : .008) + .11 * t.Radius(u0);
                t.K.Ribbon(8, s => On(A(s), Rr(s), t.Y(U(s)) - .02), s => Round(A(s)).AddScaled(new V(0, 1, 0), -.25 * Math.Sign(turn + .001)).Normalize(), s => wide, breed == 0 ? Stuff.Dab : Stuff.Dry,
                    white ? 0xd5e0ecu : t.Deep, white ? t.Snow : i % 3 == 0 ? t.Lit : t.Mid, white ? 1 : .08, s => TreeKit.Cushion(On(A(s), 1, 0), .45));
            }
            for (var j = 0; j < 3; j++) t.K.Card(new V(0, .82, 0), new V(Math.Cos(j * 2.1) * .08, 1, Math.Sin(j * 2.1) * .08), Round(j * 2.1), .19, .024, 0, Stuff.Dab, t.Mid, t.Lit, .2, TreeKit.Cushion(Out(j * 2.1)));
        }
    }
}
