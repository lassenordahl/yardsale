using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;

namespace Ski.Tests.Sim
{
    /// <summary>Winter (winter.mjs) against reference/goldens/terrain-*.bin and terrain-sites.json.</summary>
    public class TerrainParityTests
    {
        static readonly int[] Seeds = { 178, 42, 7, 2024 };

        [Test]
        public void SitesMatchTheJs()
        {
            var golden = Json.Obj(Goldens.Json("terrain-sites.json"));
            foreach (var seed in Seeds)
            {
                var H = new Winter(seed);
                var sites = Json.Arr(golden[seed.ToString()]);
                Assert.AreEqual(sites.Count, H.Sites.Length, $"seed {seed}");
                for (var i = 0; i < sites.Count; i++)
                {
                    var g = Json.Obj(sites[i]);
                    var s = H.Sites[i];
                    Assert.AreEqual(Json.Num(g, "id"), s.Id, $"seed {seed} site {i}");
                    Assert.AreEqual(Json.Num(g, "seed"), (double)s.Seed, $"seed {seed} site {i}");
                    foreach (var (name, value) in new[] { ("d", s.D), ("u", s.U), ("tilt", s.Tilt), ("x", s.X), ("z", s.Z), ("base", s.Base) })
                        Assert.AreEqual(Json.Num(g, name), value, 1e-12, $"seed {seed} site {i} {name}");
                }
            }
        }

        [TestCase(178)]
        [TestCase(42)]
        [TestCase(7)]
        [TestCase(2024)]
        public void SamplesMatchTheJs(int seed)
        {
            var bytes = Goldens.Bytes($"terrain-{seed}.bin");
            var count = BitConverter.ToInt32(bytes, 0);
            var values = new double[(bytes.Length - 8) / 8];
            Buffer.BlockCopy(bytes, 8, values, 0, values.Length * 8);
            string[] names = { "grade", "rawBed", "rawDepth", "bed", "depth", "surface" };
            var worst = new double[names.Length];
            var where = new string[names.Length];
            var off = new int[names.Length];
            var sampled = Cores.Sample(count, () => new Winter(seed), (H, k) =>
            {
                double x = values[2 + 8 * k], z = values[3 + 8 * k];
                var raw = H.RawLayers(x, z);
                var cooked = H.LayersAt(x, z);
                return new[] { H.Grade(x, z), raw.Bed, raw.Depth, cooked.Bed, cooked.Depth, H.Surface(x, z) };
            });
            for (var k = 0; k < count; k++)
            {
                var o = 2 + 8 * k;
                double x = values[o], z = values[o + 1];
                var mine = sampled[k];
                for (var m = 0; m < names.Length; m++)
                {
                    var diff = Math.Abs(mine[m] - values[o + 2 + m]);
                    if (diff > 1e-9) off[m]++;
                    if (diff > worst[m]) { worst[m] = diff; where[m] = $"({x:R}, {z:R}) js {values[o + 2 + m]:R} cs {mine[m]:R}"; }
                }
            }
            var report = new StringBuilder($"seed {seed}, {count} samples:\n");
            for (var m = 0; m < names.Length; m++)
                report.Append($"  {names[m]}: worst {worst[m]:E2} at {where[m]}, {off[m]} over 1e-9\n");
            Console.WriteLine(report.ToString());
            // Transcendentals (exp, sin, cos, pow, tanh) may differ by an ulp between V8 and .NET; that is all we allow.
            for (var m = 0; m < names.Length; m++)
                Assert.Less(worst[m], 1e-6, report.ToString());
        }
    }
}
