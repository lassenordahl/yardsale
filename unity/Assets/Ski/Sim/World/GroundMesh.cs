using System;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    /// <summary>
    /// The core mesh as world.mjs shapes it (core.mjs unpack's BufferGeometry): positions, the fan indices, the snow
    /// depth per vertex, and once the runs are graded the groom attribute (across, s, pack, run id per vertex).
    /// Float32 like the attributes; every write rounds as a Float32Array store does.
    /// </summary>
    public sealed class GroundMesh
    {
        public float[] Position;
        public int[] Index;
        public float[] Snow;
        public float[] Groom;
        public float[] Normal;
        /// <summary>The chute's ice mask and how sheltered each vertex is (chute.mjs), once incised.</summary>
        public float[] Glacier, Shelter;
        /// <summary>userData.moguls: the mogul field's landmark, when there is one.</summary>
        public RunAt? MogulField;

        public int Count => Position.Length / 3;

        public static GroundMesh FromGrid(CoreGrid grid)
        {
            grid.Unpack(out var p, out var idx);
            var snow = new float[CoreGrid.Vertices];
            Array.Copy(grid.Data, CoreGrid.N + CoreGrid.Vertices, snow, 0, snow.Length);
            return new GroundMesh { Position = p, Index = idx, Snow = snow };
        }

        public GroundMesh Clone() => new()
        {
            Position = (float[])Position.Clone(), Index = Index, Snow = (float[])Snow.Clone(),
            Groom = (float[])Groom?.Clone(), Normal = (float[])Normal?.Clone(), MogulField = MogulField,
            Glacier = (float[])Glacier?.Clone(), Shelter = (float[])Shelter?.Clone(),
        };

        /// <summary>BufferGeometry.computeVertexNormals.</summary>
        public void ComputeVertexNormals() => Normal = GroundNormals.Compute(Position, Index, Normal);

        public float X(int i) => Position[3 * i];
        public float Y(int i) => Position[3 * i + 1];
        public float Z(int i) => Position[3 * i + 2];
    }

    /// <summary>world.mjs sampler(g): the height of the core mesh, read live from its positions.</summary>
    public sealed class Sampler
    {
        readonly GroundMesh g;
        readonly double[] xs;
        readonly int[] cells;

        public Sampler(GroundMesh mesh)
        {
            g = mesh;
            var p = mesh.Position;
            var idx = mesh.Index;
            // The cells' corner x values, sorted and unique: the core axis without its last value.
            var set = new System.Collections.Generic.SortedSet<double>();
            for (var i = 0; i < idx.Length; i += 12) set.Add(p[3 * idx[i]]);
            xs = new double[set.Count];
            set.CopyTo(xs);
            var keys = new System.Collections.Generic.Dictionary<double, int>();
            for (var i = 0; i < xs.Length; i++) keys[xs[i]] = i;
            cells = new int[xs.Length * xs.Length];
            for (var i = 0; i < idx.Length; i += 12) cells[keys[p[3 * idx[i]]] + xs.Length * keys[p[3 * idx[i] + 2]]] = i;
        }

        int Lower(double x)
        {
            int a = 0, b = xs.Length;
            while (a + 1 < b)
            {
                var m = (a + b) >> 1;
                if (xs[m] <= x) a = m; else b = m;
            }
            return a;
        }

        public double At(double x, double z)
        {
            var p = g.Position;
            var idx = g.Index;
            var i = cells[Lower(x) + xs.Length * Lower(z)];
            int a = 3 * idx[i], b = 3 * idx[i + 1], c = 3 * idx[i + 4], d = 3 * idx[i + 7], m = 3 * idx[i + 2];
            double u = (x - p[a]) / ((double)p[d] - p[a]), v = (z - p[a + 2]) / ((double)p[b + 2] - p[a + 2]);
            var baseY = u + v < 1 ? p[a + 1] * (1 - u - v) : p[c + 1] * (u + v - 1);
            return baseY + JsMath.Max(v - u, 0) * p[b + 1] + JsMath.Max(u - v, 0) * p[d + 1] +
                   2 * JsMath.Min(JsMath.Min(u, v), JsMath.Min(1 - u, 1 - v)) * p[m + 1];
        }
    }
}
