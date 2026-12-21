using NUnit.Framework;
using Ski.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Tests
{
    /// <summary>The shell's engine side: its shots, its style sheet and its touch adapter where there is no touch screen.</summary>
    public class ShellEditTests
    {
        [Test]
        public void TheShellShotsAreRegistered()
        {
            HudShots.Register(); // the player does this before the scene loads
            foreach (var shot in new[] { "hud", "feel", "finish", "wipeout" })
                Assert.That(ShotCapture.Shots.ContainsKey(shot), shot);
        }

        [Test]
        public void TheStyleSheetsLoad()
        {
            Assert.NotNull(Resources.Load<StyleSheet>("UI/SkiHud"));
            Assert.NotNull(Resources.Load<ThemeStyleSheet>("UI/SkiTheme"));
        }

        [Test]
        public void TouchReadsNothingWithoutAScreen()
        {
            var input = new DeviceSkiInput();
            var held = input.Held();
            Assert.IsFalse(held.Left || held.Right || held.Up || held.Down || held.Space);
            Assert.IsFalse(input.Touch.Pressed(SkiCommand.StandUp));
        }
    }
}
