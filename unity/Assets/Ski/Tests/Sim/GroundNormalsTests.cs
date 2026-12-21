using NUnit.Framework;
using Ski.Sim.Mountain;

namespace Ski.Tests.Sim
{
    public sealed class GroundNormalsTests
    {
        [Test]
        public void ATiltedPlaneFacesUpAndAway()
        {
            // A 3×3 grid on y = 0.5 x, wound like tiles.mjs (counter-clockwise from above in three.js).
            var p = new float[27];
            for (var j = 0; j < 3; j++)
                for (var i = 0; i < 3; i++) { var a = 3 * (j * 3 + i); p[a] = i; p[a + 1] = .5f * i; p[a + 2] = j; }
            var idx = new int[24];
            var k = 0;
            for (var j = 1; j < 3; j++)
                for (var i = 1; i < 3; i++)
                {
                    var a = j * 3 + i;
                    idx[k++] = a - 4; idx[k++] = a - 1; idx[k++] = a - 3;
                    idx[k++] = a - 1; idx[k++] = a; idx[k++] = a - 3;
                }
            var n = GroundNormals.Compute(p, idx);
            GroundNormals.Smooth(p, idx, n);
            for (var v = 0; v < 9; v++)
            {
                Assert.That(n[3 * v], Is.EqualTo(-0.4472136).Within(1e-6));
                Assert.That(n[3 * v + 1], Is.EqualTo(0.8944272).Within(1e-6));
                Assert.That(n[3 * v + 2], Is.EqualTo(0).Within(1e-6));
            }
        }

        [Test]
        public void TheCoreUnpacksFourFacesPerCell()
        {
            var grid = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")));
            grid.Unpack(out var p, out var idx);
            Assert.That(idx.Length, Is.EqualTo(CoreGrid.Cells * 12));
            var m = CoreGrid.Centre(0, 0);
            Assert.That(p[3 * m], Is.EqualTo((grid.Axis(0) + grid.Axis(1)) / 2));
            Assert.That(p[3 * m + 1], Is.EqualTo(grid.Height(m)));
            Assert.That(new[] { idx[0], idx[1], idx[2] }, Is.EqualTo(new[] { 0, CoreGrid.N, m }));
        }
    }
}
