using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    /// <summary>
    /// Beyond the web game, asked for by the owner ("why do tree forests feel like a disc ... like Colorado and Utah"):
    /// where trees grow and which. It reads the land, not the distance from anywhere: a ragged treeline that climbs the
    /// ridges and drops in the hollows, closed woods broken by meandering glades, nothing where it is steep, spruce and
    /// fir on the shady sides, stone pine and wind-bent spruce near the treeline, and groves of golden aspen on the sunny
    /// middle slopes. The resort and the tiles below it ask the same field.
    /// </summary>
    public static class Woods
    {
        const double M = Units.Metre;
        /// <summary>The middle of the treeline (units): two thirds of the way up the mountain, higher on the sunny side.</summary>
        public const double Line = Massif.Floor + 45;

        /// <summary>How many of the ground's points (a metre or so apart) have a tree where a wood is thickest.</summary>
        const double Share = .27;

        static double Smooth(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }

        /// <summary>How far a slope faces the sun, -1 to 1 (nx, nz of its normal).</summary>
        static double Sunny(double nx, double nz) => Math.Max(-1, Math.Min(1, 1.9 * (.9 * nx - .44 * nz)));

        /// <summary>How thick the wood is at (x, z) (units), 0 to 1, on ground y high whose normal is n; <paramref name="gold"/> how far it is aspen.</summary>
        public static double At(double x, double z, double y, double nx, double ny, double nz, out double gold, out double edge)
        {
            double u = x / M, v = z / M;
            double wu = u + 55 * Country.Noise(u, v, 140, 11), wv = v + 55 * Country.Noise(u, v, 140, 12);
            double big = Country.Noise(wu, wv, 210, 13), mid = Country.Noise(wu, wv, 78, 14), fine = Country.Noise(u, v, 23, 15), sun = Sunny(nx, nz);
            edge = Smooth((Line + 9 * big + 5 * mid + 2 * fine + 2.5 * sun - y) / 8);
            gold = 0;
            if (edge <= 0) return 0;
            var body = Smooth((.6 * big + .62 * mid + .3 * fine + .16) / .5);
            var glade = Smooth((Math.Abs(Country.Noise(wu, wv, 105, 16)) - .05) / .11); // lanes that wander as slide paths do
            var steep = Smooth((ny - .62) / .13);
            var floor = .45 + .55 * Smooth((y - Massif.Floor - 1) / 3);
            var up = (y - Massif.Floor) / (Line - Massif.Floor);
            gold = Smooth((Country.Noise(wu, wv, 165, 17) + .42 * sun - 1.1 * Math.Abs(up - .38) + .16) / .16);
            return edge * body * glade * steep * floor;
        }

        static double Hash(double x, double z, int k)
        {
            unchecked
            {
                var h = (uint)(int)Math.Floor(x * 4096) * 374761393u + (uint)(int)Math.Floor(z * 4096) * 668265263u + (uint)k * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / 4294967296.0;
            }
        }

        /// <summary>The tree there, if one grows: <paramref name="share"/> of such points have one where the wood is thickest.</summary>
        public static bool Grows(double x, double z, double y, double nx, double ny, double nz, double share, out Tree tree, double also = 0)
        {
            tree = default;
            var dice = Hash(x, z, 1);
            if (dice > share + .004) return false;
            var thick = At(x, z, y, nx, ny, nz, out var gold, out var edge);
            thick = Math.Max(thick, also);
            // A lone one now and then outside the woods, below the treeline.
            var lone = ny > .7 ? .004 * edge : 0;
            if (dice > share * Math.Pow(thick, 1.25) + lone) return false;
            double r = Hash(x, z, 2), size = Hash(x, z, 3), turn = Hash(x, z, 4);
            TreeForm form;
            double h;
            if (r < gold * .93) { form = TreeForm.Aspen; h = .42 + .24 * size; }
            else
            {
                r = Hash(x, z, 5);
                if (edge < .75)
                {
                    form = r < .42 ? TreeForm.Wind : r < .74 ? TreeForm.Young : r < .9 ? TreeForm.Pine : TreeForm.Mature;
                    h = (form == TreeForm.Mature ? .36 : form == TreeForm.Young ? .19 : .29) + .13 * size;
                }
                else
                {
                    form = r < .55 ? TreeForm.Mature : r < .82 ? TreeForm.Young : r < .95 ? TreeForm.Pine : TreeForm.Larch;
                    h = form == TreeForm.Young ? .22 + .18 * size : .46 + .30 * size;
                }
            }
            var vary = 2 * turn - 1;
            tree = new Tree
            {
                X = x, Y = y, Z = z, H = h, Form = form, Yaw = form == TreeForm.Wind ? -1.04 + .35 * (turn - .5) : 40 * turn,
                Light = Math.Min(1, .4 + .55 * Math.Max(0, .9 * nx + .81 * ny - .44 * nz)), Dx = -nx / ny, Dz = -nz / ny,
                Width = form == TreeForm.Mature ? 1.1 + .17 * vary : 1 + .11 * vary, Sink = form is TreeForm.Larch or TreeForm.Aspen ? .045 : .085,
            };
            return true;
        }

        /// <summary>A tile's trees: on its points (positions, normals, snow, groom as Trees.Stands takes them).</summary>
        public static void Stands(float[] p, float[] n, float[] snow, float[] groom, List<Tree> into, Func<double, double, double> also = null)
        {
            var count = p.Length / 3;
            float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
            for (var i = 0; i < count; i++) { maxX = Math.Max(maxX, p[3 * i]); maxZ = Math.Max(maxZ, p[3 * i + 2]); }
            for (var i = 0; i < count; i++)
                if (groom[4 * i + 2] <= 0 && p[3 * i] != maxX && p[3 * i + 2] != maxZ && snow[i] >= .05
                    && Grows(p[3 * i], p[3 * i + 2], p[3 * i + 1], n[3 * i], n[3 * i + 1], n[3 * i + 2], Share, out var tree, also?.Invoke(p[3 * i], p[3 * i + 2]) ?? 0)) into.Add(tree);
        }

        /// <summary>The resort's own trees, on a loosened grid as fine as the tiles'.</summary>
        public static List<Tree> PlantCore(Func<double, double, double> height, Func<double, double, bool> closed, double reach)
        {
            const double step = 1 / 6.0;
            var result = new List<Tree>();
            var n = (int)(reach / step);
            for (var j = -n; j < n; j++)
                for (var i = -n; i < n; i++)
                {
                    double x = (i + Hash(i, j, 6)) * step, z = (j + Hash(i, j, 7)) * step;
                    if (Hash(x, z, 1) > Share + .004) continue;
                    var y = height(x, z);
                    if (y > Line + 11) continue; // none on the summit crest
                    const double e = .12;
                    double nx = height(x - e, z) - height(x + e, z), nz = height(x, z - e) - height(x, z + e), l = Math.Sqrt(nx * nx + nz * nz + 4 * e * e);
                    if (Grows(x, z, y, nx / l, 2 * e / l, nz / l, Share, out var tree) && !closed(x, z)) result.Add(tree);
                }
            return result;
        }
    }
}
