using System;
using System.Diagnostics;
using NUnit.Framework;
using Ski.Sim.Mountain;

namespace Ski.Tests.Sim
{
    /// <summary>mountain-seeds.test.mjs: the authored start is an exact cache of regenerated 178 terrain and snow.</summary>
    public class CoreRegenerateTests
    {
        [Test]
        public void SeedParsingKeepsTheAuthoredStart()
        {
            Assert.AreEqual(178, Terrain.ParseSeed(null));
            foreach (var n in new[] { 0d, -2147483648d, 4294967295d }) Assert.AreEqual(n, Terrain.ParseSeed(n.ToString("R")));
            foreach (var bad in new[] { "", "no", "1.1", "-2147483649", "4294967296" })
                Assert.Throws<ArgumentException>(() => Terrain.ParseSeed(bad));
        }

        [Test]
        public void Seed178RegeneratesWinterBin()
        {
            var cached = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")));
            var clock = Stopwatch.StartNew();
            var data = CoreGrid.Blank(cached.AxisCopy());
            Terrain.Regenerate(data, 178);
            var seconds = clock.Elapsed.TotalSeconds;
            int differ = 0, firstAt = -1;
            double worst = 0;
            for (var i = CoreGrid.N; i < data.Length; i++)
            {
                if (BitConverter.SingleToInt32Bits(data[i]) == BitConverter.SingleToInt32Bits(cached.Data[i])) continue;
                differ++;
                if (firstAt < 0) firstAt = i;
                worst = Math.Max(worst, Math.Abs(data[i] - cached.Data[i]));
            }
            var report = $"regenerate(178) in {seconds:0.0} s: {differ} of {data.Length - CoreGrid.N} floats differ, worst {worst:E2}"
                + (firstAt >= 0 ? $", first at {firstAt} (cs {data[firstAt]:R} js {cached.Data[firstAt]:R})" : "");
            Console.WriteLine(report);
            // Bit-exact is the goal; an ulp of a transcendental can round a float the other way, so allow a float ulp.
            Assert.Less(worst, 1e-5, report);
            Assert.Less(differ, (data.Length - CoreGrid.N) / 1000, report);
        }
    }
}
