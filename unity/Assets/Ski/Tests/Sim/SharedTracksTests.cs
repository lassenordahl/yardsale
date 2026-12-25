using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Pose;
using Ski.Sim.Snow;

namespace Ski.Tests.Sim
{
    /// <summary>Everyone's tracks: a run written down, kept in a file, and drawn again under the skier's own.</summary>
    public sealed class SharedTracksTests
    {
        const double M = Units.Metre;
        const int Mountain = 178;

        static SkiSession session;
        static RunTrack skied;

        /// <summary>Half a minute of linked turns from the summit, with its own marks in the session's snowfield.</summary>
        static RunTrack Skied()
        {
            if (skied != null) return skied;
            session = new SkiSession(new SkierGround(CoreGrid.FromBytes(File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")))));
            session.Body = new SkierBody(session, PoseParityTests.Library(), SkiMeshes.Parse(File.ReadAllText(Goldens.Path_("ski-meshes.json"))));
            session.Recorder = new RunRecorder();
            session.Recorder.Done += r => skied = r;
            session.Drop("Summit");
            var chase = new ChaseCam(new CameraSettings());
            for (var i = 0; i < 1800 && !session.WipedOut; i++)
            {
                session.Frame(1 / 60.0, new HeldKeys { Left = i / 90 % 2 == 0, Right = i / 90 % 2 == 1 }, chase.Angle, 0);
                chase.Update(session.WorldPosition(), 16.7, 16 / 9.0);
            }
            session.Recorder.End();
            Assert.That(skied, Is.Not.Null, "a run was written down");
            Assert.That(skied.Keys.Length, Is.GreaterThan(80));
            return skied;
        }

        /// <summary>A straight run south at x (texels), of a given age.</summary>
        static RunTrack Straight(int x, int z0 = 0, int keys = 40, byte age = 0, int sinkCm = 10)
        {
            var r = new RunTrack { Keys = new RunTrack.Key[keys], Age = age };
            for (var k = 0; k < keys; k++) r.Keys[k] = new RunTrack.Key { X = x, Z = z0 + 50 * k, Start = k == 0, Mark = (byte)sinkCm };
            return r;
        }

        [Test]
        public void AFileGivesBackTheRunsPutInIt()
        {
            var runs = new List<RunTrack> { Skied(), Straight(-70000, -3), Straight(12, age: 200) };
            var bytes = RunFile.Write(runs, Mountain);
            var back = RunFile.Read(bytes, Mountain);
            Assert.That(back.Count, Is.EqualTo(3));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(back[i].Age, Is.EqualTo(runs[i].Age));
                Assert.That(back[i].Keys, Is.EqualTo(runs[i].Keys), $"run {i}");
            }
            Assert.That(RunFile.Read(bytes, Mountain + 1), Is.Empty, "another mountain's lines");
            Console.WriteLine($"{bytes.Length} bytes for {runs[0].Keys.Length} keys skied and 80 straight");
        }

        [Test]
        public void ABrokenFileIsRefusedNotDrawn()
        {
            var bytes = RunFile.Write(new List<RunTrack> { Skied() }, Mountain);
            Array.Resize(ref bytes, bytes.Length / 2);
            Assert.That(() => RunFile.Read(bytes, Mountain), Throws.InstanceOf<Exception>());
            Assert.That(() => RunFile.Read(new byte[] { 1, 2, 3 }, Mountain), Throws.InstanceOf<Exception>());
        }

        /// <summary>Replayed from its keys, a run lies where the skier's own marks are: cut where they cut, as deep.</summary>
        [Test]
        public void AReplayedRunLiesInItsOwnTracks()
        {
            var run = Skied();
            var painter = new TrackPainter(new[] { run });
            var tile = new byte[Snowfield.Blank.Length];
            var field = session.Snowfield;
            var seen = new HashSet<(int, int)>();
            int cut = 0, found = 0, extra = 0, drawn = 0;
            double own = 0, replayed = 0;
            foreach (var key in run.Keys)
            {
                if (!seen.Add((key.X >> 7, key.Z >> 7))) continue;
                int tx = key.X >> 7, tz = key.Z >> 7;
                Assert.That(painter.Paint(tx, tz, tile), Is.True, $"tile {tx}, {tz}");
                for (var j = 4; j < 124; j++)
                    for (var i = 4; i < 124; i++)
                    {
                        double H(int di, int dj) => field.At((tx * 128 + i + di + .5) * field.TexelU, (tz * 128 + j + dj + .5) * field.TexelU).HeightM;
                        double P(int di, int dj) => (tile[((j + dj) * 128 + i + di) * 4] - 128) / 127.0 * Snowfield.RangeM;
                        bool Round(Func<int, int, double> h, double under)
                        {
                            for (var a = -4; a <= 4; a += 2) for (var b = -4; b <= 4; b += 2) if (h(a, b) < under) return true;
                            return false;
                        }
                        double was = H(0, 0), now = P(0, 0);
                        if (was < -.02) { cut++; own -= was; if (Round(P, -.01)) found++; }
                        if (now < -.02) { drawn++; replayed -= now; if (!Round(H, -.01)) extra++; }
                    }
            }
            Console.WriteLine($"{cut} texels cut, {found} within 16 cm of a replayed cut; {drawn} drawn, {extra} off the skier's; mean depth {own / cut:0.000} and {replayed / drawn:0.000} m");
            Assert.That(found / (double)cut, Is.GreaterThan(.9), "of the skier's cut is in the replay");
            Assert.That(extra / (double)drawn, Is.LessThan(.1), "of the replay is where the skier never cut");
            Assert.That(drawn / (double)cut, Is.InRange(.6, 1.6), "as wide");
            Assert.That(replayed / drawn / (own / cut), Is.InRange(.6, 1.5), "as deep");
        }

        [Test]
        public void TilesMeetWithoutASeam()
        {
            // A line right down the edge between two tiles, wandering over it.
            var r = Straight(0);
            for (var k = 0; k < r.Keys.Length; k++) { r.Keys[k].X = 128 + (k % 4 - 2) * 3; r.Keys[k].Beta = (sbyte)(k % 5 * 8); r.Keys[k].Edge = 30; }
            var p = new TrackPainter(new[] { r });
            byte[] a = new byte[65536], b = new byte[65536], c = new byte[65536];
            Assert.That(p.Paint(0, 3, a) && p.Paint(1, 3, b) && p.Paint(0, 4, c));
            int worst = 0, below = 0;
            for (var j = 0; j < 128; j++) worst = Math.Max(worst, Math.Abs(a[(j * 128 + 127) * 4] - b[j * 128 * 4]));
            for (var i = 0; i < 128; i++) below = Math.Max(below, Math.Abs(a[(127 * 128 + i) * 4] - c[i * 4]));
            Assert.That(worst, Is.LessThan(30), "side by side");
            Assert.That(below, Is.LessThan(30), "one below the other");
        }

        [Test]
        public void ACrowdedTileCostsNoMoreThanItsNewestLines()
        {
            var runs = new List<RunTrack>();
            for (var i = 0; i < 500; i++) runs.Add(Straight(64, keys: 8, sinkCm: 5));
            runs.Add(Straight(20, keys: 8, sinkCm: 40));
            byte[] many = new byte[65536], few = new byte[65536];
            new TrackPainter(runs).Paint(0, 1, many);
            new TrackPainter(runs.GetRange(501 - TrackPainter.MostBlocks, TrackPainter.MostBlocks)).Paint(0, 1, few);
            Assert.That(many, Is.EqualTo(few));
        }

        /// <summary>To be looked at only: the rider's snow is its own, whoever has been there before.</summary>
        [Test]
        public void TheRiderNeverFeelsThem()
        {
            var field = new Snowfield(M, windowTiles: 4);
            var shared = new SharedTracks(new TrackPainter(new[] { Straight(64, -400, 60, sinkCm: 40) }), 4);
            field.Attach(shared);
            field.Recenter(64 * field.TexelU, 64 * field.TexelU, true);
            var shown = new Dictionary<int, byte[]>();
            void Upload(int slot, byte[] data, int y0, int rows)
            {
                if (!shown.TryGetValue(slot, out var to)) shown[slot] = to = (byte[])Snowfield.Blank.Clone();
                Buffer.BlockCopy(data ?? Snowfield.Blank, y0 * 512, to, y0 * 512, rows * 512);
            }
            void Settle() { field.Flush(Upload); shared.PaintAll(); for (var i = 0; i < 10; i++) field.Flush(Upload); }
            Settle();
            byte Seen(int x, int z) => shown[field.SlotOf(x >> 7, z >> 7)][((z & 127) * 128 + (x & 127)) * 4];
            var under = Seen(64, 64);
            Assert.That(under, Is.LessThan(110), "their track is drawn");
            Assert.That(field.At(64.5 * field.TexelU, 64.5 * field.TexelU).HeightM, Is.EqualTo(0), "and not felt");
            Assert.That(field.At(64.5 * field.TexelU, 64.5 * field.TexelU).Compaction, Is.EqualTo(0));

            // The skier's own shallow cut across it: theirs stays under it, and its own shows beside it.
            field.Press(0, 64.5 * field.TexelU, 120 * field.TexelU, 64.5 * field.TexelU, 2 * field.TexelU, .05);
            field.Flush(Upload);
            Assert.That(Seen(64, 64), Is.EqualTo(under), "crossing");
            Assert.That(Seen(20, 64), Is.InRange(110, 125), "beside");

            // Away and back, over other tiles in the same slots.
            field.Recenter(40, 40, true);
            Settle();
            foreach (var tile in shown.Values) Assert.That(tile, Is.EqualTo(Snowfield.Blank), "nobody has been there");
            field.Recenter(64 * field.TexelU, 64 * field.TexelU, true);
            Settle();
            Assert.That(Seen(64, 64), Is.EqualTo(under), "there again");
            Assert.That(Seen(20, 64), Is.InRange(110, 125));
            field.Clear();
            Settle();
            Assert.That(Seen(20, 64), Is.EqualTo(128), "the skier's own are gone");
            Assert.That(Seen(64, 64), Is.EqualTo(under), "and theirs are not");
        }

        [Test]
        public void PaintingAndRecordingMakeNoGarbage()
        {
            var painter = new TrackPainter(new[] { Skied() });
            var tile = new byte[65536];
            var recorder = new RunRecorder();
            var s = session.S;
            long Pass(Action a)
            {
                a();
                var before = GC.GetAllocatedBytesForCurrentThread();
                a();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            var painting = Pass(() => { foreach (var k in skied.Keys) painter.Paint(k.X >> 7, k.Z >> 7, tile); });
            var recording = Pass(() => { for (var i = 0; i < 500; i++) recorder.Step(s, i % 7 != 0); });
            Assert.That(painting, Is.EqualTo(0), "painting");
            Assert.That(recording, Is.EqualTo(0), "recording");
        }
    }
}
