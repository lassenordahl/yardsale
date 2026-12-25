using System;
using System.Collections.Generic;

namespace Ski.Sim.Trees
{
    /// <summary>A tree prototype in its own normalized frame (height 1): positions, paint (snow mask, value, wind) and indices.</summary>
    public sealed class TreeShape
    {
        public readonly List<float> Pos = new(), Paint = new();
        public readonly List<int> Idx = new();
        public float[] Normal;
        /// <summary>larch.mjs: the vertex each fine shoot collapses to in the far level (null: by position).</summary>
        public List<int> Cluster;
        /// <summary>The tree options (<see cref="TreeKit"/>): (u, v, stuff + seed, snow) for each vertex, for the shader's brushwork.</summary>
        public List<float> Extra;
        /// <summary>A cluster stands where the vertex it is named for stands, not at its middle, so far strokes keep their length.</summary>
        public bool Lead;
        public int Count => Pos.Count / 3;

        /// <summary>The JS builds in plain (double) arrays and stores them once as Float32BufferAttributes, then computeVertexNormals.</summary>
        internal void Finish(List<double> positions, List<double> paint)
        {
            foreach (var v in positions) Pos.Add((float)v);
            foreach (var v in paint) Paint.Add((float)v);
            ComputeNormals();
        }

        public void ComputeNormals()
        {
            var p = Pos;
            var n = new float[p.Count];
            for (var t = 0; t + 2 < Idx.Count; t += 3)
            {
                int a = Idx[t], b = Idx[t + 1], c = Idx[t + 2];
                double ax = p[3 * a], ay = p[3 * a + 1], az = p[3 * a + 2];
                // three: (c - b) × (a - b)
                double cbx = p[3 * c] - p[3 * b], cby = p[3 * c + 1] - p[3 * b + 1], cbz = p[3 * c + 2] - p[3 * b + 2];
                double abx = ax - p[3 * b], aby = ay - p[3 * b + 1], abz = az - p[3 * b + 2];
                double nx = cby * abz - cbz * aby, ny = cbz * abx - cbx * abz, nz = cbx * aby - cby * abx;
                // three adds each face's normal into the Float32 attribute: one rounding per add.
                foreach (var v in new[] { a, b, c })
                {
                    n[3 * v] = (float)(n[3 * v] + nx); n[3 * v + 1] = (float)(n[3 * v + 1] + ny); n[3 * v + 2] = (float)(n[3 * v + 2] + nz);
                }
            }
            for (var i = 0; i < n.Length; i += 3)
            {
                var l = Math.Sqrt(n[i] * n[i] + n[i + 1] * n[i + 1] + n[i + 2] * n[i + 2]);
                // Vector3.divideScalar(length || 1) multiplies by the reciprocal.
                var k = 1 / (l == 0 ? 1 : l);
                n[i] = (float)(n[i] * k); n[i + 1] = (float)(n[i + 1] * k); n[i + 2] = (float)(n[i + 2] * k);
            }
            Normal = n;
        }
    }

    struct D3
    {
        public double X, Y, Z;
        public D3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static D3 operator +(D3 a, D3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static D3 operator -(D3 a, D3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static D3 operator *(D3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
        public double LengthSq => X * X + Y * Y + Z * Z;
        public D3 Normalize() { var l = Math.Sqrt(LengthSq); return l == 0 ? this : this * (1 / l); }
        public D3 Cross(D3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public D3 Lerp(D3 b, double t) => new(X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t);
    }

    /// <summary>The five forms of the forest (trees.mjs treeForms): sculpted spruce in three habits, the larch and the stone pine.</summary>
    public static class TreeShapes
    {
        static Func<double> Lcg(uint seed) => () => (seed = (uint)JsMath.Imul((int)seed, 1664525) + 1013904223u) / 4294967296.0;

        static void Push(List<double> list, double a, double b, double c)
        {
            list.Add((float)a); list.Add((float)b); list.Add((float)c);
        }

        /// <summary>glade/sculpted.mjs spruceGeometry.</summary>
        public static TreeShape Spruce(uint seed = 178, double snow = .8, string form = "mature")
        {
            snow = Math.Min(1, Math.Max(0, snow));
            var random = Lcg(seed);
            var shape = new TreeShape();
            var positions = new List<double>();
            var indices = shape.Idx;
            var paint = new List<double>();
            var lean = (random() - .5) * .045;
            double Spine(double y) => lean * y * y + .004 * Math.Sin(9 * y);
            double[][] profile = { new[] { 0, 0.0 }, new[] { .24, .85 }, new[] { .54, 1.0 }, new[] { .81, .62 }, new[] { 1, 0.0 } };
            double[][] trunkRings = { new[] { 0, 0.0 }, new[] { .04, .86 }, new[] { .58, .54 }, new[] { 1, 0.0 } };
            double[][] detailRings = { profile[0], profile[1], profile[2], profile[4] };
            void Sweep(double x, double y, double z, double angle, double length, double drop, double radius, double bend, bool detail, double shade, bool trunk)
            {
                var sides = detail ? 5 : 8;
                var rings = trunk ? trunkRings : detail ? detailRings : profile;
                double c = Math.Cos(angle), s = Math.Sin(angle);
                int? previous = null;
                foreach (var ring in rings)
                {
                    double t = ring[0], width = ring[1];
                    var start = positions.Count / 3;
                    var pitch = Math.Atan2(drop * (.45 + 1.1 * t), length);
                    for (var i = 0; i < (width != 0 ? sides : 1); i++)
                    {
                        var a = 2 * Math.PI * i / sides + t * .44;
                        var streak = Math.Sin(i * 37 + t * 12 + angle);
                        var r = radius * width * (1 + .13 * streak);
                        var up = Math.Sin(a) * r;
                        var forward = length * t + up * Math.Sin(pitch);
                        var side = bend * t * t + Math.Cos(a) * r;
                        Push(positions, x + c * forward - s * side, y - drop * t * (.45 + .55 * t) + up * Math.Cos(pitch) + streak * r * .34, z + s * forward + c * side);
                        double py = positions[positions.Count - 2];
                        Push(paint, 0, shade * (.49 + .47 * t + .08 * streak), Math.Pow(Math.Max(0, py), 2));
                    }
                    if (previous is int prev)
                        for (var i = 0; i < sides; i++)
                        {
                            var j = (i + 1) % sides;
                            if (start - prev == 1) { indices.Add(prev); indices.Add(start + i); indices.Add(start + j); }
                            else if (width == 0) { indices.Add(prev + i); indices.Add(start); indices.Add(prev + j); }
                            else
                            {
                                indices.Add(prev + i); indices.Add(start + i); indices.Add(start + j);
                                indices.Add(prev + i); indices.Add(start + j); indices.Add(prev + j);
                            }
                        }
                    previous = start;
                }
            }
            var drift = snow > .03 ? new SnowField(positions, indices, paint) : null;
            void Shoot(double x, double y, double z, double angle, double length, double drop, double radius, double bend, double shade, bool detail, double load)
            {
                Sweep(x, y, z, angle, length, drop, radius, bend, detail, shade, false);
                if (drift == null || load < .15) return;
                double c = Math.Cos(angle), s = Math.Sin(angle);
                foreach (var t in detail ? new[] { .42, .69 } : new[] { .18, .44, .66, .81 })
                {
                    var reach = t * length + radius * .23;
                    var bulge = 1 - .78 * Math.Pow(t - .5, 2);
                    drift.Ball(x + c * reach - s * bend * t * t, y - drop * t * (.45 + .55 * t) + radius * .49, z + s * reach + c * bend * t * t,
                        radius * (.22 + .99 * load) * bulge);
                }
            }
            Sweep(0, -.06, 0, 0, 0, -1.06, .019, 0, false, .42, true);
            var ang = random() * 6;
            var tiers = form == "young" ? 28 : form == "wind" ? 39 : 46;
            for (var i = 0; i < tiers; i++)
            {
                ang += 2.4 + (random() - .5) * .65;
                var y = .106 + i * .0187 * (45.0 / (tiers - 1)) + .022 * random();
                var scale = (1.09 - Math.Pow(y, 1.39)) * (.65 + .58 * random()) * (1 + .08 * Math.Sin(y * 31));
                var reachScale = form == "wind" ? 1 + .35 * Math.Cos(ang) : form == "young" ? .87 : 1;
                var length = reachScale * (i % 9 == 4 ? .149 : .081) * scale;
                var drop = .144 * scale * (.6 + .54 * random());
                var radius = (.007 + .037 * scale) * (form == "young" ? .79 : 1);
                var x = Spine(y);
                var bend = (random() - .5) * radius;
                var shade = .81 + .19 * random() + .19 * y;
                var load = snow * (.58 + .58 * random() + .25 * Math.Cos(y * 18 + ang) + .12 * Math.Sin(y * 51));
                Shoot(x, y, 0, ang, length, drop, radius, bend, shade, false, load);
                foreach (var side in new[] { -1, 1 })
                {
                    var offset = side * radius * .5;
                    var reach = .38 + .28 * random();
                    var a2 = ang + side * (.47 + .38 * random());
                    var d2 = drop * (.61 + .68 * random());
                    Shoot(x + Math.Cos(ang) * length * .47 - Math.Sin(ang) * offset, y - drop * .32, Math.Sin(ang) * length * .47 + Math.Cos(ang) * offset,
                        a2, length * reach, d2, radius * .48, bend * .4, shade, true, load * .71);
                }
            }
            Sweep(Spine(.95), .918, 0, 0, .008, -.082, .013, .003, false, 1.16, false);
            if (drift != null)
            {
                drift.Ball(Spine(.95) + .006, .982, 0, .018 * Math.Sqrt(snow));
                drift.Ball(Spine(.95), .952, 0, .021 * Math.Sqrt(snow));
                drift.Mesh();
            }
            if (form == "wind")
                for (var i = 0; i < positions.Count; i += 3)
                {
                    var y = Math.Max(0, positions[i + 1]);
                    positions[i] += .21 * y * y + .044 * Math.Sin(y * 6) * y;
                    positions[i + 1] -= .05 * y * y;
                }
            shape.Finish(positions, paint);
            return shape;
        }

        /// <summary>sculpted.mjs snowField: a surface net round overlapping snowballs so neighbouring drifts run together.</summary>
        sealed class SnowField
        {
            const double Step = .014;
            const int W = 41, H = 101;
            static readonly int[] Stride = { 1, W, W * H };
            static readonly int[] Center = { 20, 24, 20 };
            readonly float[] field = new float[W * H * W];
            readonly List<double> positions, paint;
            readonly List<int> indices;

            public SnowField(List<double> positions, List<int> indices, List<double> paint)
            {
                this.positions = positions; this.indices = indices; this.paint = paint;
                Array.Fill(field, 1f);
            }

            public void Ball(double x, double y, double z, double r)
            {
                double a = x / Step + Center[0], b = y / Step + Center[1], c = z / Step + Center[2];
                double radius = r / Step, blend = Math.Min(.72, radius * .38);
                var reach = radius + blend + 1;
                for (var k = Math.Max(1, (int)Math.Ceiling(c - reach)); k <= Math.Min(W - 2, c + reach); k++)
                    for (var j = Math.Max(1, (int)Math.Ceiling(b - reach)); j <= Math.Min(H - 2, b + reach); j++)
                        for (var i = Math.Max(1, (int)Math.Ceiling(a - reach)); i <= Math.Min(W - 2, a + reach); i++)
                        {
                            var id = i + j * W + k * Stride[2];
                            var d = Math.Sqrt((i - a) * (i - a) + (j - b) * (j - b) + (k - c) * (k - c)) - radius;
                            var h = Math.Max(blend - Math.Abs(d - field[id]), 0);
                            field[id] = (float)(Math.Min(d, field[id]) - .25 * h * h / blend);
                        }
            }

            public void Mesh()
            {
                var vertices = new int[field.Length];
                int[] corners = { 0, 1, W, W + 1, Stride[2], Stride[2] + 1, Stride[2] + W, Stride[2] + W + 1 };
                var point = new double[3];
                for (var k = 0; k < W - 1; k++)
                    for (var j = 0; j < H - 1; j++)
                        for (var i = 0; i < W - 1; i++)
                        {
                            var id = i + j * W + k * Stride[2];
                            var inside = field[id] < 0;
                            var all = true;
                            foreach (var o in corners) if (field[id + o] < 0 != inside) { all = false; break; }
                            if (all) continue;
                            point[0] = point[1] = point[2] = 0;
                            var hits = 0;
                            for (var axis = 0; axis < 3; axis++)
                                for (var v = 0; v < 8; v++)
                                {
                                    if ((v & (1 << axis)) != 0) continue;
                                    var start = id + corners[v];
                                    double fa = field[start], fb = field[start + Stride[axis]];
                                    if (fa < 0 == fb < 0) continue;
                                    for (var n = 0; n < 3; n++) point[n] += (v >> n) & 1;
                                    point[axis] += fa / (fa - fb);
                                    hits++;
                                }
                            double x = (i - Center[0] + point[0] / hits) * Step, y = (j - Center[1] + point[1] / hits) * Step, z = (k - Center[2] + point[2] / hits) * Step;
                            var index = vertices[id] = positions.Count / 3;
                            Push(positions, x, y, z);
                            Push(paint, 1, .96 + .08 * y, Math.Pow(Math.Max(0, y), 2));
                            for (var axis = 0; axis < 3; axis++)
                            {
                                if (field[id + Stride[axis]] < 0 == inside) continue;
                                int u = Stride[(axis + 1) % 3], v = Stride[(axis + 2) % 3];
                                int a = vertices[id - u], b = vertices[id - u - v], c = vertices[id - v];
                                if (inside) { indices.Add(index); indices.Add(a); indices.Add(b); indices.Add(index); indices.Add(b); indices.Add(c); }
                                else { indices.Add(index); indices.Add(c); indices.Add(b); indices.Add(index); indices.Add(b); indices.Add(a); }
                            }
                        }
            }
        }

        /// <summary>larch.mjs larchGeometry: bare rising boughs, trailing spur shoots and broken ridges of snow.</summary>
        public static TreeShape Larch(uint seed = 178, double snow = .68)
        {
            var random = Lcg(seed);
            double Jitter(double n) => n * (2 * random() - 1);
            var shape = new TreeShape { Cluster = new List<int>() };
            var positions = new List<double>();
            var paint = new List<double>();
            var indices = shape.Idx;
            var cluster = shape.Cluster;
            var twig = false;
            snow = Math.Min(1, Math.Max(0, snow));
            void Stroke(D3[] points, double[] radii, double value, bool white = false, int sides = 4)
            {
                var reference = Math.Abs(points[0].Y - points[points.Length - 1].Y) > .6 ? new D3(1, 0, 0) : new D3(0, 1, 0);
                var prev = 0;
                var @base = positions.Count / 3;
                for (var k = 0; k < points.Length; k++)
                {
                    var p = points[k];
                    var r = radii[k];
                    var next = k + 1 < points.Length ? points[k + 1] : p;
                    var before = k > 0 ? points[k - 1] : p;
                    var axis = (next - before).Normalize();
                    var right = reference.Cross(axis).Normalize();
                    var up = axis.Cross(right);
                    var start = positions.Count / 3;
                    for (var i = 0; i < (r != 0 ? sides : 1); i++)
                    {
                        var a = i * 2 * Math.PI / sides + .24 * k;
                        var q = p + right * (r * Math.Cos(a)) + up * (r * Math.Sin(a) * (white ? .76 : 1));
                        cluster.Add(twig ? @base : positions.Count / 3);
                        Push(positions, q.X, q.Y, q.Z);
                        Push(paint, white ? 1 : 0, value * (.95 + .07 * Math.Sin(i * 23 + k * 9)), Math.Pow(Math.Max(0, q.Y), 2));
                    }
                    if (k > 0)
                        for (var i = 0; i < sides; i++)
                        {
                            var j = (i + 1) % sides;
                            if (r == 0) { indices.Add(prev + i); indices.Add(prev + j); indices.Add(start); }
                            else if (k == 1) { indices.Add(prev); indices.Add(start + j); indices.Add(start + i); }
                            else
                            {
                                indices.Add(prev + i); indices.Add(prev + j); indices.Add(start + i);
                                indices.Add(prev + j); indices.Add(start + j); indices.Add(start + i);
                            }
                        }
                    prev = start;
                }
            }
            var lean = Jitter(.026);
            D3 Trunk(double y) => new(lean * y * y + .004 * Math.Sin(12 * y), y, .005 * Math.Sin(8 * y));
            D3[] Map(double[] ts, Func<double, D3> f) { var r = new D3[ts.Length]; for (var i = 0; i < ts.Length; i++) r[i] = f(ts[i]); return r; }
            Stroke(Map(new[] { -.06, .02, .24, .45, .66, .8, .94, 1 }, Trunk), new[] { 0, .013, .010, .008, .007, .005, .003, 0 }, .78, false, 7);
            void Cap(Func<double, D3> at, double start, double end, double thickness, double wood)
            {
                var r = thickness * snow;
                if (r < .002) return;
                var path = Map(new[] { 0, .2, .51, .78, 1 }, t =>
                {
                    var p = at(start + t * (end - start));
                    p.Y += wood + r * .18 * Math.Sin(Math.PI * t);
                    return p;
                });
                Stroke(path, new[] { 0, r * .82, r * 1.16, r * .69, 0 }, 1.04, true, 5);
            }
            var angle = random() * 6;
            var skirt = .17 + Jitter(.035);
            for (var i = 0; i < 49; i++)
            {
                angle += 2.4 + Jitter(.54);
                var y = skirt + (.96 - skirt) * i / 48 + Jitter(.009);
                var span = Math.Pow(1 - y, .72);
                var length = .204 * span * (1 + Jitter(.24));
                var width = .0026 + .0055 * span;
                var fall = (.32 - y * .55 + Jitter(.21)) * length;
                var bend = Jitter(.22);
                var a0 = angle;
                D3 At(double t) => Trunk(y) + new D3(length * t * Math.Cos(a0 + bend * t), -fall * t + length * .43 * t * (t - .93), length * t * Math.Sin(a0 + bend * t));
                Stroke(Map(new[] { 0, .12, .48, .8, 1 }, At), new[] { 0, width, width * .78, width * .49, 0 }, .8);
                if (random() > .12) Cap(At, .03, .78 + Jitter(.16), width * 3.5, width * .6);
                for (var j = 0; j < 5; j++)
                {
                    twig = j != 2;
                    var t = .26 + j * .14 + Jitter(.05);
                    var a = angle + (j % 2 != 0 ? 1 : -1) * (.85 + Jitter(.34));
                    var reach = length * (.46 + Jitter(.14)) * (1 - .45 * t);
                    var drop = reach * (.68 + Jitter(.48) - t * .65);
                    D3 Fork(double u) => At(t) + new D3(reach * u * Math.Cos(a), -drop * u + reach * .46 * u * (1 - u), reach * u * Math.Sin(a));
                    var w = width * .62;
                    Stroke(Map(new[] { 0, .22, .78, 1 }, Fork), new[] { 0, w, w * .49, 0 }, .94);
                    if (random() > .4) Cap(Fork, 0, .88, w * 3.65, w * .48);
                }
                twig = false;
            }
            shape.Finish(positions, paint);
            return shape;
        }

        /// <summary>stone-pine.mjs stonePineGeometry: low forks, rising secondary leaders and blunt terminal fans.</summary>
        public static TreeShape StonePine(uint seed = 178, double snow = .8)
        {
            var rand = Lcg(seed);
            var shape = new TreeShape();
            var positions = new List<double>();
            var paint = new List<double>();
            var indices = shape.Idx;
            snow = Math.Min(1, Math.Max(0, snow));
            D3 Out(double a, double r, double h) => new(Math.Cos(a) * r, h, Math.Sin(a) * r);
            var lean = Out(6.28 * rand(), .026 + .018 * rand(), 0);
            D3 Stem(double y) => new D3(.009 * Math.Sin(10 * y), y, 0) + lean * (y * y);
            void Brush(D3 @base, D3 tip, double radius, double value, string kind, double curve = 0)
            {
                var axis = (tip - @base).Normalize();
                var side = new D3(-axis.Z, 0, axis.X);
                if (side.LengthSq < 1e-8) side = new D3(0, 0, 1);
                side = side.Normalize();
                var up = side.Cross(axis);
                bool cap = kind == "snow", wood = kind == "wood";
                var widths = wood ? new[] { 0, 1, .82, .48, 0 } : cap ? new[] { 0, .78, 1, .93, .61, 0 } : new[] { 0, .77, 1, .68, 0 };
                var sides = cap ? 9 : 6;
                var phase = 6 * rand();
                var last = 0;
                for (var k = 0; k < widths.Length; k++)
                {
                    double t = (double)k / (widths.Length - 1);
                    var start = positions.Count / 3;
                    var p = @base.Lerp(tip, t);
                    p.Y += curve * 4 * t * (1 - t);
                    for (var i = 0; i < (widths[k] != 0 ? sides : 1); i++)
                    {
                        var a = 2 * Math.PI * i / sides + .32 * t;
                        var grain = Math.Sin(phase + i * 23 + t * 11);
                        var r = radius * widths[k] * (1 + .13 * grain);
                        var q = p + side * (Math.Cos(a) * r) + up * (Math.Sin(a) * r * (cap ? .78 : 1));
                        Push(positions, q.X, q.Y, q.Z);
                        Push(paint, cap ? 1 : 0, value * (cap ? .95 + .06 * t : .55 + .43 * t) + .036 * grain, Math.Pow(Math.Max(q.Y, 0), 2));
                    }
                    if (k > 0)
                        for (var i = 0; i < sides; i++)
                        {
                            var j = (i + 1) % sides;
                            if (k == 1) { indices.Add(last); indices.Add(start + i); indices.Add(start + j); }
                            else if (widths[k] == 0) { indices.Add(last + i); indices.Add(start); indices.Add(last + j); }
                            else
                            {
                                indices.Add(last + i); indices.Add(start + i); indices.Add(start + j);
                                indices.Add(last + i); indices.Add(start + j); indices.Add(last + j);
                            }
                        }
                    last = start;
                }
            }
            void Fan(D3 p, double a, double size, double load)
            {
                foreach (var side in new[] { -1, 1, 0 })
                {
                    var dir = a + side * (.61 + .24 * rand());
                    var r = size * (side != 0 ? .036 : .05);
                    var tip = p + Out(dir, size * (.074 + .025 * rand()), size * (.025 + .052 * rand()));
                    Brush(p, tip, r, .84 + .23 * rand(), "needles", -.009 * size);
                    foreach (var turn in new[] { -1, 1 })
                    {
                        var fork = p.Lerp(tip, .43);
                        Brush(fork, fork + Out(dir + turn * .6, .061 * size, (-.034 + .055 * rand()) * size), r * .45, .88, "needles");
                    }
                    if (load > .08)
                    {
                        var lift = new D3(0, .57 * r, 0);
                        Brush(p + lift, tip + lift, r * (.34 + load), 1, "snow", .006 * size);
                    }
                }
            }
            for (var i = 0; i < 4; i++) Brush(Stem(i * .22 - .07), Stem(i * .22 + .25), .028 - i * .004, .43, "wood");
            var ang = rand() * 6.28;
            for (var i = 0; i < 22; i++)
            {
                ang += 2.4 + .55 * (rand() - .5);
                double t = i / 22.0, y = .15 + t * .64 + .028 * rand();
                var spread = (.094 + .058 * rand()) * (1 - .45 * t * t);
                var @base = Stem(y);
                var elbow = @base + Out(ang, spread * .76, .014 + .043 * rand());
                var end = elbow + Out(ang + .34, spread * .24, .038 + .072 * rand());
                Brush(@base, elbow, .017, .48, "wood", -.008);
                Brush(elbow, end, .014, .53, "wood");
                var load = snow * (.64 + .53 * rand());
                Fan(end, ang, .81 + .27 * rand(), load);
                if (i % 3 != 1) Fan(elbow, ang - 1, .74 + .22 * rand(), load * .88);
            }
            for (var i = 0; i < 4; i++) Fan(Stem(.826 + .022 * i), ang + i * 2.4, .91, snow);
            shape.Finish(positions, paint);
            return shape;
        }

        /// <summary>trees.mjs detailLevels: the far level collapses neighbouring marks (snow and needles apart).</summary>
        public static (TreeShape near, TreeShape far, int[] ids) DetailLevels(TreeShape full, double resolution)
        {
            var buckets = new Dictionary<(long, long, long, long), int>();
            var clusterBuckets = new Dictionary<int, int>();
            var ids = new int[full.Count];
            var sums = new List<double[]>();
            for (var i = 0; i < full.Count; i++)
            {
                double x = full.Pos[3 * i], y = full.Pos[3 * i + 1], z = full.Pos[3 * i + 2];
                int id;
                if (full.Cluster != null)
                {
                    var key = full.Cluster[i];
                    if (!clusterBuckets.TryGetValue(key, out id)) { id = sums.Count; clusterBuckets[key] = id; sums.Add(new double[10]); }
                }
                else
                {
                    var key = ((long)(full.Paint[3 * i] * 1000), (long)JsMath.Round(x * resolution), (long)JsMath.Round(y * resolution), (long)JsMath.Round(z * resolution));
                    if (!buckets.TryGetValue(key, out id)) { id = sums.Count; buckets[key] = id; sums.Add(new double[10]); }
                }
                ids[i] = id;
                var b = sums[id];
                b[0] += x; b[1] += y; b[2] += z;
                b[3] += full.Paint[3 * i]; b[4] += full.Paint[3 * i + 1]; b[5] += full.Paint[3 * i + 2];
                b[6] += full.Normal[3 * i]; b[7] += full.Normal[3 * i + 1]; b[8] += full.Normal[3 * i + 2];
                b[9]++;
            }
            if (full.Lead)
                foreach (var (key, id) in clusterBuckets)
                    sums[id] = new double[] { full.Pos[3 * key], full.Pos[3 * key + 1], full.Pos[3 * key + 2], full.Paint[3 * key], full.Paint[3 * key + 1], full.Paint[3 * key + 2], full.Normal[3 * key], full.Normal[3 * key + 1], full.Normal[3 * key + 2], 1 };
            var far = new TreeShape { Normal = new float[sums.Count * 3] };
            if (full.Extra != null)
            {
                var extra = new float[sums.Count * 4];
                foreach (var (key, id) in clusterBuckets)
                    for (var i = 0; i < 4; i++) extra[4 * id + i] = full.Extra[4 * key + i];
                far.Extra = new List<float>(extra);
            }
            for (var k = 0; k < sums.Count; k++)
            {
                var b = sums[k];
                var inv = 1 / b[9]; // Vector3.divideScalar
                far.Pos.Add((float)(b[0] * inv)); far.Pos.Add((float)(b[1] * inv)); far.Pos.Add((float)(b[2] * inv));
                far.Paint.Add((float)(b[3] * inv)); far.Paint.Add((float)(b[4] * inv)); far.Paint.Add((float)(b[5] * inv));
                double nx = b[6], ny = b[7], nz = b[8];
                var l2 = nx * nx + ny * ny + nz * nz;
                if (l2 < 1e-10) { nx = 0; ny = 1; nz = 0; l2 = 1; }
                var l = Math.Sqrt(l2);
                var r = 1 / l;
                far.Normal[3 * k] = (float)(nx * r); far.Normal[3 * k + 1] = (float)(ny * r); far.Normal[3 * k + 2] = (float)(nz * r);
            }
            for (var t = 0; t + 2 < full.Idx.Count; t += 3)
            {
                int a = ids[full.Idx[t]], b = ids[full.Idx[t + 1]], c = ids[full.Idx[t + 2]];
                if (a != b && a != c && b != c) { far.Idx.Add(a); far.Idx.Add(b); far.Idx.Add(c); }
            }
            return (full, far, ids);
        }

        public static TreeShape Form(World.TreeForm form) => form switch
        {
            World.TreeForm.Young => Spruce(426, .58, "young"),
            World.TreeForm.Wind => Spruce(367, .69, "wind"),
            World.TreeForm.Pine => StonePine(),
            World.TreeForm.Larch => Larch(),
            World.TreeForm.Aspen => TreeOptions.Aspen(),
            _ => Spruce(),
        };
    }
}
