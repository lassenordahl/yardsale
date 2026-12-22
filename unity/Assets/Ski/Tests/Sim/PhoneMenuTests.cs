using System;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>The phone's menu, engine-free: where it sits on real upright iPhone screens and what fingers on it mean;
    /// the chase camera on a tall screen.</summary>
    public sealed class PhoneMenuTests
    {
        /// <summary>Upright iPhones: pixels, density, and the safe area's insets (left, top, right, bottom) in pixels.</summary>
        static readonly (string name, int w, int h, double dpi, double l, double t, double r, double b)[] Phones =
        {
            ("iPhone 15 Pro", 1179, 2556, 460, 0, 177, 0, 102),
            ("iPhone 15 Pro Max", 1290, 2796, 460, 0, 177, 0, 102),
            ("iPhone 13 mini", 1080, 2340, 476, 0, 150, 0, 102),
            ("iPhone 11", 828, 1792, 326, 0, 96, 0, 68),
            ("iPhone SE", 750, 1334, 326, 0, 40, 0, 0),
        };

        const int Views = 13; // the seed-178 mountain: nine presets, Slalom, Park, Pond, Pipe

        static PhoneMenu Laid(int phone = 0, int views = Views)
        {
            var p = Phones[phone];
            var m = new PhoneMenu();
            m.Layout(p.w, p.h, p.l, p.t, p.r, p.b, HudScale.PixelsPerMm(p.dpi), views, Skis.All.Length);
            return m;
        }

        static (double x, double y) Centre(MenuRect r) => (r.X + r.W / 2, r.Y + r.H / 2);

        static void Tap(PhoneMenu m, MenuRect r)
        {
            var (x, y) = Centre(r);
            Assert.IsTrue(m.Begin(x, y), "the menu takes the finger");
        }

        [Test]
        public void EverythingIsInsideTheSafeAreaApartAndBigEnoughForAFinger()
        {
            for (var i = 0; i < Phones.Length; i++)
            {
                var p = Phones[i];
                var m = Laid(i);
                var mm = HudScale.PixelsPerMm(p.dpi);
                var items = new System.Collections.Generic.List<(string what, MenuRect r)>
                {
                    ("icon", m.Icon), ("retry", m.Retry), ("lift", m.Lift), ("settings", m.Settings),
                };
                for (var v = 0; v < m.ViewCount; v++) items.Add(("view " + v, m.ViewRects[v]));
                for (var s = 0; s < m.SkiCount; s++) items.Add(("ski " + s, m.SkiRects[s]));
                Assert.AreEqual(Views, m.ViewCount, p.name);
                Assert.AreEqual(Skis.All.Length, m.SkiCount, p.name + ": every ski is listed");
                foreach (var (what, a) in items)
                {
                    var name = $"{p.name}: {what}";
                    Assert.That(a.X, Is.GreaterThanOrEqualTo(p.l), name + " left of the safe area");
                    Assert.That(a.Right, Is.LessThanOrEqualTo(p.w - p.r), name + " right of the safe area");
                    Assert.That(a.Y, Is.GreaterThanOrEqualTo(p.t), name + " above the safe area (under the Dynamic Island)");
                    Assert.That(a.Bottom, Is.LessThanOrEqualTo(p.h - p.b), name + " below the safe area");
                    // 44 pt is Apple's smallest target, about 7 mm.
                    Assert.That(Math.Min(a.W, a.H) / mm, Is.GreaterThanOrEqualTo(PhoneMenu.MinRowMm - 1e-9), name + " smaller than a fingertip");
                    if (what != "icon") Assert.IsTrue(m.Panel.Contains(Centre(a).x, Centre(a).y), name + " on the panel");
                }
                for (var a = 0; a < items.Count; a++)
                for (var b = a + 1; b < items.Count; b++)
                    Assert.IsFalse(items[a].r.Overlaps(items[b].r), $"{p.name}: {items[a].what} overlaps {items[b].what}");
                Assert.That(m.Icon.Right, Is.LessThan(p.w * .2), p.name + ": the icon is a corner, not a bar");
                Assert.That(m.Panel.Bottom, Is.LessThanOrEqualTo(p.h - p.b), p.name + ": the panel fits");
            }
        }

        [Test]
        public void TheIconOpensAndClosesTheMenuAndClosedItTakesNoOtherFinger()
        {
            var m = Laid();
            Assert.IsFalse(m.Open);
            Assert.IsFalse(m.Begin(m.Width * .2, m.Height * .6), "a thumb on the picture: the picture's");
            Assert.IsFalse(m.Begin(m.Width * .8, m.Height * .3));
            var (rx, ry) = Centre(m.Retry);
            Assert.IsFalse(m.Captures(rx, ry), "closed: the panel's items are not there");
            Assert.IsFalse(m.Begin(rx, ry));
            Assert.IsFalse(m.Take(MenuItem.Retry));
            Tap(m, m.Icon);
            Assert.IsTrue(m.Open);
            Tap(m, m.Icon);
            Assert.IsFalse(m.Open, "the icon again closes it");
            // The icon takes a finger a little outside its box.
            Assert.IsTrue(m.Begin(m.Icon.Right + 2 * m.PixelsPerMm, m.Icon.Bottom + 2 * m.PixelsPerMm));
            Assert.IsTrue(m.Open);
        }

        [Test]
        public void OpenEveryFingerIsTheMenusAndAPickIsTakenOnceAndClosesIt()
        {
            var m = Laid();
            Tap(m, m.Icon);
            Tap(m, m.SkiRects[2]);
            Assert.IsFalse(m.Open, "a pick closes the menu");
            Assert.AreEqual(2, m.TakeSki());
            Assert.AreEqual(-1, m.TakeSki(), "once");

            Tap(m, m.Icon);
            Tap(m, m.ViewRects[Views - 1]);
            Assert.AreEqual(Views - 1, m.TakeView(), "the last view (Pipe on seed 178)");
            Assert.AreEqual(-1, m.TakeView());

            foreach (var (item, r) in new[] { (MenuItem.Retry, m.Retry), (MenuItem.Lift, m.Lift), (MenuItem.Settings, m.Settings) })
            {
                Tap(m, m.Icon);
                Tap(m, r);
                Assert.IsTrue(m.Take(item), item.ToString());
                Assert.IsFalse(m.Take(item), item + " once");
            }

            // Open, a finger on the panel's own ground does nothing; one outside closes the menu. Both are the menu's.
            Tap(m, m.Icon);
            Assert.IsTrue(m.Begin(m.ViewsHead.X + 1, m.ViewsHead.Y + 1));
            Assert.IsTrue(m.Open);
            Assert.IsTrue(m.Captures(m.Width * .5, m.Height - 2), "open: the whole screen is the menu's");
            Assert.IsTrue(m.Begin(m.Width * .5, m.Height - 2), "a tap outside is taken, never a turn");
            Assert.IsFalse(m.Open, "and closes the menu");
            Assert.AreEqual(-1, m.TakeView());
            Assert.AreEqual(-1, m.TakeSki());

            Tap(m, m.Icon);
            Tap(m, m.Lift);
            m.ForgetPicks();
            Assert.IsFalse(m.Take(MenuItem.Lift), "an unread pick is forgotten at the next frame");
        }

        [Test]
        public void AHiddenMenuTakesNoFingers()
        {
            var m = Laid();
            Tap(m, m.Icon);
            m.Shown = false; // the settings or the feel panel came up
            Assert.IsFalse(m.Open, "hiding closes it");
            var (ix, iy) = Centre(m.Icon);
            Assert.IsFalse(m.Captures(ix, iy));
            Assert.IsFalse(m.Begin(ix, iy));
            m.Shown = true;
            Assert.IsTrue(m.Begin(ix, iy));
        }

        [Test]
        public void TheMenuAllocatesNothingOnceLaidOut()
        {
            var m = Laid();
            var least = long.MaxValue;
            for (var round = 0; round < 400 && least > 0; round++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                Fingers(m);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.AreEqual(0L, least, "bytes in the cleanest round of 200 frames");
        }

        static void Fingers(PhoneMenu m)
        {
            for (var i = 0; i < 200; i++)
            {
                m.ForgetPicks();
                m.Begin(m.Icon.X + 1, m.Icon.Y + 1);
                m.Begin(m.SkiRects[i % 3].X + 1, m.SkiRects[i % 3].Y + 1);
                m.TakeSki();
                m.TakeView();
                m.Take(MenuItem.Retry);
                m.Captures(i, i);
                m.Hit(i, i, out _);
            }
        }

        [Test]
        public void UprightTheLensSpansTheWidthAndTheSkierSitsHigher()
        {
            Assert.AreEqual(32, Portrait.Fov(32, 16 / 9.0), 1e-12, "wide: the lens");
            Assert.AreEqual(32, Portrait.Fov(32, 1), 1e-12);
            var aspect = 1179 / 2556.0;
            var fov = Portrait.Fov(32, aspect);
            // The horizontal angle is the lens, so the skier is as wide on the phone upright as on its side.
            var across = 2 * Math.Atan(Math.Tan(fov * Math.PI / 360) * aspect) * 180 / Math.PI;
            Assert.AreEqual(32, across, 1e-9);
            Assert.That(fov, Is.InRange(60, 66), "and the extra height is slope");
            Assert.AreEqual(0, Portrait.Lift(1.5));
            Assert.AreEqual(Portrait.MaxLift, Portrait.Lift(aspect), 1e-12);
            Assert.That(Portrait.Lift(750 / 1334.0), Is.InRange(.2, Portrait.MaxLift), "an SE, less tall");

            var cam = new ChaseCam(new CameraSettings { Lens = CameraSettings.WebLens, High = 0, Distance = 5.5 });
            cam.Update(new V3(3, 1, 4), 16, 16 / 9.0);
            Assert.AreEqual(32, cam.Fov, 1e-12);
            Assert.AreEqual(0, cam.PitchDown, 1e-12, "the desktop's camera unchanged");
            var wide = cam.StreamRadius;
            cam.Update(new V3(3, 1, 4), 16, aspect);
            Assert.AreEqual(fov, cam.Fov, 1e-12);
            // The skier is drawn a third of the way from the centre to the top.
            Assert.AreEqual(Portrait.MaxLift, Math.Tan(cam.PitchDown) / Math.Tan(fov * Math.PI / 360), 1e-9);
            // Upright, the slope seen ahead and behind stays within the tiles streamed (the web's rule on a narrow screen).
            Assert.That(cam.StreamRadius, Is.GreaterThanOrEqualTo(.87 * cam.Distance));
            Assert.That(cam.StreamRadius, Is.LessThanOrEqualTo(wide));
        }

        [Test]
        public void ThePhoneScaleReadsAtArmsLengthAndTheBudgetsFollowTheCores()
        {
            // 11 units of type on an iPhone 15 Pro: about 2 mm, about 36 pixels.
            var unit = HudScale.PhonePixelsPerUnit(460);
            Assert.That(11 * unit / HudScale.PixelsPerMm(460), Is.InRange(1.8, 2.2));
            Assert.That(HudScale.Dpi(0, 1179, 2556), Is.InRange(440, 480), "a 6.1-inch screen when none is said");
            Assert.AreEqual(326, HudScale.Dpi(326, 750, 1334));
            // Tiles in flight: 2–4 on a desktop, 1–3 on a phone (an iPhone has 6 cores, 2 fast).
            Assert.AreEqual(4, MobileBudget.TileWorkers(16, false));
            Assert.AreEqual(2, MobileBudget.TileWorkers(2, false));
            Assert.AreEqual(3, MobileBudget.TileWorkers(6, true));
            Assert.AreEqual(2, MobileBudget.TileWorkers(4, true));
            Assert.AreEqual(1, MobileBudget.TileWorkers(1, true));
            Assert.AreEqual(2048, MobileBudget.ShadeBakeSize(true));
            Assert.AreEqual(4096, MobileBudget.ShadeBakeSize(false));
        }
    }
}
