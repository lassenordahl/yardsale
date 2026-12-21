using NUnit.Framework;
using Ski.Sim;

namespace Ski.Tests.Sim
{
    public sealed class JsMathTests
    {
        // Number(x.toFixed(d)) as node prints it: the exact binary value decides, halves go away from zero.
        [TestCase(1.005, 2, 1.0)]
        [TestCase(2.5, 0, 3.0)]
        [TestCase(1.45, 1, 1.4)]
        [TestCase(-2.5, 0, -3.0)]
        [TestCase(0.125, 2, 0.13)]
        [TestCase(123.456, 1, 123.5)]
        [TestCase(1e-7, 3, 0.0)]
        [TestCase(8.345, 2, 8.35)]
        public void ToFixedRoundsAsJsDoes(double x, int digits, double want) => Assert.AreEqual(want, JsMath.ToFixed(x, digits));

        [Test]
        public void NumbersPrintAsJsPrintsThem()
        {
            Assert.AreEqual("360", JsMath.NumberToString(360));
            Assert.AreEqual("0.97", JsMath.NumberToString(0.97));
            Assert.AreEqual("0", JsMath.NumberToString(-0.0));
        }
    }
}
