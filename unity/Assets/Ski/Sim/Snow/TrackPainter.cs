using System;
using System.Collections.Generic;

namespace Ski.Sim.Snow
{
    /// <summary>Tracks to be drawn on any tile of the snowfield, by one thread at a time.</summary>
    public interface ITrackPainter
    {
        int Runs { get; }
        /// <summary>Metres of line there is to draw.</summary>
        double LengthM { get; }
        /// <summary>Memory it holds.</summary>
        long Bytes { get; }
        /// <summary>Whether there may be anything on a tile. Any thread may ask.</summary>
        bool Near(int tx, int tz);
        bool Paint(int tx, int tz, byte[] data);
        /// <summary>One more over the same tracks, for another thread.</summary>
        ITrackPainter Another();
        /// <summary>Memory another one takes.</summary>
        long BytesEach { get; }
    }

    /// <summary>
    /// Everyone's runs, ready to draw: any tile of the snowfield, painted from the lines that cross it, the same every
    /// time. Lines are kept as signed bytes from key to key in blocks of <see cref="BlockKeys"/> (6 bytes a key in all),
    /// found by a coarse grid. Painting reads only, so any one thread may do it while the game runs.
    /// </summary>
    public sealed class TrackPainter : ITrackPainter
    {
        const int Tile = Snowfield.Tile, Zero = 128, BlockKeys = 16;
        const int CellShift = 10; // 1024 texels, 41 m: 8 tiles
        /// <summary>How far a line's marks reach from it, texels: the skis across the way they go, and the snow they throw.</summary>
        const int Reach = 48;
        /// <summary>The most stretches of line drawn on one tile, the newest: a start everyone uses is trodden flat long before.</summary>
        public const int MostBlocks = 28;

        struct Block { public int X, Z, First, X0, X1, Z0, Z1; public byte Count, Age; }

        readonly sbyte[] dx, dz, edge, beta;
        readonly byte[] mark;
        readonly bool[] start;
        readonly Block[] blocks;
        readonly Dictionary<long, (int first, int count)> cells = new();
        readonly int[] inCells;
        int[] picked = new int[MostBlocks];

        public int Runs { get; }
        public int Keys => dx.Length;
        public double LengthM { get; }
        public long Bytes => dx.LongLength * 6 + blocks.LongLength * 36 + inCells.LongLength * 4;

        public long BytesEach => MostBlocks * 4;

        public ITrackPainter Another()
        {
            var p = (TrackPainter)MemberwiseClone();
            p.picked = new int[MostBlocks];
            return p;
        }

        static long CellKey(int x, int z) => ((long)x << 32) | (uint)z;

        /// <summary>Oldest first: the later of two lines cuts through the earlier.</summary>
        public TrackPainter(IReadOnlyList<RunTrack> runs)
        {
            Runs = runs.Count;
            var n = 0;
            foreach (var r in runs) n += r.Keys.Length;
            dx = new sbyte[n]; dz = new sbyte[n]; edge = new sbyte[n]; beta = new sbyte[n]; mark = new byte[n]; start = new bool[n];
            var list = new List<Block>(n / BlockKeys + runs.Count * 8);
            var i = 0;
            foreach (var r in runs)
                for (var k = 0; k < r.Keys.Length; k++, i++)
                {
                    var key = r.Keys[k];
                    start[i] = k == 0 || key.Start;
                    edge[i] = key.Edge; beta[i] = key.Beta; mark[i] = key.Mark;
                    if (!start[i])
                    {
                        dx[i] = checked((sbyte)(key.X - r.Keys[k - 1].X)); dz[i] = checked((sbyte)(key.Z - r.Keys[k - 1].Z));
                        LengthM += JsMath.Hypot(dx[i], dz[i]) * RunTrack.TexelM;
                        // The step into this key belongs to the block before it.
                        var last = list[^1];
                        Grow(ref last, key.X, key.Z);
                        list[^1] = last;
                    }
                    if (start[i] || list[^1].Count == BlockKeys)
                        list.Add(new Block { X = key.X, Z = key.Z, First = i, X0 = key.X, X1 = key.X, Z0 = key.Z, Z1 = key.Z, Age = r.Age });
                    var b = list[^1];
                    b.Count++;
                    Grow(ref b, key.X, key.Z);
                    list[^1] = b;
                }
            blocks = list.ToArray();
            var counts = new Dictionary<long, int>();
            var total = 0;
            foreach (var b in blocks)
                for (var cz = (b.Z0 - Reach) >> CellShift; cz <= (b.Z1 + Reach) >> CellShift; cz++)
                    for (var cx = (b.X0 - Reach) >> CellShift; cx <= (b.X1 + Reach) >> CellShift; cx++)
                    {
                        counts.TryGetValue(CellKey(cx, cz), out var c);
                        counts[CellKey(cx, cz)] = c + 1;
                        total++;
                    }
            inCells = new int[total];
            total = 0;
            foreach (var c in counts) { cells[c.Key] = (total, 0); total += c.Value; }
            for (var j = 0; j < blocks.Length; j++)
            {
                var b = blocks[j];
                for (var cz = (b.Z0 - Reach) >> CellShift; cz <= (b.Z1 + Reach) >> CellShift; cz++)
                    for (var cx = (b.X0 - Reach) >> CellShift; cx <= (b.X1 + Reach) >> CellShift; cx++)
                    {
                        var c = cells[CellKey(cx, cz)];
                        inCells[c.first + c.count] = j;
                        cells[CellKey(cx, cz)] = (c.first, c.count + 1);
                    }
            }
        }

        static void Grow(ref Block b, int x, int z)
        {
            b.X0 = Math.Min(b.X0, x); b.X1 = Math.Max(b.X1, x); b.Z0 = Math.Min(b.Z0, z); b.Z1 = Math.Max(b.Z1, z);
        }

        /// <summary>Whether any line runs near a tile, by the coarse grid.</summary>
        public bool Near(int tx, int tz) => cells.ContainsKey(CellKey(tx >> CellShift - 7, tz >> CellShift - 7));

        /// <summary>
        /// Paint tile (tx, tz) into <paramref name="data"/> as the snowfield keeps it. False, and nothing written, when no
        /// line crosses it. One caller at a time.
        /// </summary>
        public bool Paint(int tx, int tz, byte[] data) => Paint(tx, tz, data, true);

        /// <param name="fresh">On untouched snow, or over what is in <paramref name="data"/> already.</param>
        public bool Paint(int tx, int tz, byte[] data, bool fresh)
        {
            if (!cells.TryGetValue(CellKey(tx >> CellShift - 7, tz >> CellShift - 7), out var cell)) return false;
            int x0 = tx * Tile, z0 = tz * Tile, n = 0;
            for (var j = cell.first + cell.count - 1; j >= cell.first && n < MostBlocks; j--)
            {
                ref readonly var b = ref blocks[inCells[j]];
                if (b.X0 - Reach < x0 + Tile && b.X1 + Reach > x0 && b.Z0 - Reach < z0 + Tile && b.Z1 + Reach > z0 && Crosses(b, x0, z0)) picked[n++] = inCells[j];
            }
            if (n == 0) return false;
            if (fresh) Buffer.BlockCopy(Snowfield.Blank, 0, data, 0, data.Length);
            while (--n >= 0) Draw(blocks[picked[n]], x0, z0, data);
            return true;
        }

        /// <summary>A block's box is wide where its line is not: whether a step of it comes near the tile.</summary>
        bool Crosses(in Block b, int x0, int z0)
        {
            int x = b.X, z = b.Z;
            for (var k = b.First; k < b.First + b.Count && k + 1 < dx.Length && !start[k + 1]; k++)
            {
                int nx = x + dx[k + 1], nz = z + dz[k + 1];
                if (StepNear(x, z, nx, nz, x0, z0)) return true;
                x = nx; z = nz;
            }
            return false;
        }

        static bool StepNear(int ax, int az, int bx, int bz, int x0, int z0) =>
            Math.Min(ax, bx) - Reach < x0 + Tile && Math.Max(ax, bx) + Reach > x0 && Math.Min(az, bz) - Reach < z0 + Tile && Math.Max(az, bz) + Reach > z0;

        TrackBrush.Mark MarkAt(int k) => new()
        {
            Sink = (mark[k] & 63) * .01f, Clean = (mark[k] >> 6) / 3f, Lean = edge[k] * (float)RunTrack.Key.EdgeUnit, Slip = beta[k] * (float)RunTrack.Key.BetaUnit,
        };

        void Draw(in Block b, int x0, int z0, byte[] data)
        {
            int x = b.X, z = b.Z;
            var fade = 1 - .65f * b.Age / 255;
            for (var k = b.First; k < b.First + b.Count && k + 1 < dx.Length && !start[k + 1]; k++)
            {
                int ex = dx[k + 1], ez = dz[k + 1];
                if (StepNear(x, z, x + ex, z + ez, x0, z0))
                {
                    // A smooth line through the keys (Catmull-Rom), its ends carried straight on.
                    float m0x = start[k] ? ex : .5f * (dx[k] + ex), m0z = start[k] ? ez : .5f * (dz[k] + ez);
                    var ends = k + 2 >= dx.Length || start[k + 2];
                    float m1x = ends ? ex : .5f * (ex + dx[k + 2]), m1z = ends ? ez : .5f * (ez + dz[k + 2]);
                    TrackBrush.Step(data, x - x0 + .5f, z - z0 + .5f, ex, ez, m0x, m0z, m1x, m1z, MarkAt(k), MarkAt(k + 1), fade);
                }
                x += ex; z += ez;
            }
        }
    }
}
