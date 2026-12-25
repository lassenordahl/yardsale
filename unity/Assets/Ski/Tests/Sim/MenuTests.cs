using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Ski.Sim.Play;

namespace Ski.Tests.Sim
{
    /// <summary>The phone's shell, engine-free: its screens, its colours, its pictures and its map.</summary>
    public sealed class MenuTests
    {
        static string Ui => Path.Combine(Goldens.Root, "unity", "Assets", "Ski", "Game", "Resources", "UI");

        [Test]
        public void BackGoesWhereYouCameFromAndTheTitleStays()
        {
            var flow = new MenuFlow();
            Assert.IsFalse(flow.Open, "skiing");
            flow.Show(MenuScreen.Title);
            flow.Back();
            Assert.AreEqual(MenuScreen.Title, flow.Current, "nothing is behind the title");
            flow.Push(MenuScreen.Settings);
            flow.Push(MenuScreen.HowTo);
            flow.Push(MenuScreen.Settings);
            Assert.AreEqual(MenuScreen.HowTo, flow.Current, "a screen already open is not opened twice");
            flow.Back();
            flow.Back();
            Assert.AreEqual(MenuScreen.Title, flow.Current);
            flow.Close();
            Assert.IsFalse(flow.Open, "dropped in");
            flow.Show(MenuScreen.Pause);
            flow.Push(MenuScreen.Skis);
            flow.Back();
            Assert.AreEqual(MenuScreen.Pause, flow.Current);
            flow.Back();
            Assert.IsFalse(flow.Open, "back from pause is back to the snow");
            Assert.Throws<ArgumentException>(() => flow.Show(MenuScreen.HowTo));
        }

        [Test]
        public void EveryChangeIsToldOnce()
        {
            var flow = new MenuFlow();
            var told = new System.Collections.Generic.List<MenuScreen>();
            flow.Changed += told.Add;
            flow.Close();
            flow.Show(MenuScreen.Pause);
            flow.Push(MenuScreen.Skis);
            flow.Close();
            CollectionAssert.AreEqual(new[] { MenuScreen.Pause, MenuScreen.Skis, MenuScreen.None }, told);
        }

        [Test]
        public void EveryPaletteReads()
        {
            foreach (var p in MenuTheme.Palettes)
            {
                Assert.That(MenuTheme.Contrast(p.Ink, p.Paper), Is.GreaterThan(7), p.Name + ": text on a sheet");
                Assert.That(MenuTheme.Contrast(p.OnPlate, p.Plate), Is.GreaterThan(7), p.Name + ": a sign");
                Assert.That(MenuTheme.Contrast(p.OnPrimary, p.Primary), Is.GreaterThan(4.5), p.Name + ": the main button");
                Assert.That(MenuTheme.Contrast(p.Accent, p.Paper), Is.GreaterThan(4.5), p.Name + ": the accent");
                Assert.That(MenuTheme.Contrast(p.LogoInk, p.SkyTop), Is.GreaterThan(4), p.Name + ": the logo on its sky");
                Assert.That(MenuTheme.Contrast(p.LogoInk, p.LogoArt), Is.GreaterThan(3.5), p.Name + ": the tagline on its ribbon");
            }
        }

        [Test]
        public void EveryTopicReadsSolidAndWhileRiding()
        {
            foreach (var p in MenuTheme.Palettes)
            {
                foreach (Topic topic in System.Enum.GetValues(typeof(Topic)))
                {
                    var sheet = MenuTheme.Over(MenuTheme.Color(p, topic), .10, p.Paper);
                    Assert.That(MenuTheme.Contrast(MenuTheme.On(p, topic), MenuTheme.Color(p, topic)), Is.GreaterThan(4.5), $"{p.Name}: {topic}");
                    Assert.That(MenuTheme.Contrast(p.Ink, sheet), Is.GreaterThan(7), $"{p.Name}: a sheet of {topic}");
                    // The worst there is behind a sheet while riding: the night.
                    Assert.That(MenuTheme.Contrast(p.Ink, MenuTheme.Over(sheet, MenuTheme.RidingSheet, 0x101828)), Is.GreaterThan(7), $"{p.Name}: a sheet of {topic} at night");
                }
                // A see-through sign's words carry their own edge, so that is what they are read against.
                Assert.That(MenuTheme.Contrast(p.OnPlate, p.Ink), Is.GreaterThan(7), p.Name + ": words on a see-through sign");
            }
            Assert.AreEqual(System.Enum.GetValues(typeof(Topic)).Length, System.Enum.GetValues(typeof(Topic)).Cast<Topic>().Select(t => MenuTheme.Color(MenuTheme.Palettes[0], t)).Distinct().Count(), "two topics share a colour");
        }

        [Test]
        public void ASignpostIsColouredByWhatItPointsAt()
        {
            Assert.AreEqual((Topic.Danger, Topic.Park, Topic.Race, Topic.Snow, Topic.Trails, Topic.Ride),
                (MenuTheme.Of("Cliff drop"), MenuTheme.Of("Kicker"), MenuTheme.Of("Giant slalom"), MenuTheme.Of("Powder field"), MenuTheme.Of("Groomed run"), MenuTheme.Of("")));
        }

        [Test]
        public void EverythingThatHasAnIconHasItsPicture()
        {
            var places = new[] { "Moguls", "Terrain park", "Catwalk", "Cliff drop", "Powder field", "Ice chute", "Giant slalom", "Slalom", "Frozen lake", "Kicker", "Groomed run", "Knoll", "Drop", "Rollers", "Pillows", "Superpipe", "" };
            var names = places.Select(MenuTheme.Icon).Concat(ShellText.PhoneMoves.Select(m => m.icon)).Concat(new[] { "beacon", "skis", "return", "pause", "trails", "settings", "crash", "clock" });
            foreach (var name in names) Assert.That(Path.Combine(Ui, "Icons", name + ".png"), Does.Exist);
        }

        [Test]
        public void EveryChoiceHasItsPictures()
        {
            foreach (var kind in new[] { "ink", "art" }) Assert.That(Path.Combine(Ui, "Logos", $"summit-{kind}.png"), Does.Exist);
            foreach (var view in new[] { "title", "map" })
                for (var i = 0; i < MenuTheme.Palettes.Length; i++) Assert.That(Path.Combine(Ui, "Map", $"{view}-{i}.jpg"), Does.Exist);
        }

        [Test]
        public void AStyleFromAnotherVersionIsPutRight()
        {
            Assert.AreEqual((0, 0, 2), (MenuTheme.Clamp(99), MenuTheme.Clamp(-1), MenuTheme.Clamp(2)));
        }

        [Test]
        public void EverySkiSaysWhatItIsFor()
        {
            foreach (var id in Ski.Sim.Ride.Skis.Ids) Assert.IsNotEmpty(ShellText.SkiFor(id), id);
        }

        [Test]
        public void TheMapsPinsStandApartAndOnTheMap()
        {
            var pins = (System.Collections.Generic.Dictionary<string, object>)Ski.Sim.Json.Parse(File.ReadAllText(Path.Combine(Ui, "Map", "pins.json")));
            foreach (var drop in new SkiSession(RangeWorld.Ground(true)).Views) Assert.That(pins.Keys, Does.Contain(drop.name), "a drop the map does not show");
            var x = pins.Values.Select(p => Ski.Sim.Json.Num(((System.Collections.Generic.List<object>)p)[0]) * 362).ToArray();
            var y = pins.Values.Select(p => Ski.Sim.Json.Num(((System.Collections.Generic.List<object>)p)[1]) * 784).ToArray();
            TrailMap.Spread(x, y, 34, 24, 149, 338, 417);
            for (var i = 0; i < x.Length; i++)
            {
                Assert.That(x[i], Is.InRange(24, 338));
                Assert.That(y[i], Is.InRange(149, 417));
                for (var j = i + 1; j < x.Length; j++)
                    Assert.That(Math.Sqrt((x[i] - x[j]) * (x[i] - x[j]) + (y[i] - y[j]) * (y[i] - y[j])), Is.GreaterThan(28), "two pins under one finger");
            }
        }
    }
}
