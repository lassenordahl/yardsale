using System;
using System.Collections.Generic;

namespace Ski.Sim.Mountain
{
    /// <summary>A landform site.</summary>
    public sealed class Site
    {
        public int Id;
        public string Name;
        public double Size, Zoom;
        public uint Seed;
        public double D, U, Tilt, X, Z, S, C, Base;
        /// <summary>How steeply the ground falls away here: .73 on the baseline's cone.</summary>
        public double Fall = .73;
    }

    /// <summary>A site near a point, in its own frame.</summary>
    public struct Local
    {
        public Site Site;
        public double T, Q, W, Climate;
    }

    /// <summary>Bed (rock or ground) and snow depth at a point.</summary>
    public struct Layers
    {
        public double Bed, Depth, Tone;
        public Layers(double bed, double depth, double tone) { Bed = bed; Depth = depth; Tone = tone; }
    }

    /// <summary>Remembers what <see cref="Winter.LayersAt"/> answered for a land at a point.</summary>
    public interface ILayerBook
    {
        bool Read(double land, double x, double z, out Layers layers);
        void Write(double land, double x, double z, in Layers layers);
    }

    /// <summary>
    /// The winter terrain function: <c>winter(seed)</c> = snowSurface(extendSurface(g, original,
    /// fbm), noise, fbm, 'winter'). Mountain units, doubles. <see cref="Grade"/> is
    /// extendSurface's <c>surface</c> (exposed as <c>H.grade</c>), <see cref="Surface"/> is the returned function
    /// <c>H(x, z)</c>, <see cref="LayersAt"/> is <c>H.layers</c>, <see cref="RawLayers"/> is <c>H.rawLayers</c>.
    /// Not thread-safe: it caches knots.
    /// </summary>
    public sealed partial class Winter
    {
        // the ground
        const double GHeight = 4.81, GRadius = 3.49, GSharp = 1.34, GRough = 0.46, GScale = 0.6;
        const int Octaves = 5;

        public readonly double WorldSeed;
        readonly int seed;      // g.seed | 0
        readonly int gSeed;     // g.seed as used by ^ (ToInt32)

        /// <summary>The land under it all, in the place of the baseline's cone, or null (the baseline's mountain).</summary>
        public readonly Massif Land;

        public Winter(double worldSeed = 178, bool ridges = false)
        {
            WorldSeed = worldSeed;
            if (ridges) Land = new Massif(worldSeed);
            seed = Maths.ToInt32(worldSeed);
            gSeed = seed;
            core = .31 * GRadius;
            width = .38 * GRadius;
            ExtendSurfaceInit();
            SnowSurfaceInit();
        }

        // ---- hash, noise, fbm, original ----

        public double H32(int i, int j, int o)
        {
            unchecked
            {
                var h = i * 374761393 + j * 668265263 + (seed * 31 + o) * (int)2246822519u;
                h = (h ^ (int)((uint)h >> 13)) * 1274126177;
                return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296.0;
            }
        }

        public double Noise(double x, double y, int o)
        {
            double i = Math.Floor(x), j = Math.Floor(y), fx = x - i, fy = y - j, u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
            int ii = Maths.ToInt32(i), jj = Maths.ToInt32(j), i1 = Maths.ToInt32(i + 1), j1 = Maths.ToInt32(j + 1);
            double a = H32(ii, jj, o), b = H32(i1, jj, o), c = H32(ii, j1, o), d = H32(i1, j1, o);
            return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        }

        public double Fbm(double x, double y)
        {
            double s = 0, a = .5, f = 1, n = 0;
            for (var o = 0; o < Octaves; o++) { s += a * Noise(x * f, y * f, o); n += a; a *= .5; f *= 2; }
            return s / n * 2 - 1;
        }

        public double Original(double x, double z)
        {
            double r = Maths.Hypot(x, z) / GRadius, shape = r < 1 ? Maths.Pow(1 - r, GSharp) : 0;
            var h = GHeight * shape * (1 + GRough * Fbm(x * GScale + 7.3, z * GScale - 2.1));
            h = Maths.Max(0, h);
            return h;
        }

        internal static double Ease(double v)
        {
            var t = Maths.Min(1, Maths.Max(0, v));
            return t * t * (3 - 2 * t);
        }

        static double G(double n) => Maths.Exp(-n * n);
    }
}
