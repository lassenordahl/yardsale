using System;
using NUnit.Framework;
using Ski.Sim.Play;

namespace Ski.Tests.Sim
{
    /// <summary>The phone's on-screen controls, engine-free: where they sit on real iPhone screens and what fingers on them mean.</summary>
    public sealed class TouchPadTests
    {
        /// <summary>Landscape iPhones: pixels, density, and the safe area's insets (left, top, right, bottom) in pixels.</summary>
        static readonly (string name, int w, int h, double dpi, double l, double t, double r, double b)[] Phones =
        {
            ("iPhone 15 Pro", 2556, 1179, 460, 177, 0, 177, 63),
            ("iPhone 15 Pro Max", 2796, 1290, 460, 177, 0, 177, 63),
            ("iPhone 13 mini", 2340, 1080, 476, 150, 0, 150, 63),
            ("iPhone 11", 1792, 828, 326, 96, 0, 96, 42),
            ("iPhone SE", 1334, 750, 326, 0, 0, 0, 0),
        };

        static TouchPad Laid(int phone = 0, int views = 12)
        {
            var p = Phones[phone];
            var pad = new TouchPad();
            pad.Layout(p.w, p.h, p.l, p.t, p.r, p.b, HudScale.PixelsPerMm(p.dpi), views);
            return pad;
        }

        static PadRect R(TouchPad pad, PadKey k) => pad.Rects[(int)k];
        static (double x, double y) Centre(PadRect r) => (r.X + r.W / 2, r.Y + r.H / 2);

        [Test]
        public void EveryControlIsInsideTheSafeAreaApartAndBigEnoughForAThumb()
        {
            for (var i = 0; i < Phones.Length; i++)
            {
                var p = Phones[i];
                var pad = Laid(i);
                var mm = HudScale.PixelsPerMm(p.dpi);
                for (var k = 0; k < TouchPad.Keys + pad.ViewCount; k++)
                {
                    // The view chips show only with the menu open, and then the thumb controls are put away.
                    var open = k >= TouchPad.Keys;
                    var a = k < TouchPad.Keys ? pad.Rects[k] : pad.ViewRects[k - TouchPad.Keys];
                    var what = $"{p.name}: {(k < TouchPad.Keys ? ((PadKey)k).ToString() : "view " + (k - TouchPad.Keys))}";
                    Assert.That(a.X, Is.GreaterThanOrEqualTo(p.l), what + " left of the safe area");
                    Assert.That(a.Right, Is.LessThanOrEqualTo(p.w - p.r), what + " right of the safe area");
                    Assert.That(a.Y, Is.GreaterThanOrEqualTo(p.t), what + " above the safe area");
                    Assert.That(a.Bottom, Is.LessThanOrEqualTo(p.h - p.b), what + " below the safe area");
                    // 44 pt is Apple's smallest target, about 7 mm; the held thumb controls are bigger still.
                    Assert.That(Math.Min(a.W, a.H) / mm, Is.GreaterThanOrEqualTo(7.5), what + " smaller than a fingertip");
                    if (k <= (int)PadKey.Jump && i < Phones.Length - 1)
                        Assert.That(Math.Min(a.W, a.H) / mm, Is.GreaterThanOrEqualTo(13.9), what + " smaller than a thumb");
                    for (var o = k + 1; o < TouchPad.Keys + pad.ViewCount; o++)
                    {
                        if (open != o >= TouchPad.Keys && (k <= (int)PadKey.Jump || o <= (int)PadKey.Jump)) continue;
                        var b = o < TouchPad.Keys ? pad.Rects[o] : pad.ViewRects[o - TouchPad.Keys];
                        Assert.IsFalse(a.Overlaps(b), $"{what} overlaps control {o}");
                    }
                }
                // The thumbs' clusters: steering at the left, jumping at the right, the top row above them both.
                Assert.That(R(pad, PadKey.Right).Right, Is.LessThan(p.w * .4), p.name);
                Assert.That(R(pad, PadKey.Slide).X, Is.GreaterThan(p.w * .6), p.name);
                Assert.That(R(pad, PadKey.Views).Bottom, Is.LessThan(R(pad, PadKey.Tuck).Y), p.name);
            }
        }

        [Test]
        public void HeldControlsAreTheKeysAndSeveralThumbsAtOnceAddUp()
        {
            var pad = Laid();
            var (lx, ly) = Centre(R(pad, PadKey.Left));
            var (jx, jy) = Centre(R(pad, PadKey.Jump));
            Assert.IsTrue(pad.Begin(1, lx, ly));
            var held = pad.Held();
            Assert.IsTrue(held.Left && !held.Right && !held.Space, "◀ alone");
            Assert.IsTrue(pad.Begin(2, jx, jy));
            held = pad.Held();
            Assert.IsTrue(held.Left && held.Space, "◀ and JUMP together");
            pad.End(2); // let go of JUMP: the pop
            held = pad.Held();
            Assert.IsTrue(held.Left && !held.Space, "after the pop");
            var (tx, ty) = Centre(R(pad, PadKey.Tuck));
            var (sx, sy) = Centre(R(pad, PadKey.Slide));
            pad.Begin(3, tx, ty);
            pad.Begin(4, sx, sy);
            held = pad.Held();
            Assert.IsTrue(held.Up && held.Down && held.Left, "tuck and slide with a side (in the air: flips while spinning)");
            pad.End(1); pad.End(3); pad.End(4);
            held = pad.Held();
            Assert.IsFalse(held.Left || held.Right || held.Up || held.Down || held.Space, "all up");
        }

        [Test]
        public void AThumbSlidesFromOneSideToTheOtherAndKeepsHoldingWhenItWanders()
        {
            var pad = Laid();
            var (lx, ly) = Centre(R(pad, PadKey.Left));
            var (rx, ry) = Centre(R(pad, PadKey.Right));
            pad.Begin(7, lx, ly);
            pad.Move(7, rx, ry);
            Assert.IsTrue(pad.Held().Right && !pad.Held().Left, "slid onto ▶");
            pad.Move(7, rx, ry - 40 * pad.PixelsPerMm);
            Assert.IsTrue(pad.Held().Right, "wandered off upward: still ▶");
            // A steering thumb never becomes a jump, however far it goes.
            var (jx, jy) = Centre(R(pad, PadKey.Jump));
            pad.Move(7, jx, jy);
            Assert.IsTrue(pad.Held().Right && !pad.Held().Space, "steering stays steering");
        }

        [Test]
        public void TapsFireOnceWhenTheFingerComesDownAndFingersOffTheControlsAreLeftToThePicture()
        {
            var pad = Laid();
            foreach (var key in new[] { PadKey.Race, PadKey.Summit, PadKey.Ski, PadKey.Menu })
            {
                var (x, y) = Centre(R(pad, key));
                Assert.IsTrue(pad.Captures(x, y), key.ToString());
                Assert.IsTrue(pad.Begin(10, x, y), key.ToString());
                Assert.IsTrue(pad.Take(key), key + " once");
                Assert.IsFalse(pad.Take(key), key + " not twice");
                Assert.IsFalse(pad.Held().Left || pad.Held().Space, key + " holds nothing");
                pad.End(10);
            }
            var (jx, jy) = Centre(R(pad, PadKey.Jump));
            pad.Begin(11, jx, jy);
            Assert.IsTrue(pad.Take(PadKey.Jump), "JUMP's press is a tap too (stand up after a wipeout)");
            pad.End(11);
            Assert.IsFalse(pad.Captures(pad.Width / 2, pad.Height / 2), "the middle of the picture");
            Assert.IsFalse(pad.Begin(12, pad.Width / 2, pad.Height / 2));
            pad.Begin(13, Centre(R(pad, PadKey.Race)).x, Centre(R(pad, PadKey.Race)).y);
            pad.ForgetTaps();
            Assert.IsFalse(pad.Take(PadKey.Race), "an unread tap is forgotten at the next frame");
        }

        [Test]
        public void TheViewsOpenAsChipsAndAPickedOneIsTakenOnce()
        {
            var pad = Laid(views: 12);
            var (vx, vy) = Centre(R(pad, PadKey.Views));
            var chip = Centre(pad.ViewRects[11]);
            Assert.IsFalse(pad.Captures(chip.x, chip.y), "closed: the chips are not there");
            pad.Begin(1, vx, vy);
            pad.End(1);
            Assert.IsTrue(pad.ViewsOpen);
            Assert.IsTrue(pad.Begin(2, chip.x, chip.y));
            pad.End(2);
            Assert.IsFalse(pad.ViewsOpen, "a pick closes them");
            Assert.AreEqual(11, pad.TakeView());
            Assert.AreEqual(-1, pad.TakeView());
            pad.Begin(3, vx, vy); pad.End(3);
            pad.Begin(4, pad.Width / 2, pad.Height * .8); // a tap on the picture closes them
            Assert.IsFalse(pad.ViewsOpen);
            pad.Begin(5, vx, vy); pad.End(5);
            pad.Begin(6, vx, vy); pad.End(6);
            Assert.IsFalse(pad.ViewsOpen, "VIEWS again closes them");
        }

        [Test]
        public void AHiddenPadTakesNoFingersAndLetsGoOfThoseItHad()
        {
            var pad = Laid();
            var (lx, ly) = Centre(R(pad, PadKey.Left));
            pad.Begin(1, lx, ly);
            pad.Shown = false; // the menu or the feel panel came up
            Assert.IsFalse(pad.Held().Left);
            Assert.IsFalse(pad.Captures(lx, ly));
            Assert.IsFalse(pad.Begin(2, lx, ly));
            pad.Shown = true;
            Assert.IsTrue(pad.Begin(3, lx, ly));
        }

        [Test]
        public void ThePadAllocatesNothingOnceLaidOut()
        {
            var pad = Laid();
            var (lx, ly) = Centre(R(pad, PadKey.Left));
            var (jx, jy) = Centre(R(pad, PadKey.Jump));
            // The runtime's tiered compiler starts counting calls only after a quiet spell and allocates a little when it
            // does, so a round that allocates now and then is the runtime; garbage of the pad's own shows in every round.
            var least = long.MaxValue;
            for (var round = 0; round < 400 && least > 0; round++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                Fingers(pad, lx, ly, jx, jy);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.AreEqual(0L, least, "bytes in the cleanest round of 200 frames");
        }

        /// <summary>Two hundred frames of two thumbs (a call of its own, so the runtime's loop patching stays out of the count).</summary>
        static void Fingers(TouchPad pad, double lx, double ly, double jx, double jy)
        {
            for (var i = 0; i < 200; i++)
            {
                pad.ForgetTaps();
                pad.Begin(1, lx, ly);
                pad.Begin(2, jx, jy);
                pad.Move(1, lx + i % 30, ly);
                pad.Held();
                pad.Take(PadKey.Jump);
                pad.TakeView();
                pad.Captures(i, i);
                pad.End(1);
                pad.End(2);
            }
        }

        [Test]
        public void ThePhoneScaleReadsAtArmsLengthAndTheBudgetsFollowTheCores()
        {
            // 11 units of type on an iPhone 15 Pro: about 2 mm, about 36 pixels.
            var unit = HudScale.PhonePixelsPerUnit(460);
            Assert.That(11 * unit / HudScale.PixelsPerMm(460), Is.InRange(1.8, 2.2));
            Assert.That(HudScale.Dpi(0, 2556, 1179), Is.InRange(440, 480), "a 6.1-inch screen when none is said");
            Assert.AreEqual(326, HudScale.Dpi(326, 1334, 750));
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
