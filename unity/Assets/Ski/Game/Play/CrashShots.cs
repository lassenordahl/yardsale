using System.Collections;
using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.World;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>The <c>crash</c> capture: into a fence, a tree, and over an edge at speed (<c>-ski-into fence,tree,edge</c>), each as a strip of pictures from
    /// close by, with what the ragdoll did in the log (add <c>-ski-ragdoll-trace</c>). <c>-ski-speed</c> metres a second.</summary>
    public static class CrashShots
    {
        const double M = Units.Metre;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register() => ShotCapture.Shots["crash"] = c => Crash(c.Output);

        static IEnumerator Crash(string output)
        {
            SkiGame game = null;
            yield return HudShots.Start(_ => default, g => game = g);
            if (game == null) yield break;
            var start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            var speed = LaunchArgs.Float("-ski-speed", 13);
            game.Chase.Cam.Distance = LaunchArgs.Float("-ski-cam-dist", .8f);
            game.Chase.Cam.Tilt = LaunchArgs.Float("-ski-cam-tilt", 24);
            game.Chase.Cam.Orbit = LaunchArgs.Float("-ski-cam-orbit", 70);
            IEnumerator Ride(int frames)
            {
                game.FixedDt = 1.0 / 60;
                for (var to = game.Frames + frames; game.Frames < to;) yield return null;
            }
            foreach (var into in LaunchArgs.Value("-ski-into", "fence,tree,edge").Split(','))
            {
                var tries = 0;
                foreach (var (x, z) in Targets(game, into))
                {
                    if (tries++ > 14) break;
                    var h = game.Session.Ground.DownhillHeadingAt(x, z);
                    var back = into == "edge" ? 0 : 5 * M;
                    game.Session.Spawn(x - System.Math.Sin(h) * back, z - System.Math.Cos(h) * back, h, speed / 1.6 / game.Session.Rider.Tune.Pace);
                    game.Chase.Snap(game.Session.WorldPosition());
                    if (into == "edge") { yield return Ride(20); game.Session.Wipeout("edge", speed > 19); }
                    for (var k = 0; k < 50 && !game.Session.WipedOut; k++) yield return Ride(1);
                    var c = game.Session.Crash;
                    if (game.Session.WipedOut && (into == "edge" || (into == "tree" ? c.Reason == "tree" : Ragdoll.Trips(c)))) break;
                    if (game.Session.WipedOut) game.Session.StandUp();
                }
                var crash = game.Session.Crash;
                if (!game.Session.WipedOut) { Debug.LogError($"[Ski] Crash shot: never hit a {into}."); continue; }
                var from = game.Session.WorldPosition();
                var v = game.Session.S.V;
                var vh = JsMath.Hypot(v.X, v.Z);
                double most = 0;
                var at = 0;
                foreach (var frame in new[] { 1, 6, 12, 20, 32, 60, 120 })
                {
                    for (; at < frame; at++)
                    {
                        yield return Ride(1);
                        var q = game.Session.WorldPosition();
                        most = System.Math.Max(most, (q.Y - game.Session.Ground.SurfaceY(q.X, q.Z)) / M);
                    }
                    game.FixedDt = 1e-9;
                    yield return HudShots.Picture(output, $"{into}-{frame:000}");
                    var p = game.Session.WorldPosition();
                    Debug.Log($"[Ski] Crash shot: {into} ({crash.Reason}, top {crash.Top:0.00} m, {crash.Speed:0.0} m/s, yardsale {crash.Yardsale}) at {frame / 60.0:0.00} s: " +
                              $"{((p.X - from.X) * v.X + (p.Z - from.Z) * v.Z) / vh / M:0.0} m on, {most:0.0} m up at most.");
                }
                game.Session.StandUp();
            }
        }

        static IEnumerable<(double x, double z)> Targets(SkiGame game, string into)
        {
            var g = game.Session.Ground;
            var list = new List<(double x, double z)>();
            if (into == "fence")
            {
                foreach (var c in ((SolidGrid)g.Built).Near(0, 0, 20, 100000))
                {
                    var top = (c.Hi - g.SurfaceY(c.X, c.Z)) / M;
                    if (!c.Rock && top > .6 && top < 1.25 && JsMath.Hypot(c.X, c.Z) > 4) list.Add((c.X, c.Z));
                }
                // One in every so many: neighbours are the same fence.
                for (var i = 0; i < list.Count; i += System.Math.Max(1, list.Count / 14)) yield return list[i];
            }
            else if (into == "tree")
            {
                foreach (var t in g.World.Trees) if (t.H > 5 * M && !t.Debris) list.Add((t.X, t.Z));
                for (var i = 0; i < list.Count; i += System.Math.Max(1, list.Count / 14)) yield return list[i];
            }
            else
            {
                var p = g.World.Runs[0].At(3);
                yield return (p.X, p.Z);
            }
        }
    }
}
