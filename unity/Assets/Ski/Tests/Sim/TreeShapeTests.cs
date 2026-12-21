using System;
using System.Collections.Generic;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Trees;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The forest's five forms against trees.mjs (treeForms, then detailLevels): goldens/trees.json and trees.bin from
    /// reference/scripts/golden-trees.mjs. The topology (vertex and index counts, every index, which far vertex each near
    /// vertex collapses to) must be exact. Positions and paint are float32 on both sides and match but for an ulp of
    /// Math.sin between V8 and .NET (one wind-form vertex is a float32 ulp off). Normals are summed face by face in
    /// float32 as three does; on the sliver faces of the snow nets a one-ulp position moves a normal by up to 2.5e-5
    /// (wind form, vertex 3816), so they get their own bound.
    /// </summary>
    public sealed class TreeShapeTests
    {
        const double Tolerance = 2e-7, NormalTolerance = 5e-5;

        static readonly TreeForm[] Order = { TreeForm.Mature, TreeForm.Young, TreeForm.Wind, TreeForm.Pine, TreeForm.Larch };

        [Test]
        public void EveryFormAndLevelMatchesTheWeb()
        {
            var meta = Json.Arr(Json.Obj(Goldens.Json("trees.json"))["forms"]);
            var bin = Goldens.Bytes("trees.bin");
            var at = 0;
            float[] Floats(int n) { var a = new float[n]; Buffer.BlockCopy(bin, at, a, 0, 4 * n); at += 4 * n; return a; }
            int[] Ints(int n) { var a = new int[n]; Buffer.BlockCopy(bin, at, a, 0, 4 * n); at += 4 * n; return a; }
            Assert.That(meta.Count, Is.EqualTo(Order.Length));
            var failures = new List<string>();
            for (var f = 0; f < Order.Length; f++)
            {
                var form = Order[f];
                var entry = Json.Obj(meta[f]);
                Assert.That(Json.Str(entry, "form"), Is.EqualTo(form.ToString().ToLowerInvariant()));
                var (near, far, ids) = TreeShapes.DetailLevels(TreeShapes.Form(form), form == TreeForm.Pine ? 19 : 29);
                var levels = Json.Arr(entry["levels"]);
                var shapes = new[] { near, far };
                for (var l = 0; l < 2; l++)
                {
                    var level = Json.Obj(levels[l]);
                    var name = form + " " + Json.Str(level, "level");
                    int vertices = (int)Json.Num(level, "vertices"), indices = (int)Json.Num(level, "indices");
                    var shape = shapes[l];
                    var pos = Floats(3 * vertices);
                    var nor = Floats(3 * vertices);
                    var paint = Floats(3 * vertices);
                    var idx = Ints(indices);
                    if (shape.Count != vertices || shape.Idx.Count != indices)
                    {
                        failures.Add($"{name}: {shape.Count} vertices, {shape.Idx.Count} indices; the web has {vertices}, {indices}");
                        continue;
                    }
                    for (var i = 0; i < indices; i++)
                        if (shape.Idx[i] != idx[i]) { failures.Add($"{name}: index {i} is {shape.Idx[i]}, the web's {idx[i]}"); break; }
                    Compare(name + " position", shape.Pos, pos, Tolerance, failures);
                    Compare(name + " normal", shape.Normal, nor, NormalTolerance, failures);
                    Compare(name + " paint", shape.Paint, paint, Tolerance, failures);
                }
                var webIds = Ints(near.Count);
                for (var i = 0; i < ids.Length; i++)
                    if (ids[i] != webIds[i]) { failures.Add($"{form}: near vertex {i} collapses to {ids[i]}, the web's {webIds[i]}"); break; }
            }
            Assert.That(at, Is.EqualTo(bin.Length), "read the whole golden");
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }

        static void Compare(string name, IReadOnlyList<float> mine, float[] web, double tolerance, List<string> failures)
        {
            var worst = 0.0;
            var where = -1;
            for (var i = 0; i < web.Length; i++)
            {
                var d = Math.Abs(mine[i] - (double)web[i]);
                if (d > worst) { worst = d; where = i; }
            }
            if (worst > tolerance) failures.Add($"{name}: component {where} (vertex {where / 3}) is {mine[where]}, the web's {web[where]} (off {worst:g3})");
        }
    }
}
