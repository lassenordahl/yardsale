using NUnit.Framework;
using Ski.Sim;

namespace Ski.Tests.Sim
{
    public class UnitsTests
    {
        [Test]
        public void AMetreIsPointZeroSevenFiveUnits()
        {
            Assert.AreEqual(0.075, Units.ToUnits(1), 1e-15);
            Assert.AreEqual(1.0, Units.ToMetres(0.075), 1e-15);
        }
    }
}
