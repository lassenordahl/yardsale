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

        /// <summary>A pool's reach along the way its lamp points and across it (units), as BuildPools has it.</summary>
        const double Along = 1.45, Across = 1.1;

        /// <summary>A square of lit snow: corners, how much light falls on each (every lamp's together), triangles.</summary>
        public sealed class Lit
        {
            public readonly List<float> Pos = new(), Light = new();
            public readonly List<int> Index = new();
        }

        /// <summary>
        /// The same pools laid on the snow's own triangles, in squares of ground. <see cref="BuildPools"/>'s fans are coarser
        /// than the snow, whose bumps came up through them and cut hard-edged holes in the light (playtest 5).
        /// </summary>
        public static List<Lit> Drape(IReadOnlyList<Lamp> lamps, params (float[] pos, int[] index)[] snow)
        {
            const double cell = 1.5, square = 8;
            (int, int) Cell(double x, double z, double size) => ((int)Math.Floor(x / size), (int)Math.Floor(z / size));
            var near = new Dictionary<(int, int), List<Lamp>>();
            foreach (var lamp in lamps)
            {
                var (cx, cz) = Cell(lamp.Tx, lamp.Tz, cell);
                for (var i = cx - 1; i <= cx + 1; i++)
                    for (var j = cz - 1; j <= cz + 1; j++)
                    {
                        if (!near.TryGetValue((i, j), out var list)) near[(i, j)] = list = new List<Lamp>();
                        list.Add(lamp);
                    }
            }
            var result = new List<Lit>();
            foreach (var (p, index) in snow)
            {
                var light = new float[p.Length / 3];
                for (var k = 0; k < light.Length; k++)
                {
                    double x = p[3 * k], z = p[3 * k + 2], sum = 0;
                    if (!near.TryGetValue(Cell(x, z, cell), out var list)) continue;
                    foreach (var lamp in list)
                    {
                        double ax = lamp.Tx - lamp.X, az = lamp.Tz - lamp.Z, al = JsMath.Hypot(ax, az), dx = x - lamp.Tx, dz = z - lamp.Tz;
                        if (al == 0) al = 1;
                        double u = (dx * ax + dz * az) / al / Along, v = (dz * ax - dx * az) / al / Across, f = 1 - Math.Sqrt(u * u + v * v);
                        if (f <= 0) continue;
                        var s = f * f * (3 - 2 * f);
                        sum += .6 * s + .2 * s * s;
                    }
                    light[k] = (float)sum;
                }
                var squares = new Dictionary<(int, int), (Lit lit, Dictionary<int, int> at)>();
                for (var t = 0; t < index.Length; t += 3)
                {
                    int a = index[t], b = index[t + 1], c = index[t + 2];
                    if (light[a] + light[b] + light[c] <= 0) continue;
                    var key = Cell(p[3 * a], p[3 * a + 2], square);
                    if (!squares.TryGetValue(key, out var q)) { squares[key] = q = (new Lit(), new Dictionary<int, int>()); result.Add(q.lit); }
                    for (var e = 0; e < 3; e++)
                    {
                        var k = index[t + e];
                        if (!q.at.TryGetValue(k, out var n))
                        {
                            q.at[k] = n = q.lit.Light.Count;
                            q.lit.Pos.Add(p[3 * k]); q.lit.Pos.Add(p[3 * k + 1]); q.lit.Pos.Add(p[3 * k + 2]);
                            q.lit.Light.Add(light[k]);
                        }
                        q.lit.Index.Add(n);
                    }
                }
            }
            return result;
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
