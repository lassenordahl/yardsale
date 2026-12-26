using System.Collections;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>The <c>pose</c> capture: the skier close by on the Course piste, from in front and from the side: gliding, in a held turn
    /// each way, pulled harder, changing edge, tucked, and in the air under a pulled thumb. To judge the body's rigging by.</summary>
    public static class PoseShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            ShotCapture.Shots["pose"] = c => Poses(c.Output);
            ShotCapture.Shots["powderpose"] = c => Powder(c.Output);
        }

        /// <summary>The <c>powderpose</c> capture: even turns down the powder on powder skis (<c>-ski-ski</c>), close by at tenths of one turn, from in
        /// front as the film that <see cref="Ski.Sim.Pose.PowderTurn"/> was measured from, from the side, and as the game sees it.</summary>
        static IEnumerator Powder(string output)
        {
            const int turn = 57;
            SkiGame game = null;
            HeldKeys held = default;
            yield return HudShots.Start(_ => held, g => { game = g; g.Session.Rider.Ski = Skis.Get(LaunchArgs.Value("-ski-ski") ?? "powder"); });
            if (game == null) yield break;
            game.Session.Drop(LaunchArgs.Value("-ski-only") ?? "Powder");
            var start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            var cam = game.Chase.Cam;
            for (var n = 0; n <= 4 * turn; n++)
            {
                held = (n / turn) % 2 == 0 ? new HeldKeys { Left = true } : new HeldKeys { Right = true };
                game.FixedDt = 1.0 / 60;
                var next = game.Frames + 1;
                while (game.Frames < next) yield return null;
                if (n < 3 * turn || (n - 3 * turn) % (turn / 5) != 0) continue;
                game.FixedDt = 1e-9;
                foreach (var (view, tilt, orbit, far) in new[] { ("front", 12.0, 0.0, .8), ("side", 12.0, 75.0, .8), ("game", CameraSettings.OwnerTilt, 0.0, 1.6) })
                {
                    (cam.Tilt, cam.Orbit) = (tilt, orbit);
                    game.Chase.Distance = cam.Distance = far;
                    yield return null;
                    yield return HudShots.Picture(output, $"{(n - 3 * turn) / (turn / 5) * 2:00}-{view}");
                }
            }
            var s = game.Session.S;
            Debug.Log($"[Ski] Powder pose shot: speed {s.Speed:0.0}, sink {s.Sink:0.00}, rhythm {s.Rhythm:0.00}, wiped out {game.Session.WipedOut}.");
        }

        static IEnumerator Poses(string output)
        {
            SkiGame game = null;
            HeldKeys held = default;
            yield return HudShots.Start(_ => held, g => game = g);
            if (game == null) yield break;
            game.Session.Drop(LaunchArgs.Value("-ski-only") ?? "Course");
            var start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            var s = game.Session.S;
            var cam = game.Chase.Cam;
            cam.Distance = LaunchArgs.Float("-ski-cam-dist", .8f);
            game.Chase.Distance = cam.Distance;
            IEnumerator Ride(HeldKeys keys, int frames)
            {
                held = keys;
                game.FixedDt = 1.0 / 60;
                for (var to = game.Frames + frames; game.Frames < to;) yield return null;
            }
            IEnumerator Take(string name)
            {
                game.FixedDt = 1e-9;
                foreach (var (view, tilt, orbit) in new[] { ("front", 18.0, 0.0), ("side", 12.0, 75.0), ("game", CameraSettings.OwnerTilt, 0.0) })
                {
                    (cam.Tilt, cam.Orbit) = (tilt, orbit);
                    yield return null;
                    yield return HudShots.Picture(output, $"{name}-{view}");
                }
                (cam.Tilt, cam.Orbit) = (CameraSettings.OwnerTilt, 0);
            }
            yield return Ride(default, 70);
            yield return Take("1-glide");
            yield return Ride(new HeldKeys { Left = true }, 34);
            yield return Take("2-left");
            yield return Ride(new HeldKeys { Right = true }, 7);
            yield return Take("3-change");
            yield return Ride(new HeldKeys { Right = true, Hard = 1 }, 36);
            yield return Take("4-hard");
            // The two lines behind: from the game's own height, further off.
            yield return Ride(new HeldKeys { Left = true }, 50);
            yield return Ride(new HeldKeys { Right = true }, 45);
            game.FixedDt = 1e-9;
            (game.Chase.Distance, cam.Tilt) = (cam.Distance = 2.2, 60);
            yield return null;
            yield return HudShots.Picture(output, "9-tracks-game");
            (game.Chase.Distance, cam.Tilt) = (cam.Distance = LaunchArgs.Float("-ski-cam-dist", .8f), CameraSettings.OwnerTilt);
            yield return Ride(new HeldKeys { Up = true }, 40);
            yield return Take("5-tuck");
            yield return Ride(new HeldKeys { Space = true }, 32);
            yield return Ride(new HeldKeys { Stick = true }, 14);
            yield return Take("6-jump");
            yield return Ride(new HeldKeys { Stick = true, AirHeld = true, AirX = -.3 }, 12);
            yield return Take("7-spin");
            yield return Ride(new HeldKeys { Stick = true, AirHeld = true, AirY = .3 }, 16);
            yield return Take("8-flip");
            Debug.Log($"[Ski] Pose shot: speed {s.Speed:0.0}, grounded {s.Grounded}, wiped out {game.Session.WipedOut}.");
        }
    }
}
