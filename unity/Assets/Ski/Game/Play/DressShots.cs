using System;
using System.Collections;
using Ski.Sim.World;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Capture shots of the mountain's dressing beyond the web game: <c>crags</c> (a rock outcrop close by),
    /// <c>crags-far</c> (a slope of them from afar), <c>lift-bottom</c> (a loading area: pad, maze, load line, shack),
    /// <c>lift-top</c> (an unload ramp, railings and snow fences), <c>buried</c> (a cabin all under, its chimney
    /// smoking), <c>buried-eaves</c> (one drifted to the eaves) and <c>sponsor</c> (a park kicker with its dye, flags and can). The skier is stood beside the thing for scale, held
    /// still, and a fixed camera looks at it. <c>-ski-index</c> picks which one (crags are ordered by size), and
    /// <c>-ski-cam-turn</c> (degrees off the fall line) swings the crag shots round.
    /// </summary>
    public static class DressShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            ShotCapture.Shots["crags"] = _ => Shot("crags");
            ShotCapture.Shots["crags-far"] = _ => Shot("crags-far");
            ShotCapture.Shots["lift-bottom"] = _ => Shot("lift-bottom");
            ShotCapture.Shots["lift-top"] = _ => Shot("lift-top");
            ShotCapture.Shots["sponsor"] = _ => Shot("sponsor");
            ShotCapture.Shots["buried"] = _ => Shot("buried");
            ShotCapture.Shots["buried-eaves"] = _ => Shot("buried-eaves");
        }

        static IEnumerator Shot(string name)
        {
            SkiPrefs.Keep = false;
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            game.Input = new ScriptedSkiInput();
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 60) yield return null;
            if (!game.Ready) yield break;
            yield return null;
            var w = game.Session.Ground.World;
            var index = (int)LaunchArgs.Float("-ski-index", 0);
            var ground = game.Session.Ground;
            // The camera's eye and the point it looks at (x, z, height over the snow there), and where the skier stands.
            double ex, ez, eh, tx, tz, th, sx, sz;
            string what;
            switch (name)
            {
                case "crags":
                case "crags-far":
                {
                    if (w.Crags == null || w.Crags.Count == 0) { Debug.LogError("[Ski] No crags on this mountain."); yield break; }
                    var list = new System.Collections.Generic.List<Crag>(w.Crags);
                    list.Sort((a, b) => Biggest(b).CompareTo(Biggest(a)));
                    var c = list[Math.Min(index, list.Count - 1)];
                    var far = name == "crags-far";
                    // From below and off to one side, so the tall downhill face shows.
                    var back = c.Radius + (far ? 5.5 : 1.6 + 1.6 * Biggest(c));
                    // The first swing off the fall line with no tree or crag between the eye and the rock.
                    double ox = 0, oz = 0;
                    foreach (var deg in new[] { LaunchArgs.Float("-ski-cam-turn", 40), -40, 70, -70, 15, -15, 100, -100 })
                    {
                        var turn = deg * Math.PI / 180;
                        ox = c.Dx * Math.Cos(turn) + c.Dz * Math.Sin(turn);
                        oz = c.Dz * Math.Cos(turn) - c.Dx * Math.Sin(turn);
                        if (Open(w, c, ox, oz, back)) break;
                    }
                    ex = c.X + ox * back; ez = c.Z + oz * back; eh = far ? 1.3 : .32;
                    tx = c.X; tz = c.Z; th = Biggest(c) * (far ? .2 : .45);
                    sx = c.X + ox * (c.Radius + .5); sz = c.Z + oz * (c.Radius + .5);
                    what = $"{c.Kind} of {c.Type}, {c.Pieces.Count} pieces, {Biggest(c) / Ski.Sim.Units.Metre:0.0} m tall";
                    break;
                }
                case "sponsor":
                {
                    if (w.Parks == null || w.Parks.List.Count == 0) { Debug.LogError("[Ski] No park on this mountain."); yield break; }
                    var ramps = w.Parks.List[0].Ramps;
                    var r = ramps[Math.Min(index, ramps.Count - 1)];
                    var back = LaunchArgs.Float("-ski-cam-dist", 1.0f);
                    (ex, ez) = (r.X + r.Dx * back, r.Z + r.Dz * back);
                    eh = .42;
                    (tx, tz, th) = (r.X, r.Z, .05);
                    (sx, sz) = (r.X - r.Dx * .9, r.Z - r.Dz * .9);
                    what = $"kicker {index} of {ramps.Count}, {w.Sponsor.CanAt.Count} cans on the mountain";
                    break;
                }
                case "lift-bottom":
                case "lift-top":
                {
                    var bottom = name == "lift-bottom";
                    var areas = w.LiftAreas.FindAll(a => a.Bottom == bottom && a.Pieces.Count > 2);
                    if (areas.Count == 0) { Debug.LogError("[Ski] No lift areas."); yield break; }
                    var a = areas[Math.Min(index, areas.Count - 1)];
                    var m = a.Mirror;
                    (ex, ez) = bottom ? a.At(-1.0, m * 1.0) : a.At(-1.0, m * 1.2);
                    eh = bottom ? .55 : .5;
                    (tx, tz) = bottom ? a.At(-.05, m * .22) : a.At(-.05, m * .2);
                    th = .06;
                    (sx, sz) = bottom ? a.At(-.6, m * .62) : a.At(-.45, m * .75);
                    what = $"lift {a.Route} {(bottom ? "bottom" : "top")}: {string.Join(", ", a.Pieces.ConvertAll(p => p.Kind.ToString()))}, {a.Dropped} left out";
                    break;
                }
                default:
                {
                    var level = name == "buried" ? BuriedCabins.Level.Under : BuriedCabins.Level.ToTheEaves;
                    var list = w.Burials.FindAll(b => b.Level == level);
                    if (list.Count == 0) { Debug.LogError($"[Ski] No cabin {level}."); yield break; }
                    var b = list[Math.Min(index, list.Count - 1)];
                    var out_ = b.HalfX + BuriedCabins.Flat + b.Reach;
                    (ex, ez) = b.World(out_ + .7, b.HalfZ + .5);
                    eh = .42;
                    tx = b.X; tz = b.Z; th = .04;
                    (sx, sz) = b.World(out_ + .2, -b.HalfZ - .45);
                    what = $"cabin {b.Cabin} {b.Level}";
                    break;
                }
            }
            var s = game.Session;
            var heading = Math.Atan2(tx - sx, tz - sz);
            s.Spawn(sx, sz, heading, 0);
            s.Controls.Reset();
            game.FixedDt = 1e-9;
            // Never under the snow between: the eye stands that high over the higher of its own ground and the target's.
            var eye = new Ski.Sim.Ride.V3(ex, Math.Max(ground.SurfaceY(ex, ez), ground.SurfaceY(tx, tz)) + eh, ez);
            var target = new Ski.Sim.Ride.V3(tx, ground.SurfaceY(tx, tz) + th, tz);
            game.ShotCamera = (eye, target);
            game.Chase.Snap(s.WorldPosition());
            start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            for (var i = 0; i < 20; i++) yield return null;
            Debug.Log($"[Ski] Dress shot {name}: {what}.");
        }

        /// <summary>No tree or other crag near the line from the eye back to the rock.</summary>
        static bool Open(Ski.Sim.World.WorldResult w, Crag c, double ox, double oz, double back)
        {
            for (var d = c.Radius; d <= back + .2; d += .08)
            {
                double x = c.X + ox * d, z = c.Z + oz * d;
                foreach (var t in w.Trees) if (!t.Debris && Math.Abs(t.X - x) < .2 && Math.Abs(t.Z - z) < .2) return false;
                foreach (var o in w.Crags) if (o != c && Crags.Covers(new System.Collections.Generic.List<Crag> { o }, x, z, .1)) return false;
            }
            return true;
        }

        static double Biggest(Crag c)
        {
            double most = 0;
            foreach (var p in c.Pieces) most = Math.Max(most, p.Height);
            return most;
        }
    }
}
