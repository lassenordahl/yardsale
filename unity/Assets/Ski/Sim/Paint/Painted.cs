using System;
using System.Collections.Generic;

namespace Ski.Sim.Paint
{
    /// <summary>
    /// A vertex-coloured mesh as the web game's painters build it (positions, linear rgb, triangles), in mountain
    /// units, with the Object3D transform three.js puts on it: position, then yaw about +y, then a uniform scale.
    /// </summary>
    public sealed class Painted
    {
        public string Name;
        public readonly List<float> Pos = new(), Rgb = new();
        public readonly List<int> Idx = new();
        public double X, Y, Z, Yaw, Scale = 1;
        /// <summary>A full rotation instead of the yaw: the columns right, up, forward (makeBasis).</summary>
        public V? Right, Up, Forward;
        /// <summary>Not drawn into the baked structure shadows (chairs, ropes, decks...).</summary>
        public bool NoShadow;

        public int Count => Pos.Count / 3;
        public bool Empty => Pos.Count == 0;

        /// <summary>The vertex in world mountain units (three's Object3D: scale, rotate about y, translate).</summary>
        public (double x, double y, double z) World(int i)
        {
            double x = Pos[3 * i] * Scale, y = Pos[3 * i + 1] * Scale, z = Pos[3 * i + 2] * Scale;
            if (Right != null)
            {
                V r = Right.Value, u = Up.Value, f = Forward.Value;
                return (X + r.X * x + u.X * y + f.X * z, Y + r.Y * x + u.Y * y + f.Y * z, Z + r.Z * x + u.Z * y + f.Z * z);
            }
            double c = Math.Cos(Yaw), s = Math.Sin(Yaw);
            return (X + x * c + z * s, Y + y, Z - x * s + z * c);
        }
    }

    /// <summary>three.js Color, with ColorManagement on: a hex is sRGB and is stored linear.</summary>
    public static class ThreeColor
    {
        public static double SrgbToLinear(double c) => c < 0.04045 ? c * 0.0773993808 : Math.Pow(c * 0.9478672986 + 0.0521327014, 2.4);

        public static (double r, double g, double b) Hex(uint hex) =>
            (SrgbToLinear(((hex >> 16) & 255) / 255.0), SrgbToLinear(((hex >> 8) & 255) / 255.0), SrgbToLinear((hex & 255) / 255.0));
    }

    /// <summary>three.js Vector3 arithmetic, in doubles as JS has them.</summary>
    public struct V
    {
        public double X, Y, Z;
        public V(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V Of(double[] a) => new(a[0], a[1], a[2]);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public V Normalize()
        {
            var l = Length;
            if (l == 0) l = 1;
            return new V(X / l, Y / l, Z / l);
        }

        public V Cross(V b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public V Sub(V b) => new(X - b.X, Y - b.Y, Z - b.Z);
        public V Lerp(V b, double t) => new(X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t);
        public V AddScaled(V b, double s) => new(X + b.X * s, Y + b.Y * s, Z + b.Z * s);
    }

    /// <summary>pigment.mjs brush: one loaded stroke from a to b, flattened under pressure, split at its tip.</summary>
    public sealed class Brush
    {
        readonly Func<double, double> jitter;
        readonly List<float> pos, rgb;
        readonly List<int> indices;
        readonly Action<V> append;
        static readonly double[] Ts = { 0, .09, .34, .66, .9, 1 };
        const int N = 7;

        public Brush(Func<double, double> jitter, List<float> pos, List<float> rgb, List<int> indices, Action<V> append = null)
        {
            this.jitter = jitter;
            this.pos = pos;
            this.rgb = rgb;
            this.indices = indices;
            this.append = append ?? (p => { pos.Add((float)p.X); pos.Add((float)p.Y); pos.Add((float)p.Z); });
        }

        public void Mark(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) =>
            Mark(V.Of(a), V.Of(b), V.Of(across), width, depth, ink, taper);

        public void Mark(V start, V end, V across, double width, double depth, uint ink, double taper = .18)
        {
            var axis = end.Sub(start).Normalize();
            var up = axis.Cross(across).Normalize();
            var side = up.Cross(axis);
            var bend = jitter(width * .22);
            var skew = jitter(.06);
            var (pr, pg, pb) = ThreeColor.Hex(ink);
            var prev = -1;
            foreach (var t in Ts)
            {
                var first = pos.Count / 3;
                var pressure = t == 0 || t == 1 ? 0 : t == .09 ? .94 : t == .9 ? 1 - taper : 1;
                var count = pressure != 0 ? N : 1;
                for (var i = 0; i < count; i++)
                {
                    var angle = i * Math.PI * 2 / N + .27 * t;
                    var u = Math.Cos(angle) * pressure;
                    var v = Math.Sin(angle) * pressure;
                    var point = start.Lerp(end, t + u * skew);
                    point = point.AddScaled(side, width * u * (1 + jitter(.12)) + bend * 4 * t * (1 - t));
                    point = point.AddScaled(up, depth * v * (1 + jitter(.2)));
                    append(point);
                    var value = .94 + jitter(.09) + .085 * u;
                    rgb.Add((float)(pr * value)); rgb.Add((float)(pg * value)); rgb.Add((float)(pb * value));
                    if (prev >= 0 && count == N)
                    {
                        var j = (i + 1) % N;
                        if (first - prev == 1) { indices.Add(prev); indices.Add(first + i); indices.Add(first + j); }
                        else
                        {
                            indices.Add(prev + i); indices.Add(first + i); indices.Add(first + j);
                            indices.Add(prev + i); indices.Add(first + j); indices.Add(prev + j);
                        }
                    }
                }
                if (pressure == 0 && prev >= 0)
                    for (var i = 0; i < N; i++) { indices.Add(prev + i); indices.Add(first); indices.Add(prev + (i + 1) % N); }
                prev = first;
            }
        }
    }

    /// <summary>The seeded generator every painter uses: an LCG on uint32, returned in [0, 1).</summary>
    public sealed class Lcg
    {
        public int State;
        public Lcg(double seed) { State = JsMath.ToInt32(seed); }
        public double Next() => (uint)(State = JsMath.Imul(State, 1664525) + 1013904223) / 4294967296.0;
        public double Jitter(double a) => a * (2 * Next() - 1);
        public uint Pick(uint[] list) => list[(int)Math.Floor(Next() * list.Length)];
    }

    /// <summary>A rope line a skier ducks under: its poles and how high the rope runs.</summary>
    public sealed class Rope
    {
        public List<(double x, double y, double z)> Poles;
        public double Height;
    }

    /// <summary>fences.mjs painter: a set of brush buffers that becomes one mesh.</summary>
    public sealed class Painter
    {
        public readonly Painted Mesh = new();
        public readonly Lcg Rand;
        public readonly Brush Brush;
        public readonly List<Rope> Ropes = new();

        public Painter(double seed = 178)
        {
            Rand = new Lcg(seed);
            Brush = new Brush(Rand.Jitter, Mesh.Pos, Mesh.Rgb, Mesh.Idx);
        }

        public double Jitter(double a) => Rand.Jitter(a);
        public uint Pick(uint[] list) => Rand.Pick(list);
        public List<int> Idx => Mesh.Idx;

        public void Mark(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) =>
            Brush.Mark(a, b, across, width, depth, ink, taper);

        public int Vertex(double x, double y, double z, uint color, double wash = 1)
        {
            var (r, g, b) = ThreeColor.Hex(color);
            Mesh.Pos.Add((float)x); Mesh.Pos.Add((float)y); Mesh.Pos.Add((float)z);
            Mesh.Rgb.Add((float)(r * wash)); Mesh.Rgb.Add((float)(g * wash)); Mesh.Rgb.Add((float)(b * wash));
            return Mesh.Pos.Count / 3 - 1;
        }

        public void Quad(double[] a, double[] b, double[] c, double[] d, uint color)
        {
            var w = 1 + Jitter(.1);
            var i = Vertex(a[0], a[1], a[2], color, w);
            Vertex(b[0], b[1], b[2], color, w); Vertex(c[0], c[1], c[2], color, w * .96); Vertex(d[0], d[1], d[2], color, w * .96);
            Mesh.Idx.Add(i); Mesh.Idx.Add(i + 1); Mesh.Idx.Add(i + 2); Mesh.Idx.Add(i); Mesh.Idx.Add(i + 2); Mesh.Idx.Add(i + 3);
        }

        public Painted Named(string name)
        {
            Mesh.Name = name;
            return Mesh;
        }
    }
}
