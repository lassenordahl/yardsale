using System;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using Ski.BurstTerrain;
using Ski.Game;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Tests.Sim;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Ski.Tests
{
    /// <summary>
    /// The Burst-compiled terrain (<see cref="WinterB"/> in <see cref="TileGroundJob"/>, <see cref="RegenerateJob"/> and a
    /// sampling job) against the managed <see cref="Winter"/> it mirrors and the goldens. As plain C# it is
    /// bit-exact (<see cref="WinterBGoldenTests"/>); here Burst's own transcendentals may differ from Mono's by an ulp,
    /// so each test reports how many values moved and by how much, and holds them to what the goldens already allow.
    /// </summary>
    public sealed class BurstTerrainTests
    {
        [BurstCompile(FloatPrecision.High, FloatMode.Strict, CompileSynchronously = true)]
        struct SampleJob : IJobParallelFor
        {
            public WinterB Winter;
            public TerrainCaches Caches;
            [ReadOnly] public NativeArray<double> X, Z;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<double> Out; // 7 values a point
            [NativeDisableParallelForRestriction] public NativeArray<int> Managed;
            [Unity.Collections.LowLevel.Unsafe.NativeSetThreadIndex] int thread;

            public unsafe void Execute(int k)
            {
                var flag = 0;
                TerrainCalls.Managed(ref flag);
                if (flag != 0) Managed[0] = 1;
                ref var cache = ref *Caches.For(thread, Winter.WorldSeed);
                double x = X[k], z = Z[k];
                var l = Winter.LayersAt(x, z, ref cache);
                var r = Winter.RawLayers(x, z, ref cache);
                Out[7 * k] = l.Bed; Out[7 * k + 1] = l.Depth; Out[7 * k + 2] = l.Tone;
                Out[7 * k + 3] = r.Bed; Out[7 * k + 4] = r.Depth;
                Out[7 * k + 5] = Winter.Grade(x, z, ref cache);
                Out[7 * k + 6] = Winter.Lift(x, z, ref cache);
            }
        }

        static double[] Sample(int seed, (double x, double z)[] points, out bool burst, bool ridges = false)
        {
            var xs = new NativeArray<double>(points.Length, Allocator.TempJob);
            var zs = new NativeArray<double>(points.Length, Allocator.TempJob);
            for (var k = 0; k < points.Length; k++) { xs[k] = points[k].x; zs[k] = points[k].z; }
            var output = new NativeArray<double>(points.Length * 7, Allocator.TempJob);
            var managed = new NativeArray<int>(1, Allocator.TempJob);
            var caches = TerrainCaches.Create();
            try
            {
                new SampleJob { Winter = WinterB.Create(seed, ridges), Caches = caches, X = xs, Z = zs, Out = output, Managed = managed }
                    .Schedule(points.Length, 32).Complete();
                burst = managed[0] == 0;
                return output.ToArray();
            }
            finally
            {
                xs.Dispose(); zs.Dispose(); output.Dispose(); managed.Dispose(); caches.Dispose();
            }
        }

        [Test]
        public void TheJobsRunBurstCompiled()
        {
            Assert.IsTrue(BurstCompiler.IsEnabled, "Burst is off in this Editor");
            Sample(178, new[] { (20.0, 3.0) }, out var burst);
            Assert.IsTrue(burst, "the sampling job ran as managed code");
        }

        [TestCase(178, false)]
        [TestCase(42, false)]
        [TestCase(178, true)]
        public void SamplesMatchTheManagedWinter(int seed, bool ridges)
        {
            var points = WinterBGoldenTests.Points(seed, ridges ? 2500 : 8000, ridges ? 165 : 70); // (4,000 of them as plain C# in the fast lane)
            var clock = Stopwatch.StartNew();
            var mine = Sample(seed, points, out var burst, ridges);
            var burstMs = clock.Elapsed.TotalMilliseconds;
            Assert.IsTrue(burst, "not Burst-compiled");
            string[] names = { "bed", "depth", "tone", "raw bed", "raw depth", "grade", "lift" };
            var exact = 0;
            var off = new int[names.Length];
            var worst = new double[names.Length];
            var where = new string[names.Length];
            clock.Restart();
            // The managed one is the wait here: the cores share it out, a stretch of points and a Winter each.
            var specs = new double[points.Length * names.Length];
            System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, points.Length, 500), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, () =>
            {
                var winter = new Winter(seed, ridges) { Fresh = true };
                return (winter, wild: new Wild(winter));
            }, (range, loop, own) =>
            {
                for (var k = range.Item1; k < range.Item2; k++)
                {
                    var (x, z) = points[k];
                    var l = own.winter.LayersAt(x, z);
                    var r = own.winter.RawLayers(x, z);
                    var o = names.Length * k;
                    (specs[o], specs[o + 1], specs[o + 2], specs[o + 3], specs[o + 4]) = (l.Bed, l.Depth, l.Tone, r.Bed, r.Depth);
                    (specs[o + 5], specs[o + 6]) = (own.winter.Grade(x, z), own.wild.Lift(x, z));
                    own.winter.TrimCaches(20_000);
                }
                return own;
            }, own => { });
            var managedMs = clock.Elapsed.TotalMilliseconds;
            for (var k = 0; k < points.Length; k++)
                for (var m = 0; m < names.Length; m++)
                {
                    double b = mine[7 * k + m], spec = specs[7 * k + m];
                    if (BitConverter.DoubleToInt64Bits(b) == BitConverter.DoubleToInt64Bits(spec)) { exact++; continue; }
                    var d = Math.Abs(b - spec);
                    if (d > 1e-9) off[m]++;
                    if (d > worst[m]) { worst[m] = d; where[m] = $"({points[k].x:R}, {points[k].z:R}) managed {spec:R} burst {b:R}"; }
                }
            var report = new StringBuilder($"seed {seed}, {points.Length} points: {exact} of {points.Length * names.Length} values bit-exact; " +
                                           $"Burst job {burstMs:0} ms, managed {managedMs:0} ms\n");
            for (var m = 0; m < names.Length; m++)
                report.Append($"  {names[m]}: worst {worst[m]:E2} {where[m]}, {off[m]} over 1e-9\n");
            UnityEngine.Debug.Log(report.ToString());
            // An ulp of a transcendental may tip a threshold (powder smoothing at 2.5 cm of snow, a wild feature's even
            // pitch) at a handful of points; anything systematic shows as many points over 1e-9.
            for (var m = 0; m < names.Length; m++)
                Assert.LessOrEqual(off[m], points.Length / 2000, report.ToString());
        }

        [TestCase(42)]
        [TestCase(7)]
        public void SamplesMatchTheJs(int seed)
        {
            var bytes = Goldens.Bytes($"terrain-{seed}.bin");
            var count = BitConverter.ToInt32(bytes, 0);
            var values = new double[(bytes.Length - 8) / 8];
            Buffer.BlockCopy(bytes, 8, values, 0, values.Length * 8);
            var points = new (double, double)[count];
            for (var k = 0; k < count; k++) points[k] = (values[2 + 8 * k], values[3 + 8 * k]);
            var mine = Sample(seed, points, out _);
            double worst = 0;
            // terrain-*.bin: x, z, grade, rawBed, rawDepth, bed, depth, surface.
            for (var k = 0; k < count; k++)
            {
                var o = 2 + 8 * k;
                double[] js = { values[o + 2], values[o + 3], values[o + 4], values[o + 5], values[o + 6] };
                double[] b = { mine[7 * k + 5], mine[7 * k + 3], mine[7 * k + 4], mine[7 * k], mine[7 * k + 1] };
                for (var m = 0; m < js.Length; m++) worst = Math.Max(worst, Math.Abs(js[m] - b[m]));
            }
            UnityEngine.Debug.Log($"seed {seed}: {count} golden samples, worst {worst:E2}");
            Assert.Less(worst, 1e-6, "as TerrainGoldenTests allows the managed Winter");
        }

        static float[] Axis() => CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Shipped("winter.bin"))).AxisCopy();

        [Test]
        public void TilesMatchTheWorker()
        {
            var golden = Json.Obj(Goldens.Json("tiles-178.json"));
            var axis = Axis();
            var caches = TerrainCaches.Create();
            var winter = WinterB.Create(178);
            var buffers = new TileGroundBuffers();
            try
            {
                foreach (var pair in Json.Obj(golden["tiles"]))
                {
                    var key = pair.Key.Split(':');
                    var xs = Tiles.AxisStrip(axis, int.Parse(key[0]));
                    var zs = Tiles.AxisStrip(axis, int.Parse(key[1]));
                    var size = xs.Length * zs.Length;
                    buffers.Schedule(winter, caches, xs, zs).Complete();
                    var height = buffers.Height;
                    var snow = buffers.Snow;
                    var o = Json.Obj(pair.Value);
                    var positions = Json.Arr(o["positions"]);
                    var depths = Json.Arr(o["snow"]);
                    int differ = 0;
                    double worst = 0;
                    for (var v = 0; v < size; v++)
                    {
                        var d = Math.Max(Math.Abs(Json.Num(positions[3 * v + 1]) - height[v]), Math.Abs(Json.Num(depths[v]) - snow[v]));
                        if (d > 1e-12) differ++;
                        worst = Math.Max(worst, d);
                    }
                    UnityEngine.Debug.Log($"tile {pair.Key}: {differ} of {2 * size} floats differ from the golden, worst {worst:E2}");
                    // A float32 ulp where an ulp of a transcendental rounds a height the other way.
                    Assert.Less(worst, 1e-5, $"tile {pair.Key}");
                    Assert.LessOrEqual(differ, size / 100, $"tile {pair.Key}");
                }
            }
            finally
            {
                buffers.Dispose();
                caches.Dispose();
            }
        }

        static float[] Regenerate(double seed, out double ms)
        {
            var axis = Axis();
            using var data = new NativeArray<float>(CoreGrid.Blank(axis), Allocator.TempJob);
            var caches = TerrainCaches.Create(WinterCache.RowKnotCapacity);
            var clock = Stopwatch.StartNew();
            RegenerateJob.Schedule(seed, data, caches).Complete();
            ms = clock.Elapsed.TotalMilliseconds;
            caches.Dispose();
            return data.ToArray();
        }

        [Test]
        public void Seed178RegeneratesWinterBin()
        {
            var cached = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Shipped("winter.bin")));
            var data = Regenerate(178, out var ms);
            int differ = 0;
            double worst = 0;
            for (var i = CoreGrid.N; i < data.Length; i++)
            {
                if (BitConverter.SingleToInt32Bits(data[i]) == BitConverter.SingleToInt32Bits(cached.Data[i])) continue;
                differ++;
                worst = Math.Max(worst, Math.Abs(data[i] - cached.Data[i]));
            }
            var report = $"Burst regenerate(178) in {ms:0} ms: {differ} of {data.Length - CoreGrid.N} floats differ, worst {worst:E2}";
            UnityEngine.Debug.Log(report);
            Assert.Less(worst, 1e-5, report);
            Assert.Less(differ, (data.Length - CoreGrid.N) / 1000, report);
        }

        [Test]
        public void Seed42RegeneratesAsTheManagedRegenerate()
        {
            var data = Regenerate(42, out var ms);
            // The managed regenerate takes a while under Mono: hold a band of rows through the powder face to it.
            var clock = Stopwatch.StartNew();
            var spec = Terrain.Regenerate(CoreGrid.Blank(Axis()), 42, null, 200, 232);
            var managedMs = clock.Elapsed.TotalMilliseconds * CoreGrid.N / 32;
            int differ = 0, compared = 0;
            double worst = 0;
            for (var i = CoreGrid.N; i < data.Length; i++)
            {
                if (float.IsNaN(spec[i])) continue;
                compared++;
                if (BitConverter.SingleToInt32Bits(data[i]) == BitConverter.SingleToInt32Bits(spec[i])) continue;
                differ++;
                worst = Math.Max(worst, Math.Abs(data[i] - spec[i]));
            }
            var report = $"Burst regenerate(42) in {ms:0} ms (managed, by its rows 200-231: about {managedMs:0} ms); " +
                         $"rows 200-231: {differ} of {compared} floats differ, worst {worst:E2}";
            UnityEngine.Debug.Log(report);
            Assert.Greater(compared, 30000);
            Assert.Less(worst, 1e-5, report);
            Assert.Less(differ, compared / 1000, report);
        }
    }
}
