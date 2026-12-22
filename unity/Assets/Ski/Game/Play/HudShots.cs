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
            ShotCapture.Shots["loading"] = _ => Loading();
        }

        static readonly Func<int, HeldKeys> LinkedTurns = f => (f / 90) % 2 == 0 ? new HeldKeys { Left = true } : new HeldKeys { Right = true };

        static IEnumerator Start(Func<int, HeldKeys> script, Action<SkiGame> ready)
        {
            SkiPrefs.Keep = false;
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            game.Input = new ScriptedSkiInput { Script = script };
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 60) yield return null;
            if (!game.Ready) yield break;
            yield return null; // the shell builds on its first frame
            game.Hud.Chrome = !MobileTier.Phone; // the phone layout starts with the menu put away
            game.Chase.Cam.Distance = LaunchArgs.Float("-ski-cam-dist", 2.5f);
            ready(game);
        }

        /// <summary>Hold the skier still while the picture catches up.</summary>
        static IEnumerator Settle(SkiGame game)
        {
            game.FixedDt = 1e-9;
            game.Input = new ScriptedSkiInput();
            var start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            for (var i = 0; i < 20; i++) yield return null; // the HUD's 90 ms and the signposts' 250 ms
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
        /// The phone layout (run it with <c>-ski-phone</c> at a phone's size, e.g. 2556x1179): mid-run on the giant
        /// slalom with the on-screen controls, a thumb on ◀ and one on JUMP; <c>-ski-views</c> opens the views menu, <c>-ski-menu</c> the page chrome.
        /// </summary>
        static IEnumerator Phone()
        {
            SkiGame game = null;
            yield return Start(LinkedTurns, g =>
            {
                game = g;
                g.Session.Drop(LaunchArgs.Value("-ski-drop", "Course"));
            });
            if (game == null) yield break;
            var frames = (int)LaunchArgs.Float("-ski-frames", 240);
            while (game.Frames < frames) yield return null;
            yield return Settle(game);
            var pad = game.Hud.Pad?.Pad;
            if (pad == null)
            {
                Debug.LogError("[Ski] Phone shot: no on-screen controls (run with -ski-phone).");
                yield break;
            }
            static (double, double) Centre(PadRect r) => (r.X + r.W / 2, r.Y + r.H / 2);
            if (LaunchArgs.Has("-ski-menu")) game.Hud.Chrome = true;
            else if (LaunchArgs.Has("-ski-views"))
            {
                var (vx, vy) = Centre(pad.Rects[(int)PadKey.Views]);
                pad.Begin(90, vx, vy);
                pad.End(90);
            }
            else
            {
                var (lx, ly) = Centre(pad.Rects[(int)PadKey.Left]);
                var (jx, jy) = Centre(pad.Rects[(int)PadKey.Jump]);
                pad.Begin(91, lx, ly);
                pad.Begin(92, jx, jy);
            }
            for (var i = 0; i < 5; i++) yield return null;
            Debug.Log($"[Ski] Phone shot: {Screen.width}x{Screen.height}, {MobileTier.Dpi:0} dpi, insets {MobileTier.Insets}, " +
                      $"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, views open {pad.ViewsOpen}.");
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
            s.SizePct = (JsMath.Hypot(w0.X, w0.Z) + 3) / SkiSession.BaseRadiusFull * 100;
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
