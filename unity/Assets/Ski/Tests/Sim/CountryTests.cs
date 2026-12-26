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
    /// <summary>The mountain below the resort (<see cref="Country"/>): there is something to ski to all the way down it.</summary>
    public sealed class CountryTests
    {
        const double M = Units.Metre;
        static Winter Snow => RangeWorld.Snow;
        static Country Country => RangeWorld.Country();

        [Test]
        public void EveryKindIsSpreadOverTheWholeLowerMountain()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var c = Country;
            Console.WriteLine($"{c.Places.Count} places, {c.Lifts.Count} lifts in {watch.ElapsedMilliseconds} ms");
            foreach (PlaceKind kind in Enum.GetValues(typeof(PlaceKind)))
            {
                var all = c.Places.FindAll(p => p.Kind == kind);
                Console.WriteLine($"{kind}: {all.Count}, metres out {string.Join(" ", all.Select(p => (int)(JsMath.Hypot(p.X, p.Z) / M)).OrderBy(d => d))}, grade {all.Average(p => p.Grade):0.00}, crags {all.Sum(p => p.Crags.Count)}, trees {all.Sum(p => p.Trees.Count)}, huts {all.Sum(p => p.Huts.Count)}");
                if (kind != PlaceKind.Base) Assert.That(all.Count, Is.GreaterThanOrEqualTo(12), $"{kind}");
            }
            // "Why are you only placing like 20 things. We should be doing hundreds."
            Assert.That(c.Places.Count, Is.GreaterThanOrEqualTo(600));
            Assert.That(c.Lifts.Count, Is.GreaterThanOrEqualTo(14), "lifts");
        }

        [Test]
        public void WhicheverWayDownThereIsSomethingEveryFewSeconds()
        {
            // Straight down from the edge of the resort, every 5 degrees: the longest stretch with no place within 60 m of the way.
            var gaps = new List<double>();
            var least = 99;
            for (var a = 0; a < 360; a += 5)
            {
                double u = Math.Sin(a * Math.PI / 180), v = Math.Cos(a * Math.PI / 180), last = 0, worst = 0;
                var met = new HashSet<Place>();
                for (var r = 31.0; r < 95; r += .5)
                {
                    foreach (var p in Country.Places) if (JsMath.Hypot(r * u - p.X, r * v - p.Z) < p.Reach + 60 * M) met.Add(p);
                    if (Country.Places.Exists(p => JsMath.Hypot(r * u - p.X, r * v - p.Z) < p.Reach + 30 * M)) last = r;
                    worst = Math.Max(worst, r - Math.Max(31, last));
                }
                gaps.Add(worst / M);
                least = Math.Min(least, met.Count);
            }
            gaps.Sort();
            Console.WriteLine($"longest empty stretch, metres: median {gaps[gaps.Count / 2]:0}, worst {gaps[^1]:0}; fewest places on a way down {least}");
            Assert.That(least, Is.GreaterThanOrEqualTo(4));
            Assert.That(gaps[gaps.Count / 2], Is.LessThan(130));
        }

        [Test]
        public void EveryPlaceHasASnowWayThroughIt()
        {
            // From the top of each to the bottom, 2 m at a time: down or a little across, off its rocks by a body's width.
            var shut = new List<string>();
            var rock = new Dictionary<PlaceKind, List<double>>();
            foreach (var p in Country.Places)
            {
                var n = (int)(p.Radius / 2);
                bool Open(int i, int j)
                {
                    double s = 2 * i, q = 2 * j;
                    if (s * s + q * q > p.Radius * p.Radius) return Math.Abs(j) < n;
                    var (x, z) = p.At(s, q);
                    // A cliff drop is one step of rock from side to side, and the way is off it: only what stands on it shuts it.
                    if (p.Kind != PlaceKind.Huck && Country.Shape(p, x, z, 0).Rock > .5) return false;
                    foreach (var h in p.Huts) if (JsMath.Hypot(h[0] - x, h[1] - z) < 5 * M) return false;
                    foreach (var t in p.Trees) if (JsMath.Hypot(t.x - x, t.z - z) < 1.6 * M) return false;
                    foreach (var c in p.Crags) if (JsMath.Hypot(c.X - x, c.Z - z) < c.Radius + .8 * M) return false;
                    return true;
                }
                int bare = 0, all = 0;
                var now = new bool[2 * n + 1];
                for (var j = -n; j <= n; j++) now[j + n] = Open(-n, j);
                for (var i = -n; i <= n; i++)
                {
                    var next = new bool[2 * n + 1];
                    for (var j = -n; j <= n; j++)
                    {
                        if (4 * (i * i + j * j) < p.Radius * p.Radius)
                        {
                            all++;
                            var (x, z) = p.At(2 * i, 2 * j);
                            if (Country.Shape(p, x, z, 0).Rock > .7) bare++;
                        }
                        // Within the middle half, so that going round the outside does not count.
                        if (Math.Abs(2 * j) > .62 * p.Radius || !Open(i, j)) continue;
                        for (var d = -1; d <= 1; d++) if (j + d >= -n && j + d <= n && now[j + d + n]) next[j + n] = true;
                    }
                    now = next;
                }
                if (!now.Any(b => b)) shut.Add($"{p.Kind} {p.Index}");
                if (!rock.TryGetValue(p.Kind, out var list)) rock[p.Kind] = list = new List<double>();
                list.Add(100.0 * bare / all);
            }
            foreach (var kv in rock) Console.WriteLine($"{kv.Key}: rock {kv.Value.Average():0}% (most {kv.Value.Max():0}%)");
            Console.WriteLine("shut: " + string.Join(", ", shut));
            Assert.That(shut, Is.Empty);
        }

        [Test]
        public void ThePlacesKeepApartAndRunOutIntoTheMountain()
        {
            var places = Country.Places;
            for (var i = 0; i < places.Count; i++)
            {
                var p = places[i];
                Assert.That(Math.Max(Math.Abs(p.X), Math.Abs(p.Z)) - p.Reach, Is.GreaterThan(30.2), "clear of the resort's ground");
                for (var j = 0; j < i; j++) Assert.That(JsMath.Hypot(p.X - places[j].X, p.Z - places[j].Z), Is.GreaterThan(p.Reach + places[j].Reach), "no two overlap");
                for (var k = 0; k < 24; k++)
                {
                    var (x, z) = p.At(.995 * p.Radius * Math.Cos(k * Math.PI / 12), .995 * p.Radius * Math.Sin(k * Math.PI / 12));
                    var y = Snow.Surface(x, z);
                    var g = Country.Shape(p, x, z, y);
                    Assert.That((g.Y - y) / M, Is.EqualTo(0).Within(.35), $"{p.Kind} {p.Index} at its edge");
                    Assert.That(g.Rock, Is.LessThan(.05));
                }
            }
        }

        /// <summary>The skier's ground on the furnished mountain with the country round it, and what its rocks are to run into.</summary>
        static SkierGround Skied() => RangeWorld.Ground(true);

        [Test]
        public void TheSkisAreOnTheGroundTheTilesDraw()
        {
            var with = Skied();
            var without = RangeWorld.Ground(false);
            const double step = Tiles.Width / (double)Tiles.Subdivisions;
            var axis = RangeWorld.Grid().AxisCopy();
            double hi = axis[^1], worst = 0;
            var checkedAt = 0;
            foreach (var p in Country.Places)
            {
                if (p.X < hi + p.Reach) continue;
                // On the mesh's points it is the shape itself; the web's ground is under it.
                double x = hi + Math.Round((p.X - hi) / step) * step, z = p.Z > hi ? hi + Math.Round((p.Z - hi) / step) * step : double.NaN;
                if (double.IsNaN(z)) continue;
                var y = without.Bare(x, z);
                var off = Math.Abs(with.Bare(x, z) - Country.GroundAt(x, z, y).Y); // what the tiles are drawn from
                if (off / M > .02) Console.WriteLine($"{p.Kind} {p.Index}: {off / M:0.00} m off");
                worst = Math.Max(worst, off);
                checkedAt++;
            }
            Assert.That(checkedAt, Is.GreaterThan(2));
            Assert.That(worst / M, Is.LessThan(.04), "metres: under the skis the land is curved through points half a metre apart");
            // Rock is rock to the skis, and only where the shape has it.
            var peak = Country.Places.Find(p => p.Kind == PlaceKind.Peak);
            var bare = 0;
            for (var s = -40; s <= 40; s += 4)
                for (var q = -40; q <= 40; q += 4)
                {
                    var (x, z) = peak.At(s, q);
                    if (with.SnowAtMountain(x, z).Rock > .5) bare++;
                }
            Assert.That(bare, Is.InRange(40, 330));
        }

        [Test]
        public void EveryPlaceIsSkiedInto()
        {
            var ground = Skied();
            var session = new SkiSession(ground) { SizePct = 100 };
            var falls = new Dictionary<PlaceKind, (int down, int of)>();
            var soon = new List<string>();
            // So many of each kind, from all over the mountain: there are hundreds, and Unity's runtime is some ten times slower.
#if UNITY_5_3_OR_NEWER
            const int most = 3;
#else
            const int most = 10;
#endif
            var ridden = Country.Places.GroupBy(p => p.Kind).SelectMany(g => { var all = g.ToList(); return all.Where((_, k) => k % Math.Max(1, all.Count / most) == 0); }).ToList();
            foreach (var p in ridden)
            {
                var (x, z) = Country.StartOf(p);
                var h0 = Math.Atan2(p.Dx, p.Dz);
                session.Spawn(x, z, h0, 4);
                session.Controls.Reset();
                var f = 0;
                for (; f < 240 && !session.WipedOut; f++)
                {
                    var wp = session.WorldPosition();
                    var want = h0 + .5 * Math.Sin(f / 60.0 * Math.PI / 1.2);
                    var gap = Math.Atan2(Math.Sin(want - session.S.Yaw), Math.Cos(want - session.S.Yaw));
                    session.Frame(1 / 60.0, new HeldKeys { Right = gap > .06, Left = gap < -.06 }, Math.Atan2(wp.X, wp.Z), 0);
                }
                falls.TryGetValue(p.Kind, out var n);
                falls[p.Kind] = (n.down + (session.WipedOut ? 1 : 0), n.of + 1);
                if (session.WipedOut && f < 60) soon.Add($"{p.Kind} {p.Index} at {f / 60.0:0.0} s: {session.Crash?.Reason}");
            }
            foreach (var kv in falls) Console.WriteLine($"{kv.Key}: {kv.Value.down} of {kv.Value.of} down in 4 s without looking");
            Console.WriteLine("within a second: " + string.Join(", ", soon));
            Assert.That(soon.Count, Is.LessThanOrEqualTo(ridden.Count / 20));
            Assert.That(falls.Values.Sum(n => n.down), Is.LessThan(ridden.Count * .3));
        }

        [Test]
        public void SkiingThroughThePlacesAllocatesNothing()
        {
            var ground = Skied();
            double sum = 0;
            void Pass()
            {
                foreach (var p in Country.Places)
                    if (p.Index % 20 == 0)
                        for (var s = -p.Radius; s < p.Radius; s += 3)
                        {
                            double x = p.X + s * p.Dx * M, z = p.Z + s * p.Dz * M;
                            sum += ground.SurfaceY(x, z) + ground.SnowAtMountain(x, z).Rock + ground.Cover(x, z) + (int)ground.WaterAt(x, z, out _);
                        }
            }
            Pass();
            Pass();
            // The outer mountain itself remembers what it has worked out, and makes a little when it has to again: no more than that.
            long Made()
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                Pass();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            var with = Made();
            ground = RangeWorld.Ground(false);
            Pass();
            Pass();
            var without = Made();
            Console.WriteLine($"{with} bytes with the places, {without} without ({sum:0})");
            Assert.That(with, Is.LessThanOrEqualTo(without * 1.1 + 2000));
        }
    }
}
