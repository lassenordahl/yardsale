using NUnit.Framework;
using Ski.Sim.Snow;

namespace Ski.Tests.Sim
{
    /// <summary>The snow that is moved: pressed, piled and kept.</summary>
    public class SnowfieldTests
    {
        static Snowfield Make() => new(0.15, windowTiles: 4);
        static void Near(double a, double b, double tol, string what) => Assert.That(a, Is.EqualTo(b).Within(tol), what);

        [Test]
        public void ASkiPressesATrenchToItsOwnDepth()
        {
            var sf = Make();
            void Stroke() => sf.Press(0, -0.3, 0, 0.3, 0.012, 0.2, 0.8);
            Stroke();
            var once = sf.At(0, 0);
            Near(once.TrenchM, 0.2, 0.01, "trench depth");
            Assert.That(once.Compaction, Is.GreaterThan(0.7));
            Stroke();
            Stroke();
            Assert.That(sf.At(0, 0).HeightM, Is.EqualTo(once.HeightM));
            Assert.That(sf.At(0.1, 0).HeightM, Is.EqualTo(0), "snow away from the ski is untouched");
        }

        [Test]
        public void ThrownSnowAddsUp()
        {
            var sf = Make();
            sf.Pile(0, -0.3, 0, 0.3, 0.02, 0.08);
            Near(sf.At(0, 0).BermM, 0.08, 0.012, "one pass");
            sf.Pile(0, -0.3, 0, 0.3, 0.02, 0.08);
            Near(sf.At(0, 0).BermM, 0.16, 0.02, "two passes");
            var pieces = Make();
            for (var z = -0.3; z < 0.3 - 1e-9; z += 0.02) pieces.Pile(0, z, 0, z + 0.02, 0.02, 0.08);
            Near(pieces.At(0, 0.01).BermM, 0.08, 0.02, "in pieces");
            var still = Make();
            for (var i = 0; i < 50; i++) still.Pile(0, 0, 0, 0, 0.02, 0.08);
            Assert.That(still.At(0, 0).BermM, Is.EqualTo(0));
        }

        [Test]
        public void ALaterTrackCutsThroughAnEarlierPile()
        {
            var sf = Make();
            sf.Pile(-0.3, 0, 0.3, 0, 0.03, 0.2);
            sf.Press(0, -0.3, 0, 0.3, 0.012, 0.1);
            Near(sf.At(0, 0).HeightM, -0.1, 0.01, "crossing");
            Assert.That(sf.At(0.15, 0).BermM, Is.GreaterThan(0.15), "the pile stands either side of the cut");
            sf.Pile(-0.3, 0, 0.3, 0, 0.03, 0.06);
            Near(sf.At(0, 0).HeightM, -0.04, 0.012, "partly filled");
        }

        [Test]
        public void HeightsStayInRangeAndFarMarksLast()
        {
            var sf = Make();
            sf.Press(0, 0, 0, 0, 0.05, 5);
            Near(sf.At(0, 0).TrenchM, Snowfield.RangeM, 0.01, "deepest");
            for (var i = 0; i < 20; i++) sf.Pile(1, -0.1, 1, 0.1, 0.03, 0.2);
            Near(sf.At(1, 0).BermM, Snowfield.RangeM, 0.01, "highest");
            sf.Recenter(40, 40, true);
            sf.Press(40, 40, 40, 40.1, 0.02, 0.3);
            Near(sf.At(40, 40.05).TrenchM, 0.3, 0.01, "far mark");
            Near(sf.At(0, 0).TrenchM, Snowfield.RangeM, 0.01, "first mark");
            Assert.That(sf.TileCount, Is.GreaterThanOrEqualTo(3));
        }
    }
}
