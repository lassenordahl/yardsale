using System;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// world.mjs sampler(g): the height of the core mesh at (x, z), read off the cell's four faces as the mesh draws
    /// them (corner a, its row neighbour b, the far corner c, the column neighbour d, and the centre m). The world's
    /// shaping (moguls, ponds, the chute, the parks) writes into the grid's heights, and this reads them as they stand.
    /// </summary>
    public sealed class CoreSurface
    {
        readonly float[] data;
        readonly float[] xs;
        const int N = CoreGrid.N;

        public CoreSurface(CoreGrid grid)
        {
            data = grid.Data;
            // The cells' corner coordinates: the axis without its last value.
            xs = new float[N - 1];
            Array.Copy(data, xs, N - 1);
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
            int i = Lower(x), j = Lower(z);
            // Vertices of cell (i, j): a = j*N+i, b = a+N, c = b+1, d = a+1, m = the centre.
            int a = j * N + i, b = a + N, c = b + 1, d = a + 1, m = CoreGrid.Centre(i, j);
            double ax = data[i], az = data[j], dx = data[i + 1], bz = data[j + 1];
            double ya = data[N + a], yb = data[N + b], yc = data[N + c], yd = data[N + d], ym = data[N + m];
            double u = (x - ax) / (dx - ax), v = (z - az) / (bz - az);
            var baseY = u + v < 1 ? ya * (1 - u - v) : yc * (u + v - 1);
            return baseY + Math.Max(v - u, 0) * yb + Math.Max(u - v, 0) * yd + 2 * Math.Min(Math.Min(u, v), Math.Min(1 - u, 1 - v)) * ym;
        }
    }
}
