using System;
using Ski.Sim.Mountain;

namespace Ski.BurstTerrain
{
    /// <summary>
    /// The knots and wild cells one tile's samples read, worked out once before its vertices (each knot and cell by
    /// one thread) and then shared read-only, so the job threads do not each derive them again in their own caches.
    /// A sample outside the window falls back to the thread's memo. Values are the same either way.
    /// </summary>
    public unsafe struct TileWindow
    {
        // How far a tile sample reaches past its vertices: the rim normal's .34, then the snow envelope's widest
        // neighbour (.52 across the wind), then the cubic's support (one knot below, two above).
        const double Reach = .34 + .52;

        public int KnotI0, KnotJ0, KnotW, KnotH;
        public int CellI0, CellJ0, CellW, CellH;
        public double* Knots;
        public Feature* Cells;

        public int KnotCount => KnotW * KnotH;
        public int CellCount => CellW * CellH;

        /// <summary>The window of a tile whose vertices span [x0, x1] × [z0, z1]; the caller points it at its storage.</summary>
        public static TileWindow For(double x0, double x1, double z0, double z1)
        {
            var w = new TileWindow
            {
                KnotI0 = (int)Math.Floor((x0 - Reach) / WinterB.KnotStep) - 1,
                KnotJ0 = (int)Math.Floor((z0 - Reach) / WinterB.KnotStep) - 1,
                CellI0 = (int)Math.Floor((x0 - .34 - Wild.REACH) / Wild.CELL),
                CellJ0 = (int)Math.Floor((z0 - .34 - Wild.REACH) / Wild.CELL),
            };
            w.KnotW = (int)Math.Floor((x1 + Reach) / WinterB.KnotStep) + 2 - w.KnotI0 + 1;
            w.KnotH = (int)Math.Floor((z1 + Reach) / WinterB.KnotStep) + 2 - w.KnotJ0 + 1;
            w.CellW = (int)Math.Floor((x1 + .34 + Wild.REACH) / Wild.CELL) - w.CellI0 + 1;
            w.CellH = (int)Math.Floor((z1 + .34 + Wild.REACH) / Wild.CELL) - w.CellJ0 + 1;
            return w;
        }

        public bool Knot(int i, int j, out double value)
        {
            int a = i - KnotI0, b = j - KnotJ0;
            if ((uint)a < (uint)KnotW && (uint)b < (uint)KnotH) { value = Knots[b * KnotW + a]; return true; }
            value = 0;
            return false;
        }

        public bool Cell(int i, int j, out Feature value)
        {
            int a = i - CellI0, b = j - CellJ0;
            if ((uint)a < (uint)CellW && (uint)b < (uint)CellH) { value = Cells[b * CellW + a]; return true; }
            value = default;
            return false;
        }

        /// <summary>Fills knot <paramref name="k"/> of the window (the pre-pass; the window is not in use yet).</summary>
        public void FillKnot(ref WinterB winter, int k, ref WinterCache cache) =>
            Knots[k] = winter.Rock((KnotI0 + k % KnotW) * WinterB.KnotStep, (KnotJ0 + k / KnotW) * WinterB.KnotStep, ref cache);

        public void FillCell(ref WinterB winter, int k, ref WinterCache cache) =>
            Cells[k] = winter.Cell(CellI0 + k % CellW, CellJ0 + k / CellW, ref cache);

        /// <summary>
        /// Vertex <paramref name="v"/> of a tile on axes <paramref name="xs"/> × <paramref name="zs"/> through window
        /// <paramref name="window"/> (filled, or null): its height and snow, and on the border its rim normal (zero
        /// inside). TileGroundJob runs this for every vertex.
        /// </summary>
        public static void Vertex(ref WinterB winter, ref WinterCache cache, TileWindow* window, float* xs, int nx, float* zs, int nz, int v,
            float* height, float* snow, float* rim)
        {
            var before = cache.Window;
            cache.Window = window;
            int a = v % nx, b = v / nx;
            float x = xs[a], z = zs[b];
            winter.TileVertex(x, z, ref cache, out height[v], out snow[v]);
            float rx = 0, ry = 0, rz = 0;
            if (a == 0 || b == 0 || a == nx - 1 || b == nz - 1) winter.RimNormal(x, z, ref cache, out rx, out ry, out rz);
            rim[3 * v] = rx; rim[3 * v + 1] = ry; rim[3 * v + 2] = rz;
            cache.Window = before;
        }
    }
}
