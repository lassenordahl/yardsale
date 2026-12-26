using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Ride;
using Ski.Sim.Trees;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>The forest the game plants is uneven, costs what the even one did, and gets out of the skier's way.</summary>
    public sealed class WildTreeTests
    {
        static readonly TreeForm[] Forms = { TreeForm.Mature, TreeForm.Young, TreeForm.Wind, TreeForm.Pine, TreeForm.Larch };
        static readonly TreeStyle Even = TreeOptions.Style(6, 2);

        [Test]
        public void EveryWildTreeStandsInItsFrameAtTheEvenOnesPrice()
        {
            foreach (var form in Forms)
            {
                var (even, evenFar, _) = TreeShapes.DetailLevels(PaintedTrees.Form(Even, form), 1);
                for (var v = 0; v < WildTrees.Variants; v++)
                {
                    var (near, far, _) = TreeShapes.DetailLevels(PaintedTrees.Form(TreeStyle.Wild, form, v), 1);
                    double low = 9, high = -9, reach = 0;
                    for (var i = 0; i < near.Count; i++)
                    {
                        low = Math.Min(low, near.Pos[3 * i + 1]);
                        high = Math.Max(high, near.Pos[3 * i + 1]);
                        reach = Math.Max(reach, JsMath.Hypot(near.Pos[3 * i], near.Pos[3 * i + 2]));
                    }
                    var what = $"{form} {v}: {near.Idx.Count / 3} triangles ({even.Idx.Count / 3}), far {far.Idx.Count / 3} ({evenFar.Idx.Count / 3}); {low:0.00} to {high:0.00}, {reach:0.00} across";
                    Console.WriteLine(what);
                    Assert.That(near.Pos.All(float.IsFinite) && near.Normal.All(float.IsFinite) && far.Normal.All(float.IsFinite), what);
                    Assert.That(low, Is.InRange(-.16, -.02), what);
                    Assert.That(high, Is.InRange(.9, 1.1), what);
                    Assert.That(reach, Is.InRange(.15, .46), what);
                    Assert.That(near.Idx.Count, Is.LessThanOrEqualTo(even.Idx.Count * 1.1), what);
                    Assert.That(far.Idx.Count, Is.LessThanOrEqualTo(evenFar.Idx.Count * 1.1), what);
                }
            }
        }

        /// <summary>How far the crown reaches differs from side to side, far more than the even tree's does.</summary>
        [Test]
        public void ItsCrownIsLopsided()
        {
            for (var v = 0; v < WildTrees.Variants; v++)
                Assert.That(Unevenness(PaintedTrees.Form(TreeStyle.Wild, TreeForm.Mature, v)), Is.GreaterThan(1.5 * Unevenness(PaintedTrees.Form(Even, TreeForm.Mature))), $"variant {v}");
        }

        /// <summary>Spread (deviation over mean) of the crown's reach over twelve sides at six heights.</summary>
        static double Unevenness(TreeShape s)
        {
            double sum = 0;
            for (var band = 0; band < 6; band++)
            {
                var reach = new double[12];
                for (var i = 0; i < s.Count; i++)
                {
                    double x = s.Pos[3 * i], y = s.Pos[3 * i + 1], z = s.Pos[3 * i + 2];
                    if ((int)Math.Floor((y - .15) / .11) != band) continue;
                    var k = (int)((Math.Atan2(z, x) + Math.PI) / (2 * Math.PI) * 11.999);
                    reach[k] = Math.Max(reach[k], JsMath.Hypot(x, z));
                }
                var mean = reach.Average();
                sum += Math.Sqrt(reach.Average(r => (r - mean) * (r - mean))) / mean / 6;
            }
            return sum;
        }

        [Test]
        public void AForestHasAllOfThem()
        {
            var seen = new HashSet<int>();
            for (var i = 0; i < 60; i++)
            {
                var v = WildTrees.VariantAt(3.1 + .37 * i, -7 + .21 * i);
                Assert.That(v, Is.InRange(0, WildTrees.Variants - 1));
                Assert.AreEqual(v, WildTrees.VariantAt(3.1 + .37 * i, -7 + .21 * i));
                seen.Add(v);
            }
            Assert.AreEqual(WildTrees.Variants, seen.Count);
        }

        // --- See-through ----------------------------------------------------------

        static readonly Tree Fir = new() { X = 0, Y = 0, Z = 0, H = .4, Width = 1.1, Sink = .08, Form = TreeForm.Mature };
        static readonly V3 Eye = new(0, 1.2, 1.2);
        static V3 At(double x, double z) => new(x, .012, z);

        [Test]
        public void OnlyTreesInFrontOfTheSkierFade()
        {
            Assert.That(TreeFade.Wanted(Fir, Eye, At(0, -.06)), Is.EqualTo(TreeFade.Least).Within(1e-9), "behind it");
            Assert.That(TreeFade.Wanted(Fir, Eye, At(.03, .03)), Is.EqualTo(TreeFade.Least).Within(1e-9), "under it");
            Assert.AreEqual(1, TreeFade.Wanted(Fir, Eye, At(0, .4)), "in front of it");
            Assert.AreEqual(1, TreeFade.Wanted(Fir, Eye, At(.5, -.1)), "beside it");
            Assert.AreEqual(1, TreeFade.Wanted(Fir, new V3(0, 3, .6), At(0, -.6)), "far enough behind to be seen over it");
        }

        [Test]
        public void ATreeFadesSmoothlyOutAndBack()
        {
            var fade = new TreeFade();
            double last = 1, dt = 1 / 60.0;
            double Step(V3? skier) { fade.Begin(dt, Eye, skier); return fade.Of(Fir); }
            for (var i = 0; i < 60; i++)
            {
                var now = Step(At(0, -.06));
                Assert.That(now, Is.InRange(last - .15, last), "out, a little a frame");
                last = now;
            }
            Assert.That(last, Is.EqualTo(TreeFade.Least).Within(.01));
            for (var i = 0; i < 180; i++)
            {
                var now = Step(At(0, .5));
                Assert.That(now, Is.InRange(last, last + .08), "and back");
                last = now;
            }
            Assert.AreEqual(1, last);
            Assert.AreEqual(0, fade.Count, "and forgotten");
        }

        [Test]
        public void ATreeThatLeftThePictureComesBackSolidAndNoGarbageIsMade()
        {
            var fade = new TreeFade();
            var crowd = Enumerable.Range(0, 200).Select(i => { var t = Fir; t.X = .001 * i; return t; }).ToArray();
            void Frame(bool there, V3? skier)
            {
                fade.Begin(1 / 60.0, Eye, skier);
                if (there) foreach (var t in crowd) fade.Of(t);
            }
            for (var i = 0; i < 10; i++) Frame(true, At(0, -.06));
            Assert.That(fade.Count, Is.InRange(1, 64), "no more than there is room for");
            for (var i = 0; i < 200; i++) Frame(false, null); // both ways once, warm
            for (var i = 0; i < 10; i++) Frame(true, At(0, -.06));
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 50; i++) Frame(true, At(0, -.06));
            for (var i = 0; i < 200; i++) Frame(false, null);
            var made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, made);
            Assert.AreEqual(0, fade.Count);
        }
    }
}
