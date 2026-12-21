using System;
using System.Text.RegularExpressions;

namespace Ski.Sim.Mountain
{
    /// <summary>terrain.mjs: the seed parser and regenerate(buffer, seed), which fills the core grid's heights and snow.</summary>
    public static class Terrain
    {
        public static double ParseSeed(string value)
        {
            if (value == null) return 178;
            if (!Regex.IsMatch(value, @"^-?\d+$")) throw new ArgumentException("Expected a 32-bit integer mountain seed");
            if (!double.TryParse(value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var n)
                || n < -2147483648d || n > 4294967295d)
                throw new ArgumentException("Expected a 32-bit integer mountain seed");
            return n;
        }

        /// <summary>
        /// Reuse only the common grid axis (data[0..n)). The original patch sampled Float32 corners, its extensions
        /// double-precision lattice points, then applied powder to eligible corners before refining the four-face cells.
        /// <paramref name="data"/> is the winter.bin layout: axis, then heights, then snow (see <see cref="CoreGrid"/>).
        /// </summary>
        public static float[] Regenerate(float[] data, double seed, Winter H = null, int rowStart = 0, int rowEnd = CoreGrid.N)
        {
            const int n = CoreGrid.N;
            var count = CoreGrid.Vertices;
            if (data.Length != n + 2 * count) throw new ArgumentException("Incomplete mountain grid");
            H ??= new Winter(seed);
            var powder = H.PowderSite;
            const double step = 9.0 / 105;
            double Coord(double x)
            {
                var i = JsMath.Round((x + 4.5) / step);
                return i >= 0 && i <= 105 ? x : i * step - 4.5;
            }
            void Store(int i, Layers l)
            {
                data[n + i] = (float)(l.Bed + l.Depth);
                data[n + count + i] = (float)l.Depth;
            }
            for (var j = rowStart; j < rowEnd; j++)
                for (var i = 0; i < n; i++)
                {
                    double x = data[i], z = data[j];
                    var a = H.RawLayers(Coord(x), Coord(z));
                    if (JsMath.Hypot(x - powder.X, z - powder.Z) < 5 && (double)(float)a.Depth >= .025 && PowderEligible(H, x, z, powder))
                    {
                        var b = H.LayersAt(x, z);
                        if ((float)b.Depth != (float)a.Depth) a = b;
                    }
                    Store(j * n + i, a);
                    if (i < n - 1 && j < n - 1)
                        Store(n * n + j * (n - 1) + i, H.LayersAt(JsMath.Fround((x + data[i + 1]) / 2), JsMath.Fround((z + data[j + 1]) / 2)));
                }
            return data;
        }

        static bool PowderEligible(Winter H, double x, double z, Site powder)
        {
            foreach (var local in H.Nearby(x, z))
                if (local.Site.Seed == powder.Seed && Winter.PowderWeight(local.T, local.Q) > 0) return true;
            return false;
        }
    }
}
