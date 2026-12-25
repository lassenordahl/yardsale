using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    public enum TreeForm { Mature, Young, Wind, Pine, Larch, Aspen }

    /// <summary>A planted tree (trees.mjs treeSite): where, how tall, its form and how it sits on the slope.</summary>
    public struct Tree
    {
        public double X, Y, Z, H, Yaw, Light, Dx, Dz, Width, Sink;
        public TreeForm Form;
        /// <summary>Sticks, brush and buried tops (debris.mjs): nothing to run into.</summary>
        public bool Debris;
    }

    /// <summary>trees.mjs: the forest's placement rules (the meshes are drawn by the game).</summary>
    public static class Trees
    {
        static double Hash(double x, double z, double k)
        {
            var n = Math.Sin(x * 87.2 + z * 143.7 + k * 19.03) * 48974.31;
            return n - Math.Floor(n);
        }

        /// <summary>World-space patches cross tile edges. Prefer wind-shaped crowns on exposed shoulders.</summary>
        public static Tree Site(double x, double y, double z, double original, double yaw, double light, double dx, double dz)
        {
            double r = Hash(x, z, 178), u = Hash(x, z, 179), species = Hash(x, z, 452);
            var exposed = JsMath.Max(0, JsMath.Min(1, .41 + .22 * y + .25 * Math.Cos(2 * x - z)));
            var patch = Math.Sin(1.54 * x + Math.Cos(2 * z)) * Math.Sin(2.1 * z + .6 * x);
            var copse = .5 + .5 * Math.Cos(x * 2.6 + Math.Sin(z * 2.2) + z * .5);
            var larch = .055 + .20 * copse * (1 - exposed) + .045 * light;
            var pine = .075 + .17 * (1 - copse) + .09 * exposed;
            var form = TreeForm.Mature;
            var h = .32 + .105 * u;
            if (species < larch)
            {
                form = TreeForm.Larch;
                h = .265 + .142 * u;
            }
            else if (species < larch + pine)
            {
                form = TreeForm.Pine;
                h *= .82;
            }
            else if (r < .115 + .39 * exposed)
            {
                form = TreeForm.Wind;
                h = .235 + .103 * u;
                yaw = -1.04 + .35 * (u - .5);
            }
            else if (r < .41 + .21 * exposed + .14 * patch)
            {
                form = TreeForm.Young;
                h = .145 + .105 * u;
            }
            h = JsMath.Min(h, original * 1.14);
            var variation = Math.Sin(85 * x + 37 * z);
            var width = form == TreeForm.Mature ? 1.13 + .20 * variation : 1 + .11 * variation;
            var sink = form == TreeForm.Larch ? .045 : .085 + .023 * variation;
            return new Tree { X = x, Y = y, Z = z, H = h, Yaw = yaw, Light = light, Dx = dx, Dz = dz, Form = form, Width = width, Sink = sink };
        }

        public static List<Tree> PlantCore(List<TreeSite> sites, Func<double, double, double> height, Placements.Blocked excluded, Chute.Site chute)
        {
            var result = new List<Tree>();
            foreach (var s in sites)
            {
                double x = s.X, z = s.Z, h = s.Scale;
                if (Chute.InIce(x, z, chute) || excluded(x, z, .14)) continue;
                var d = .12 * h;
                var dx = (height(x + d, z) - height(x - d, z)) / (2 * d);
                var dz = (height(x, z + d) - height(x, z - d)) / (2 * d);
                result.Add(Site(x, height(x, z), z, h, s.Yaw, s.Light, dx, dz));
            }
            return result;
        }

        /// <summary>trees.mjs stands: sparse stands on a streamed tile's supported, snow-covered vertices.</summary>
        public static void Stands(float[] p, float[] n, float[] snow, float[] groom, List<Tree> result)
        {
            var count = p.Length / 3;
            float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
            for (var i = 0; i < count; i++) { maxX = Math.Max(maxX, p[3 * i]); maxZ = Math.Max(maxZ, p[3 * i + 2]); }
            for (var i = 0; i < count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2];
                if (groom != null && groom[4 * i + 2] > 0) continue;
                if (p[3 * i] == maxX || p[3 * i + 2] == maxZ || n[3 * i + 1] < .67 || snow[i] < .06) continue;
                var patch = Math.Sin(1.3 * x + .5 * z) + Math.Cos(.95 * z - .4 * x);
                if (patch < .2) continue;
                var hash = Math.Sin(57.17 * x + 98.71 * z) * 37211.21;
                var u = hash - Math.Floor(hash);
                if (u > .075) continue;
                var light = .4 + .55 * JsMath.Max(0, .9 * n[3 * i] + .81 * n[3 * i + 1] - .44 * n[3 * i + 2]);
                result.Add(Site(x, p[3 * i + 1], z, .31 + 1.8 * u, hash, JsMath.Min(1, light), -n[3 * i] / n[3 * i + 1], -n[3 * i + 2] / n[3 * i + 1]));
            }
        }

        static double ShadowWidth(TreeForm f) => f switch
        {
            TreeForm.Mature => .21, TreeForm.Wind => .21, TreeForm.Young => .16, TreeForm.Larch => .145, TreeForm.Aspen => .17, _ => .245,
        };

        static double Saturate(double x) => JsMath.Max(0, JsMath.Min(1, x));

        /// <summary>trees.mjs contacts: the tree contact-shadow map (n x n bytes, 1/64 unit a pixel, centred on cx, cz).</summary>
        public static byte[] Contacts(List<Tree> sites, int n = 4096, double cx = 0, double cz = 0, byte[] pixels = null)
        {
            const double step = 1 / 64.0;
            pixels ??= new byte[n * n];
            foreach (var t in sites)
            {
                double x = t.X, z = t.Z, h = t.H, sx = t.Dx, sz = t.Dz;
                var reach = (int)Math.Ceiling(.54 * h / step);
                int X = (int)Math.Floor((x - cx) / step + n / 2.0), Z = (int)Math.Floor((z - cz) / step + n / 2.0);
                var width = ShadowWidth(t.Form);
                for (var j = Z - reach; j <= Z + reach; j++)
                    for (var i = X - reach; i <= X + reach; i++)
                    {
                        if (i < 0 || i >= n || j < 0 || j >= n) continue;
                        double dx = (i + .5 - n / 2.0) * step + cx - x, dz = (j + .5 - n / 2.0) * step + cz - z;
                        double u = (-.898 * dx + .439 * dz) / h, v = Math.Abs(.439 * dx + .898 * dz) / h;
                        var relief = JsMath.Max(-.08, JsMath.Min(.12, (sx * dx + sz * dz) / h));
                        var k = 2.2 * u + relief;
                        var w = u > 0 ? (t.Form == TreeForm.Larch ? .42 : .69) * Saturate((width - .15 * k - v) * 12) * Saturate((1.04 - k) * 7) * Saturate((.5 - u) * 12) : 0;
                        var contact = JsMath.Pow(Saturate(1 - JsMath.Hypot(dx, dz) / (h * width)), .7);
                        var value = (byte)JsMath.Round(255 * JsMath.Max(w, contact));
                        if (value > pixels[j * n + i]) pixels[j * n + i] = value;
                    }
            }
            return pixels;
        }
    }
}
