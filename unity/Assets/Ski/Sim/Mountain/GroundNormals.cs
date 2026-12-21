using System;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// The ground's vertex normals, as three.js and core.mjs make them: <c>computeVertexNormals</c> (area-weighted face
    /// normals), <c>rimNormal</c> (the rim's normals from the height function, so neighbours agree), and
    /// <c>smoothNormals</c> (average over triangle neighbours, rim pinned). Float32 like the BufferAttributes.
    /// Positions here are in mountain units, sim frame.
    /// </summary>
    public static class GroundNormals
    {
        /// <summary>three.js BufferGeometry.computeVertexNormals for an indexed geometry.</summary>
        public static float[] Compute(float[] p, int[] idx, float[] normals = null)
        {
            var n = normals ?? new float[p.Length];
            Array.Clear(n, 0, n.Length);
            for (var t = 0; t < idx.Length; t += 3)
            {
                int a = 3 * idx[t], b = 3 * idx[t + 1], c = 3 * idx[t + 2];
                float cbx = p[c] - p[b], cby = p[c + 1] - p[b + 1], cbz = p[c + 2] - p[b + 2];
                float abx = p[a] - p[b], aby = p[a + 1] - p[b + 1], abz = p[a + 2] - p[b + 2];
                float x = cby * abz - cbz * aby, y = cbz * abx - cbx * abz, z = cbx * aby - cby * abx;
                n[a] += x; n[a + 1] += y; n[a + 2] += z;
                n[b] += x; n[b + 1] += y; n[b + 2] += z;
                n[c] += x; n[c + 1] += y; n[c + 2] += z;
            }
            for (var i = 0; i < n.Length; i += 3)
            {
                var l = (float)Math.Sqrt(n[i] * n[i] + n[i + 1] * n[i + 1] + n[i + 2] * n[i + 2]);
                if (l > 0) { n[i] /= l; n[i + 1] /= l; n[i + 2] /= l; }
            }
            return n;
        }

        /// <summary>core.mjs rimNormal: the normal from central differences of bed + depth at two spans.</summary>
        public static void Rim(Func<double, double, double> surface, double x, double z, float[] into, int at)
        {
            double nx = 0, nz = 0;
            foreach (var e in Spans)
            {
                nx += (surface(x - e, z) - surface(x + e, z)) / (2 * e);
                nz += (surface(x, z - e) - surface(x, z + e)) / (2 * e);
            }
            nx /= 2; nz /= 2;
            var l = JsMath.Hypot(nx, 1, nz);
            into[at] = (float)(nx / l); into[at + 1] = (float)(1 / l); into[at + 2] = (float)(nz / l);
        }

        static readonly double[] Spans = { .17, .34 };

        /// <summary>core.mjs rimNormals: every vertex on the bounding rim takes <see cref="Rim"/>.</summary>
        public static void RimAll(float[] p, float[] n, Func<double, double, double> surface)
        {
            Bounds(p, out var x0, out var x1, out var z0, out var z1);
            for (var i = 0; i < p.Length; i += 3)
            {
                float x = p[i], z = p[i + 2];
                if (x > x0 && x < x1 && z > z0 && z < z1) continue;
                Rim(surface, x, z, n, i);
            }
        }

        /// <summary>core.mjs smoothNormals: the mogul run's vertices (groom w near 2) keep their own normals.</summary>
        public static void Smooth(float[] p, int[] idx, float[] n, int passes = 2, float[] groom = null) => Smooth(p, idx, n, passes, null, null, groom);

        /// <summary><see cref="Smooth(float[], int[], float[], int)"/> with caller-kept scratch (at least the vertex
        /// count of flags and the normals' length of floats), so a worker smoothing tile after tile makes no garbage.</summary>
        public static void Smooth(float[] p, int[] idx, float[] n, int passes, bool[] pinnedScratch, float[] sumScratch, float[] groom = null)
        {
            Bounds(p, out var x0, out var x1, out var z0, out var z1);
            var count = p.Length / 3;
            var pinned = pinnedScratch != null && pinnedScratch.Length >= count ? pinnedScratch : new bool[count];
            for (var i = 0; i < count; i++)
            {
                float x = p[3 * i], z = p[3 * i + 2];
                pinned[i] = x <= x0 || x >= x1 || z <= z0 || z >= z1 ||
                            (groom != null && groom[4 * i + 2] > 0 && Math.Abs(groom[4 * i + 3] - 2) < .25);
            }
            var sum = sumScratch != null && sumScratch.Length >= n.Length ? sumScratch : new float[n.Length];
            for (var pass = 0; pass < passes; pass++)
            {
                Array.Copy(n, sum, n.Length);
                for (var t = 0; t < idx.Length; t += 3)
                {
                    int a = 3 * idx[t], b = 3 * idx[t + 1], c = 3 * idx[t + 2];
                    for (var k = 0; k < 3; k++)
                    {
                        sum[a + k] += .5f * (n[b + k] + n[c + k]);
                        sum[b + k] += .5f * (n[a + k] + n[c + k]);
                        sum[c + k] += .5f * (n[a + k] + n[b + k]);
                    }
                }
                for (var i = 0; i < count; i++)
                {
                    if (pinned[i]) continue;
                    var j = 3 * i;
                    var l = JsMath.Hypot(sum[j], sum[j + 1], sum[j + 2]);
                    if (l == 0) l = 1;
                    n[j] = (float)(sum[j] / l); n[j + 1] = (float)(sum[j + 1] / l); n[j + 2] = (float)(sum[j + 2] / l);
                }
            }
        }

        static void Bounds(float[] p, out float x0, out float x1, out float z0, out float z1)
        {
            x0 = z0 = float.PositiveInfinity; x1 = z1 = float.NegativeInfinity;
            for (var i = 0; i < p.Length; i += 3)
            {
                float x = p[i], z = p[i + 2];
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
            }
        }
    }
}
