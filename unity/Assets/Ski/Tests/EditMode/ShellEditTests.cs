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
            Assert.NotNull(Resources.Load<StyleSheet>("UI/Yardsale"));
        }

        [Test]
        public void EverySignStylePrints()
        {
            var paint = new Paintwork(0);
            var button = new VisualElement();
            var word = new Label("DROP IN");
            var map = new VisualElement();
            paint.Button(button);
            paint.Head(word);
            paint.Ink(word, p => p.OnPrimary);
            paint.Map(map, "title");
            paint.Logo();
            for (var i = 0; i < Ski.Sim.Play.MenuTheme.Palettes.Length; i++)
            {
                paint.Set(i);
                var p = Ski.Sim.Play.MenuTheme.Palettes[i];
                Assert.AreEqual((Color)Paintwork.Rgb(p.Primary, (float)Ski.Sim.Play.MenuTheme.ButtonOpacity), button.style.backgroundColor.value, p.Name);
                Assert.NotNull(map.style.backgroundImage.value.texture, p.Name + ": its map");
                Assert.NotNull(word.style.unityFontDefinition.value.fontAsset, p.Name + ": its face");
            }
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
