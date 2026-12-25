using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Ski.Sim.Ride;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// The line one run left in the snow, as little as will draw it again: a key every <see cref="KeyM"/> metres on the
    /// snow, in strokes (a jump lifts the pen). Positions are whole snowfield texels (4 cm).
    /// </summary>
    public sealed class RunTrack
    {
        /// <summary>Metres between keys, and the longest step a key can take (a delta is one signed byte of texels).</summary>
        public const double KeyM = 2, TexelM = 0.04;
        public const int MaxStep = 126;

        public struct Key
        {
            /// <summary>Texels.</summary>
            public int X, Z;
            /// <summary>The lean on the edge (-1..1), and the slip between the way it points and the way it goes (radians).</summary>
            public sbyte Edge, Beta;
            /// <summary>How deep it sank, straight down (cm, 6 bits), and how clean the carve was (0..3, 2 bits).</summary>
            public byte Mark;
            /// <summary>The first of a stroke.</summary>
            public bool Start;

            public const double EdgeUnit = 1 / 60.0, BetaUnit = Math.PI / 127;
        }

        public Key[] Keys = Array.Empty<Key>();
        /// <summary>How old it is: 0 fresh, 255 nearly snowed over.</summary>
        public byte Age;

        /// <summary>How clean a carve is, 0..1 (SkierBody.Stamp's): packed snow, on an edge, no skid.</summary>
        public static double Clean(RiderState s)
        {
            var soft = Clamp01(s.Sink / 0.3);
            return (1 - soft) * Clamp01(Math.Abs(s.Edge) * 1.7) * (1 - Clamp01(s.Skid * 3)) * (1 - s.Slide) * Clamp01(s.Snow.Firm * 1.5);
        }

        internal static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        public static Key At(RiderState s, bool start) => new()
        {
            X = (int)Math.Floor(s.P.X / TexelM), Z = (int)Math.Floor(s.P.Z / TexelM), Start = start,
            Edge = (sbyte)Math.Round(Math.Max(-1, Math.Min(1, s.Edge)) / Key.EdgeUnit),
            Beta = (sbyte)Math.Round(Math.Max(-Math.PI, Math.Min(Math.PI, s.Beta)) / Key.BetaUnit),
            Mark = (byte)((int)Math.Round(Math.Max(0, Math.Min(.63, s.Sink / Math.Max(.5, s.N.Y))) * 100) | (int)Math.Round(3 * Clean(s)) << 6),
        };
    }

    /// <summary>Writes down a run as it is skied. No garbage until the run ends.</summary>
    public sealed class RunRecorder
    {
        /// <summary>A run shorter than this many keys is not worth keeping.</summary>
        const int Fewest = 10;
        readonly RunTrack.Key[] keys;
        int count, stroke;
        double lastX, lastZ;
        bool down;
        /// <summary>A run is over: its line.</summary>
        public event Action<RunTrack> Done;
        public int Count => count;

        public RunRecorder(int most = 20000) => keys = new RunTrack.Key[most];

        /// <summary>A step of the ride: on the snow, or not (in the air, or fallen).</summary>
        public void Step(RiderState s, bool riding)
        {
            if (!riding || !s.Grounded) { Lift(); return; }
            var d = JsMath.Hypot(s.P.X - lastX, s.P.Z - lastZ);
            // Further than a key can say: a lift, or a teleport.
            if (down && d > (RunTrack.MaxStep - 2) * RunTrack.TexelM) Lift();
            if (down && d < RunTrack.KeyM || count == keys.Length) return;
            keys[count++] = RunTrack.At(s, !down);
            stroke = down ? stroke + 1 : 1;
            down = true;
            lastX = s.P.X; lastZ = s.P.Z;
        }

        void Lift()
        {
            // One key is no line.
            if (down && stroke == 1) count--;
            down = false;
        }

        public void End()
        {
            Lift();
            if (count >= Fewest && Done != null)
            {
                var run = new RunTrack { Keys = new RunTrack.Key[count] };
                Array.Copy(keys, run.Keys, count);
                Done(run);
            }
            count = 0;
        }
    }

    /// <summary>
    /// Many runs in one file. Columns of second differences, gzipped: about 1 byte a metre. The header says which
    /// mountain the lines were skied on, since they fit no other.
    /// </summary>
    public static class RunFile
    {
        const int Magic = 0x4b525459; // "YTRK"
        const int Version = 1;

        public static byte[] Write(IReadOnlyList<RunTrack> runs, int mountain)
        {
            using var result = new MemoryStream();
            using (var zip = new GZipStream(result, CompressionLevel.Optimal, true))
            using (var w = new BinaryWriter(zip))
            {
                w.Write(Magic); w.Write(Version); w.Write(mountain); w.Write(runs.Count);
                var total = 0;
                foreach (var r in runs)
                {
                    w.Write(r.Age); w.Write(r.Keys.Length);
                    total += r.Keys.Length;
                }
                var col = new byte[5][];
                for (var c = 0; c < 5; c++) col[c] = new byte[total];
                var starts = new List<int>();
                var i = 0;
                foreach (var r in runs)
                {
                    int pdx = 0, pdz = 0, pe = 0, pb = 0;
                    for (var k = 0; k < r.Keys.Length; k++, i++)
                    {
                        var key = r.Keys[k];
                        if (k == 0 || key.Start)
                        {
                            starts.Add(i); starts.Add(key.X); starts.Add(key.Z);
                            pdx = pdz = pe = pb = 0;
                        }
                        else
                        {
                            int dx = key.X - r.Keys[k - 1].X, dz = key.Z - r.Keys[k - 1].Z;
                            if (Math.Abs(dx) > RunTrack.MaxStep || Math.Abs(dz) > RunTrack.MaxStep) throw new InvalidDataException($"A step of {dx}, {dz} texels in a run.");
                            col[0][i] = unchecked((byte)(dx - pdx)); col[1][i] = unchecked((byte)(dz - pdz));
                            pdx = dx; pdz = dz;
                        }
                        col[2][i] = unchecked((byte)(key.Edge - pe)); col[3][i] = unchecked((byte)(key.Beta - pb));
                        pe = key.Edge; pb = key.Beta;
                        col[4][i] = key.Mark;
                    }
                }
                w.Write(starts.Count / 3);
                foreach (var v in starts) w.Write(v);
                foreach (var c in col) w.Write(c);
            }
            return result.ToArray();
        }

        /// <summary>The runs of a file, or none if it is of another mountain or another version. Throws on a broken one.</summary>
        public static List<RunTrack> Read(byte[] bytes, int mountain)
        {
            using var r = new BinaryReader(new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress));
            var runs = new List<RunTrack>();
            if (r.ReadInt32() != Magic) throw new InvalidDataException("Not a file of runs.");
            if (r.ReadInt32() != Version || r.ReadInt32() != mountain) return runs;
            var n = r.ReadInt32();
            const int most = 40_000_000;
            if (n < 0 || n > 1_000_000) throw new InvalidDataException($"{n} runs.");
            long total = 0;
            for (var i = 0; i < n; i++)
            {
                var age = r.ReadByte();
                var count = r.ReadInt32();
                total += count;
                if (count < 0 || total > most) throw new InvalidDataException("Too many keys.");
                runs.Add(new RunTrack { Age = age, Keys = new RunTrack.Key[count] });
            }
            var strokes = r.ReadInt32();
            if (strokes < 0 || strokes > total) throw new InvalidDataException($"{strokes} strokes.");
            var starts = new int[strokes * 3];
            for (var i = 0; i < starts.Length; i++) starts[i] = r.ReadInt32();
            var col = new byte[5][];
            for (var c = 0; c < 5; c++)
            {
                col[c] = r.ReadBytes((int)total);
                if (col[c].Length != total) throw new EndOfStreamException();
            }
            int at = 0, s = 0;
            foreach (var run in runs)
            {
                int x = 0, z = 0, dx = 0, dz = 0, e = 0, b = 0;
                for (var k = 0; k < run.Keys.Length; k++, at++)
                {
                    var start = s < strokes && starts[s * 3] == at;
                    if (start)
                    {
                        x = starts[s * 3 + 1]; z = starts[s * 3 + 2]; s++;
                        dx = dz = e = b = 0;
                    }
                    else
                    {
                        dx = unchecked((sbyte)(dx + col[0][at])); dz = unchecked((sbyte)(dz + col[1][at]));
                        x += dx; z += dz;
                    }
                    e = unchecked((sbyte)(e + col[2][at])); b = unchecked((sbyte)(b + col[3][at]));
                    run.Keys[k] = new RunTrack.Key { X = x, Z = z, Edge = (sbyte)e, Beta = (sbyte)b, Mark = col[4][at], Start = start };
                }
            }
            return runs;
        }
    }
}
