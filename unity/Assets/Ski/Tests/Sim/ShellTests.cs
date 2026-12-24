using System;
using System.Collections.Generic;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>The game's shell, engine-free: the HUD's words, the feel panel's store, the picture pacing, touch and the
    /// signposts, held to view.js and feel-panel.js.</summary>
    public sealed class ShellTests
    {
        static SkierGround ground;
        static SkierGround Ground => ground ??= new SkierGround(CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))));

        // --- words ---

        [Test]
        public void FeelNamesAndNumbersReadAsThePanelShowsThem()
        {
            Assert.AreEqual("gravity", ShellText.Words("gravity"));
            Assert.AreEqual("glide mu", ShellText.Words("glideMu"));
            Assert.AreEqual("edge max °", ShellText.Words("edgeMaxDeg"));
            Assert.AreEqual("slide angle °", ShellText.Words("slideAngleDeg"));
            Assert.AreEqual("one leg pop", ShellText.Words("oneLegPop"));
            // toFixed(max(0, min(4, -floor(log10(step))))).
            Assert.AreEqual("13.0", ShellText.Fmt(13, .1));
            Assert.AreEqual("0.035", ShellText.Fmt(.035, .005));
            Assert.AreEqual("0.0128", ShellText.Fmt(.0128, .0005));
            Assert.AreEqual("50", ShellText.Fmt(50, 1));
            Assert.AreEqual("12.3", ShellText.Fmt(12.25, .25), "toFixed rounds a tie up");
            Assert.AreEqual("100% · 1.3 km", ShellText.Size(100, SkiSession.BaseRadiusFull));
            Assert.AreEqual("56°", ShellText.Camera("tilt", 55.7));
            Assert.AreEqual("-0.40", ShellText.Camera("high", -.4));
            foreach (var id in Skis.Ids) Assert.IsNotEmpty(ShellText.Blurb(id), id);
        }

        [Test]
        public void TheHudLineSaysWhatTheWebsDoes()
        {
            Assert.AreEqual("42 km/h · groomed · 310 m · ↓ 1240 m to the bottom", ShellHud.TopLine(42, "groomed", 0, 310, 1240));
            Assert.AreEqual("7 km/h · deep powder · tuck · air · back seat · 5 m", ShellHud.TopLine(7, "deep powder", 1 | 2 | 8 | 16, 5, ShellHud.NoLeft));
            Assert.AreEqual("0 km/h · ice · sketchy · 0 m · ↓ 0 m to the bottom", ShellHud.TopLine(0, "ice", 16 | 32, 0, 0));
            Assert.AreEqual("0 km/h · rock · chatter · 0 m", ShellHud.TopLine(0, "rock", 32, 0, ShellHud.NoLeft));
        }

        [Test]
        public void TheHudRebuildsTextOnlyWhenItChangesAndShowsTheCards()
        {
            var session = new SkiSession(Ground) { SizePct = 25 };
            session.Drop("Summit");
            var hud = new ShellHud();
            Assert.IsTrue(hud.Update(session, 0));
            StringAssert.IsMatch("^[0-9]+ km/h · ", hud.Top);
            StringAssert.Contains("m to the bottom", hud.Top);
            var version = hud.TopVersion;
            Assert.IsFalse(hud.Update(session, .05), "every 90 ms");
            Assert.IsTrue(hud.Update(session, .2));
            Assert.AreEqual(version, hud.TopVersion, "nothing moved, nothing rebuilt");
            Assert.AreEqual(ShellHud.CardKind.None, hud.Card);

            // Ride to the bottom: the finish card, then the lift back up.
            var t = .2;
            var sawFinish = false;
            for (var frame = 0; frame < 60 * 120 && !sawFinish; frame++)
            {
                var left = Math.Floor(frame / 90.0) % 2 == 0;
                var wp = session.WorldPosition();
                session.Frame(1 / 60.0, new HeldKeys { Left = left, Right = !left }, Math.Atan2(wp.X, wp.Z), 0);
                if (session.WipedOut)
                {
                    hud.Update(session, t += .1);
                    Assert.AreEqual(ShellHud.CardKind.Wipeout, hud.Card);
                    Assert.That(hud.CardTitle is "Wipeout" or "Yardsale");
                    Assert.AreEqual(SkiSession.Reason(session.Crash?.Reason), hud.CardText);
                    session.StandUp();
                }
                hud.Update(session, t += 1 / 60.0);
                sawFinish = hud.Card == ShellHud.CardKind.Finish;
            }
            Assert.IsTrue(sawFinish, "the finish card came up at the base ring");
            Assert.AreEqual("Bottom of the mountain", hud.CardTitle);
            StringAssert.EndsWith(" m", hud.CardText);
            StringAssert.Contains(":", hud.CardText);
            Assert.IsFalse(hud.Top.Contains("to the bottom"), "past the ring: no distance left");
            for (var i = 0; i < 60 * 6; i++) { session.Frame(1 / 60.0, default, 0, 0); hud.Update(session, t += 1 / 60.0); }
            Assert.AreEqual(ShellHud.CardKind.None, hud.Card, "the lift took the skier back to the summit");
        }

        [Test]
        public void StandingStillSaysHowToHike()
        {
            var session = new SkiSession(Ground);
            session.Drop("Summit");
            session.Spawn(0.3, 0.3, 0, 0);
            var hud = new ShellHud();
            var t = 0.0;
            for (var i = 0; i < 120; i++) { session.Frame(1 / 60.0, new HeldKeys { Down = true, Shift = true }, 0, 0); hud.Update(session, t += 1 / 60.0); }
            if (session.S.Speed < 1.6 && session.S.Grounded)
            {
                Assert.IsTrue(hud.HikeShown, $"stopped for {t:0.0} s at {session.S.Speed:0.00} m/s");
                Assert.AreEqual("Hold ↑ to hike uphill", hud.HikeText);
            }
            hud.Phone = true;
            hud.Update(session, t += 1);
            Assert.AreEqual(ShellText.Hike(false, true), hud.HikeText);
        }

        // --- feel ---

        [Test]
        public void TheFeelStoreKeepsOnlyWhatDiffersAndRestoresIt()
        {
            var feel = Feel.Defaults();
            var saved = ShellFeel.Save(feel, "allMountain", 1);
            Assert.AreEqual(0, ((Dictionary<string, object>)saved["feel"]).Count, "nothing changed, nothing kept");
            Assert.AreEqual(2.0, saved["v"]);

            var gravity = Feel.Find("gravity");
            var drag = Feel.Find("dragUpright");
            ShellFeel.Set(feel, gravity, ShellFeel.Snap(gravity, 9.04));
            ShellFeel.Set(feel, drag, ShellFeel.Snap(drag, .0145));
            Assert.AreEqual(9.0, feel.Gravity);
            Assert.AreEqual(.0145, feel.DragUpright, "snapped to the slider's step, as the number it parses as");
            Assert.AreEqual(2, ShellFeel.CountChanged(feel));

            var json = Json.Write(ShellFeel.Save(feel, "powder", 1234));
            var back = new Feel();
            var ski = ShellFeel.Load((Dictionary<string, object>)Json.Parse(json), back);
            Assert.AreEqual("powder", ski);
            foreach (var d in Feel.Table) Assert.AreEqual(d.Get(feel), d.Get(back), d.Key);

            // Unknown keys, non-numbers and other versions are passed over.
            var odd = (Dictionary<string, object>)Json.Parse("{\"v\":2,\"feel\":{\"gravity\":7,\"noSuch\":1,\"swing\":\"x\"},\"ski\":\"snowboard\"}");
            Assert.AreEqual(Skis.DefaultSki, ShellFeel.Load(odd, back));
            Assert.AreEqual(7, back.Gravity);
            Assert.AreEqual(Feel.Find("swing").V, back.Swing);
            var v1 = (Dictionary<string, object>)Json.Parse("{\"v\":1,\"feel\":{\"gravity\":7}}");
            ShellFeel.Load(v1, back);
            Assert.AreEqual(13, back.Gravity, "a v1 store meant other speeds: ignored");
            Assert.AreEqual(Skis.DefaultSki, ShellFeel.Load(null, back));

            ShellFeel.Reset(feel);
            Assert.AreEqual(0, ShellFeel.CountChanged(feel));
            StringAssert.Contains("\"ski\"", ShellFeel.Copy(feel, "race"));
        }

        [Test]
        public void EveryFeelNumberSnapsToItsOwnDefault()
        {
            foreach (var d in Feel.Table)
            {
                Assert.AreEqual(d.V, ShellFeel.Snap(d, d.V), d.Step / 2 + 1e-12, d.Key);
                var k = (ShellFeel.Snap(d, d.V) - d.Min) / d.Step;
                Assert.AreEqual(Math.Round(k), k, 1e-6, $"{d.Key} on the slider's grid");
                Assert.AreEqual(d.Min, ShellFeel.Snap(d, d.Min - 10), d.Key);
                Assert.That(ShellFeel.Snap(d, d.Max + 10) <= d.Max, d.Key);
            }
            CollectionAssert.AreEqual(Feel.Groups, ShellFeel.Groups(), "FEEL_GROUPS order");
        }

        // --- pacing ---

        [Test]
        public void LateFramesDrawFewerPixelsAndCalmOnesSharpenBack()
        {
            var pace = new ShellPace();
            double t = 0;
            void Frames(int n, double dt) { for (var i = 0; i < n; i++) pace.Frame(t += dt); }
            Frames(180, 16.7);
            Assert.AreEqual(1, pace.Scale, "on time: full scale");
            Frames(90, 33.4); // every frame late
            Assert.AreEqual(.85, pace.Scale, 1e-12);
            for (var k = 0; k < 10; k++) Frames(90, 33.4);
            Assert.AreEqual(.5, pace.Scale, 1e-12, "never below half");
            // Back on time: five calm windows, then a step up of 12%.
            Frames(90 * 4, 16.7);
            Assert.AreEqual(.5, pace.Scale, 1e-12);
            Frames(90, 16.7);
            Assert.AreEqual(.56, pace.Scale, 1e-12);
            // Sharpened and it did not hold: wait 40 windows.
            Frames(90, 33.4);
            var held = pace.Scale;
            Assert.Less(held, .56);
            Frames(90 * 30, 16.7);
            Assert.AreEqual(held, pace.Scale, 1e-12, "held off");
            Assert.AreEqual(1500 / 2560.0, ShellPace.PixelCap(2560, 1440), 1e-12);
            Assert.AreEqual(1, ShellPace.PixelCap(1280, 720));
            Assert.IsFalse(pace.Frame(t += 500), "back from a hidden window: not counted");
        }

        // --- touch ---

        [Test]
        public void TouchIsTheWebsGesturesSpokenAsKeys()
        {
            var touch = new ShellTouch(2); // 2 device pixels a CSS pixel
            Assert.IsFalse(touch.Held(0).Left);
            touch.Begin(1, 100, 800, 1000, 0);
            Assert.IsTrue(touch.TakeTap(), "a finger down stands a fallen skier up");
            Assert.IsFalse(touch.TakeTap());
            var k = touch.Held(0);
            Assert.IsTrue(k.Left && !k.Right && !k.Space && k.Slide == 0, "a held left side turns left");
            // Dragged down: the slide grows with the drag, (dy - 14) / 70 CSS px, full at 84.
            touch.Move(1, 800 + 2 * 49, .5);
            k = touch.Held(.5);
            Assert.AreEqual(.5, k.Slide, 1e-12, "half a slide at 49 CSS px");
            Assert.AreEqual(1, k.Flip, "past 34 px: in the air, a flip forward");
            Assert.IsFalse(k.Down, "a dragged thumb is not the ↓ key (no pole push from one thumb)");
            touch.Move(1, 800 + 2 * 120, .6);
            Assert.AreEqual(1, touch.Held(.6).Slide, 1e-12, "full");
            touch.Move(1, 800, .7);
            touch.Begin(2, 900, 800, 1000, .8);
            k = touch.Held(.8);
            Assert.IsFalse(k.Left || k.Right);
            Assert.IsTrue(k.Space, "both thumbs: the crouch");
            touch.Move(1, 800 + 2 * 40, 1.2);
            touch.Move(2, 800 + 2 * 40, 1.2);
            k = touch.Held(1.2);
            Assert.IsTrue(k.Sweep && !k.Space, "both swept down: the pole push, not the crouch");
            touch.End(1);
            touch.End(2);
            Assert.IsFalse(touch.Any);

            // A flick: 50 CSS px up in 60 ms. One thumb waits 70 ms for the other, then jumps off one leg.
            touch.Begin(3, 700, 800, 1000, 2);
            touch.Move(3, 800 - 2 * 25, 2.03);
            touch.Move(3, 800 - 2 * 50, 2.06);
            k = touch.Held(2.07);
            Assert.AreEqual(0, k.JumpPower, "waiting for the other thumb");
            Assert.IsFalse(k.Up, "the flick is spent: not a tuck");
            k = touch.Held(2.06 + ShellTouch.FlickWait + .01);
            Assert.AreEqual(Math.Min(1, .55 + 50 / 160.0), k.JumpPower, 1e-12, "harder flicks jump higher");
            Assert.AreEqual(1, k.JumpSide, "one thumb, on the right: a push off one leg");
            Assert.AreEqual(0, touch.Held(2.2).JumpPower, "once");
            touch.End(3);
            // Both thumbs flicked together: a two-legged pop straight up, at once.
            touch.Begin(4, 100, 800, 1000, 3);
            touch.Begin(5, 900, 800, 1000, 3);
            touch.Move(4, 800 - 2 * 60, 3.04);
            touch.Move(5, 800 - 2 * 100, 3.05);
            k = touch.Held(3.05);
            Assert.AreEqual(1, k.JumpPower, 1e-12, "the stronger flick");
            Assert.AreEqual(0, k.JumpSide, "both legs");
            touch.End(4);
            touch.End(5);
            // A slow push up is a tuck.
            touch.Begin(6, 700, 800, 1000, 4);
            for (var i = 1; i <= 10; i++) touch.Move(6, 800 - 2 * 4 * i, 4 + .1 * i);
            k = touch.Held(5);
            Assert.IsTrue(k.Up && k.Right && !k.Space && k.JumpPower == 0 && k.Flip == -1, "pushed up slowly: tuck");
        }

        [Test]
        public void TouchGoesThroughTheControlsAsTheWebReadsIt()
        {
            var c = new SkiControls();
            var st = new RiderState { Speed = 12 };
            // The analogue slide.
            var input = c.Read(new HeldKeys { Left = true, Slide = .4 }, st, false, 0, 0);
            Assert.AreEqual(.4, input.Slide, 1e-12);
            Assert.AreEqual(1, c.Read(new HeldKeys { Shift = true, Slide = .4 }, st, false, 0, 0).Slide, "the key is full");
            // A flick jumps from the snow, harder flicks higher, one thumb off one leg toward the skier's side.
            input = c.Read(new HeldKeys { JumpPower = .8, JumpSide = 1 }, st, false, 0, 0);
            Assert.IsTrue(input.Jump);
            Assert.AreEqual(.8, input.JumpPower, 1e-12);
            Assert.AreEqual(-1, input.JumpSide, "the screen's right is the skier's left coming toward the camera (steerFor)");
            Assert.IsTrue(input.Tuck, "tucked until it lands");
            st.Grounded = false;
            input = c.Read(new HeldKeys { JumpPower = .8 }, st, false, 0, 0);
            Assert.IsFalse(input.Jump, "no jump in the air");
            Assert.IsTrue(input.Tuck);
            st.Grounded = true;
            input = c.Read(default, st, false, 0, 0);
            Assert.IsFalse(input.Tuck, "landed: the tuck ends");
            // Both thumbs swept down when slow: one pole push per sweep, and no slide.
            st.Speed = 3;
            input = c.Read(new HeldKeys { Sweep = true, Slide = 1 }, st, false, 0, 0);
            Assert.IsTrue(input.Pole);
            Assert.AreEqual(0, input.Slide);
            Assert.IsFalse(c.Read(new HeldKeys { Sweep = true, Slide = 1 }, st, false, 0, 0).Pole, "held: once");
            c.Read(default, st, false, 0, 0);
            Assert.IsTrue(c.Read(new HeldKeys { Sweep = true }, st, false, 0, 0).Pole, "swept again: again");
            // A thumb past 34 px flips in the air.
            st.Grounded = false;
            Assert.AreEqual(1, c.Read(new HeldKeys { Flip = 1 }, st, false, 0, 0).Flip);
            Assert.AreEqual(-1, c.Read(new HeldKeys { Up = true, Flip = -1 }, st, false, 0, 0).Flip);
        }

        // --- signposts ---

        sealed class TopDown : IGuideView
        {
            // Looking straight down, north up the screen: x right, z up, 20 px a unit, the skier at the centre.
            public double Cx, Cz;
            public double Width => 1000;
            public double Height => 800;
            public void Project(double x, double y, double z, out double sx, out double sy)
            {
                sx = 500 + (x - Cx) * 20;
                sy = 400 - (z - Cz) * 20;
            }
        }

        [Test]
        public void SignpostsPointDownhillAtTheNearestOfEachKindEachSide()
        {
            var g = new ShellGuides();
            var wp = new V3(0, 10, 0);
            g.Add("Moguls", -5, 0, 8);         // left, reachable
            g.Add("Moguls", -8, 0, 6);         // left, further
            g.Add("Kicker", -3, 1, 9.7);       // left, too flat to reach (10 - 9.7 < .13 × 3.2)
            g.Add("Terrain park", 6, -2, 8);   // right
            g.Add("Moguls", 4, 0, 9);          // right, nearer than the park, same kind as the left
            g.Add("Ice chute", 1, 0, 9.9);     // too close (under 2.2)
            g.Add("Powder field", 50, 0, -40); // too far (over 42)
            var view = new TopDown();
            Assert.IsTrue(g.Update(0, wp, false, false, 100, view, null, null, null));
            ref readonly var left = ref g.Side(0);
            ref readonly var right = ref g.Side(1);
            Assert.IsTrue(left.Shown);
            Assert.AreEqual("Moguls", g.KindName(left.Kind));
            Assert.AreEqual(5, left.D, 1e-12);
            Assert.AreEqual(JsMath.Round(5 / Units.Metre / 10) * 10, left.Metres);
            Assert.AreEqual(Math.PI, Math.Abs(left.Angle), 1e-12, "pointing left");
            Assert.IsTrue(right.Shown);
            Assert.AreEqual("Terrain park", g.KindName(right.Kind), "the right names something other than the left");
            Assert.AreEqual(400 + 500 * 40 / 120.0, right.Top, 1e-9, "where the line to it meets the right edge");

            Assert.IsFalse(g.Update(.1, wp, false, false, 100, view, null, null, null), "every 250 ms");
            // The base ring caps what is pointed at.
            Assert.IsTrue(g.Update(.3, wp, false, false, 5.5, view, null, null, null));
            Assert.IsTrue(g.Side(0).Shown);
            Assert.AreEqual(5, g.Side(0).D, 1e-12);
            Assert.AreEqual("Moguls", g.KindName(g.Side(1).Kind), "the park is past the ring; the right falls back to moguls");
            g.Update(.6, wp, true, false, 100, view, null, null, null);
            Assert.IsFalse(g.Side(0).Shown || g.Side(1).Shown, "hidden while down");
        }

        [Test]
        public void SignpostsStayWithWhatTheyShowUnlessAnotherIsClearlyNearer()
        {
            var g = new ShellGuides();
            var wp = new V3(0, 10, 0);
            g.Add("Moguls", -5, 0, 7);
            g.Add("Catwalk", -6, 0, 7);
            var view = new TopDown();
            g.Update(0, wp, false, false, 100, view, null, null, null);
            Assert.AreEqual("Moguls", g.KindName(g.Side(0).Kind));
            // Ski a little toward the catwalk's side: it is nearer now, but not by a quarter.
            wp = new V3(-.8, 10, 1.5);
            view.Cx = wp.X;
            view.Cz = wp.Z;
            g.Update(1, wp, false, false, 100, view, null, null, null);
            Assert.AreEqual("Moguls", g.KindName(g.Side(0).Kind), "kept");
        }

        [Test]
        public void SignpostsAllocateNothingOnceWarm()
        {
            var g = new ShellGuides();
            for (var i = 0; i < 200; i++) g.Add(i % 3 == 0 ? "Moguls" : i % 3 == 1 ? "Kicker" : "Groomed run", Math.Sin(i) * 30, Math.Cos(i) * 30, -10);
            var marks = new List<BuiltMark> { new() { Kind = null, X = 3, Y = 0, Z = -4 }, new() { Kind = "Wind lip", X = -6, Y = 0, Z = 3 } };
            var view = new TopDown();
            var wp = new V3(0, 10, 0);
            double t = 0;
            // Warm both paths first (the runtime's tiered compilation allocates on the first calls of a new one).
            for (var i = 0; i < 50; i++) g.Update(t += .3, wp, false, i % 2 == 0, 100, view, i % 3 == 0 ? null : marks, null, null);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) g.Update(t += .3, wp, false, i % 2 == 0, 100, view, null, null, null);
            var grewplaces = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, grewplaces, "places");
            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) g.Update(t += .3, wp, false, i % 2 == 0, 100, view, marks, null, null);
            var grewmarks = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, grewmarks, "and the surveyed marks");

            var hud = new ShellHud();
            var session = new SkiSession(Ground);
            session.Drop("Summit");
            hud.Update(session, 0);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 1; i <= 100; i++) hud.Update(session, i * .1);
            var grewhud = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, grewhud, "a HUD with nothing new to say");

            var touch = new ShellTouch(2);
            touch.Begin(1, 10, 10, 100, 0);
            for (var i = 0; i < 50; i++) { touch.Move(1, 10 + i, i * .01); touch.Held(i * .01); }
            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) { touch.Move(1, 10 + i, i * .01); touch.Held(i * .01); }
            var grewtouch = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, grewtouch, "touch");
        }

        [Test]
        public void TheWorldsPlacesAreTheWebsKinds()
        {
            // A small stand-in world: what AddWorld reads, laid out by hand.
            var w = new WorldResult
            {
                Surface = (x, z) => -x - z,
                Landmarks = new Dictionary<string, (double x, double z)?> { ["Moguls"] = (1, 2), ["Powder"] = (3, 4), ["Chute"] = null },
                Ramps = new List<RampSite> { new() { X = 5, Z = 5, Dx = 1, Dz = 0 } },
                Cliffs = new List<CliffSite> { new() { X = 0, Z = 10, Dx = 0, Dz = 1 } },
            };
            var g = new ShellGuides();
            g.AddWorld(w);
            var names = new List<string>();
            foreach (var p in g.Places) names.Add(g.KindName(p.Kind));
            CollectionAssert.AreEqual(new[] { "Moguls", "Cliff drop", "Powder field", "Kicker" }, names);
            Assert.AreEqual(5 - 1.2, g.Places[3].X, 1e-12, "a kicker is aimed at from its in-run");
            Assert.AreEqual(10 - 2.4, g.Places[1].Z, 1e-12, "a cliff from where its run-in starts");
            Assert.AreEqual(-3, g.Places[0].Y, 1e-12, "stood on the surface");
        }
    }
}
