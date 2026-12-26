using System;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// Draws the snowfield's tiles from a <see cref="MountainFile"/>: ground trodden by hundreds is packed and dull, and on
    /// it go the newest lines there are. The skier's own runs (from this phone) go over them. Holds a few cells read out,
    /// round the skier; the rest stay packed.
    /// </summary>
    public sealed class MountainPainter : ITrackPainter
    {
        const int Tile = Snowfield.Tile, CellTexels = MountainFile.Cell * MountainFile.Unit, HalfTexels = MountainFile.Half * MountainFile.Unit;
        /// <summary>How far a stroke reaches from its start (64 m), and its marks from it, in texels.</summary>
        const int Reach = 1600, Marks = 48;
        /// <summary>The window is a cell across, so with what reaches into it nine at most.</summary>
        const int Kept = 12;
        /// <summary>Lines on one tile. Past this it is all cut up anyway.</summary>
        public const int MostStrokes = 32;
        /// <summary>From how many runs (log2) the snow starts to look trodden, and where it can look no more so.</summary>
        const float From = 5, To = 10;

        static readonly float[] Sinks = { .01f, .04f, .08f, .14f, .2f, .265f, .34f, .42f }, Slips = { -.9f, -.27f, 0, .27f, .9f };

        readonly MountainFile file;
        TrackPainter mine;
        MountainFile.CellData[] cells;
        readonly float[] wayX = new float[256], wayZ = new float[256];
        MountainFile.CellData[] near;
        int[] next;
        (MountainFile.CellData cell, int stroke)[] picked;
        long clock;

        public int Runs => file.Runs + (mine?.Runs ?? 0);
        /// <summary>As if every stroke were a whole one.</summary>
        public double LengthM => file.Strokes * 64.0 + (mine?.LengthM ?? 0);
        public long Bytes { get; }

        public MountainPainter(MountainFile file, TrackPainter mine = null)
        {
            this.file = file;
            this.mine = mine;
            Room();
            // A step is 4 m, rounded as the service rounds it.
            for (var h = 0; h < 256; h++)
            {
                var a = h * 2 * Math.PI / 256;
                wayX[h] = (float)(Math.Round(Math.Sin(a) * 12800) / 256 * MountainFile.Unit);
                wayZ[h] = (float)(Math.Round(Math.Cos(a) * 12800) / 256 * MountainFile.Unit);
            }
            Bytes = file.Bytes + BytesEach + (mine?.Bytes ?? 0);
        }

        public long BytesEach => Kept * (long)file.MostStrokes * (20 + 2 * MountainFile.Longest);

        void Room()
        {
            cells = new MountainFile.CellData[Kept];
            for (var i = 0; i < Kept; i++) cells[i] = new MountainFile.CellData(file.MostStrokes);
            near = new MountainFile.CellData[9]; next = new int[9];
            picked = new (MountainFile.CellData, int)[MostStrokes];
        }

        public ITrackPainter Another()
        {
            var p = (MountainPainter)MemberwiseClone();
            p.Room();
            p.mine = (TrackPainter)mine?.Another();
            return p;
        }

        static int CellOf(int texel) => (texel + HalfTexels) / CellTexels - (texel < -HalfTexels ? 1 : 0);

        public bool Near(int tx, int tz)
        {
            int x = tx * Tile, z = tz * Tile;
            for (var cz = CellOf(z - Reach - Marks); cz <= CellOf(z + Tile + Reach + Marks); cz++)
                for (var cx = CellOf(x - Reach - Marks); cx <= CellOf(x + Tile + Reach + Marks); cx++)
                    if (file.CountIn(cx, cz) > 0) return true;
            return mine != null && mine.Near(tx, tz);
        }

        MountainFile.CellData Open(int cell)
        {
            MountainFile.CellData oldest = null;
            foreach (var c in cells)
            {
                if (c.Index == cell) { c.Used = ++clock; return c; }
                if (oldest == null || c.Used < oldest.Used) oldest = c;
            }
            // Nobody's until it is read: a cell that breaks off must not be found again half full.
            oldest.Index = -1;
            file.Read(cell, oldest);
            oldest.Used = ++clock;
            return oldest;
        }

        public bool Paint(int tx, int tz, byte[] data)
        {
            int x0 = tx * Tile, z0 = tz * Tile, n = 0, found = 0;
            for (var cz = CellOf(z0 - Reach - Marks); cz <= CellOf(z0 + Tile + Reach + Marks); cz++)
                for (var cx = CellOf(x0 - Reach - Marks); cx <= CellOf(x0 + Tile + Reach + Marks); cx++)
                    if (file.CountIn(cx, cz) > 0) { near[n] = Open(cz * MountainFile.Cells + cx); next[n++] = 0; }
            // The newest first, whichever cell they start in.
            for (var age = 0; age < 8 && found < MostStrokes; age++)
                for (var c = 0; c < n && found < MostStrokes; c++)
                    for (; next[c] < near[c].Count && near[c].Strokes[next[c]].Age <= age && found < MostStrokes; next[c]++)
                        if (Crosses(near[c], next[c], x0, z0)) picked[found++] = (near[c], next[c]);
            var trodden = Trodden(x0, z0);
            if (found == 0 && !trodden) return mine != null && mine.Paint(tx, tz, data);
            Buffer.BlockCopy(Snowfield.Blank, 0, data, 0, data.Length);
            if (trodden) Tread(x0, z0, data);
            while (--found >= 0) Draw(picked[found].cell, picked[found].stroke, x0, z0, data);
            mine?.Paint(tx, tz, data, false);
            return true;
        }

        static bool StepNear(float ax, float az, float bx, float bz) =>
            Math.Min(ax, bx) - Marks < Tile && Math.Max(ax, bx) + Marks > 0 && Math.Min(az, bz) - Marks < Tile && Math.Max(az, bz) + Marks > 0;

        bool Crosses(MountainFile.CellData c, int stroke, int x0, int z0)
        {
            ref readonly var s = ref c.Strokes[stroke];
            float x = s.X * MountainFile.Unit - x0, z = s.Z * MountainFile.Unit - z0, far = s.Count * 100 + Marks;
            if (x - far > Tile || x + far < 0 || z - far > Tile || z + far < 0) return false;
            for (var k = s.First; k < s.First + s.Count; k++)
            {
                float nx = x + wayX[c.Heading[k]], nz = z + wayZ[c.Heading[k]];
                if (StepNear(x, z, nx, nz)) return true;
                x = nx; z = nz;
            }
            return false;
        }

        static TrackBrush.Mark MarkOf(byte state, byte from, byte to) => new()
        {
            Sink = Sinks[state & 7], Clean = (state >> 3 & 3) / 3f, Slip = Slips[Math.Min(4, state >> 5)],
            // How hard it bends says how far over the skier was. A right turn is a lean of more than 0, and takes the heading down.
            Lean = Math.Max(-1, Math.Min(1, (sbyte)(byte)(from - to) / 14f)),
        };

        void Draw(MountainFile.CellData c, int stroke, int x0, int z0, byte[] data)
        {
            ref readonly var s = ref c.Strokes[stroke];
            float x = s.X * MountainFile.Unit - x0 + .5f, z = s.Z * MountainFile.Unit - z0 + .5f, fade = 1 - .65f * s.Age / 7;
            var before = s.Before;
            for (int k = s.First, last = s.First + s.Count - 1; k <= last; k++)
            {
                byte h = c.Heading[k], after = k < last ? c.Heading[k + 1] : s.After;
                float ex = wayX[h], ez = wayZ[h];
                if (StepNear(x, z, x + ex, z + ez))
                    TrackBrush.Step(data, x, z, ex, ez, .5f * (wayX[before] + ex), .5f * (wayZ[before] + ez), .5f * (ex + wayX[after]), .5f * (ez + wayZ[after]),
                        MarkOf(c.State[k], before, h), MarkOf(c.State[Math.Min(last, k + 1)], h, after), fade);
                x += ex; z += ez;
                before = h;
            }
        }

        /// <summary>Runs over the middle of a square, as log2.</summary>
        float Busy(int sx, int sz) => sx < 0 || sz < 0 || sx >= MountainFile.Squares || sz >= MountainFile.Squares ? 0 : file.Traffic[sz * MountainFile.Squares + sx] * .25f;

        const float SquareTexels = MountainFile.Square * MountainFile.Unit;

        bool Trodden(int x0, int z0)
        {
            int i0 = (int)Math.Floor((x0 + HalfTexels) / SquareTexels - .5f), j0 = (int)Math.Floor((z0 + HalfTexels) / SquareTexels - .5f);
            for (var j = j0; j <= j0 + 2; j++) for (var i = i0; i <= i0 + 2; i++) if (Busy(i, j) > From) return true;
            return false;
        }

        /// <summary>Snow many have been over: packed, and a little rough, evenly from square to square.</summary>
        void Tread(int x0, int z0, byte[] data)
        {
            for (var j = 0; j < Tile; j++)
            {
                float v = (z0 + j + .5f + HalfTexels) / SquareTexels - .5f;
                var sz = (int)Math.Floor(v);
                v -= sz;
                int had = int.MinValue;
                float a = 0, b = 0;
                for (var i = 0; i < Tile; i++)
                {
                    float u = (x0 + i + .5f + HalfTexels) / SquareTexels - .5f;
                    var sx = (int)Math.Floor(u);
                    u -= sx;
                    if (sx != had)
                    {
                        had = sx;
                        a = Busy(sx, sz) * (1 - v) + Busy(sx, sz + 1) * v;
                        b = Busy(sx + 1, sz) * (1 - v) + Busy(sx + 1, sz + 1) * v;
                    }
                    var t = (a + (b - a) * u - From) / (To - From);
                    if (t <= 0) continue;
                    if (t > 1) t = 1;
                    var o = (j * Tile + i) * 4;
                    data[o + 1] = (byte)(90 * t); data[o + 2] = (byte)(110 * t);
                }
            }
        }
    }
}
