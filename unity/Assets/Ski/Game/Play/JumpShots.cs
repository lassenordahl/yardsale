using System.Collections;
using Ski.Sim.Play;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>The <c>jump</c> capture: one charged jump on the Course piste (or at the landmark <c>-ski-only</c> names), from the game's own camera, as a strip of
    /// pictures (riding, charging, full, launch, rising, the top, landing). Run with <c>-ski-phone</c>.</summary>
    public static class JumpShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register() => ShotCapture.Shots["jump"] = c => Jump(c.Output);

        static IEnumerator Jump(string output)
        {
            SkiGame game = null;
            var crouch = false;
            yield return HudShots.Start(_ => new HeldKeys { Space = crouch }, g => game = g);
            if (game == null) yield break;
            game.Session.Drop(LaunchArgs.Value("-ski-only") ?? "Course");
            var start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            IEnumerator Ride(int frames)
            {
                game.FixedDt = 1.0 / 60;
                for (var to = game.Frames + frames; game.Frames < to;) yield return null;
            }
            IEnumerator Take(string name)
            {
                game.FixedDt = 1e-9;
                yield return HudShots.Picture(output, name);
            }
            var s = game.Session.S;
            yield return Ride(LaunchArgs.Int("-ski-frames", 100));
            yield return Take("1-riding");
            crouch = true;
            yield return Ride(17);
            yield return Take("2-charging");
            yield return Ride(26);
            yield return Take("3-full");
            crouch = false;
            yield return Ride(6);
            yield return Take("4-launch");
            yield return Ride(12);
            yield return Take("5-rising");
            // The top: as high off the snow as it gets before the ground falls away.
            double high = 0;
            for (var k = 0; k < LaunchArgs.Int("-ski-top", 40) && !s.Grounded; k++) { yield return Ride(1); high = System.Math.Max(high, game.Chase.Air / Ski.Sim.Units.Metre); }
            yield return Take("6-top");
            for (var k = 0; k < 240 && !s.Grounded; k++) yield return Ride(1);
            yield return Ride(4);
            yield return Take("7-landing");
            Debug.Log($"[Ski] Jump shot: pop {game.Session.PopPower:0.00}, {high:0.0} m up, air {s.AirTime:0.00} s, landing {game.Session.LandImpact:0.0} m/s, wiped out {game.Session.WipedOut}.");
        }
    }
}
