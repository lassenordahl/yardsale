using System;
using System.Threading;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// Everyone's tracks under the skier's own, round the skier: the snowfield's window of tiles painted by
    /// an <see cref="ITrackPainter"/> on a thread of its own, nearest first. To be looked at only: the rider reads the
    /// snowfield's own tiles and never these. All its room is made at the start.
    /// </summary>
    public sealed class SharedTracks : IDisposable
    {
        enum State : byte { Empty, Wanted, Painting, Ready, Shown }

        public readonly ITrackPainter Painter;
        readonly int w;
        readonly State[] state;
        readonly int[] slotX, slotZ;
        readonly bool[] known;
        readonly byte[][] data;
        /// <summary>A tile put by: a byte of height, and half a byte each of how packed and how rough. Half what is drawn from.</summary>
        const int TileBytes = Snowfield.Tile * Snowfield.Tile * 2;
        readonly byte[] painted = new byte[Snowfield.Blank.Length];
        byte[] spare = new byte[TileBytes];
        public long Bytes => Painter.Bytes + (data.LongLength + 1) * TileBytes + painted.LongLength;
        readonly object gate = new();
        int cx, cz, open;
        bool closed;
        Thread thread;

        /// <summary>The most tiles put on the GPU in one frame (64 KB each).</summary>
        public int PerFrame = 4;
        /// <summary>Tiles painted so far, and the time it took (ms), for the traces.</summary>
        public int Painted { get; private set; }
        public double PaintMs { get; private set; }
        public double WorstMs { get; private set; }
        public Exception Failure { get; private set; }

        public SharedTracks(ITrackPainter painter, int windowTiles)
        {
            Painter = painter;
            w = windowTiles;
            state = new State[w * w]; slotX = new int[w * w]; slotZ = new int[w * w]; known = new bool[w * w];
            data = new byte[w * w][];
            for (var i = 0; i < data.Length; i++) data[i] = new byte[TileBytes];
        }

        /// <summary>Paint on a thread. Without it, <see cref="PaintAll"/> does it where it is called (tests).</summary>
        public void Run()
        {
            if (thread != null) return;
            thread = new Thread(Work) { IsBackground = true, Name = "Shared tracks", Priority = ThreadPriority.BelowNormal };
            thread.Start();
        }

        /// <summary>Tiles asked for and not yet on the GPU.</summary>
        public int Open { get { lock (gate) return open; } }

        internal void Centre(int tx, int tz) { lock (gate) { cx = tx; cz = tz; } }

        /// <summary>A slot of the window is to show this tile. True when it showed another.</summary>
        internal bool Want(int slot, int tx, int tz)
        {
            if (known[slot] && slotX[slot] == tx && slotZ[slot] == tz) return false;
            lock (gate)
            {
                if (state[slot] is State.Wanted or State.Painting or State.Ready) open--;
                known[slot] = true; slotX[slot] = tx; slotZ[slot] = tz;
                state[slot] = Painter.Near(tx, tz) ? State.Wanted : State.Empty;
                if (state[slot] == State.Wanted) { open++; Monitor.Pulse(gate); }
            }
            return true;
        }

        /// <summary>What a slot shows of everyone's tracks, or null.</summary>
        internal byte[] Shown(int slot) => state[slot] == State.Shown ? data[slot] : null;

        /// <summary>The nearest tile painted since, now to be shown.</summary>
        internal bool Take(out int slot, out int tx, out int tz)
        {
            lock (gate)
            {
                slot = open > 0 ? Nearest(State.Ready) : -1;
                tx = tz = 0;
                if (slot < 0) return false;
                state[slot] = State.Shown; open--;
                tx = slotX[slot]; tz = slotZ[slot];
                return true;
            }
        }

        int Nearest(State of)
        {
            int best = -1, least = int.MaxValue;
            for (var i = 0; i < state.Length; i++)
            {
                if (state[i] != of) continue;
                int x = slotX[i] - cx, z = slotZ[i] - cz, d = x * x + z * z;
                if (d < least) { least = d; best = i; }
            }
            return best;
        }

        bool PaintOne(int slot, int tx, int tz)
        {
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var any = Painter.Paint(tx, tz, painted);
            if (any) Pack(painted, spare);
            var ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            lock (gate)
            {
                Painted++; PaintMs += ms; WorstMs = Math.Max(WorstMs, ms);
                // Asked for something else meanwhile.
                if (state[slot] != State.Painting || slotX[slot] != tx || slotZ[slot] != tz) return any;
                if (!any) { state[slot] = State.Empty; open--; return false; }
                (data[slot], spare) = (spare, data[slot]);
                state[slot] = State.Ready;
            }
            return true;
        }

        void Work()
        {
            try
            {
                while (true)
                {
                    int slot, tx, tz;
                    lock (gate)
                    {
                        while (!closed && (slot = Nearest(State.Wanted)) < 0) Monitor.Wait(gate);
                        if (closed) return;
                        slot = Nearest(State.Wanted);
                        state[slot] = State.Painting;
                        tx = slotX[slot]; tz = slotZ[slot];
                    }
                    PaintOne(slot, tx, tz);
                }
            }
            catch (Exception e) { Failure = e; }
        }

        /// <summary>Paint every tile asked for, here and now.</summary>
        public void PaintAll()
        {
            if (thread != null) throw new InvalidOperationException("The thread paints.");
            for (int slot; (slot = Nearest(State.Wanted)) >= 0;)
            {
                state[slot] = State.Painting;
                PaintOne(slot, slotX[slot], slotZ[slot]);
            }
        }

        public void Dispose()
        {
            lock (gate) { closed = true; Monitor.PulseAll(gate); }
            thread?.Join();
        }

        static void Pack(byte[] tile, byte[] into)
        {
            for (int i = 0, o = 0; i < tile.Length; i += 4, o += 2)
            {
                into[o] = tile[i];
                into[o + 1] = (byte)((tile[i + 1] + 8) / 17 << 4 | (tile[i + 2] + 8) / 17);
            }
        }

        /// <summary>
        /// The skier's own marks over everyone's, rows y0 to y0 + rows: a cut goes to its own floor or stays at theirs, a
        /// pile lies on what was there, and a fresh clean cut is clean.
        /// </summary>
        public static void Over(byte[] own, byte[] under, byte[] into, int y0, int rows)
        {
            int from = y0 * Snowfield.Tile * 4, to = (y0 + rows) * Snowfield.Tile * 4;
            own ??= Snowfield.Blank;
            for (var i = from; i < to; i += 4)
            {
                int a = own[i], b = under[i >> 1], two = under[(i >> 1) + 1], pack = own[i + 1], rough = own[i + 2], old = (two & 15) * 17;
                into[i] = (byte)(a <= 128 ? Math.Min(a, b) : Math.Min(255, b + a - 128));
                into[i + 1] = (byte)Math.Max(pack, (two >> 4) * 17);
                into[i + 2] = (byte)Math.Max(rough, old * (255 - pack) / 255);
                into[i + 3] = 0;
            }
        }
    }
}
