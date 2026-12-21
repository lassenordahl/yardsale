using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>lifts.mjs lineMesh, chairGeometry and carriers: a chairlift's stations, towers, haul rope and moving chairs.</summary>
    public sealed class LiftLine
    {
        public Painted Mesh = new();
        /// <summary>How many of the mesh's indices are solid (stations and towers), before the rope.</summary>
        public int SolidCount;
        public List<Lifts.CircuitPoint> Path;
        public Painted Chair = new();
        public int Chairs;
        public double Length, Period;
        const double Speed = .133;
        const uint Iron = 0x273454;
        static readonly double[] X = { 1, 0, 0 }, Y = { 0, 1, 0 }, Z = { 0, 0, 1 };

        /// <summary>The pose of chair i at a time: route-local position and yaw (carriers).</summary>
        public (double x, double y, double z, double yaw) ChairAt(int i, double seconds)
        {
            var length = Path[Path.Count - 1].D;
            var d = (seconds * Speed + i * length / Chairs) % length;
            int lo = 0, hi = Path.Count - 1;
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                if (Path[mid].D <= d) lo = mid; else hi = mid;
            }
            var a = Path[lo];
            var b = Path[hi];
            var t = (d - a.D) / (b.D - a.D);
            return (a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z), a.Yaw + t * (b.Yaw - a.Yaw));
        }

        // A unit cylinder (CylinderGeometry(1, 1, 1, 8)): positions and indices as three builds them.
        static (List<double> pos, List<int> idx) cylinder;
        static (List<double> pos, List<int> idx) Cylinder()
        {
            if (cylinder.pos != null) return cylinder;
            var pos = new List<double>();
            var idx = new List<int>();
            const int radial = 8, heightSegments = 1;
            const double half = .5;
            var index = 0;
            var grid = new List<int[]>();
            for (var y = 0; y <= heightSegments; y++)
            {
                var row = new int[radial + 1];
                var v = (double)y / heightSegments;
                for (var x = 0; x <= radial; x++)
                {
                    var u = (double)x / radial;
                    var theta = u * Math.PI * 2;
                    pos.Add(Math.Sin(theta)); pos.Add(-v + half); pos.Add(Math.Cos(theta));
                    row[x] = index++;
                }
                grid.Add(row);
            }
            for (var x = 0; x < radial; x++)
                for (var y = 0; y < heightSegments; y++)
                {
                    int a = grid[y][x], b = grid[y + 1][x], c = grid[y + 1][x + 1], d = grid[y][x + 1];
                    idx.Add(a); idx.Add(b); idx.Add(d); idx.Add(b); idx.Add(c); idx.Add(d);
                }
            foreach (var top in new[] { true, false })
            {
                var centerStart = index;
                var sign = top ? 1 : -1;
                for (var x = 1; x <= radial; x++) { pos.Add(0); pos.Add(half * sign); pos.Add(0); index++; }
                var centerEnd = index;
                for (var x = 0; x <= radial; x++)
                {
                    var theta = (double)x / radial * Math.PI * 2;
                    pos.Add(Math.Sin(theta)); pos.Add(half * sign); pos.Add(Math.Cos(theta));
                    index++;
                }
                for (var x = 0; x < radial; x++)
                {
                    int c = centerStart + x, i = centerEnd + x;
                    if (top) { idx.Add(i); idx.Add(i + 1); idx.Add(c); }
                    else { idx.Add(i + 1); idx.Add(i); idx.Add(c); }
                }
            }
            return cylinder = (pos, idx);
        }

        public static LiftLine Build(List<LiftPoint> route, Func<double, double, double> heightAt, uint accent)
        {
            var line = new LiftLine();
            var positions = line.Mesh.Pos;
            var colors = line.Mesh.Rgb;
            var indices = line.Mesh.Idx;
            void Part(uint color, V center, V scale, (double x, double y, double z, double w) q)
            {
                var (shape, sidx) = Cylinder();
                var first = positions.Count / 3;
                var (r, g, b) = ThreeColor.Hex(color);
                for (var i = 0; i < shape.Count; i += 3)
                {
                    var v = new V(shape[i] * scale.X, shape[i + 1] * scale.Y, shape[i + 2] * scale.Z);
                    v = Rotate(v, q);
                    positions.Add((float)(v.X + center.X)); positions.Add((float)(v.Y + center.Y)); positions.Add((float)(v.Z + center.Z));
                    colors.Add((float)r); colors.Add((float)g); colors.Add((float)b);
                }
                foreach (var index in sidx) indices.Add(first + index);
            }
            void Rod(uint color, double radius, double[] a, double[] b)
            {
                var start = V.Of(a);
                var end = V.Of(b);
                var axis = end.Sub(start);
                Part(color, start.Lerp(end, .5), new V(radius, axis.Length, radius), FromUnitVectors(new V(0, 1, 0), axis.Normalize()));
            }
            var state = JsMath.ToInt32(JsMath.Round(1e6 * route[0].Z));
            double Wash() => (uint)(state = JsMath.Imul(state, 1664525) + 1013904223) / 4294967296.0;
            uint Choose(uint[] palette) => palette[(int)Math.Floor(Wash() * palette.Length)];
            double Jitter(double a) => (2 * Wash() - 1) * a;
            var brush = new Brush(Jitter, positions, colors, indices);
            void Mark(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) => brush.Mark(a, b, across, width, depth, ink, taper);
            var first = route[0];
            var last = route[route.Count - 1];
            var length = JsMath.Hypot(last.X - first.X, last.Z - first.Z);
            var step = length / (route.Count - 1);
            double u = (last.X - first.X) / length, v = (last.Z - first.Z) / length;
            line.Length = length;

            void Footings(double z, double y, double outDir)
            {
                foreach (var side in new[] { -1, 1 })
                    foreach (var offset in new[] { -0.115, 0.115 })
                    {
                        double x = 0.179 * side, s = z + 0.035 * outDir + offset;
                        var b = heightAt(first.X + s * u + x * v, first.Z + s * v - x * u);
                        Mark(new[] { x, b - 0.036, s }, new[] { x, y + 0.084, s }, X, 0.019, 0.019, Choose(Cabin.Ink));
                        Mark(new[] { x + 0.015 * side, b - 0.006, s }, new[] { x + 0.015 * side, y + 0.063, s }, Z, 0.013, 0.005, Choose(Cabin.Ember), 0.56);
                        Mark(new[] { x, b - 0.025, s }, new[] { x, b + 0.023, s }, Z, 0.023, 0.022, 0x516b94);
                        Mark(new[] { x, y - 0.067, s }, new[] { x, y + 0.077, s - 0.08 * Math.Sign(offset) }, X, 0.01, 0.01, 0x60282b);
                    }
            }
            void Terminal(double z, double y, double outDir)
            {
                Rod(Iron, Lifts.Gauge - 0.012, new[] { 0, y + 0.017, z }, new[] { 0, y + 0.047, z });
                Rod(Iron, 0.024, new[] { 0, y + 0.04, z }, new[] { 0, y + 0.085, z });
                y += 0.062;
                var mid = z + 0.04 * outDir;
                foreach (var side in new[] { -1, 1 })
                    foreach (var end in new[] { false, true })
                    {
                        double[] At(double a, double b, double c = 0) => end ? new[] { a, y + b, mid + side * (0.148 + c) } : new[] { side * (0.155 + c), y + b, mid + a };
                        var span = end ? 0.168 : 0.16;
                        var across = end ? X : Z;
                        for (var i = 0; i < 5; i++)
                        {
                            var t = 0.019 + i * 0.023;
                            var pa = At(-span - 0.01, t);
                            var pb = At(span + 0.01, t + Jitter(0.008));
                            Mark(pa, pb, Y, 0.028, 0.015, Choose(new uint[] { 0xb85933, 0xc06537, 0xb25532 }));
                        }
                        foreach (var sign in new[] { -1, 1 })
                        {
                            var endX = sign * (span - 0.008);
                            var pa = At(-sign * 0.025, 0.055, 0.012);
                            var pb = At(endX, 0.06 + Jitter(0.01), 0.013);
                            Mark(pa, pb, Y, 0.041, 0.012, Choose(Cabin.Ember), 0.45);
                            pa = At(endX, 0.043, 0.021);
                            pb = At(0, 0.038 + Jitter(0.009), 0.024);
                            Mark(pa, pb, Y, 0.015, 0.004, Choose(Cabin.Ember), 0.7);
                        }
                        if (end)
                            for (var i = 0; i < 6; i++)
                            {
                                var sp = 0.132 - i * 0.021;
                                Mark(At(-sp, 0.113 + i * 0.011), At(sp, 0.113 + i * 0.011), Y, 0.022, 0.012, 0x943e2b);
                            }
                        foreach (var sign in new[] { -1, 1 })
                        {
                            var center = sign * span * 0.52;
                            Mark(At(center - 0.04, 0.082, 0.021), At(center + 0.039, 0.079, 0.021), Y, 0.024, 0.009, Choose(Cabin.Ink));
                            Mark(At(center - 0.029, 0.083, 0.03), At(center + 0.03, 0.084, 0.03), Y, 0.014, 0.004, 0x405474);
                            Mark(At(center - 0.024, 0.09, 0.034), At(center + 0.014, 0.088, 0.034), Y, 0.004, 0.002, 0x98bbde, 0.81);
                        }
                        foreach (var a in new[] { -span + 0.01, 0, span - 0.01 })
                        {
                            var pa = At(a, -0.003, 0.017);
                            var pb = At(a + Jitter(0.005), end ? 0.126 : 0.117, 0.018);
                            Mark(pa, pb, across, 0.011, 0.013, Choose(Cabin.Ink));
                        }
                        Mark(At(-span - 0.02, 0.008, 0.011), At(span + 0.018, 0.009, 0.012), Y, 0.014, 0.018, Choose(Cabin.Ink));
                        Mark(At(-span - 0.01, 0.109, 0.018), At(span + 0.01, 0.112, 0.016), Y, 0.015, 0.016, 0x79352a);
                    }
                var roof = new Brush(Jitter, positions, colors, indices, p =>
                {
                    positions.Add((float)(0.255 * p.X)); positions.Add((float)(y + 0.183 + 0.186 * (p.Y - 1))); positions.Add((float)(mid + 0.19 * p.Z));
                });
                Cabin.PaintRoof((a, b, across, width, depth, ink, taper) => roof.Mark(a, b, across, width, depth, ink, taper), Wash, 0.79, 1.06, 1, 0.655, 0.52, 0.9 * v + 0.44 * u);
            }
            void Tower(double z, double y, double extension = 0)
            {
                y += 0.094;
                Mark(new[] { 0, y - 0.6 - extension, z }, new[] { 0, y + 0.083, z }, X, 0.021, 0.019, Iron);
                Mark(new[] { -0.009, y - 0.425, z + 0.012 }, new[] { 0.001, y + 0.04, z + 0.012 }, X, 0.01, 0.008, 0x587398);
                foreach (var side in new[] { -1, 1 })
                {
                    Mark(new[] { -0.004, y - 0.37, z + side * 0.019 }, new[] { 0.007, y + 0.022, z + side * 0.019 }, X, 0.008, 0.005, 0x506687, 0.63);
                    Mark(new[] { -0.004, y - 0.28, z + side * 0.022 }, new[] { 0.003, y - 0.09, z + side * 0.023 }, X, 0.003, 0.003, 0x8097b7, 0.7);
                    Mark(new[] { side * 0.132, y + 0.043, z }, new[] { 0, y + 0.06, z }, Y, 0.006, 0.018, side == 1 ? 0xfff7d9u : 0xadc4e4u, 0.46);
                }
                Mark(new[] { 0, y - 0.55 - extension, z }, new[] { 0, y - 0.448, z }, X, 0.034, 0.031, 0x53678a);
                Mark(new[] { 0, y - 0.468, z }, new[] { 0, y - 0.38, z }, X, 0.025, 0.024, accent);
                Mark(new[] { -0.135, y + 0.04, z }, new[] { 0.135, y + 0.04, z }, Y, 0.016, 0.018, Iron);
                Mark(new[] { -0.129, y + 0.054, z }, new[] { 0.129, y + 0.058, z }, Y, 0.009, 0.018, 0xe6ecf2);
                foreach (var x in new[] { -Lifts.Gauge, Lifts.Gauge })
                {
                    Mark(new[] { 0, y - 0.025, z }, new[] { x, y + 0.055, z }, Z, 0.008, 0.007, Iron);
                    var side = Math.Sign(x);
                    var arm = x - side * 0.026;
                    Mark(new[] { arm, y - 0.097, z }, new[] { arm, y + 0.053, z }, X, 0.008, 0.009, 0x526b90);
                    Rod(Iron, 0.012, new[] { arm, y - 0.087, z }, new[] { x - side * 0.012, y - 0.087, z });
                    Rod(0x91aedc, 0.009, new[] { arm - side * 0.004, y - 0.087, z }, new[] { arm, y - 0.087, z });
                }
            }
            Terminal(0, Lifts.Top(route, 0), -1);
            Terminal(length, Lifts.Top(route, route.Count - 1), 1);
            for (var i = 1; i < route.Count - 1; i++) Tower(i * step, Lifts.Top(route, i), route[i].Extension);
            var path = Lifts.Circuit(route, length);
            Footings(0, Lifts.Top(route, 0), -1);
            Footings(length, Lifts.Top(route, route.Count - 1), 1);
            line.SolidCount = indices.Count;
            for (var i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                var start = new[] { a.X, a.Y, a.Z };
                var end = new[] { b.X, b.Y, b.Z };
                Rod(Iron, 0.004, start, end);
                Mark(start, end, Y, 0.005, 0.005, 0x303955, 0.32);
            }
            line.Path = path;
            line.Mesh.Name = "Lift";
            line.Mesh.X = first.X; line.Mesh.Z = first.Z;
            line.Mesh.Yaw = Math.Atan2(last.X - first.X, last.Z - first.Z);
            line.Chair = ChairGeometry(Jitter, Choose);
            line.Chair.NoShadow = true;
            var total = path[path.Count - 1].D;
            line.Chairs = (int)JsMath.Round(total / 0.72);
            line.Period = total / Speed;
            return line;
        }

        static Painted ChairGeometry(Func<double, double> jitter, Func<uint[], uint> choose)
        {
            var chair = new Painted { Name = "Chair" };
            var brush = new Brush(jitter, chair.Pos, chair.Rgb, chair.Idx);
            void Mark(double[] a, double[] b, double[] across, double width, double depth, uint ink, double taper = .18) => brush.Mark(a, b, across, width, depth, ink, taper);
            void Bar(double dy, double dz, double width, double depth, uint color) => Mark(new[] { -0.051, dy, dz }, new[] { 0.051, dy, dz }, Y, width, depth, color);
            Mark(new[] { 0, 0, -0.009 }, new[] { 0, 0, 0.009 }, X, 0.008, 0.007, Iron);
            Mark(new[] { 0, 0.006, 0 }, new[] { 0, -0.056, 0 }, X, 0.005, 0.005, Iron);
            Bar(-0.047, 0, 0.004, 0.004, Iron);
            foreach (var edge in new[] { -0.042, 0.042 })
            {
                Mark(new[] { edge, -0.043, 0 }, new[] { edge, -0.099, 0 }, X, 0.004, 0.004, Iron);
                Mark(new[] { edge, -0.076, -0.022 }, new[] { edge, -0.078, 0.023 }, X, 0.004, 0.004, Iron);
            }
            Bar(-0.093, 0, 0.006, 0.022, choose(Cabin.Ink));
            Bar(-0.087, 0, 0.004, 0.018, choose(Cabin.Ember));
            Bar(-0.079, -0.016, 0.018, 0.007, choose(Cabin.Ink));
            Bar(-0.078, -0.021, 0.011, 0.006, choose(Cabin.Ember));
            Bar(-0.078, -0.012, 0.01, 0.005, 0xb85933);
            Bar(-0.068, -0.02, 0.003, 0.006, 0xffedc1);
            return chair;
        }

        // three's Quaternion.setFromUnitVectors and applyQuaternion.
        static (double x, double y, double z, double w) FromUnitVectors(V from, V to)
        {
            var r = from.X * to.X + from.Y * to.Y + from.Z * to.Z + 1;
            double x, y, z, w;
            if (r < 2.220446049250313e-16)
            {
                r = 0;
                if (Math.Abs(from.X) > Math.Abs(from.Z)) { x = -from.Y; y = from.X; z = 0; w = r; }
                else { x = 0; y = -from.Z; z = from.Y; w = r; }
            }
            else
            {
                x = from.Y * to.Z - from.Z * to.Y;
                y = from.Z * to.X - from.X * to.Z;
                z = from.X * to.Y - from.Y * to.X;
                w = r;
            }
            var l = Math.Sqrt(x * x + y * y + z * z + w * w);
            if (l == 0) return (0, 0, 0, 1);
            return (x / l, y / l, z / l, w / l);
        }

        static V Rotate(V v, (double x, double y, double z, double w) q)
        {
            double tx = 2 * (q.y * v.Z - q.z * v.Y), ty = 2 * (q.z * v.X - q.x * v.Z), tz = 2 * (q.x * v.Y - q.y * v.X);
            return new V(v.X + q.w * tx + q.y * tz - q.z * ty, v.Y + q.w * ty + q.z * tx - q.x * tz, v.Z + q.w * tz + q.x * ty - q.y * tx);
        }
    }
}
