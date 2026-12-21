using System.Collections.Generic;
using NUnit.Framework;
using System.IO;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Ride;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>solids.mjs on seed 178: a lift's towers and terminals stop a skier, the cable overhead does not.</summary>
    public class SolidsTests
    {
        [Test]
        public void TowersAreSolidAndTheCableOverheadIsNot()
        {
            var world = WorldParityTests.Build(178, out _);
            var route = world.Routes[0];
            var line = LiftLine.Build(route, world.Surface, 0xc6442c);
            var grid = SolidGrid.Build(new List<(Painted, bool)> { (line.Mesh, false) }, world.Surface, .4 * Units.Metre, 1.7 * Units.Metre);
            Assert.That(grid.Count, Is.GreaterThan(20), "the line marks cells");
            // The bottom terminal stands beside its route point: a skier walking into it is stopped.
            var foot = route[0];
            var near = grid.Near(foot.X, foot.Z, .5, 1);
            Assert.That(near, Is.Not.Empty, "cells at the bottom terminal");
            var cell = near[0];
            Assert.That(grid.Hit(cell.X, world.Surface(cell.X, cell.Z), cell.Z, .3 * Units.Metre, out var hit), Is.True, "the bottom terminal is solid");
            Assert.That(hit.Soft, Is.False);
            // Halfway between two towers only the cable passes, far overhead.
            var a = route[route.Count / 2];
            var b = route[route.Count / 2 + 1];
            double mx = (a.X + b.X) / 2, mz = (a.Z + b.Z) / 2;
            Assert.That(grid.Hit(mx, world.Surface(mx, mz), mz, .3 * Units.Metre, out _), Is.False, "the span between towers is open");
        }

        [Test]
        public void TheSkiersGroundStopsAtACabinWallAndATreeTrunk()
        {
            var world = WorldParityTests.Build(178, out _);
            var cabin = world.Cabins[0];
            var layers = Cabin.Build(world.Surface, cabin[0], cabin[1], cabin[2], cabin.Length > 3 ? cabin[3] : 178);
            var list = new List<(Painted, bool)>();
            foreach (var l in layers) list.Add((l, false));
            var axis = CoreGrid.FromBytes(File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();
            var ground = new SkierGround(world, axis) { Built = SolidGrid.Build(list, world.Surface, .4 * Units.Metre, 1.7 * Units.Metre) };
            const double M = Units.Metre;
            double cx = cabin[0], cz = cabin[1];
            var y = world.Surface(cx, cz);
            Assert.That(ground.Collide(new V3(cx / M, y / M, cz / M), .3, out var hit), Is.True, "inside the cabin");
            Assert.That(hit.Kind, Is.EqualTo("wall"));
            // A big tree: its trunk stops, its branches only brush.
            Tree tree = default;
            foreach (var t in world.Trees) if (!t.Debris && t.H > tree.H) tree = t;
            ground.RebuildSolids();
            var ty = world.Surface(tree.X, tree.Z);
            Assert.That(ground.Collide(new V3(tree.X / M, ty / M, tree.Z / M), .3, out var trunk), Is.True);
            Assert.That(trunk.Kind, Is.EqualTo("tree"));
            Assert.That(trunk.Soft, Is.False, "a trunk is not skied through");
        }
    }
}
