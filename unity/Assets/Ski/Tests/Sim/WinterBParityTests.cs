using System;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.BurstTerrain;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The Burst-ready <see cref="WinterB"/> against the managed <see cref="Winter"/> it was ported from, run as plain
    /// C#: the same operations in the same order, except that pow(x, 3) and pow(x, 2) are rounded once
    /// (<see cref="Js.Cube"/>, <see cref="Js.Square"/>) where the platform's pow may land an ulp off (V8's fdlibm pow
    /// squares exactly and cubes all but correctly). So samples agree to an ulp or two, and the Float32 tiles and
    /// regenerated grid bit for bit. (The Burst compiled jobs are held to the same in EditMode, <c>BurstTerrainTests</c>.)
    /// </summary>
    public sealed unsafe class WinterBParityTests
    {
        static float[] Axis() => CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();

        /// <summary>Points over the whole mountain and beyond: the core, the flanks, the landforms, the far tiles.</summary>
        public static (double x, double z)[] Points(int seed, int count)
        {
            var random = new Random(seed);
            var points = new (double, double)[count];
            for (var k = 0; k < count; k++)
            {
                var r = k % 4 == 0 ? random.NextDouble() * 4 : random.NextDouble() * 70;
                var a = random.NextDouble() * Math.PI * 2;
                points[k] = (r * Math.Cos(a), r * Math.Sin(a));
            }
            return points;
        }

        /// <summary>The managed winter at each point: bed, depth, tone, raw bed, raw depth, grade and wild lift.</summary>
        public static double[][] Managed(int seed, (double x, double z)[] points) => Cores.Sample(points.Length, () => { var H = new Winter(seed); return (H, wild: new Wild(H)); }, (its, k) =>
        {
            var (H, wild) = its;
            var (x, z) = points[k];
            H.TrimCaches(20_000);
            var l = H.LayersAt(x, z);
            var r = H.RawLayers(x, z);
            return new[] { l.Bed, l.Depth, l.Tone, r.Bed, r.Depth, H.Grade(x, z), wild.Lift(x, z) };
        });

        [TestCase(178)]
        [TestCase(42)]
        public void SamplesMatchTheManagedWinter(int seed)
        {
            var H = new Winter(seed);
            using var B = new WinterSampler(seed);
            Assert.AreEqual(H.PowderSite.Seed, B.Winter.Powder.Seed, "powder site");
            Assert.AreEqual(H.PowderSite.X, B.Winter.Powder.X, "powder site x");
            int exact = 0, over = 0;
            double worst = 0;
            string at = null;
            var points = Points(seed, 4000);
            var managed = Managed(seed, points);
            var ported = Cores.Sample(points.Length, () => new WinterSampler(seed), (its, k) =>
            {
                var (x, z) = points[k];
                var b = its.LayersAt(x, z);
                var rb = its.RawLayers(x, z);
                return new[] { b.Bed, b.Depth, b.Tone, rb.Bed, rb.Depth, its.Grade(x, z), its.Lift(x, z) };
            }, its => its.Dispose());
            for (var k = 0; k < points.Length; k++)
            {
                var (x, z) = points[k];
                double[] spec = managed[k], mine = ported[k];
                for (var m = 0; m < mine.Length; m++)
                {
                    if (BitConverter.DoubleToInt64Bits(mine[m]) == BitConverter.DoubleToInt64Bits(spec[m])) { exact++; continue; }
                    var d = Math.Abs(mine[m] - spec[m]);
                    if (d > 1e-9) over++;
                    if (d > worst) { worst = d; at = $"value {m} at ({x:R}, {z:R}): managed {spec[m]:R}, WinterB {mine[m]:R}"; }
                }
            }
            var report = $"seed {seed}: {exact} of {4000 * 7} values bit-exact, worst {worst:E2} ({at}), {over} over 1e-9";
            Console.WriteLine(report);
            Assert.AreEqual(0, over, report);
            Assert.Less(worst, 1e-12, report);
        }

        [Test]
        public void TilesMatchTheManagedWorker()
        {
            var axis = Axis();
            var H = new Winter(178);
            var wild = new Wild(H);
            Func<double, double, double> lifted = (x, z) => { var l = H.LayersAt(x, z); return l.Bed + wild.Lift(x, z) + l.Depth; };
            using var B = new WinterSampler(178);
            using var other = new WinterSampler(178);
            var differ = 0;
            string first = null;
            foreach (var (i, j) in new[] { (-1, 3), (15, 7), (-4, -2), (20, 16), (7, -3) })
            {
                var xs = Tiles.AxisStrip(axis, i);
                var zs = Tiles.AxisStrip(axis, j);
                var tile = Tiles.Generate(H, wild, xs, zs);
                var rim = new float[3];
                // Through a window filled by another cache, as the job does it.
                var window = TileWindow.For(xs[0], xs[xs.Length - 1], zs[0], zs[zs.Length - 1]);
                var knots = new double[window.KnotCount];
                var cells = new Feature[window.CellCount];
                var size = xs.Length * zs.Length;
                var heights = new float[size];
                var snows = new float[size];
                var rims = new float[3 * size];
                fixed (double* kp = knots)
                fixed (Feature* cp = cells)
                fixed (float* xp = xs, zp = zs, hp = heights, sp = snows, rp = rims)
                {
                    window.Knots = kp;
                    window.Cells = cp;
                    for (var k = 0; k < window.KnotCount; k++) window.FillKnot(ref other.Winter, k, ref *other.Cache);
                    for (var k = 0; k < window.CellCount; k++) window.FillCell(ref other.Winter, k, ref *other.Cache);
                    for (var v = 0; v < size; v++) TileWindow.Vertex(ref B.Winter, ref *B.Cache, &window, xp, xs.Length, zp, zs.Length, v, hp, sp, rp);
                }
                for (var b = 0; b < zs.Length; b++)
                    for (var a = 0; a < xs.Length; a++)
                    {
                        var v = b * xs.Length + a;
                        B.Winter.TileVertex(xs[a], zs[b], ref *B.Cache, out var y, out var snow);
                        if (y != heights[v] || snow != snows[v]) { differ++; first ??= $"tile {i}:{j} vertex {a},{b}: the window changed it"; }
                        void Check(float mine, float spec, string what)
                        {
                            if (BitConverter.SingleToInt32Bits(mine) == BitConverter.SingleToInt32Bits(spec)) return;
                            differ++;
                            first ??= $"tile {i}:{j} vertex {a},{b} {what}: managed {spec:R}, WinterB {mine:R}";
                        }
                        Check(y, tile.Positions[3 * v + 1], "height");
                        Check(snow, tile.Snow[v], "snow");
                        if (a > 0 && b > 0 && a < xs.Length - 1 && b < zs.Length - 1) continue;
                        GroundNormals.Rim(lifted, xs[a], zs[b], rim, 0);
                        B.Winter.RimNormal(xs[a], zs[b], ref *B.Cache, out var nx, out var ny, out var nz);
                        Check(nx, rim[0], "rim x"); Check(ny, rim[1], "rim y"); Check(nz, rim[2], "rim z");
                        Check(rims[3 * v], rim[0], "windowed rim x"); Check(rims[3 * v + 2], rim[2], "windowed rim z");
                    }
            }
            Assert.AreEqual(0, differ, $"{differ} floats differ; first {first}");
        }

        [Test]
        public unsafe void RegeneratedRowsMatchTheManagedRegenerate()
        {
            // A band of rows through the powder face and the chute, at seed 42 (the whole grid is the EditMode test's).
            var axis = Axis();
            var spec = Terrain.Regenerate(CoreGrid.Blank(axis), 42, null, 200, 216);
            var mine = CoreGrid.Blank(axis);
            using var B = new WinterSampler(42);
            fixed (float* data = mine)
                for (var j = 200; j < 216; j++) B.Winter.RegenerateRow(data, CoreGrid.N, j, ref *B.Cache);
            var differ = 0;
            for (var k = 0; k < mine.Length; k++)
                if (BitConverter.SingleToInt32Bits(mine[k]) != BitConverter.SingleToInt32Bits(spec[k])) differ++;
            Assert.AreEqual(0, differ, $"{differ} floats differ");
        }

        [Test]
        public void CubesAndSquaresAreRoundedOnce()
        {
            var random = new Random(3);
            for (var k = 0; k < 200_000; k++)
            {
                var t = random.NextDouble() * 4 - 2;
                Assert.AreEqual(Exact(t, 3), Js.Cube(t), $"cube of {t:R}");
                Assert.AreEqual(Exact(t, 2), Js.Square(t), $"square of {t:R}");
            }
        }

        /// <summary>t^n rounded to the nearest double (ties to even), through exact integers.</summary>
        static double Exact(double t, int n)
        {
            var negative = t < 0 && n % 2 == 1;
            var bits = BitConverter.DoubleToInt64Bits(Math.Abs(t));
            long mantissa = (bits & 0xfffffffffffffL) | (1L << 52);
            var exponent = (int)((bits >> 52) & 0x7ff) - 1075;
            var value = System.Numerics.BigInteger.Pow(mantissa, n);
            var e = exponent * n;
            // Keep 53 bits, round the rest to nearest, ties to even.
            var length = (int)Math.Ceiling(System.Numerics.BigInteger.Log(value, 2) + 1e-9);
            while (System.Numerics.BigInteger.Pow(2, length) <= value) length++;
            var drop = length - 53;
            if (drop > 0)
            {
                var unit = System.Numerics.BigInteger.One << drop;
                var rest = value & (unit - 1);
                value >>= drop;
                var half = unit >> 1;
                if (rest > half || (rest == half && !value.IsEven)) value += 1;
                e += drop;
            }
            var result = (double)value * Math.Pow(2, e);
            return negative ? -result : result;
        }

        [Test]
        public unsafe void ACacheAllocatesNothingOnceWarm()
        {
            using var B = new WinterSampler(178);
            var points = Points(7, 200);
            void Pass()
            {
                for (var k = 0; k < points.Length; k++) B.Winter.TileVertex((float)points[k].x, (float)points[k].z, ref *B.Cache, out _, out _);
            }
            Pass();
            Pass();
            var before = GC.GetAllocatedBytesForCurrentThread();
            Pass();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated);
        }
    }
}
