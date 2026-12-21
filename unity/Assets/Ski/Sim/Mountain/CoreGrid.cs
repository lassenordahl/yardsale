using System;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// core.mjs: the 512² core grid. Seed 178 is cached in winter.bin: one shared X/Z axis (piecewise uniform), then
    /// heights and snow for n² corner vertices followed by (n-1)² cell-centre vertices, as float32. Every cell has a
    /// fifth vertex at its centre and four faces (a, b, m), (b, b+1, m), (b+1, a+1, m), (a+1, a, m).
    /// </summary>
    public sealed class CoreGrid
    {
        public const int N = 512;
        public const int Cells = (N - 1) * (N - 1);
        public const int Vertices = N * N + Cells;
        public const float CoverScale = .08f;

        /// <summary>The raw winter.bin layout: axis[N], heights[Vertices], snow[Vertices].</summary>
        public readonly float[] Data;

        public CoreGrid(float[] data)
        {
            if (data.Length != N + 2 * Vertices) throw new ArgumentException("Incomplete mountain");
            Data = data;
        }

        public static CoreGrid FromBytes(byte[] bytes)
        {
            var data = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, data, 0, data.Length * 4);
            return new CoreGrid(data);
        }

        public byte[] ToBytes()
        {
            var bytes = new byte[Data.Length * 4];
            Buffer.BlockCopy(Data, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        public float Axis(int i) => Data[i];
        public float Height(int vertex) => Data[N + vertex];
        public float Snow(int vertex) => Data[N + Vertices + vertex];

        /// <summary>A copy of the axis with heights and snow cleared (NaN), ready for <see cref="Terrain.Regenerate"/>.</summary>
        public static float[] Blank(float[] axis)
        {
            var data = new float[N + 2 * Vertices];
            Array.Copy(axis, data, N);
            for (var i = N; i < data.Length; i++) data[i] = float.NaN;
            return data;
        }

        public float[] AxisCopy()
        {
            var axis = new float[N];
            Array.Copy(Data, axis, N);
            return axis;
        }

        /// <summary>core.mjs unpack: positions (x, height, z per vertex, sim frame) and the four-faces-per-cell index.</summary>
        public void Unpack(out float[] positions, out int[] indices)
        {
            positions = new float[Vertices * 3];
            indices = new int[Cells * 12];
            for (var z = 0; z < N; z++)
                for (var x = 0; x < N; x++)
                {
                    int a = z * N + x, b = a + N;
                    Vertex(positions, a, Data[x], Data[z]);
                    if (x == N - 1 || z == N - 1) continue;
                    int cell = z * (N - 1) + x, m = N * N + cell, k = cell * 12;
                    Vertex(positions, m, (Data[x] + Data[x + 1]) / 2, (Data[z] + Data[z + 1]) / 2);
                    indices[k] = a; indices[k + 1] = b; indices[k + 2] = m;
                    indices[k + 3] = b; indices[k + 4] = b + 1; indices[k + 5] = m;
                    indices[k + 6] = b + 1; indices[k + 7] = a + 1; indices[k + 8] = m;
                    indices[k + 9] = a + 1; indices[k + 10] = a; indices[k + 11] = m;
                }
        }

        void Vertex(float[] positions, int i, float x, float z)
        {
            positions[3 * i] = x;
            positions[3 * i + 1] = Data[N + i];
            positions[3 * i + 2] = z;
        }

        /// <summary>Index of the centre vertex of cell (x, z).</summary>
        public static int Centre(int x, int z) => N * N + z * (N - 1) + x;

        /// <summary>The fractional vertex index of a coordinate on the piecewise-uniform axis (core.mjs axisIndex).</summary>
        public double AxisIndex(double v)
        {
            int lo = 0, hi = N - 1;
            if (v <= Data[0]) return (v - Data[0]) / (Data[1] - Data[0]);
            if (v >= Data[N - 1]) return N - 1 + (v - Data[N - 1]) / (Data[N - 1] - Data[N - 2]);
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                if (Data[mid] <= v) lo = mid; else hi = mid;
            }
            return lo + (v - Data[lo]) / (Data[hi] - Data[lo]);
        }
    }
}
