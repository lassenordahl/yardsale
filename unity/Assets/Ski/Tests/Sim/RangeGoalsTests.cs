#if !UNITY_5_3_OR_NEWER // engine-free and heavy (a minute in the fast lane, ten in the Editor): the fast lane runs them
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>What the owner asked of the mountain, in their words, as things that can be measured.</summary>
    public sealed class RangeGoalsTests
    {
        const double M = Units.Metre;
        static Massif Land => RangeWorld.Snow.Land;

        /// <summary>"It looks like a nipple": the top is a crest with several tops, not a point on a cone.</summary>
        [Test]
        public void TheSummitIsACrestAndNotAPoint()
        {
            // Its outline from every side. A point is as narrow from all of them; a crest is long from most, with tops along it.
            var narrow = new List<string>();
            int wide = 0, tops = 0;
            for (var a = 0; a < 180; a += 15)
            {
                double u = Math.Cos(a * Math.PI / 180), v = Math.Sin(a * Math.PI / 180);
                var sky = new double[321];
                for (var k = 0; k < sky.Length; k++)
                {
                    sky[k] = -99;
                    for (var d = -40.0; d <= 40; d += .5) sky[k] = Math.Max(sky[k], Land.At((k - 160) * .25 * u - d * v, (k - 160) * .25 * v + d * u));
                }
                var top = sky.Max();
                double Wide(double under) => .25 / M * sky.Count(y => y > top - under * M);
                // Tops within 40 m of the highest, a notch of 8 m or more on both sides of each.
                var count = 0;
                for (var k = 1; k + 1 < sky.Length; k++)
                {
                    if (sky[k] < top - 40 * M) continue;
                    double left = sky[k], right = sky[k];
                    bool own = true;
                    for (var j = k - 1; j >= 0 && own && left > sky[k] - 8 * M; j--) { own = sky[j] < sky[k]; left = Math.Min(left, sky[j]); }
                    for (var j = k + 1; j < sky.Length && own && right > sky[k] - 8 * M; j++) { own = sky[j] <= sky[k]; right = Math.Min(right, sky[j]); }
                    if (own) count++;
                }
                Console.WriteLine($"{a}: {count} tops, {Wide(8):0} m wide 8 m down, {Wide(25):0} m at 25, {Wide(100):0} m at 100");
                // A 50 degree point is 42 m wide 25 m down.
                if (Wide(25) < 55) narrow.Add($"{a}");
                if (Wide(25) >= 150) wide++;
                if (count >= 3) tops++;
            }
            Assert.That(wide, Is.GreaterThanOrEqualTo(6));
            Assert.That(tops, Is.GreaterThanOrEqualTo(8));
            Assert.That(narrow, Is.Empty);
        }

        /// <summary>"Ridges, not just like a pyramid", "random into all directions".</summary>
        [Test]
        public void TheMountainIsNoConeAnywhere()
        {
            foreach (var (lo, hi) in new[] { (4, 15), (15, 30), (30, 60), (60, 95) })
            {
                var sums = new Dictionary<int, (double y, int n)>();
                var all = new List<(int r, double y)>();
                for (double x = -hi; x <= hi; x += 1)
                    for (double z = -hi; z <= hi; z += 1)
                    {
                        var r = JsMath.Hypot(x, z);
                        if (r < lo || r > hi) continue;
                        var y = Land.At(x, z);
                        sums.TryGetValue((int)r, out var s);
                        sums[(int)r] = (s.y + y, s.n + 1);
                        all.Add(((int)r, y));
                    }
                double mean = all.Average(p => p.y), spread = all.Average(p => (p.y - mean) * (p.y - mean)), left = all.Average(p => Math.Pow(p.y - sums[p.r].y / sums[p.r].n, 2));
                Console.WriteLine($"{lo / M:0}-{hi / M:0} m out: a cone explains {100 * (1 - left / spread):0}%");
                Assert.That(1 - left / spread, Is.LessThan(.8)); // the web's: 96 to 98%
            }
            // Round every ring the ground goes up and down over several ridges.
            // The first ring is on the shoulders of the summit crest itself (27 out to either hand, the open bowl between): fewer there.
            foreach (var r in new[] { 25, 35, 45, 65 })
            {
                var crests = 0;
                var ring = Enumerable.Range(0, 180).Select(k => Land.At(r * Math.Cos(k * Math.PI / 90), r * Math.Sin(k * Math.PI / 90))).ToArray();
                for (var k = 0; k < 180; k++)
                {
                    double left = ring[k], right = ring[k];
                    var top = true;
                    for (var j = 1; j < 90 && top && left > ring[k] - 25 * M; j++) { left = Math.Min(left, ring[(k - j + 180) % 180]); top = ring[(k - j + 180) % 180] < ring[k]; }
                    for (var j = 1; j < 90 && top && right > ring[k] - 25 * M; j++) { right = Math.Min(right, ring[(k + j) % 180]); top = ring[(k + j) % 180] <= ring[k]; }
                    if (top) crests++;
                }
                Console.WriteLine($"{r / M:0} m out: {crests} ridges");
                Assert.That(crests, Is.GreaterThanOrEqualTo(r < 27 ? 3 : 5));
            }
        }

        /// <summary>"Why is there a square in the beginning rather than one full mountain": the resort's edge is nowhere to be seen.</summary>
        [Test]
        public void TheResortsEdgeIsNoEdge()
        {
            var ground = RangeWorld.Ground(true);
            double Bend(double at)
            {
                // How sharply the ground turns as it crosses a square of this half side.
                var bends = new List<double>();
                for (var t = -at + 1; t < at - 1; t += .37)
                    foreach (var (x, z, u, v) in new[] { (at, t, 1, 0), (-at, t, -1, 0), (t, at, 0, 1), (t, -at, 0, -1) })
                    {
                        const double e = .3;
                        bends.Add(Math.Abs(ground.SurfaceY(x + e * u, z + e * v) - 2 * ground.SurfaceY(x, z) + ground.SurfaceY(x - e * u, z - e * v)) / M);
                    }
                return bends.Average();
            }
            double edge = Bend(30.1), about = (Bend(27) + Bend(28.5) + Bend(32) + Bend(33.5)) / 4;
            Console.WriteLine($"bend at the edge {edge:0.00} m, about it {about:0.00} m");
            Assert.That(edge, Is.LessThan(1.35 * about));
        }

        /// <summary>"A flat base, a natural end": all round, the mountain runs out into its valley, and nothing drops off.</summary>
        [Test]
        public void TheMountainEndsInAFlatValley()
        {
            var feet = new List<double>();
            for (var a = 0; a < 360; a += 5)
            {
                double u = Math.Cos(a * Math.PI / 180), v = Math.Sin(a * Math.PI / 180), foot = 0;
                for (var r = 170.0; r > 20 && foot == 0; r -= 1) if (Land.At(r * u, r * v) > Massif.Floor + 1.3) foot = r;
                feet.Add(foot);
                for (var r = foot + 12; r < 230; r += 6) Assert.That(Math.Abs(RangeWorld.Snow.Surface(r * u, r * v) - Massif.Floor), Is.LessThan(1.6), $"{a} at {r / M:0} m");
            }
            Console.WriteLine($"foot of the mountain {feet.Min() / M:0} to {feet.Max() / M:0} m out");
            Assert.That(feet.Max() - feet.Min(), Is.GreaterThan(20), "no circle");
        }

        /// <summary>"Forests feel like a disc after a certain line": where trees stand is not told by how far out or how high it is.</summary>
        [Test]
        public void TheForestsAreNoDisc()
        {
            var trees = new Dictionary<int, (int wood, int all)>();
            var points = new List<(int r, bool wood)>();
            int aspen = 0, wooded = 0;
            for (double x = -100; x <= 100; x += 2)
                for (double z = -100; z <= 100; z += 2)
                {
                    var y = RangeWorld.Snow.Surface(x, z);
                    if (y < Massif.Floor + 3) continue;
                    const double e = .3;
                    double nx = RangeWorld.Snow.Surface(x - e, z) - RangeWorld.Snow.Surface(x + e, z), nz = RangeWorld.Snow.Surface(x, z - e) - RangeWorld.Snow.Surface(x, z + e), l = Math.Sqrt(nx * nx + nz * nz + 4 * e * e);
                    var thick = Woods.At(x, z, y, nx / l, 2 * e / l, nz / l, out var gold, out _);
                    var ring = (int)(JsMath.Hypot(x, z) / 6);
                    trees.TryGetValue(ring, out var t);
                    trees[ring] = (t.wood + (thick > .3 ? 1 : 0), t.all + 1);
                    points.Add((ring, thick > .3));
                    if (thick > .3) { wooded++; if (gold > .5) aspen++; }
                }
            foreach (var kv in trees.OrderBy(kv => kv.Key)) Console.Write($"{kv.Key * 6 / M:0} m {100 * kv.Value.wood / kv.Value.all}%  ");
            double mean = points.Average(p => p.wood ? 1.0 : 0), spread = mean * (1 - mean), left = points.Average(p => Math.Pow((p.wood ? 1.0 : 0) - (double)trees[p.r].wood / trees[p.r].all, 2));
            Console.WriteLine($"\nwooded {100 * mean:0}%, of that aspen {100 * aspen / wooded}%; distance explains {100 * (1 - left / spread):0}%");
            Assert.That(1 - left / spread, Is.LessThan(.25));
            Assert.That(mean, Is.InRange(.12, .6));
            Assert.That((double)aspen / wooded, Is.InRange(.12, .55), "golden aspens");
        }

        /// <summary>"Each base area should have a lift. Lifts should have paths up to the summit, even if it's connected through catwalks."</summary>
        [Test]
        public void EveryVillageReachesTheSummitByLift()
        {
            var c = RangeWorld.Country();
            Assert.That(c.Bases.Count, Is.GreaterThanOrEqualTo(4));
            foreach (var b in c.Bases)
            {
                var own = Enumerable.Range(0, c.Lifts.Count).Where(k => JsMath.Hypot(c.Lifts[k][0].X - b.X, c.Lifts[k][0].Z - b.Z) < b.Reach + 1).ToList();
                Assert.That(own, Is.Not.Empty, $"village {b.Index} has a lift");
                Assert.That(own.Any(c.ReachesSummit), $"village {b.Index} reaches the summit");
                // Each change is a catwalk from the one's top to the other's foot.
                for (var k = own.First(c.ReachesSummit); c.Climbs[k] >= 0; k = c.Climbs[k])
                {
                    LiftPoint top = c.Lifts[k][^1], foot = c.Lifts[c.Climbs[k]][0];
                    var walk = c.Trails.List.Find(t => t.Catwalk && JsMath.Hypot(t.Line[0].X - top.X, t.Line[0].Z - top.Z) < 1.5 && JsMath.Hypot(t.Line[^1].X - foot.X, t.Line[^1].Z - foot.Z) < 1.5);
                    Assert.That(walk, Is.Not.Null, $"from lift {k} on to {c.Climbs[k]}");
                }
            }
            foreach (var l in c.Lifts.Where((_, k) => c.Climbs[k] == -1)) Assert.That(JsMath.Hypot(l[^1].X, l[^1].Z) / M, Is.LessThan(110), "to the summit itself");
        }

        /// <summary>The resort marks what it grooms: every trail goes down all the way, and comes out at a village or a lift.</summary>
        [Test]
        public void EveryTrailRunsDownToAVillageOrALift()
        {
            var c = RangeWorld.Country();
            var runs = c.Trails.List.Where(t => !t.Road).ToList();
            Assert.That(runs.Count, Is.GreaterThanOrEqualTo(18));
            foreach (var t in runs)
            {
                for (var k = 1; k < t.Line.Length; k++) Assert.That(t.Line[k].Y, Is.LessThan(t.Line[k - 1].Y), $"{t.Name} at {t.Line[k].S / M:0} m");
                var end = t.Line[^1];
                Assert.That(c.Bases.Exists(b => JsMath.Hypot(b.X - end.X, b.Z - end.Z) < b.Reach) || c.Lifts.Exists(l => JsMath.Hypot(l[0].X - end.X, l[0].Z - end.Z) < 2), $"{t.Name} ends somewhere");
                Assert.That(t.By, Is.EqualTo(TrailMarker.Resort));
            }
            foreach (TrailGrade g in Enum.GetValues(typeof(TrailGrade))) Assert.That(runs.Count(t => t.Grade == g && !t.Catwalk), Is.GreaterThan(0), $"{g}");
        }

        /// <summary>"That should be when the mountain ends and you're done": the run is over on the valley floor, and not before.</summary>
        [Test]
        public void TheRunEndsOnTheValleyFloor()
        {
            var c = RangeWorld.Country();
            var session = new SkiSession(RangeWorld.Ground(true)) { SizePct = 100 };
            // The skier's ground was made with the country; the session asks the world for it.
            var w = RangeWorld.World();
            w.Country = c;
            try
            {
                Assert.That(session.ToValley);
                var ended = 0;
                foreach (var b in c.Bases)
                {
                    var (x, z) = b.At(-170, 0);
                    session.Spawn(x, z, Math.Atan2(b.Dx, b.Dz), 14);
                    session.Controls.Reset();
                    Assert.That(session.Finished, Is.False);
                    var f = 0;
                    for (; f < 60 * 60 && !session.Finished && !session.WipedOut; f++)
                    {
                        var wp = session.WorldPosition();
                        session.Frame(1 / 60.0, default, Math.Atan2(wp.X, wp.Z), 0);
                    }
                    var at = session.WorldPosition();
                    Console.WriteLine($"{b.Index}: finished {session.Finished} after {f / 60.0:0} s, {session.LeftM(at.X, at.Z):0} m up, {JsMath.Hypot(at.X, at.Z) / M:0} m out, crash {session.Crash?.Reason}");
                    if (session.Finished) { ended++; Assert.That(session.LeftM(at.X, at.Z), Is.LessThan(6)); }
                }
                Assert.That(ended, Is.GreaterThanOrEqualTo(c.Bases.Count - 1));
            }
            finally { w.Country = null; }
        }

        /// <summary>"Cars and stuff that drive off to the distance", down a road through a forest.</summary>
        [Test]
        public void CarsLeaveByTheForestRoad()
        {
            var c = RangeWorld.Country();
            var traffic = new Traffic(c);
            Assert.That(traffic.Count, Is.GreaterThan(30));
            var far = c.Away.Line[^1];
            Assert.That(c.Away.Length / M, Is.GreaterThan(900));
            int near = 0, gone = 0;
            for (var k = 0; k < traffic.Count; k++)
            {
                var was = traffic.At(k, 0);
                for (var t = 1; t < 400; t++)
                {
                    var p = traffic.At(k, t);
                    if (p.Size > .99 && was.Size > .99) Assert.That(JsMath.Hypot(p.X - was.X, p.Z - was.Z) / M, Is.LessThan(16), $"car {k} at {t} s does not jump");
                    was = p;
                    if (k > 0) continue;
                    if (JsMath.Hypot(p.X - c.Bases[0].X, p.Z - c.Bases[0].Z) < 9) near++;
                    if (JsMath.Hypot(p.X - far.X, p.Z - far.Z) < 9) gone++;
                }
            }
            Assert.That(near, Is.GreaterThan(0)); Assert.That(gone, Is.GreaterThan(0));
            // Forest on both sides of it, none on it.
            int trees = 0, clear = 0;
            for (var k = 20; k < c.Away.Line.Length - 10; k += 2)
                foreach (var e in new[] { -1, 1 })
                {
                    var p = c.Away.Line[k];
                    double q = e * 35 * M;
                    if (c.Roadside(p.X + q * p.Dz, p.Z - q * p.Dx) > .5) trees++; else clear++;
                    Assert.That(c.Roadside(p.X, p.Z), Is.EqualTo(0));
                }
            Console.WriteLine($"beside the road: {trees} places wooded, {clear} open");
            Assert.That(trees, Is.GreaterThan(2 * clear));
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var k = 0; k < traffic.Count; k++) traffic.At(k, 1234.5);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(100), "no garbage while they drive");
        }
    }
}
#endif
