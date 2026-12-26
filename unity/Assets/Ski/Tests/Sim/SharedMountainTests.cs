using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Ski.Sim.Snow;

namespace Ski.Tests.Sim
{
    /// <summary>The mountain file services/tracks makes, read and drawn by the game.</summary>
    public sealed class SharedMountainTests
    {
        const int Mountain = 178, U = MountainFile.Unit;
        static string Data(string name) => Path.Combine(Goldens.Root, "services", "tracks", "testdata", name);
        static MountainFile file;
        static MountainFile Made => file ??= new MountainFile(File.ReadAllBytes(Data("mountain.bin")), Mountain);

        static IEnumerable<MountainFile.CellData> Cells(MountainFile f)
        {
            var c = new MountainFile.CellData(f.MostStrokes);
            for (var i = 0; i < MountainFile.Cells * MountainFile.Cells; i++) { f.Read(i, c); if (c.Count > 0) yield return c; }
        }

        [Test]
        public void TheGameReadsWhatTheServiceWrote()
        {
            var hash = 0xcbf29ce484222325UL;
            void Add(int v) => hash = unchecked((hash ^ (uint)v) * 0x100000001b3UL);
            int strokes = 0, steps = 0;
            foreach (var t in Made.Traffic) Add(t);
            foreach (var c in Cells(Made))
                for (var i = 0; i < c.Count; i++)
                {
                    var s = c.Strokes[i];
                    strokes++; steps += s.Count;
                    Add(s.X); Add(s.Z); Add(s.Before); Add(s.After); Add(s.Age);
                    for (var k = s.First; k < s.First + s.Count; k++) { Add(c.Heading[k]); Add(c.State[k]); }
                }
            Assert.That($"{Made.Runs} {strokes} {steps} {hash:x16}", Is.EqualTo(File.ReadAllText(Data("mountain.txt")).Trim()));
        }

        [Test]
        public void ABrokenFileIsRefused()
        {
            var bytes = File.ReadAllBytes(Data("mountain.bin"));
            Assert.That(() => new MountainFile(bytes, Mountain + 1), Throws.InstanceOf<InvalidDataException>());
            foreach (var n in new[] { 0, 3, 40, 3000, bytes.Length / 2, bytes.Length - 1 })
            {
                var cut = new byte[n];
                Array.Copy(bytes, cut, n);
                Assert.That(() => new MountainFile(cut, Mountain), Throws.InstanceOf<IOException>().Or.InstanceOf<InvalidDataException>(), $"the first {n} bytes");
            }
            // Bytes changed anywhere: refused, or drawn wrong, but never a crash of another kind.
            var random = new Random(4);
            for (var i = 0; i < 200; i++)
            {
                var worse = (byte[])bytes.Clone();
                worse[random.Next(worse.Length)] ^= (byte)(1 + random.Next(255));
                try { foreach (var _ in Cells(new MountainFile(worse, Mountain))) { } }
                catch (InvalidDataException) { }
                catch (EndOfStreamException) { }
            }
        }

        /// <summary>Along every line there is a groove, and tiles agree where they meet.</summary>
        [Test]
        public void LinesAreDrawnWhereTheyRan()
        {
            var p = new MountainPainter(Made);
            byte[] tile = new byte[65536], right = new byte[65536];
            int crowded = 0, drawn = 0, looked = 0, seams = 0, rows = 0;
            foreach (var c in Cells(Made))
                for (var i = 0; i < c.Count; i += 9)
                {
                    int x = c.Strokes[i].X * U, z = c.Strokes[i].Z * U, tx = x >> 7, tz = z >> 7;
                    Assert.That(p.Near(tx, tz));
                    // Where more start than a tile is given, the older ones are left out: that is meant.
                    var starts = 0;
                    for (var q = 0; q < c.Count; q++) if (c.Strokes[q].X * U >> 7 == tx && c.Strokes[q].Z * U >> 7 == tz) starts++;
                    if (starts > MountainPainter.MostStrokes / 2) { crowded++; continue; }
                    Assert.That(p.Paint(tx, tz, tile));
                    var deepest = 128;
                    // The skis run either side of the line.
                    for (var a = -7; a <= 7; a++) for (var b = -7; b <= 7; b++)
                        if (((x & 127) + a) is >= 0 and < 128 && ((z & 127) + b) is >= 0 and < 128) deepest = Math.Min(deepest, tile[(((z & 127) + b) * 128 + (x & 127) + a) * 4]);
                    looked++;
                    if (deepest < 127) drawn++;
                    if (!p.Paint(tx + 1, tz, right)) continue;
                    for (var j = 0; j < 128; j++) { rows++; if (Math.Abs(tile[(j * 128 + 127) * 4] - right[j * 128 * 4]) > 40) seams++; }
                }
            Console.WriteLine($"{drawn} of {looked} lines drawn where they start, {crowded} in a crowd not looked at; {seams} of {rows} rows do not meet");
            Assert.That(looked, Is.GreaterThan(20));
            Assert.That(drawn / (double)looked, Is.GreaterThan(.97));
            Assert.That(seams / (double)rows, Is.LessThan(.01));
        }

        [Test]
        public void DrawingItMakesNoGarbage()
        {
            var p = new MountainPainter(Made);
            var tile = new byte[65536];
            void All() { for (var z = -60; z < 60; z += 5) for (var x = -300; x < 300; x += 7) p.Paint(x, z, tile); }
            All();
            long Pass()
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                All();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Pass();
            var made = Pass();
            Assert.That(made, Is.EqualTo(0));
        }

        /// <summary>Three threads leave what one would, tile for tile.</summary>
        [Test]
        public void ManyHandsPaintTheSame()
        {
            var one = new MountainPainter(Made);
            var tiles = new List<(int x, int z)>();
            foreach (var c in Cells(Made)) for (var i = 0; i < c.Count; i += 3) tiles.Add((c.Strokes[i].X * U >> 7, c.Strokes[i].Z * U >> 7));
            var want = new Dictionary<(int, int), int>();
            int Sum(ITrackPainter p, (int x, int z) t, byte[] tile)
            {
                if (!p.Paint(t.x, t.z, tile)) return 0;
                var h = 17;
                foreach (var b in tile) h = unchecked(h * 31 + b);
                return h;
            }
            var room = new byte[65536];
            foreach (var t in tiles) want[t] = Sum(one, t, room);
            var wrong = 0;
            System.Threading.Tasks.Parallel.For(0, 3, n =>
            {
                var p = one.Another();
                var tile = new byte[65536];
                for (var i = 0; i < tiles.Count; i++) { var t = tiles[(i * (n + 1) + n * 37) % tiles.Count]; if (Sum(p, t, tile) != want[t]) System.Threading.Interlocked.Increment(ref wrong); }
            });
            Assert.That(tiles.Count, Is.GreaterThan(200));
            Assert.That(wrong, Is.EqualTo(0));
        }
    }
}
