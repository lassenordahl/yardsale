using System;
using System.Collections.Generic;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// Everyone's runs, ready to draw: any tile of the snowfield, painted from the lines that cross it, the same every
    /// time. Lines are kept as signed bytes from key to key in blocks of <see cref="BlockKeys"/> (6 bytes a key in all),
    /// found by a coarse grid. Painting reads only, so any one thread may do it while the game runs.
    /// </summary>
    public sealed class TrackPainter
    {
        const int Tile = Snowfield.Tile, Zero = 128, BlockKeys = 16;
        const int CellShift = 10; // 1024 texels, 41 m: 8 tiles
        /// <summary>How far a line's marks reach from it, texels: the skis across the way they go, and the snow they throw.</summary>
        const int Reach = 48;
        /// <summary>The most stretches of line drawn on one tile, the newest: a start everyone uses is trodden flat long before.</summary>
        public const int MostBlocks = 28;
        /// <summary>Between the middles of the skis, and how long they are (metres).</summary>
        const float Stance = .34f, SkiLength = 1.8f;
        const float HalfWidth = .055f, HalfWaist = .047f;

        struct Block { public int X, Z, First, X0, X1, Z0, Z1; public byte Count, Age; }

        readonly sbyte[] dx, dz, edge, beta;
        readonly byte[] mark;
        readonly bool[] start;
        readonly Block[] blocks;
        readonly Dictionary<long, (int first, int count)> cells = new();
        readonly int[] inCells;
        readonly int[] picked = new int[MostBlocks];

        public int Runs { get; }
        public int Keys => dx.Length;
        public double LengthM { get; }
        public long Bytes => dx.LongLength * 6 + blocks.LongLength * 36 + inCells.LongLength * 4;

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
        public bool Paint(int tx, int tz, byte[] data)
        {
            if (!cells.TryGetValue(CellKey(tx >> CellShift - 7, tz >> CellShift - 7), out var cell)) return false;
            int x0 = tx * Tile, z0 = tz * Tile, n = 0;
            for (var j = cell.first + cell.count - 1; j >= cell.first && n < MostBlocks; j--)
            {
                ref readonly var b = ref blocks[inCells[j]];
                if (b.X0 - Reach < x0 + Tile && b.X1 + Reach > x0 && b.Z0 - Reach < z0 + Tile && b.Z1 + Reach > z0 && Crosses(b, x0, z0)) picked[n++] = inCells[j];
            }
            if (n == 0) return false;
            Buffer.BlockCopy(Snowfield.Blank, 0, data, 0, data.Length);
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
                    Step(x - x0 + .5f, z - z0 + .5f, ex, ez, m0x, m0z, m1x, m1z, k, fade, data);
                }
                x += ex; z += ez;
            }
        }

        const int Pieces = 4;

        void Step(float x, float z, float ex, float ez, float m0x, float m0z, float m1x, float m1z, int k, float fade, byte[] data)
        {
            const float T = 1 / (float)RunTrack.TexelM;
            float px = x, pz = z, ptx = m0x, ptz = m0z;
            for (var i = 1; i <= Pieces; i++)
            {
                float t = i / (float)Pieces, t2 = t * t, t3 = t2 * t, mid = t - .5f / Pieces;
                float a = -2 * t3 + 3 * t2, b = t3 - 2 * t2 + t, c = t3 - t2;
                float qx = x + a * ex + b * m0x + c * m1x, qz = z + a * ez + b * m0z + c * m1z;
                float da = -6 * t2 + 6 * t, db = 3 * t2 - 4 * t + 1, dc = 3 * t2 - 2 * t;
                float qtx = da * ex + db * m0x + dc * m1x, qtz = da * ez + db * m0z + dc * m1z;
                // What SkierBody.Stamp makes of the ride, from what the key kept of it.
                float sink = Mix(mark[k] & 63, mark[k + 1] & 63, mid) * .01f, clean = Mix(mark[k] >> 6, mark[k + 1] >> 6, mid) / 3;
                float lean = Mix(edge[k], edge[k + 1], mid) * (float)RunTrack.Key.EdgeUnit, slip = Mix(beta[k], beta[k + 1], mid) * (float)RunTrack.Key.BetaUnit;
                float soft = Unit(sink / .3f), across = Math.Abs((float)Math.Sin(slip));
                float half = Mix(Mix(HalfWaist, HalfWidth + .009f, soft) * Mix(1, .4f, clean), .046f, clean) * T;
                half = Math.Max(half, .5f * SkiLength * across * T);
                float depth = (Math.Max(.012f, Math.Min(.58f, sink + .012f + .022f * Math.Abs(lean) * (1 - soft))) + .045f * clean) * fade;
                float pack = Math.Min(1, Math.Max(.25f, .3f + soft * .5f + .6f * clean)) * fade;
                float thrown = Math.Min(.34f, sink * (.3f + .55f * across) + .1f * across + .03f * Math.Abs(lean) * (1 - soft)) * (1 - clean) * fade;
                var side = slip != 0 && across > .1f ? Math.Sign(slip) : Math.Sign(lean);
                float pr = 1 / Math.Max(1e-3f, (float)Math.Sqrt(ptx * ptx + ptz * ptz)), qr = 1 / Math.Max(1e-3f, (float)Math.Sqrt(qtx * qtx + qtz * qtz));
                // To the right of the way it goes: (cos, -sin) of the heading.
                float prx = ptz * pr, prz = -ptx * pr, qrx = qtz * qr, qrz = -qtx * qr;
                for (var ski = -1; ski <= 1; ski += 2)
                {
                    // Turned across the line, the skis stand less far apart.
                    var o = ski * .5f * Stance * T * (float)Math.Cos(slip);
                    Press(data, px + prx * o, pz + prz * o, qx + qrx * o, qz + qrz * o, half, depth, pack, (1 - clean) * fade);
                    if (thrown <= .008f || side == 0) continue;
                    var pile = Math.Max(half * 1.4f, .07f * T);
                    if (across > .1f) pile = Math.Max(.07f * T, HalfWidth * 1.4f * T);
                    var out_ = half + pile * .9f;
                    Pile(data, px + prx * (o + side * out_), pz + prz * (o + side * out_), qx + qrx * (o + side * out_), qz + qrz * (o + side * out_), pile, thrown, .12f + thrown);
                    if (soft > .35f && across < .25f)
                        Pile(data, px + prx * (o - side * out_), pz + prz * (o - side * out_), qx + qrx * (o - side * out_), qz + qrz * (o - side * out_), pile, thrown * .7f, .12f + thrown);
                }
                if (sink > .2f)
                {
                    // Deep snow: the legs push a wide trough and heap its sides.
                    var deep = sink - .2f;
                    Press(data, px, pz, qx, qz, .34f * T, (.06f + deep * .9f) * fade, .25f * fade, fade);
                    for (var w = -1; w <= 1; w += 2)
                    {
                        var o = w * .62f * T;
                        Pile(data, px + prx * o, pz + prz * o, qx + qrx * o, qz + qrz * o, .2f * T, (.05f + deep * .5f) * (w == side ? 1 : .6f) * fade, .3f);
                    }
                }
                px = qx; pz = qz; ptx = qtx; ptz = qtz;
            }
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Unit(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>Snowfield.Press on one tile, in its own texels and in floats.</summary>
        static void Press(byte[] data, float ax, float az, float bx, float bz, float rad, float depthM, float pack, float rough)
        {
            rad = Math.Max(.8f, rad);
            float wall = Math.Min(1.6f, .5f + rad * .35f), reach = rad + wall, floor = Zero - Math.Min(depthM / (float)Snowfield.RangeM, 1) * 127, g = pack * 255, r = rough * 255;
            if (!Box(ax, az, bx, bz, reach, out var i0, out var i1, out var j0, out var j1)) return;
            float dx = bx - ax, dz = bz - az, l2 = Math.Max(1e-9f, dx * dx + dz * dz), inner = Math.Max(0, rad - wall), inner2 = inner * inner, reach2 = reach * reach;
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    float x = i + .5f - ax, z = j + .5f - az, t = Unit((x * dx + z * dz) / l2);
                    x -= dx * t; z -= dz * t;
                    var d2 = x * x + z * z;
                    if (d2 >= reach2) continue;
                    float w = 1;
                    if (d2 > inner2)
                    {
                        w = Unit((reach - (float)Math.Sqrt(d2)) / (2 * wall));
                        w = w * w * (3 - 2 * w);
                    }
                    var o = (j * Tile + i) * 4;
                    int cur = data[o];
                    var target = floor * w + Math.Max(cur, Zero) * (1 - w);
                    if (target < cur - .5f) data[o] = (byte)(target + .5f);
                    if (g * w > data[o + 1]) data[o + 1] = (byte)(g * w);
                    // A clean cut through churned snow is clean again.
                    var b = data[o + 2];
                    data[o + 2] = (byte)Math.Max(r * w, b * (1 - w) + Math.Min(b, r) * w);
                }
        }

        /// <summary>Snowfield.Pile on one tile.</summary>
        static void Pile(byte[] data, float ax, float az, float bx, float bz, float rad, float heightM, float capM)
        {
            float add = heightM / (float)Snowfield.RangeM * 127, cap = Zero + Math.Min(capM / (float)Snowfield.RangeM, 1) * 127, dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            if (add < .5f || l2 < 1e-4f || !Box(ax, az, bx, bz, rad, out var i0, out var i1, out var j0, out var j1)) return;
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    float x = i + .5f - ax, z = j + .5f - az, t = (x * dx + z * dz) / l2;
                    if (t < 0 || t >= 1) continue;
                    x -= dx * t; z -= dz * t;
                    var q = 1 - (x * x + z * z) / (rad * rad);
                    if (q <= 0) continue;
                    var o = (j * Tile + i) * 4;
                    var next = Math.Min(cap, (float)Math.Floor(data[o] + add * q * q + .5f));
                    if (next <= data[o]) continue;
                    data[o] = (byte)next;
                    if (data[o + 2] < 150 * q) data[o + 2] = (byte)(150 * q);
                }
        }

        static bool Box(float ax, float az, float bx, float bz, float reach, out int i0, out int i1, out int j0, out int j1)
        {
            i0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - reach)); i1 = Math.Min(Tile - 1, (int)Math.Ceiling(Math.Max(ax, bx) + reach));
            j0 = Math.Max(0, (int)Math.Floor(Math.Min(az, bz) - reach)); j1 = Math.Min(Tile - 1, (int)Math.Ceiling(Math.Max(az, bz) + reach));
            return i0 <= i1 && j0 <= j1;
        }
    }
}
