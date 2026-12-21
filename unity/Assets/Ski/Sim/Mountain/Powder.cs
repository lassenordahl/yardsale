using System;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// powder.mjs bakePowder: how deep the loose snow is, everywhere on the core, in one baked grid that both the rider
    /// and the ground shader read. Broad drifts from smooth noise; hollows fill, ridges and steeps are scoured.
    /// </summary>
    public sealed class Powder
    {
        public const double PowderMax = 0.7; // metres of loose snow at the deepest
        public const int Size = 192;

        public readonly byte[] Data = new byte[Size * Size];
        public readonly double Min, Max, Span;

        static double Hash(int ix, int iz, int seed)
        {
            var h = unchecked(ix * 374761393 + iz * 668265263 + (int)(seed * 2246822519L));
            h = JsMath.Imul(h ^ (int)((uint)h >> 13), 1274126177);
            return (uint)(h ^ (int)((uint)h >> 16)) / 4294967295.0;
        }

        static double Fade(double t) => t * t * (3 - 2 * t);

        static double Noise(double x, double z, int seed)
        {
            var ix = (int)Math.Floor(x);
            var iz = (int)Math.Floor(z);
            double fx = Fade(x - ix), fz = Fade(z - iz);
            double a = Hash(ix, iz, seed), b = Hash(ix + 1, iz, seed), c = Hash(ix, iz + 1, seed), d = Hash(ix + 1, iz + 1, seed);
            return a + (b - a) * fx + (c - a + (a - b + d - c) * fx) * fz;
        }

        /// <summary>Bake over [min, max] in x and z (mountain units); surface(mx, mz) is the ground height.</summary>
        public Powder(Func<double, double, double> surface, double min, double max, int seed = 178)
        {
            Min = min;
            Max = max;
            Span = max - min;
            var d = Span / Size;
            for (var j = 0; j < Size; j++)
            {
                var z = min + (j + 0.5) * d;
                for (var i = 0; i < Size; i++)
                {
                    var x = min + (i + 0.5) * d;
                    // Broad drifts: two scales of smooth noise.
                    var drift = 0.65 * Noise(x * 0.55, z * 0.55, seed) + 0.35 * Noise(x * 1.7 + 9, z * 1.7 - 4, seed + 1);
                    // The ground's shape, over a few cells: hollows collect, ridges shed.
                    var e = d * 2.5;
                    var h = surface(x, z);
                    double hx0 = surface(x - e, z), hx1 = surface(x + e, z), hz0 = surface(x, z - e), hz1 = surface(x, z + e);
                    var hollow = (hx0 + hx1 + hz0 + hz1 - 4 * h) / (e * e); // + in a dip
                    var steep = JsMath.Hypot(hx1 - hx0, hz1 - hz0) / (2 * e);
                    var depth = 0.12 + 0.62 * Fade(Math.Min(1, Math.Max(0, (drift - 0.28) / 0.5)));
                    depth += Math.Max(-0.2, Math.Min(0.25, hollow * 0.045));
                    depth *= 1 - 0.55 * Fade(Math.Min(1, Math.Max(0, (steep - 0.75) / 0.6))); // sloughs off the steepest faces
                    Data[j * Size + i] = (byte)JsMath.Round(255 * Math.Min(1, Math.Max(0.06, depth / PowderMax)));
                }
            }
        }

        /// <summary>Loose snow at (mx, mz) in metres, bilinear over the baked grid.</summary>
        public double DepthAt(double mx, double mz)
        {
            var u = Math.Min(Size - 1.001, Math.Max(0, (mx - Min) / Span * Size - 0.5));
            var v = Math.Min(Size - 1.001, Math.Max(0, (mz - Min) / Span * Size - 0.5));
            int i = (int)u, j = (int)v;
            double fu = u - i, fv = v - j;
            var k = j * Size + i;
            var a = Data[k] + (Data[k + 1] - Data[k]) * fu;
            var b = Data[k + Size] + (Data[k + Size + 1] - Data[k + Size]) * fu;
            return (a + (b - a) * fv) / 255 * PowderMax;
        }
    }
}
