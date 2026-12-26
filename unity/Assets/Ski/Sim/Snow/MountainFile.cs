using System;
using System.IO;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// The mountain as everyone has left it, in one small file made by services/tracks (mountain.rs; the layout is in
    /// docs/shared-tracks.md): how many runs went over each 8 m square, and pieces of real lines by 128 m cells. The file
    /// is kept as it came, and a cell is only read when somebody skis near it.
    /// </summary>
    public sealed class MountainFile
    {
        public const int Unit = 2, Cell = 1600, Square = 100, Cells = 36, Squares = Cells * Cell / Square, Half = Cells * Cell / 2, Longest = 16;
        const int Magic = 0x4e544d59; // "YMTN"
        const int Version = 1, Scale = 14, Low = 1 << 23, Most = 25 << 20;

        /// <summary>One of the shares-of-2^14 tables the file is packed with.</summary>
        sealed class Table
        {
            public readonly ushort[] Freq, Cum;
            readonly byte[] near = new byte[257];

            public Table(BinaryReader r, int n)
            {
                Freq = new ushort[n]; Cum = new ushort[n];
                var sum = 0;
                for (var i = 0; i < n; i++)
                {
                    Cum[i] = (ushort)sum;
                    Freq[i] = r.ReadUInt16();
                    if (Freq[i] == 0) throw new InvalidDataException("An empty share.");
                    sum += Freq[i];
                    if (sum > 1 << Scale) break;
                }
                if (sum != 1 << Scale) throw new InvalidDataException("Shares that do not add up.");
                for (int k = 0, s = 0; k < 256; k++)
                {
                    while (s + 1 < n && Cum[s + 1] <= k << Scale - 8) s++;
                    near[k] = (byte)s;
                }
            }

            public int Find(int v)
            {
                int s = near[v >> Scale - 8];
                while (s + 1 < Cum.Length && Cum[s + 1] <= v) s++;
                return s;
            }
        }

        struct Reader
        {
            readonly byte[] data;
            readonly int end;
            int at;
            uint x;

            public Reader(byte[] data, int at, int size)
            {
                if (size < 4) throw new InvalidDataException("A cell cut short.");
                this.data = data; end = at + size;
                x = (uint)(data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3]);
                this.at = at + 4;
            }

            void Advance(int start, int freq)
            {
                x = (uint)freq * (x >> Scale) + (x & (1 << Scale) - 1) - (uint)start;
                while (x < Low)
                {
                    if (at >= end) throw new InvalidDataException("A cell cut short.");
                    x = x << 8 | data[at++];
                }
            }

            public int Get(Table t)
            {
                var s = t.Find((int)(x & (1 << Scale) - 1));
                Advance(t.Cum[s], t.Freq[s]);
                return s;
            }

            public int Raw(int bits)
            {
                var v = (int)(x & (1 << Scale) - 1) >> Scale - bits;
                Advance(v << Scale - bits, 1 << Scale - bits);
                return v;
            }
        }

        public struct Stroke
        {
            /// <summary>Where it starts, in units of 8 cm, and its first step among the cell's.</summary>
            public int X, Z, First;
            public byte Count, Before, After, Age;
        }

        /// <summary>A cell read out: its strokes, the newest first.</summary>
        public sealed class CellData
        {
            public int Index = -1, Count;
            public readonly Stroke[] Strokes;
            public readonly byte[] Heading, State;
            internal long Used;
            public CellData(int most) { Strokes = new Stroke[most]; Heading = new byte[most * Longest]; State = new byte[most * Longest]; }
        }

        readonly byte[] file;
        readonly int[] at = new int[Cells * Cells], size = new int[Cells * Cells], count = new int[Cells * Cells];
        readonly Table counts, ages;
        readonly Table[] turn, sink, clean, slip;

        public int Runs { get; }
        public int Day { get; }
        /// <summary>log2(1 + runs) in quarters, by 8 m squares, x first.</summary>
        public readonly byte[] Traffic = new byte[Squares * Squares];
        public int MostStrokes { get; }
        public int Strokes { get; }
        public long Bytes => file.LongLength + Traffic.LongLength;

        /// <summary>Throws on a file that is broken, or of another mountain or version.</summary>
        public MountainFile(byte[] file, int mountain)
        {
            this.file = file;
            if (file.Length > Most) throw new InvalidDataException("Too big a file.");
            using var r = new BinaryReader(new MemoryStream(file));
            if (r.ReadInt32() != Magic || r.ReadUInt16() != Version || r.ReadUInt16() != Cells) throw new InvalidDataException("Not a file of a mountain, or of another version.");
            if (r.ReadInt32() != mountain) throw new InvalidDataException("Another mountain.");
            Day = r.ReadInt32();
            Runs = r.ReadInt32();
            Table[] Some(int contexts, int n)
            {
                var t = new Table[contexts];
                for (var i = 0; i < contexts; i++) t[i] = new Table(r, n);
                return t;
            }
            counts = Some(1, Longest)[0]; ages = Some(1, 8)[0];
            turn = Some(4, 256); sink = Some(8, 8); clean = Some(4, 4); slip = Some(5, 5);
            var flow = Some(8, 64);
            var n = r.ReadInt32();
            var here = (int)r.BaseStream.Position;
            if (n < 0 || n > file.Length - here) throw new InvalidDataException("Traffic cut short.");
            var d = new Reader(file, here, n);
            for (var i = 0; i < Traffic.Length; i++)
            {
                int left = i % Squares > 0 ? Traffic[i - 1] : 0, up = i >= Squares ? Traffic[i - Squares] : 0;
                Traffic[i] = (byte)d.Get(flow[FlowContext(left + up)]);
            }
            r.BaseStream.Position = here + n;
            long start = here + n + Cells * Cells * 8;
            for (var i = 0; i < at.Length; i++)
            {
                size[i] = r.ReadInt32(); count[i] = r.ReadInt32();
                // The fewest bits a stroke can take are its place and heading: 30.
                if (size[i] < 0 || count[i] < 0 || start + size[i] > file.Length || count[i] > size[i] / 3) throw new InvalidDataException("A cell cut short.");
                at[i] = (int)start;
                start += size[i];
                MostStrokes = Math.Max(MostStrokes, count[i]);
                Strokes += count[i];
            }
            if (start != file.Length) throw new InvalidDataException("More than there should be.");
        }

        static int FlowContext(int sum) => sum == 0 ? 0 : sum <= 7 ? 1 : sum <= 15 ? 2 : sum <= 25 ? 3 : sum <= 37 ? 4 : sum <= 51 ? 5 : sum <= 70 ? 6 : 7;

        static int TurnContext(byte bend)
        {
            var b = Math.Abs((int)(sbyte)bend);
            return b <= 1 ? 0 : b <= 4 ? 1 : b <= 9 ? 2 : 3;
        }

        public int CountIn(int cx, int cz) => cx < 0 || cz < 0 || cx >= Cells || cz >= Cells ? 0 : count[cz * Cells + cx];

        /// <summary>Read a cell out. No garbage.</summary>
        public void Read(int cell, CellData into)
        {
            into.Index = cell;
            into.Count = 0;
            if (count[cell] == 0) return;
            int x0 = cell % Cells * Cell - Half, z0 = cell / Cells * Cell - Half, k = 0;
            var d = new Reader(file, at[cell], size[cell]);
            for (var i = 0; i < count[cell]; i++)
            {
                var s = new Stroke { First = k, Count = (byte)(d.Get(counts) + 1), Age = (byte)d.Get(ages), X = x0 + d.Raw(11), Z = z0 + d.Raw(11), Before = (byte)d.Raw(8) };
                byte heading = s.Before, bend = 0;
                for (var j = 0; j <= s.Count; j++)
                {
                    bend += (byte)d.Get(turn[TurnContext(bend)]);
                    heading += bend;
                    if (j < s.Count) into.Heading[k + j] = heading;
                    else s.After = heading;
                }
                int a = 0, b = 0, c = 2;
                for (var j = 0; j < s.Count; j++)
                {
                    a = d.Get(sink[a]); b = d.Get(clean[b]); c = d.Get(slip[c]);
                    into.State[k + j] = (byte)(a | b << 3 | c << 5);
                }
                k += s.Count;
                into.Strokes[i] = s;
            }
            into.Count = count[cell];
        }
    }
}
