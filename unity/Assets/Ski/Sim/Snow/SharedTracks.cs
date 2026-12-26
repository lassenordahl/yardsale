using System;
using System.Threading;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// Everyone's tracks under the skier's own, round the skier: the snowfield's window of tiles painted by
    /// an <see cref="ITrackPainter"/> on threads of its own, nearest first. To be looked at only: the rider reads the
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
        /// <summary>A painter, and the tile it is at.</summary>
        sealed class Hand
        {
            public ITrackPainter Painter;
            public readonly byte[] Painted = new byte[Snowfield.Blank.Length];
            public byte[] Spare = new byte[TileBytes];
        }

        readonly Hand[] hands;
        public long Bytes => Painter.Bytes + (hands.Length - 1) * Painter.BytesEach + data.LongLength * TileBytes + hands.Length * (TileBytes + (long)Snowfield.Blank.Length);
        readonly object gate = new();
        int cx, cz, open;
        bool closed;
        Thread[] threads;

        /// <summary>The most tiles put on the GPU in one frame (64 KB each): a few as the window moves, more when all of it is new.</summary>
        public int PerFrame = 4, PerFrameNew = 16;
        internal int Now => Open > w * w / 4 ? Math.Max(PerFrame, PerFrameNew) : PerFrame;
        /// <summary>Tiles painted so far, and the time it took (ms), for the traces.</summary>
        public int Painted { get; private set; }
        public double PaintMs { get; private set; }
        public double WorstMs { get; private set; }
        public Exception Failure { get; private set; }

        public SharedTracks(ITrackPainter painter, int windowTiles, int threads = 1)
        {
            Painter = painter;
            hands = new Hand[threads];
            for (var i = 0; i < threads; i++) hands[i] = new Hand { Painter = i == 0 ? painter : painter.Another() };
            w = windowTiles;
            state = new State[w * w]; slotX = new int[w * w]; slotZ = new int[w * w]; known = new bool[w * w];
            data = new byte[w * w][];
            for (var i = 0; i < data.Length; i++) data[i] = new byte[TileBytes];
        }

        /// <summary>Paint on a thread. Without it, <see cref="PaintAll"/> does it where it is called (tests).</summary>
        public void Run()
        {
            if (threads != null) return;
            threads = new Thread[hands.Length];
            for (var i = 0; i < threads.Length; i++)
            {
                var hand = hands[i];
                threads[i] = new Thread(() => Work(hand)) { IsBackground = true, Name = "Shared tracks", Priority = ThreadPriority.BelowNormal };
                threads[i].Start();
            }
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

        bool PaintOne(Hand hand, int slot, int tx, int tz)
        {
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var any = hand.Painter.Paint(tx, tz, hand.Painted);
            if (any) Pack(hand.Painted, hand.Spare);
            var ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            lock (gate)
            {
                Painted++; PaintMs += ms; WorstMs = Math.Max(WorstMs, ms);
                // Asked for something else meanwhile.
                if (state[slot] != State.Painting || slotX[slot] != tx || slotZ[slot] != tz) return any;
                if (!any) { state[slot] = State.Empty; open--; return false; }
                (data[slot], hand.Spare) = (hand.Spare, data[slot]);
                state[slot] = State.Ready;
            }
            return true;
        }

        void Work(Hand hand)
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
                    PaintOne(hand, slot, tx, tz);
                }
            }
            catch (Exception e) { Failure = e; }
        }

        /// <summary>Paint every tile asked for, here and now.</summary>
        public void PaintAll()
        {
            if (threads != null) throw new InvalidOperationException("The threads paint.");
            for (int slot; (slot = Nearest(State.Wanted)) >= 0;)
            {
                state[slot] = State.Painting;
                PaintOne(hands[0], slot, slotX[slot], slotZ[slot]);
            }
        }

        public void Dispose()
        {
            lock (gate) { closed = true; Monitor.PulseAll(gate); }
            if (threads != null) foreach (var t in threads) t.Join();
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
