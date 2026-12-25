using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using Ski.Sim.Mountain;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    public sealed class MassifTests
    {
        /// <summary>range.bin is what the generator makes today: change the land and it has to be baked again (tools/world-relief.py --core).</summary>
        [Test]
        public void TheBakedCoreIsTheGeneratorsOwn()
        {
            var grid = RangeWorld.Grid();
            var snow = new Winter(178, ridges: true);
            grid.Unpack(out var p, out _);
            var off = 0;
            var worst = 0.0;
            for (var i = CoreGrid.N * CoreGrid.N; i < CoreGrid.Vertices; i += 257) // the cells' centres: the corners are sampled off their own points
            {
                var d = Math.Abs(snow.Surface(p[3 * i], p[3 * i + 2]) - p[3 * i + 1]);
                worst = Math.Max(worst, d);
                if (d > .01) off++;
            }
            Console.WriteLine($"{off} off by over 1 cm, worst {worst:0.0000} units");
            Assert.That(off, Is.LessThanOrEqualTo(4));
        }

        [Test]
        public void TheResortIsLaidOutOnTheRidges()
        {
            var w = RangeWorld.World();
            var b = new StringBuilder();
            foreach (var r in w.Runs) { b.Append("run" + r.Id); for (var k = 0; k <= 30; k++) { var p = r.At(k * r.Length / 30); b.Append($" {p.X:0.00},{p.Z:0.00}"); } b.AppendLine(); }
            foreach (var r in w.Routes) { b.Append("lift"); foreach (var p in r) b.Append($" {p.X:0.00},{p.Z:0.00}"); b.AppendLine(); }
            foreach (var c in w.Cabins) b.AppendLine($"hut {c[0]:0.00},{c[1]:0.00}");
            foreach (var c in w.Cliffs) b.AppendLine($"cliff {c.X:0.00},{c.Z:0.00}");
            foreach (var c in w.Ponds.List) b.AppendLine($"pond {c.X:0.00},{c.Z:0.00}");
            foreach (var c in w.Ramps) b.AppendLine($"ramp {c.X:0.00},{c.Z:0.00}");
            if (w.Pipe != null) { b.Append("pipe"); for (var v = 0; v <= 160; v += 20) { var p = w.Pipe.World(0, v); b.Append($" {p.x:0.00},{p.z:0.00}"); } b.AppendLine(); }
            Console.WriteLine($"{w.Runs.Count} runs, {w.Routes.Count} lifts, {w.Cabins.Count} huts, {w.Cliffs.Count} cliffs, {w.Ponds.List.Count} lakes, {w.Ramps.Count} kickers, {w.ParkRuns.Count} parks, {w.Links.Count} catwalks, {w.Trees.Count} trees, pipe {w.Pipe != null}");
            var to = Environment.GetEnvironmentVariable("SKI_LAYOUT");
            if (to != null) File.WriteAllText(to, b.ToString());
            Assert.That(w.Runs.Count, Is.GreaterThanOrEqualTo(6));
            Assert.That(w.Routes.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(w.Pipe, Is.Not.Null);
        }
    }
}
