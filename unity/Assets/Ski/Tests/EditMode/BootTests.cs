using NUnit.Framework;
using Ski.Game;

namespace Ski.Tests
{
    public class BootTests
    {
        [Test]
        public void TheEmptyShotIsRegistered() => Assert.That(ShotCapture.Shots.ContainsKey("empty"));
    }
}
