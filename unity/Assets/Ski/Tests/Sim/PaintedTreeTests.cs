using System;
using System.Linq;
using NUnit.Framework;
using Ski.Sim.Trees;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>The painted forest (playtest 3): every style and form is a tree of the size the mountain plants, and no
    /// dearer to draw than the web's.</summary>
    public sealed class PaintedTreeTests
    {
        static readonly TreeForm[] Forms = { TreeForm.Mature, TreeForm.Young, TreeForm.Wind, TreeForm.Pine, TreeForm.Larch };

        [TestCase(TreeStyle.Boughs)]
        [TestCase(TreeStyle.Spires)]
        [TestCase(TreeStyle.Ghosts)]
        public void EveryTreeStandsInItsFrameAndCostsNoMoreThanTheWebs(TreeStyle style)
        {
            foreach (var form in Forms)
            {
                var (near, far, ids) = TreeShapes.DetailLevels(PaintedTrees.Form(style, form), 1);
                var (webNear, webFar, _) = TreeShapes.DetailLevels(TreeShapes.Form(form), form == TreeForm.Pine ? 19 : 29);
                double low = 9, high = -9, reach = 0;
                for (var i = 0; i < near.Count; i++)
                {
                    low = Math.Min(low, near.Pos[3 * i + 1]);
                    high = Math.Max(high, near.Pos[3 * i + 1]);
                    reach = Math.Max(reach, Math.Sqrt(near.Pos[3 * i] * near.Pos[3 * i] + near.Pos[3 * i + 2] * near.Pos[3 * i + 2]));
                }
                Console.WriteLine($"{style} {form}: {near.Count} vertices, {near.Idx.Count / 3} triangles; far {far.Count}, {far.Idx.Count / 3} (web {webNear.Idx.Count / 3}, {webFar.Idx.Count / 3}); {low:0.00} to {high:0.00} high, {reach:0.00} across");
                Assert.That(near.Pos.All(float.IsFinite) && near.Normal.All(float.IsFinite) && far.Normal.All(float.IsFinite), $"{style} {form}: finite");
                Assert.That(near.Paint.All(c => c >= 0 && c <= 1.3f), $"{style} {form}: colours");
                Assert.That(low, Is.InRange(-.16, -.02), $"{form}: rooted under the snow");
                Assert.That(high, Is.InRange(.9, 1.1), $"{form}: as tall as the mountain asks");
                Assert.That(reach, Is.InRange(.1, .42), $"{form}: as wide");
                Assert.That(near.Idx.Count, Is.LessThanOrEqualTo(Math.Max(webNear.Idx.Count, 27000)), $"{style} {form}: triangles near");
                Assert.That(far.Idx.Count, Is.LessThan(near.Idx.Count * .5), $"{style} {form}: the far level is lighter");
                Assert.AreEqual(near.Count, ids.Length);
            }
        }

        /// <summary>The 24 options (TreeOptions): whole, in their frame, no dearer than a tree may be, and lighter far off.</summary>
        [Test]
        public void EveryTreeOptionStandsInItsFrame()
        {
            var wrong = new System.Collections.Generic.List<string>();
            void Check(bool ok, string what) { if (!ok) wrong.Add(what); }
                for (var o = 0; o < TreeOptions.Options; o++)
                    for (var b = 0; b < TreeOptions.Breeds; b++)
                        foreach (var form in Forms)
                        {
                            var name = $"{TreeOptions.Names[o]} / {TreeOptions.BreedNames[o][b]} {form}";
                            var (near, far, ids) = TreeShapes.DetailLevels(PaintedTrees.Form(TreeOptions.Style(o, b), form), 1);
                            double low = 9, high = -9, reach = 0;
                            for (var i = 0; i < near.Count; i++)
                            {
                                low = Math.Min(low, near.Pos[3 * i + 1]);
                                high = Math.Max(high, near.Pos[3 * i + 1]);
                                reach = Math.Max(reach, Math.Sqrt(near.Pos[3 * i] * near.Pos[3 * i] + near.Pos[3 * i + 2] * near.Pos[3 * i + 2]));
                            }
                            if (form == TreeForm.Mature) Console.WriteLine($"{name}: {near.Idx.Count / 3} triangles, far {far.Idx.Count / 3}; {low:0.00} to {high:0.00}, {reach:0.00} across");
                            Check(near.Pos.All(float.IsFinite) && near.Normal.All(float.IsFinite) && far.Pos.All(float.IsFinite) && far.Normal.All(float.IsFinite), $"{name}: finite");
                            Check(near.Paint.All(c => c >= 0 && c <= 1.3f), $"{name}: colours");
                            Check(low >= -.16 && low <= -.02, $"{name}: rooted {low:0.000}");
                            Check(high >= .9 && high <= 1.1, $"{name}: height {high:0.000}");
                            Check(reach >= .1 && reach <= .46, $"{name}: width {reach:0.000}");
                            Check(near.Idx.Count / 3 <= 9000, $"{name}: triangles near {near.Idx.Count / 3}");
                            Check(far.Idx.Count / 3 <= Math.Max(1500, near.Idx.Count / 6), $"{name}: triangles far {far.Idx.Count / 3}");
                            Check(near.Extra.Count == 4 * near.Count && far.Extra.Count == 4 * far.Count && ids.Length == near.Count, $"{name}: brushwork");
                        }
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        [Test]
        public void ATreeIsTheSameTreeEveryTime()
        {
            var a = PaintedTrees.Form(TreeStyle.Boughs, TreeForm.Mature);
            var b = PaintedTrees.Form(TreeStyle.Boughs, TreeForm.Mature);
            CollectionAssert.AreEqual(a.Pos, b.Pos);
            CollectionAssert.AreEqual(a.Paint, b.Paint);
        }
    }
}
