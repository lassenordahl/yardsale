using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>moguls.mjs: an 84 m bump field down run 2, refined into the core mesh.</summary>
    public static class Moguls
    {
        const double Metre = .03, FieldMetres = 84, Length = FieldMetres * Metre;

        static double Ease(double t)
        {
            t = JsMath.Min(1, JsMath.Max(0, t));
            return t * t * (3 - 2 * t);
        }

        // Prefer a sustained fall line to a steep pitch separated by flat shelves.
        static double? ChooseStart(Run run, Func<double, double, double> surface)
        {
            const double step = Length / 14;
            var best = double.PositiveInfinity;
            double? start = null;
            var heights = new List<double>();
            for (var i = 0; i * step <= run.Length; i++)
            {
                var a = run.At(i * step);
                heights.Add(a.Weight > .95 ? surface(a.X, a.Z) : double.NaN);
                if (i < 14) continue;
                double score = 0;
                for (var j = i - 14; j < i; j++)
                {
                    var grade = (heights[j] - heights[j + 1]) / step;
                    if (!(grade > .12 && grade < .95)) { score = double.PositiveInfinity; break; }
                    score += JsMath.Pow(grade - .48, 2);
                }
                if (score < best) { best = score; start = (i - 14) * step; }
            }
            return start;
        }

        /// <summary>Metres down and across the piste.</summary>
        public static double Relief(double d, double x)
        {
            var ends = Ease((JsMath.Min(d, FieldMetres - d) - 1.5 + .8 * Math.Sin(.93 * x)) / 12);
            var sides = Ease((10 - Math.Abs(x) + .45 * Math.Sin(.38 * d)) / 3);
            if (ends == 0 || sides == 0) return 0;
            var phase = Math.PI * (d + .52 * Math.Sin(.42 * x + .21 * d) + .36 * Math.Sin(.67 * d - .3 * x)) / 3.65;
            var lane = x + .82 * ends * Math.Cos(phase) + .36 * Math.Sin(.29 * d + .47 * x);
            var ridge = Math.Cos(2 * Math.PI * lane / 3.9);
            var row = Math.Cos(2 * phase - .32 * Math.Cos(2 * phase));
            var height = .31 + .044 * Math.Sin(1.1 * x + .5 * d) + .03 * Math.Cos(.87 * d - .6 * x);
            return Metre * ends * sides * height * (ridge + (.55 + .36 * ridge) * row);
        }

        static float[] Grow(float[] data, int k, int n, List<int> parents)
        {
            if (data == null) return null;
            var output = new float[(n + parents.Count / 2) * k];
            Array.Copy(data, output, data.Length);
            for (int i = 0, j = n * k; i < parents.Count; i += 2)
            {
                int a = k * parents[i], b = k * parents[i + 1];
                for (var t = 0; t < k; t++) output[j++] = (float)(((double)output[a + t] + output[b + t]) * .5);
            }
            return output;
        }

        // Split only edges with both ends in the field.
        static int Refine(GroundMesh mesh, bool[] inside)
        {
            var n = inside.Length;
            var src = mesh.Index;
            var edges = new Dictionary<long, int>();
            var parents = new List<int>();
            var patch = new List<int>();
            var count = 0;
            int Mid(int a, int b)
            {
                var key = (long)Math.Min(a, b) * (1L << 24) + Math.Max(a, b);
                if (edges.TryGetValue(key, out var found)) return found;
                var i = n + parents.Count / 2;
                parents.Add(a); parents.Add(b);
                edges[key] = i;
                return i;
            }
            void Split(int a, int b, int c, int depth, bool edgeOnly)
            {
                if (depth == 0) { patch.Add(a); patch.Add(b); patch.Add(c); return; }
                var ab = Mid(a, b);
                if (edgeOnly)
                {
                    Split(a, ab, c, depth - 1, true); Split(ab, b, c, depth - 1, true);
                    return;
                }
                int bc = Mid(b, c), ca = Mid(c, a);
                Split(a, ab, ca, depth - 1, false); Split(ab, b, bc, depth - 1, false);
                Split(ca, bc, c, depth - 1, false); Split(ab, bc, ca, depth - 1, false);
            }
            for (var i = 0; i < src.Length; i += 3)
            {
                int a = src[i], b = src[i + 1], c = src[i + 2];
                if (inside[a] && inside[b]) Split(a, b, c, 3, !inside[c]);
                else if (inside[b] && inside[c]) Split(b, c, a, 3, true);
                else if (inside[c] && inside[a]) Split(c, a, b, 3, true);
                else { src[count++] = a; src[count++] = b; src[count++] = c; }
            }
            var result = new int[count + patch.Count];
            Array.Copy(src, result, count);
            patch.CopyTo(result, count);
            mesh.Index = result;
            mesh.Position = Grow(mesh.Position, 3, n, parents);
            mesh.Snow = Grow(mesh.Snow, 1, n, parents);
            mesh.Groom = Grow(mesh.Groom, 4, n, parents);
            mesh.Normal = Grow(mesh.Normal, 3, n, parents);
            mesh.Glacier = Grow(mesh.Glacier, 1, n, parents);
            mesh.Shelter = Grow(mesh.Shelter, 1, n, parents);
            return count;
        }

        /// <summary>Bin the new triangles only; queries elsewhere retain the carved surface.</summary>
        sealed class PatchSampler
        {
            readonly float[] p;
            readonly int[] idx;
            readonly Dictionary<double, List<int>> bins = new();
            readonly Func<double, double, double> surface;

            static double Cell(double x) => Math.Floor(x / .055);

            public PatchSampler(GroundMesh mesh, int first, Func<double, double, double> surface)
            {
                p = mesh.Position;
                idx = mesh.Index;
                this.surface = surface;
                for (var i = first; i < idx.Length; i += 3)
                {
                    int a = 3 * idx[i], b = 3 * idx[i + 1], c = 3 * idx[i + 2];
                    double x0 = Cell(Math.Min(p[a], Math.Min(p[b], p[c]))), x1 = Cell(Math.Max(p[a], Math.Max(p[b], p[c])));
                    double z0 = Cell(Math.Min(p[a + 2], Math.Min(p[b + 2], p[c + 2]))), z1 = Cell(Math.Max(p[a + 2], Math.Max(p[b + 2], p[c + 2])));
                    for (var x = x0; x <= x1; x++)
                        for (var z = z0; z <= z1; z++)
                        {
                            var key = x + 4096 * z;
                            if (!bins.TryGetValue(key, out var bin)) bins[key] = bin = new List<int>();
                            bin.Add(i);
                        }
                }
            }

            public double At(double x, double z)
            {
                if (bins.TryGetValue(Cell(x) + 4096 * Cell(z), out var bin))
                    foreach (var i in bin)
                    {
                        int a = 3 * idx[i], b = 3 * idx[i + 1], c = 3 * idx[i + 2];
                        double bx = (double)p[b] - p[a], bz = (double)p[b + 2] - p[a + 2], cx = (double)p[c] - p[a], cz = (double)p[c + 2] - p[a + 2];
                        double dx = x - p[a], dz = z - p[a + 2], det = bx * cz - bz * cx;
                        double u = (dx * cz - dz * cx) / det, v = (bx * dz - bz * dx) / det;
                        if (u >= -1e-7 && v >= -1e-7 && u + v <= 1.0000001) return (1 - u - v) * p[a + 1] + u * p[b + 1] + v * p[c + 1];
                    }
                return surface(x, z);
            }
        }

        public static Func<double, double, double> Shape(GroundMesh mesh, List<Run> runs, Func<double, double, double> surface)
        {
            var run = runs.Find(r => r.Id == 2);
            if (run == null) return surface;
            var found = ChooseStart(run, surface);
            if (found == null) return surface;
            var start = found.Value;
            mesh.MogulField = run.At(start + Length / 2);
            var groom = mesh.Groom;
            var normal = mesh.Normal;
            var count = mesh.Count;
            var inside = new bool[count];
            for (var i = 0; i < count; i++)
            {
                var d = groom[4 * i + 1] - start;
                inside[i] = groom[4 * i + 3] == run.Id && Math.Abs(groom[4 * i]) < .44 && d > -.14 && d < Length + .14;
            }
            var first = Refine(mesh, inside);
            var p = mesh.Position;
            var g = mesh.Groom;
            for (var i = 0; i < mesh.Count; i++)
            {
                if (i < inside.Length && !inside[i]) continue;
                var dy = Relief((g[4 * i + 1] - start) / Metre, g[4 * i] / Metre);
                p[3 * i + 1] = (float)(p[3 * i + 1] + dy * Ease((g[4 * i + 2] - .5) * 2));
            }
            mesh.ComputeVertexNormals();
            var normals = mesh.Normal;
            for (var i = 0; i < inside.Length; i++)
                if (!inside[i]) { normals[3 * i] = normal[3 * i]; normals[3 * i + 1] = normal[3 * i + 1]; normals[3 * i + 2] = normal[3 * i + 2]; }
            return new PatchSampler(mesh, first, surface).At;
        }
    }
}
