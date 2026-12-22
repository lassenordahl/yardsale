using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// Beyond the web game: the rock outcrops (crags), the lift terminals' loading areas and fences, and cabins drifted
    /// under the snow. Where each goes, that it keeps off everything it must, that it is the same for a seed, and how the
    /// skier meets it.
    /// </summary>
    public sealed class WorldDressTests
    {
        const double M = Units.Metre;

        static float[] Axis() => CoreGrid.FromBytes(File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();

        static Func<double, double, double> Cover(WorldResult w)
        {
            var axis = Axis();
            var winter = new Winter(w.Seed);
            return (x, z) => SkierGround.CoverAt(axis, w.Mesh.Snow, winter, x, z);
        }

        static WorldResult WithCrags(double seed)
        {
            var w = WorldParityTests.Build(seed, out _);
            if (w.Crags == null) World.PlaceCrags(w, Cover(w));
            return w;
        }

        [TestCase(178)]
        [TestCase(42)]
        public void CragsStandOnRockAndKeepOffEverythingElse(double seed)
        {
            var w = WithCrags(seed);
            var cover = Cover(w);
            Assert.That(w.Crags.Count, Is.InRange(8, Crags.Most), $"seed {seed}: a mountain's worth of crags");
            var kinds = new HashSet<CragKind>();
            var types = new HashSet<RockType>();
            foreach (var c in w.Crags)
            {
                kinds.Add(c.Kind);
                types.Add(c.Type);
                // Where rock already shows: bare cover at the middle or round it, or steep ground with thin snow.
                var bare = 0;
                for (var k = 0; k < 7; k++)
                {
                    double a = k * Math.PI / 3, r = k == 6 ? 0 : .3;
                    if (cover(c.X + r * Math.Sin(a), c.Z + r * Math.Cos(a)) < Crags.BareCover) bare++;
                }
                Assert.That(bare >= 4 || (c.Grade > .75 && cover(c.X, c.Z) < .03), $"seed {seed}: crag at ({c.X:0.00}, {c.Z:0.00}) is on snow");
                foreach (var p in c.Pieces)
                    for (var k = 0; k < 16; k++)
                    {
                        double a = k * Math.PI / 8, u = 1.15 * p.A * Math.Cos(a), v = 1.15 * p.B * Math.Sin(a);
                        double x = p.X + u * p.Ux + v * p.Uz, z = p.Z + u * p.Uz - v * p.Ux;
                        var where = $"seed {seed}: crag at ({c.X:0.00}, {c.Z:0.00}), foot point ({x:0.00}, {z:0.00})";
                        Assert.That(w.Excluded(x, z, .02), Is.False, where + " on a run or catwalk");
                        Assert.That(w.NearLift(x, z, .02), Is.False, where + " under a lift");
                        Assert.That(LiftAreas.Covers(w.LiftAreas, x, z), Is.False, where + " in a lift area");
                        Assert.That(w.LiftAreas.Exists(la => JsMath.Hypot(x - la.X, z - la.Z) < World.Spare), Is.False, where + " on a terminal's loading snow");
                        Assert.That(w.Pipe != null && w.Pipe.Covers(x, z), Is.False, where + " in the pipe");
                        Assert.That(w.Ponds.Inside(x, z, 0) || World.OnDeck(w, x, z) || Chute.InIce(x, z, w.Chute), Is.False, where + " on water, a kicker or ice");
                        Assert.That(w.Cliffy(x, z, 0), Is.False, where + " on a cliff jump");
                    }
                foreach (var t in w.Trees)
                    foreach (var p in c.Pieces)
                        Assert.That(Crags.InPiece(p, t.X, t.Z), Is.False, $"seed {seed}: a tree at ({t.X:0.00}, {t.Z:0.00}) inside a crag");
            }
            var tally = new Dictionary<string, int>();
            foreach (var c in w.Crags) { var k = c.Kind + "/" + c.Type; tally[k] = tally.TryGetValue(k, out var n) ? n + 1 : 1; }
            Console.WriteLine($"seed {seed}: {w.Crags.Count} crags: " + string.Join(", ", new List<string>(tally.Keys).ConvertAll(k => k + " " + tally[k])));
            Assert.That(kinds.Count, Is.GreaterThanOrEqualTo(3), $"seed {seed}: towers, bands, fins and boulder fields, not one kind");
            Assert.That(types.Count, Is.GreaterThanOrEqualTo(3), $"seed {seed}: several rock types");
            for (var i = 0; i < w.Crags.Count; i++)
                for (var j = i + 1; j < w.Crags.Count; j++)
                    Assert.That(JsMath.Hypot(w.Crags[i].X - w.Crags[j].X, w.Crags[i].Z - w.Crags[j].Z), Is.GreaterThan(w.Crags[i].Radius + w.Crags[j].Radius),
                        $"seed {seed}: crags {i} and {j} overlap");
        }

        [Test]
        public void CragsAreTheSameEveryTimeForASeed()
        {
            var w = WithCrags(178);
            var first = w.Crags;
            var again = World.PlaceCrags(w, Cover(w));
            Assert.AreEqual(first.Count, again.Count);
            for (var i = 0; i < again.Count; i++)
            {
                Assert.AreEqual(first[i].X, again[i].X, 0, $"crag {i}");
                Assert.AreEqual(first[i].Kind, again[i].Kind, $"crag {i}");
                Assert.AreEqual(first[i].Pieces.Count, again[i].Pieces.Count, $"crag {i}");
            }
            var a = new Crags.Mesh();
            var b = new Crags.Mesh();
            Crags.Build(first, w.Surface, a);
            Crags.Build(again, w.Surface, b);
            Assert.AreEqual(a.Count, b.Count);
            for (var i = 0; i < a.Pos.Count; i++) Assert.AreEqual(a.Pos[i], b.Pos[i], 0, $"vertex float {i}");
        }

        [Test]
        public void CragMeshesAreClosedOutwardFacingAndStandOutOfTheSnow()
        {
            var w = WithCrags(178);
            var mesh = new Crags.Mesh();
            var columns = new List<Crags.Column>();
            Crags.Build(w.Crags, w.Surface, mesh, columns);
            var pieces = 0;
            foreach (var c in w.Crags) pieces += c.Pieces.Count;
            Assert.AreEqual(pieces, columns.Count, "a column per piece");
            Assert.AreEqual(0, mesh.Count % 3);
            Assert.That(mesh.Count, Is.LessThan(120000), "few enough vertices to draw in a handful of batches");
            for (var t = 0; t < mesh.Count; t += 3)
            {
                double ax = mesh.Pos[3 * t], ay = mesh.Pos[3 * t + 1], az = mesh.Pos[3 * t + 2];
                double ux = mesh.Pos[3 * t + 3] - ax, uy = mesh.Pos[3 * t + 4] - ay, uz = mesh.Pos[3 * t + 5] - az;
                double vx = mesh.Pos[3 * t + 6] - ax, vy = mesh.Pos[3 * t + 7] - ay, vz = mesh.Pos[3 * t + 8] - az;
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                var dot = nx * mesh.Nrm[3 * t] + ny * mesh.Nrm[3 * t + 1] + nz * mesh.Nrm[3 * t + 2];
                Assert.That(dot, Is.GreaterThan(0), $"triangle {t / 3}: its winding agrees with its normal");
            }
            // The tallest piece of every crag stands well out of the snow: a tower 5 m and more, a band 2 m, boulders a third of a metre.
            foreach (var c in w.Crags)
            {
                double most = 0;
                foreach (var p in c.Pieces) most = Math.Max(most, p.Height);
                var least = c.Kind == CragKind.Tower ? 5 : c.Kind == CragKind.Boulders ? .3 : 1.5;
                Assert.That(most / M, Is.GreaterThan(least), $"crag {c.Kind} at ({c.X:0.00}, {c.Z:0.00})");
            }
        }

        [Test]
        public void TheSkierHitsACragAsRock()
        {
            var w = WithCrags(178);
            var columns = new List<Crags.Column>();
            Crags.Build(w.Crags, w.Surface, new Crags.Mesh(), columns);
            var grid = SolidGrid.Build(new List<(Painted, bool)>(), w.Surface, .4 * M, 1.7 * M, columns);
            var ground = new SkierGround(w, Axis()) { Built = grid };
            var hits = 0;
            foreach (var c in w.Crags)
            {
                var p = c.Pieces[0];
                var y = w.Surface(p.X, p.Z);
                if (p.Height / M < 1) continue;
                Assert.That(ground.Collide(new V3(p.X / M, y / M, p.Z / M), .3, out var hit), Is.True, $"{c.Kind} at ({p.X:0.00}, {p.Z:0.00}) is solid");
                Assert.That(hit.Kind, Is.EqualTo("rock"));
                Assert.That(hit.Soft, Is.False);
                hits++;
                // Well clear of every crag, nothing.
                var (ox, oz) = (c.X + (c.Radius + .3) * c.Dz, c.Z - (c.Radius + .3) * c.Dx);
                if (!Crags.Covers(w.Crags, ox, oz, .1))
                    Assert.That(grid.Hit(ox, w.Surface(ox, oz), oz, .3 * M, out _), Is.False, $"open snow beside the crag at ({c.X:0.00}, {c.Z:0.00})");
            }
            Assert.That(hits, Is.GreaterThan(5));
        }

        [TestCase(178)]
        [TestCase(42)]
        public void EveryLiftHasALoadingAreaAtTheBottomAndFencesAtTheTop(double seed)
        {
            var w = WorldParityTests.Build(seed, out _);
            Assert.AreEqual(2 * w.Routes.Count, w.LiftAreas.Count, "a bottom and a top per lift");
            var withMaze = 0;
            var withRail = 0;
            foreach (var area in w.LiftAreas)
            {
                var route = w.Routes[area.Route];
                double y0 = route[0].Y, y1 = route[route.Count - 1].Y;
                var low = area.Bottom ? Math.Min(y0, y1) : Math.Max(y0, y1);
                var at = y0 <= y1 == area.Bottom ? route[0] : route[route.Count - 1];
                Assert.AreEqual(at.X, area.X, 0, $"seed {seed}: the {(area.Bottom ? "bottom" : "top")} area of lift {area.Route} sits at its {(area.Bottom ? "lower" : "upper")} terminal");
                Assert.AreEqual(low, at.Y, 0);
                var kinds = area.Pieces.ConvertAll(p => p.Kind);
                if (area.Bottom && kinds.Contains(LiftAreas.Kind.Maze) && kinds.Contains(LiftAreas.Kind.LoadLine)) withMaze++;
                if (!area.Bottom && kinds.Contains(LiftAreas.Kind.Rail)) withRail++;
                foreach (var p in area.Pieces)
                    foreach (var (x, z) in LiftAreas.Dense(p.Line, .04))
                    {
                        var where = $"seed {seed}: lift {area.Route} {(area.Bottom ? "bottom" : "top")} {p.Kind} at ({x:0.00}, {z:0.00})";
                        Assert.That(World.Built(w, x, z, 0), Is.False, where + " on a run, a cabin, water or a kicker");
                        for (var r = 0; r < w.Routes.Count; r++)
                            if (r != area.Route)
                                Assert.That(Near(w.Routes[r], x, z) < .3, Is.False, where + " under another lift");
                    }
            }
            Assert.That(withMaze, Is.GreaterThanOrEqualTo(w.Routes.Count / 2), $"seed {seed}: most bottoms have a maze and a load line");
            Assert.That(withRail, Is.GreaterThanOrEqualTo(w.Routes.Count / 2), $"seed {seed}: most tops have a railing");
            // The same for a seed.
            var again = LiftAreas.Plan(w.Routes, (route, x, z, pad) => World.Built(w, x, z, pad), w.Trees);
            Assert.AreEqual(w.LiftAreas.Count, again.Count);
        }

        [TestCase(178)]
        [TestCase(42)]
        public void TheLoadingPadIsFlatAndTheSkierStandsOnIt(double seed)
        {
            var w = WorldParityTests.Build(seed, out _);
            var pads = w.LiftAreas.FindAll(a => a.Bottom && a.Pieces.Exists(p => p.Kind == LiftAreas.Kind.Pad));
            Assert.That(pads.Count, Is.GreaterThanOrEqualTo(1), $"seed {seed}: some bottoms have room for a graded pad");
            foreach (var a in pads)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                // Inside the pad by more than the core's coarsest cell, where every ground triangle is on the pad.
                for (var s = LiftAreas.PadS0 + .18; s <= LiftAreas.PadS1 - .18; s += .05)
                    for (var c = LiftAreas.PadC0 + .18; c <= LiftAreas.PadC1 - .18; c += .05)
                    {
                        var (x, z) = a.At(s, a.Mirror * c);
                        var y = w.Surface(x, z);
                        Assert.AreEqual(LiftAreas.PadAt(a, x, z).y, y, .004, $"seed {seed}: lift {a.Route}'s pad at s {s:0.00}, c {c:0.00}");
                        lo = Math.Min(lo, y); hi = Math.Max(hi, y);
                    }
                // About 1.5%: no more than a few centimetres over the pad's length.
                Assert.That((hi - lo) / M, Is.LessThan(.5), $"seed {seed}: lift {a.Route}'s pad is flat");
            }
        }

        [TestCase(178)]
        [TestCase(42)]
        public void ThePadsPaintLiesFlatOnTheSnow(double seed)
        {
            // The pad's corduroy and the load line are strokes laid on the snow. They once took "up" as their across
            // direction, which stands a brush's width on edge: white slabs 0.4 m tall all through the maze.
            var w = WorldParityTests.Build(seed, out _);
            var flat = new List<LiftAreas.Area>();
            foreach (var a in w.LiftAreas)
            {
                if (!a.Bottom) continue;
                var only = new LiftAreas.Area { Route = a.Route, Bottom = true, X = a.X, Y = a.Y, Z = a.Z, Ux = a.Ux, Uz = a.Uz, Cx = a.Cx, Cz = a.Cz, Mirror = a.Mirror };
                foreach (var p in a.Pieces)
                    if (p.Kind == LiftAreas.Kind.Pad || p.Kind == LiftAreas.Kind.LoadLine) only.Pieces.Add(p);
                flat.Add(only);
            }
            var ground = w.Unburied ?? w.Surface; // what the pads were painted on, before the cabins drifted in
            var paint = LiftAreaPaint.Paint(flat, ground);
            var mesh = paint.Flat.Mesh;
            Assert.That(mesh.Count, Is.GreaterThan(100), $"seed {seed}: pads painted");
            for (var i = 0; i < mesh.Count; i++)
            {
                var (x, y, z) = mesh.World(i);
                // Never standing over the snow (it may dip under it, or ride a little over a bank, where the coarse ground bends at the pad's edge; on edge they stood 0.4 m and more).
                Assert.That((y - ground(x, z)) / M, Is.LessThan(.3), $"seed {seed}: pad paint at ({x:0.000}, {z:0.000}) lies on the snow");
            }
        }

        [Test]
        public void SnowFencesAreSkiedThrough()
        {
            // A solid snow fence below the summit's top station caught the HUD shot's skier (linked turns from the
            // summit): they are lath, drawn and skied through, never a wall.
            var w = WorldParityTests.Build(178, out _);
            Assert.That(w.LiftPaint.Fence.Mesh.Count, Is.GreaterThan(0), "seed 178 has snow fences");
            var grid = SolidGrid.Build(new List<(Painted, bool)> { (w.LiftPaint.Fence.Mesh, true) }, w.Surface, .4 * M, 1.7 * M);
            foreach (var a in w.LiftAreas)
                foreach (var p in a.Pieces)
                {
                    if (p.Kind != LiftAreas.Kind.SnowFence) continue;
                    foreach (var (x, z) in LiftAreas.Dense(p.Line, .02))
                        if (grid.Hit(x, w.Surface(x, z) + .02, z, .3 * M, out var hit))
                            Assert.That(hit.Soft, $"fence at ({x:0.000}, {z:0.000}) is soft");
                }
            var solid = SolidGrid.Build(new List<(Painted, bool)> { (w.LiftPaint.Solid.Mesh, false) }, w.Surface, .4 * M, 1.7 * M);
            // The spot the HUD shot's skier hit (seed 178): nothing solid there now.
            const double hx = -.425, hz = -1.883;
            Assert.That(solid.Hit(hx, w.Surface(hx, hz), hz, .3 * M, out _), Is.False, "the HUD shot's line is clear of solid lift pieces");
        }

        static double Near(List<LiftPoint> line, double x, double z)
        {
            var a = line[0];
            var b = line[line.Count - 1];
            double dx = b.X - a.X, dz = b.Z - a.Z;
            var t = Math.Max(0, Math.Min(1, ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz)));
            return JsMath.Hypot(x - a.X - t * dx, z - a.Z - t * dz);
        }

        [TestCase(178)]
        [TestCase(42)]
        public void SomeCabinsAreDriftedInAndTheDriftIsSnowToSkiOver(double seed)
        {
            var w = WorldParityTests.Build(seed, out _);
            if (w.Cabins.Count < 3) Assert.Inconclusive($"seed {seed} has {w.Cabins.Count} cabins");
            Assert.That(w.Burials.Count, Is.GreaterThanOrEqualTo(1), $"seed {seed}: some cabins are buried");
            Assert.That(w.Burials.Count, Is.LessThan(w.Cabins.Count), $"seed {seed}: and some still stand");
            foreach (var b in w.Burials)
            {
                var c = w.Cabins[b.Cabin];
                var where = $"seed {seed}: cabin {b.Cabin} ({b.Level})";
                Assert.AreEqual(b.Base, w.Unburied(c[0], c[1]), 3e-3, where + ": stands on the ground as it was");
                var snow = w.Surface(b.X, b.Z) - b.Base;
                if (b.Level == BuriedCabins.Level.Under) Assert.That(snow, Is.GreaterThan(b.Roof), where + ": the drift is over the roof");
                else
                {
                    Assert.That(snow, Is.LessThan(b.Roof * .8), where + ": the roof stands out");
                    Assert.That(snow, Is.GreaterThan(b.Roof * .3), where + ": the walls are drifted in");
                }
                // Gentle enough to ski over: no step in the drift steeper than about 30Â° (ground grid, so measured over 0.1).
                for (var k = 0; k < 16; k++)
                {
                    var a = k * Math.PI / 8;
                    for (var d = 0.0; d < b.Reach + BuriedCabins.Flat + Math.Max(b.HalfX, b.HalfZ); d += .05)
                    {
                        double x = b.X + d * Math.Sin(a), z = b.Z + d * Math.Cos(a);
                        var rise = b.MoundAt(x, z) - b.MoundAt(x + .1 * Math.Sin(a), z + .1 * Math.Cos(a));
                        Assert.That(Math.Abs(rise) / .1, Is.LessThan(Math.Tan(32 * Math.PI / 180)), where + $": the drift at {d:0.00} along {k}");
                    }
                }
                // Nothing the drift buries: no run, lift, other cabin or kicker under it.
                for (var k = 0; k < 32; k++)
                {
                    var a = k * Math.PI / 16;
                    var (x, z) = b.World(Math.Cos(a) * (b.HalfX + BuriedCabins.Flat + b.Reach * .98), Math.Sin(a) * (b.HalfZ + BuriedCabins.Flat + b.Reach * .98));
                    Assert.That(World.Built(w, x, z, 0, b.Cabin) || w.NearLift(x, z, 0), Is.False, where + $": the drift's edge at ({x:0.00}, {z:0.00})");
                }
            }
            Assert.That(w.Burials.Exists(b => b.Level == BuriedCabins.Level.Under) || w.Burials.Count < 2, $"seed {seed}: at least one all under");
        }

        [Test]
        public void AnUnderCabinShowsItsChimneyAndTheSkierRidesOverIt()
        {
            var w = WorldParityTests.Build(178, out _);
            var under = w.Burials.Find(b => b.Level == BuriedCabins.Level.Under);
            if (under == null) Assert.Inconclusive("seed 178 has no cabin all under");
            var chimney = BuriedCabins.Chimney(under, w.Surface);
            double top = double.MinValue;
            for (var i = 0; i < chimney.Count; i++) top = Math.Max(top, chimney.World(i).y);
            var (fx, fz) = under.World(under.FlueX, under.FlueZ);
            Assert.That((top - w.Surface(fx, fz)) / M, Is.GreaterThan(1), "the pipe stands a metre and more out of the drift");
            // The skier's ground over the hut is the drift's snow: it rides over at the drift's height, with no wall under it.
            var ground = new SkierGround(w, Axis());
            var h = ground.RideHeight(under.X / M, under.Z / M);
            Assert.That(h * M, Is.GreaterThan(under.Base + under.Roof - .02), "the ride goes over the roof");
            Assert.That(ground.SnowAtMountain(under.X, under.Z).Rock, Is.EqualTo(0), "snow, not rock");
        }

        [Test]
        public void TheSummitRunGetsDownPastTheDressing()
        {
            // In the player, the perf run (linked turns from the summit, seed 178) once caught on a snow fence across
            // the slope above a top station and stood there for the rest of the run. This headless line did not catch
            // even then (its camera differs), so it guards the run with every fence, railing and crag solid rather
            // than replaying that catch; the player's perf capture is the check that did.
            var w = WithCrags(178);
            var columns = new List<Crags.Column>();
            Crags.Build(w.Crags, w.Surface, new Crags.Mesh(), columns);
            var solids = new List<(Painted, bool)> { (w.LiftPaint.Solid.Mesh, false), (w.LiftPaint.Fence.Mesh, true), (w.Edging.Mesh, false) };
            var grid = SolidGrid.Build(solids, w.Surface, .4 * M, 1.7 * M, columns);
            var session = new Ski.Sim.Play.SkiSession(new SkierGround(w, Axis()) { Built = grid }) { SizePct = 25 };
            session.Drop("Summit");
            var finished = false;
            for (var frame = 0; frame < 60 * 120 && !finished; frame++)
            {
                var left = Math.Floor(frame / 60.0 / 1.5) % 2 == 0;
                var wp = session.WorldPosition();
                session.Frame(1 / 60.0, new Ski.Sim.Play.HeldKeys { Left = left, Right = !left }, Math.Atan2(wp.X, wp.Z), 0);
                if (session.WipedOut) session.StandUp();
                finished = session.Finished;
            }
            Assert.That(finished, "reached the base in two minutes");
        }
    }
}
