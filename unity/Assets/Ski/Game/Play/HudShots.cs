using System;
using System.Collections;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Capture shots of the shell (milestone 9): <c>hud</c> (mid-run with the page chrome), <c>feel</c> (the feel panel
    /// open, one number moved so a changed row shows), <c>finish</c> (the finish card at the base ring) and
    /// <c>wipeout</c> (the wipeout card). Fixed 1/60 s steps and scripted keys, so the same frames every time; nothing
    /// is saved. <c>-ski-cam-dist</c> and <c>-ski-frames</c> as for midrun.
    /// </summary>
    public static class HudShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            ShotCapture.Shots["hud"] = _ => Hud(false);
            ShotCapture.Shots["feel"] = _ => Hud(true);
            ShotCapture.Shots["finish"] = _ => Finish();
            ShotCapture.Shots["wipeout"] = _ => Wipeout();
            ShotCapture.Shots["phone"] = _ => Phone();
            ShotCapture.Shots["screens"] = c => Screens(c.Output);
            ShotCapture.Shots["snow"] = c => Snow(c.Output);
            ShotCapture.Shots["loading"] = _ => Loading();
            ShotCapture.Shots["looks"] = c => Looks(c.Output);
        }

        static readonly Func<int, HeldKeys> LinkedTurns = f => (f / 90) % 2 == 0 ? new HeldKeys { Left = true } : new HeldKeys { Right = true };

        internal static IEnumerator Start(Func<int, HeldKeys> script, Action<SkiGame> ready)
        {
            SkiPrefs.Keep = false;
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            game.Input = new ScriptedSkiInput { Script = script };
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 150) yield return null;
            if (!game.Ready) { Debug.LogError("[Ski] Shot: the mountain was not ready in 150 s."); yield break; } // a busy machine must not pass with no pictures
            yield return null; // the shell builds on its first frame
            game.Hud.Chrome = !MobileTier.Phone; // the phone layout starts with the menu put away
            game.Chase.Cam.Distance = LaunchArgs.Float("-ski-cam-dist", MobileTier.Phone ? (float)game.Chase.Cam.Distance : 2.5f);
            ready(game);
        }

        /// <summary>Hold the skier still while the picture catches up.</summary>
        static IEnumerator Settle(SkiGame game)
        {
            game.FixedDt = 1e-9;
            game.Input = new ScriptedSkiInput();
            var start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            start = Time.realtimeSinceStartup;
            for (var i = 0; i < 20 || Time.realtimeSinceStartup - start < 2.5f; i++) yield return null; // the HUD's 90 ms, the signposts' 250 ms and their scout
        }

        static IEnumerator Hud(bool feel)
        {
            SkiGame game = null;
            yield return Start(LinkedTurns, g =>
            {
                game = g;
                if (!feel) return;
                g.Session.Rider.Feel.EdgeMaxDeg = 55;
                g.Hud.ShowFeel(true);
            });
            if (game == null) yield break;
            var frames = (int)LaunchArgs.Float("-ski-frames", 480);
            var s = game.Session;
            var crashed = false;
            while (game.Frames < frames)
            {
                if (!crashed && s.Crash != null)
                {
                    // The HUD shot is a clean run; a crash in it is a regression in the world or the ride (it was one).
                    crashed = true;
                    var wp = s.WorldPosition();
                    Debug.LogError($"[Ski] HUD shot: crashed ({s.Crash.Reason}) at frame {game.Frames}, mountain ({wp.X:0.000}, {wp.Z:0.000}), {s.DistanceM:0} m.");
                }
                yield return null;
            }
            yield return Settle(game);
            Debug.Log($"[Ski] HUD shot: {s.S.Speed:0.0} m/s, {s.SnowType()}, {s.DistanceM:0} m, feel open {game.Hud.FeelOpen}.");
        }

        /// <summary>
        /// The phone layout (run it with <c>-ski-phone</c> at an upright phone's size, e.g. 1179x2556): mid-run on the
        /// giant slalom with the race clock running, or a screen of its menu (<c>-ski-screen title|pause|mountain|skis|
        /// settings|howto|feel</c>), in any sign style (<c>-ski-signs 0|1|2</c>); <c>-ski-howto</c> shows the
        /// first-run card.
        /// </summary>
        static IEnumerator Phone()
        {
            SkiGame game = null;
            yield return Start(LinkedTurns, g =>
            {
                game = g;
                if (LaunchArgs.Value("-ski-ski") is { } ski) g.Session.Rider.Ski = Skis.Get(ski); // which pair: race, downhill, ...
                g.Session.Drop(LaunchArgs.Value("-ski-drop", "Course"));
            });
            if (game == null) yield break;
            var frames = (int)LaunchArgs.Float("-ski-frames", 240);
            while (game.Frames < frames) yield return null;
            var menu = game.Hud.Menu;
            if (menu == null)
            {
                Debug.LogError("[Ski] Phone shot: no phone menu (run with -ski-phone).");
                yield break;
            }
            if (LaunchArgs.Value("-ski-screen") is { } name)
            {
                if (!Enum.TryParse<MenuScreen>(name, true, out var screen)) Debug.LogError($"[Ski] Phone shot: no screen {name}.");
                else if (screen is MenuScreen.Title or MenuScreen.Pause) menu.Show(screen);
                else menu.Push(screen);
            }
            // Behind the painted map there is no picture to wait for.
            if (menu.Current is MenuScreen.None or MenuScreen.Pause or MenuScreen.Feel) yield return Settle(game);
            else for (var i = 0; i < 30; i++) yield return null;
            Debug.Log($"[Ski] Phone shot: {Screen.width}x{Screen.height}, {MobileTier.Dpi:0} dpi, insets {MobileTier.Insets}, " +
                      $"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, screen {menu.Current}, paused {game.Hud.Paused}, " +
                      $"ski {Skis.Ids[game.Hud.SkiIndex]}, race {game.Race.State} {game.Race.Elapsed:0.0} s, fov {game.Chase.Fov:0.0}.");
        }

        /// <summary>The snow where one kind meets another, seen from over the skier as it is skied: every drop, and each
        /// end and side of the superpipe, in one run (<c>snow-&lt;place&gt;.png</c>).</summary>
        static IEnumerator Snow(string output)
        {
            SkiGame game = null;
            yield return Start(_ => default, g => game = g);
            if (game == null) yield break;
            if (game.Hud.Menu != null) game.Hud.Menu.Close();
            var pipe = game.Mountain.Core.World.Pipe;
            var places = new System.Collections.Generic.List<(string name, double x, double z, double heading)>();
            var only = LaunchArgs.Value("-ski-only", null);
            foreach (var v in game.Session.Views) places.Add((v.name, double.NaN, 0, 0));
            if (pipe != null)
                foreach (var (name, u, v) in new[] { ("pipe-top", 0.0, -14.0), ("pipe-left", -24.0, 60.0), ("pipe-right", 24.0, 90.0), ("pipe-in", 0, 70), ("pipe-end", 0, 165), ("pipe-side-low", 26, 150) })
                {
                    var (x, z) = pipe.World(u, v);
                    places.Add((name, x, z, Math.Atan2(pipe.Dx, pipe.Dz)));
                }
            // The core's edge, and out on the streamed mountain.
            for (var k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4 + .2, r = k % 2 == 0 ? 27 : 46;
                places.Add(("out-" + k, Math.Sin(a) * r, Math.Cos(a) * r, a));
            }
            foreach (var place in places)
            {
                if (only != null && !place.name.Contains(only)) continue;
                game.FixedDt = 1.0 / 60;
                if (double.IsNaN(place.x)) game.Session.Drop(place.name);
                else game.Session.Spawn(place.x, place.z, place.heading, .5);
                var from = game.Frames;
                while (game.Frames < from + LaunchArgs.Int("-ski-frames", 80)) yield return null;
                yield return Settle(game);
                yield return Picture(output, "snow-" + place.name.ToLowerInvariant().Replace(' ', '-'));
            }
        }

        /// <summary>Every phone screen in every sign style, from one mountain (a capture each would build it again):
        /// <c>&lt;style&gt;-&lt;screen&gt;.png</c>. Run it like the phone shot, with <c>-ski-phone</c>.</summary>
        static IEnumerator Screens(string output)
        {
            SkiGame game = null;
            yield return Start(LinkedTurns, g =>
            {
                game = g;
                g.Session.Drop("Course");
            });
            if (game == null) yield break;
            // A beacon left on the way, so what it adds is in the pictures.
            while (game.Frames < 120) yield return null;
            game.Session.PlantBeacon();
            while (game.Frames < 240) yield return null;
            var hud = game.Hud;
            if (hud.Menu == null)
            {
                Debug.LogError("[Ski] Screens shot: no phone menu (run with -ski-phone).");
                yield break;
            }
            hud.Menu.Show(MenuScreen.Pause);
            yield return Settle(game);
            for (var style = 0; style < MenuTheme.Palettes.Length; style++)
            {
                hud.Paint.Set(style);
                foreach (MenuScreen screen in Enum.GetValues(typeof(MenuScreen)))
                {
                    if (screen == MenuScreen.None) hud.Menu.Close();
                    else if (screen is MenuScreen.Title or MenuScreen.Pause) hud.Menu.Show(screen);
                    else { hud.Menu.Show(MenuScreen.Title); hud.Menu.Push(screen); }
                    yield return Picture(output, $"{style}-{screen}");
                }
            }
            hud.Menu.Close();
            hud.Paint.Set(0);
            hud.OpenSkis();
            yield return Picture(output, "0-Tray");
            game.Session.ClearBeacon();
            hud.Paint.Set(0);
            for (var i = 0; i < 200; i++) yield return null;
            yield return Picture(output, "0-NoBeacon");
            game.Session.Wipeout("edge", true);
            for (var i = 0; i < 30; i++) yield return null;
            yield return Picture(output, "0-Yardsale");
        }

        internal static IEnumerator Picture(string output, string name)
        {
            for (var i = 0; i < 12; i++) yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, name.ToLowerInvariant() + ".png"));
            yield return null;
            yield return null;
        }

        /// <summary>
        /// What playtest 15 asked to see, in one run (<c>looks-&lt;what&gt;.png</c>): the skier in among big trees, the beacon
        /// they left, a kicker taken straight, the mountain's rock, and the forest from over it.
        /// </summary>
        static IEnumerator Looks(string output)
        {
            SkiGame game = null;
            yield return Start(_ => default, g => game = g);
            if (game == null) yield break;
            if (game.Hud.Menu != null) game.Hud.Menu.Close();
            const double M = Units.Metre;
            var s = game.Session;
            IEnumerator Ride(int frames)
            {
                game.FixedDt = 1.0 / 60;
                for (var until = game.Frames + frames; game.Frames < until;) yield return null;
            }
            IEnumerator Take(string name)
            {
                yield return Settle(game);
                yield return Picture(output, "looks-" + name);
                var wp = s.WorldPosition();
                Debug.Log($"[Ski] Looks: {name} at ({wp.X:0.00}, {wp.Z:0.00}), {s.S.Speed:0.0} m/s, on the snow {s.S.Grounded}, wiped out {s.WipedOut}.");
            }
            s.Drop();
            yield return Ride(150);
            s.PlantBeacon();
            yield return Ride(9);
            yield return Take("beacon");

            // The thickest stand of tall trees that is in: stood in the middle of it, the forest between them and the camera.
            Ski.Sim.World.Tree best = default;
            var most = -1;
            s.Drop("OldForest");
            yield return Ride(4); // the tiles are asked for as the skier is seen to be there
            yield return Settle(game);
            foreach (var grove in game.Mountain.Groves.Map.Values)
                for (var i = 0; i < grove.Length; i += 3)
                {
                    var t = grove[i];
                    if (t.Debris || t.H < 4.5 * M) continue;
                    var near = 0;
                    foreach (var o in grove)
                        if (!o.Debris && o.H > 3 * M && Math.Abs(o.X - t.X) < 12 * M && Math.Abs(o.Z - t.Z) < 12 * M) near++;
                    if (near > most) (most, best) = (near, t);
                }
            if (most > 0)
            {
                double l = Math.Sqrt(best.X * best.X + best.Z * best.Z), ux = best.X / l, uz = best.Z / l;
                s.Spawn(best.X - ux * 2.2 * M, best.Z - uz * 2.2 * M, null, 0);
                game.Chase.Snap(s.WorldPosition());
                Debug.Log($"[Ski] Looks: {most} tall trees within 12 m.");
                yield return Take("trees");
            }

            // Down onto the nearest kicker, straight, and off the end of it.
            s.Drop("Park");
            yield return Ride(4);
            yield return Settle(game);
            var ramps = game.Mountain.Core.World.Ramps;
            if (ramps.Count > 0)
            {
                var at = s.WorldPosition();
                var site = ramps[0];
                double Off(Ski.Sim.World.RampSite r) => (r.Park ? 0 : 1000) + Math.Abs(r.X - at.X) + Math.Abs(r.Z - at.Z);
                foreach (var r in ramps) if (Off(r) < Off(site)) site = r;
                s.Spawn(site.X - site.Dx * 26 * M, site.Z - site.Dz * 26 * M, Math.Atan2(site.Dx, site.Dz), 11);
                game.Chase.Snap(s.WorldPosition());
                yield return Take("runup");
                game.FixedDt = 1.0 / 60;
                for (var until = game.Frames + 300; game.Frames < until && s.S.Grounded;) yield return null;
                yield return Ride(14);
                yield return Take("kicker");
            }
        }

        /// <summary>The loading screen, over a mountain that is still being built.</summary>
        static IEnumerator Loading()
        {
            LoadingScreen.Show(SkiGame.Create(LaunchArgs.Float("-ski-seed", 178)));
            for (var i = 0; i < 20; i++) yield return null;
        }

        static IEnumerator Finish()
        {
            SkiGame game = null;
            yield return Start(_ => default, g => game = g);
            if (game == null) yield break;
            // Dropped on the Course piste with the base ring drawn three units below it: skied headless with linked
            // turns until the ring (up again after a fall), then drawn as the skier pulls up.
            game.FixedDt = 1e-9;
            var s = game.Session;
            s.Drop("Course");
            var w0 = s.WorldPosition();
            s.SizePct = (Maths.Hypot(w0.X, w0.Z) + 3) / SkiSession.BaseRadiusFull * 100;
            for (var frame = 0; frame < 60 * 240 && !s.Finished; frame++)
            {
                var left = Math.Floor(frame / 90.0) % 2 == 0;
                var wp = s.WorldPosition();
                s.Frame(1 / 60.0, new HeldKeys { Left = left, Right = !left }, Math.Atan2(wp.X, wp.Z), 0);
                if (s.WipedOut) s.StandUp();
                if (frame % 600 == 599) yield return null;
            }
            game.Chase.Snap(s.WorldPosition());
            game.FixedDt = 1.0 / 60;
            var at = game.Frames;
            while (game.Frames - at < 90) yield return null; // pulled up, the card read
            yield return Settle(game);
            if (!s.Finished) Debug.LogError("[Ski] Finish shot: never reached the base ring.");
            Debug.Log($"[Ski] Finish shot: finished {s.Finished} in {s.RunClock()}, {s.DistanceM:0} m.");
        }

        static IEnumerator Wipeout()
        {
            SkiGame game = null;
            yield return Start(_ => new HeldKeys { Up = true }, g =>
            {
                game = g;
                // Skis that chatter from walking pace: straight down in a tuck, and down.
                var f = g.Session.Rider.Feel;
                f.StableSpeed = 6;
                f.WobbleGain = 3;
                g.Session.Drop("Course");
            });
            if (game == null) yield break;
            var start = game.Frames;
            while (!game.Session.WipedOut && game.Frames - start < 60 * 30) yield return null;
            var at = game.Frames;
            while (game.Frames - at < 45) yield return null;
            yield return Settle(game);
            Debug.Log($"[Ski] Wipeout shot: down {game.Session.WipedOut}, {game.Session.Crash?.Reason}.");
        }
    }
}
