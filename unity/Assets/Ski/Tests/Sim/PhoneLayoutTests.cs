using System;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>The phone layout's camera, scale and budgets, engine-free.</summary>
    public sealed class PhoneLayoutTests
    {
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

            var cam = new ChaseCam(new CameraSettings { Lens = CameraSettings.BaselineLens, High = 0, Distance = 5.5 });
            cam.Update(new V3(3, 1, 4), 16, 16 / 9.0);
            Assert.AreEqual(32, cam.Fov, 1e-12);
            Assert.AreEqual(0, cam.PitchDown, 1e-12, "the desktop's camera unchanged");
            var wide = cam.StreamRadius;
            cam.Update(new V3(3, 1, 4), 16, aspect);
            Assert.AreEqual(fov, cam.Fov, 1e-12);
            // The skier is drawn a third of the way from the centre to the top.
            Assert.AreEqual(Portrait.MaxLift, Math.Tan(cam.PitchDown) / Math.Tan(fov * Math.PI / 360), 1e-9);
            // Upright, the slope seen ahead and behind stays within the tiles streamed (the baseline's rule on a narrow screen).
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
            Assert.AreEqual(460, HudScale.Dpi(460, 1320, 2868), "a 6.9-inch iPhone that says so");
            Assert.That(HudScale.Dpi(326, 1320, 2868), Is.InRange(450, 465), "a newer iPhone the engine does not know says 326: no iPhone is 9.7 inches");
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
