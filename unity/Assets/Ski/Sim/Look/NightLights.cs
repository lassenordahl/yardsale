using System;
using System.Collections.Generic;
using Ski.Sim.Paint;

namespace Ski.Sim.Look
{
    /// <summary>
    /// lights.mjs nightLights, the geometry: a pool of light draped on the snow under each bank of lamps (longer across
    /// the piste than along it: the bank is a row), with a fall-off from 1 at the middle to 0 at the rim; the glows at the
    /// lamp heads, a faint haze over each pool, and the cabin windows. Mountain units.
    /// </summary>
    public static class NightLights
    {
        public const int Sectors = 28, Rings = 7;
        /// <summary>lights.mjs: sprite sizes (units across) and strengths of the heads, the haze and the windows.</summary>
        public const double HeadSize = .56, HeadStrength = 1, HazeSize = 1.2, HazeStrength = .06, WindowSize = .2, WindowStrength = 1;

        public sealed class Pools
        {
            public readonly List<float> Pos = new(), Fall = new();
            public readonly List<int> Index = new();
        }

        public static Pools BuildPools(IReadOnlyList<Lamp> lamps, Func<double, double, double> surface)
        {
            var g = new Pools();
            foreach (var lamp in lamps)
            {
                var b = g.Pos.Count / 3;
                double ax = lamp.Tx - lamp.X, az = lamp.Tz - lamp.Z, al = JsMath.Hypot(ax, az);
                if (al == 0) al = 1;
                double fx = ax / al, fz = az / al;
                g.Pos.Add((float)lamp.Tx); g.Pos.Add((float)(lamp.Ty + .004)); g.Pos.Add((float)lamp.Tz);
                g.Fall.Add(1);
                for (var r = 1; r <= Rings; r++)
                    for (var k = 0; k < Sectors; k++)
                    {
                        double a = 2 * Math.PI * k / Sectors, u = Math.Cos(a) * 1.45 * r / Rings, v = Math.Sin(a) * 1.1 * r / Rings;
                        double x = lamp.Tx + fx * u - fz * v, z = lamp.Tz + fz * u + fx * v;
                        g.Pos.Add((float)x); g.Pos.Add((float)(surface(x, z) + .004)); g.Pos.Add((float)z);
                        g.Fall.Add((float)(1 - (double)r / Rings));
                        int i = b + 1 + (r - 1) * Sectors + k, j = b + 1 + (r - 1) * Sectors + (k + 1) % Sectors;
                        if (r == 1) { g.Index.Add(b); g.Index.Add(i); g.Index.Add(j); }
                        else { g.Index.Add(i - Sectors); g.Index.Add(i); g.Index.Add(j); g.Index.Add(i - Sectors); g.Index.Add(j); g.Index.Add(j - Sectors); }
                    }
            }
            return g;
        }

        /// <summary>Lamp heads that glow (dim ones, at cabins, do not), haze over each pool, and cabin windows.</summary>
        public static (List<(double x, double y, double z)> heads, List<(double x, double y, double z)> haze) Glows(IReadOnlyList<Lamp> lamps)
        {
            var heads = new List<(double, double, double)>();
            var haze = new List<(double, double, double)>();
            foreach (var l in lamps)
            {
                if (!l.Dim) heads.Add((l.X, l.Y, l.Z));
                haze.Add((l.Tx, l.Ty + .09, l.Tz));
            }
            return (heads, haze);
        }

        /// <summary>world.mjs: a lit window at each cabin.</summary>
        public static List<(double x, double y, double z)> Windows(IEnumerable<double[]> cabins, Func<double, double, double> surface)
        {
            var w = new List<(double, double, double)>();
            foreach (var c in cabins) w.Add((c[0], surface(c[0], c[1]) + .045, c[1]));
            return w;
        }
    }
}
