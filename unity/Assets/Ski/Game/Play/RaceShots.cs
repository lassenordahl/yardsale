using System;
using System.Collections;
using Ski.Sim;
using Ski.Sim.Play;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Capture shots beyond the web game: <c>race</c> (a course run from the restart, the clock running), <c>race-finish</c>
    /// (just over the finish line, under its banner, the time and the best on the HUD), <c>pipe</c> (in the air off a
    /// superpipe wall) and <c>pipe-wide</c> (the drop-in from further back: arch, banners, walls). Fixed 1/60 s steps,
    /// the keys from <see cref="RaceLine"/> or none, so the same frames every time. <c>-ski-course</c> 0 or 1 picks the
    /// course, <c>-ski-cam-dist</c> the camera's distance.
    /// </summary>
    public static class RaceShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            ShotCapture.Shots["race"] = _ => Race(false);
            ShotCapture.Shots["race-finish"] = _ => Race(true);
            ShotCapture.Shots["pipe"] = _ => Pipe(false);
            ShotCapture.Shots["pipe-wide"] = _ => Pipe(true);
        }

        static IEnumerator Start(Action<SkiGame> ready, float distance)
        {
            SkiPrefs.Keep = false;
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            game.Input = new ScriptedSkiInput();
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 60) yield return null;
            if (!game.Ready) yield break;
            yield return null; // the shell builds on its first frame
            game.Chase.Cam.Distance = LaunchArgs.Float("-ski-cam-dist", distance);
            ready(game);
        }

        /// <summary>
        /// The camera <paramref name="tilt"/> degrees over the skier, <paramref name="distance"/> away, looking along
        /// <paramref name="heading"/> (radians, the way down the pipe), turned <paramref name="turn"/> radians off it.
        /// </summary>
        static void Look(SkiGame game, double heading, double turn, double tilt, double distance)
        {
            var cam = game.Chase.Cam;
            cam.Tilt = LaunchArgs.Float("-ski-cam-tilt", (float)tilt);
            cam.Distance = LaunchArgs.Float("-ski-cam-dist", (float)distance);
            var wp = game.Session.WorldPosition();
            game.Chase.Snap(wp);
            // The eye sits along (sin, cos) of the angle round the summit plus the orbit: put it behind, up the pipe.
            var behind = heading + Math.PI + turn;
            cam.Orbit = (behind - game.Chase.Angle) * 180 / Math.PI;
            game.Chase.Snap(wp);
        }

        /// <summary>Hold the skier still while the picture catches up.</summary>
        static IEnumerator Settle(SkiGame game)
        {
            game.FixedDt = 1e-9;
            game.Input = new ScriptedSkiInput();
            var start = Time.realtimeSinceStartup;
            while ((!game.Mountain.TilesReady || game.Mountain.Countryside is { Ready: false }) && Time.realtimeSinceStartup - start < 100) yield return null;
            for (var i = 0; i < 20; i++) yield return null;
        }

        static IEnumerator Race(bool finish)
        {
            SkiGame game = null;
            yield return Start(g => game = g, 2.5f);
            if (game == null || game.Race.Courses.Count == 0) yield break;
            var course = game.Race.Courses[Math.Min(game.Race.Courses.Count - 1, (int)LaunchArgs.Float("-ski-course", 1))];
            var c = course.Start;
            game.RestartRace(); // from wherever the summit drop is: the nearest course
            if (game.Race.Active != course)
            {
                // The other one: restart beside it.
                game.Race.Restart(c.X, c.Z, out var x, out var z, out var heading);
                game.Session.Spawn(x, z, heading, 1.5);
                game.Session.Controls.Reset();
                game.Chase.Snap(game.Session.WorldPosition());
            }
            game.Input = new ScriptedSkiInput { Script = _ => RaceLine.Keys(course, game.Session.S) };
            var startFrame = game.Frames;
            var after = -1;
            while (game.Frames - startFrame < 60 * 120)
            {
                if (game.Session.WipedOut) game.Session.StandUp();
                if (!finish && game.Race.State == RaceClock.Phase.Running && game.Race.Elapsed > LaunchArgs.Float("-ski-race-seconds", 4)) break;
                if (finish && game.Race.State == RaceClock.Phase.Finished)
                {
                    if (after < 0) after = game.Frames;
                    if (game.Frames - after >= (int)LaunchArgs.Float("-ski-after", 14)) break;
                }
                yield return null;
            }
            yield return Settle(game);
            var r = game.Race;
            Debug.Log($"[Ski] Race shot: {course.Name}, {r.State}, {RaceClock.Format(r.Elapsed)}, best {RaceClock.Format(course.Best)}, abandoned {r.Abandoned}.");
        }

        static IEnumerator Pipe(bool wide)
        {
            SkiGame game = null;
            yield return Start(g => game = g, wide ? 9f : 3.2f);
            if (game == null) yield break;
            var pipe = game.Session.Ground.World?.Pipe;
            if (pipe == null) { Debug.LogError("[Ski] No superpipe on this mountain."); yield break; }
            var s = game.Session;
            if (wide)
            {
                s.Drop("Pipe");
                for (var i = 0; i < 30; i++) yield return null;
                Look(game, Math.Atan2(pipe.Dx, pipe.Dz), 0, 58, 3.5);
                yield return Settle(game);
                Debug.Log("[Ski] Pipe shot: the drop-in.");
                yield break;
            }
            // Down the pipe and 50° toward its right wall at 18 m/s: up the wall, into the air, held in the pipe.
            var (x, z) = pipe.World(0, 40);
            double down = Math.Atan2(pipe.Dx, pipe.Dz), right = Math.Atan2(pipe.Dz, -pipe.Dx), a = 50 * Math.PI / 180;
            var toward = Math.Atan2(Math.Sin(down) * Math.Cos(a) + Math.Sin(right) * Math.Sin(a), Math.Cos(down) * Math.Cos(a) + Math.Cos(right) * Math.Sin(a));
            s.Spawn(x, z, toward, 18 / 1.6);
            s.Controls.Reset();
            game.Chase.Snap(s.WorldPosition());
            var aired = false;
            var start = game.Frames;
            while (game.Frames - start < 240)
            {
                if (!s.S.Grounded) aired = true;
                // Just past the top of the flight, out above the coping.
                if (aired && !s.S.Grounded && s.S.V.Y < -.5) break;
                yield return null;
            }
            Look(game, Math.Atan2(pipe.Dx, pipe.Dz), -.25, 38, 2.2);
            yield return Settle(game);
            pipe.Local(s.S.P.X * Units.Metre, s.S.P.Z * Units.Metre, out var u, out var v);
            Debug.Log($"[Ski] Pipe shot: aired {aired}, side {s.S.PipeSide}, {u:0.0} m across at {v:0} m along, {s.S.Speed:0.0} m/s.");
        }
    }
}
