using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ski.Sim;
using Ski.Sim.World;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// <c>trees</c>: a stand of trees close by, to judge how they are painted (<c>-ski-trees N</c> picks the style,
    /// <c>-ski-form N</c> the form looked for, <c>-ski-cam-dist</c> in tree heights). <c>trailmap</c>: the whole mountain as
    /// the trail map sees it, from across the valley, with <c>map.json</c> beside it saying where the drops, runs,
    /// lifts and trees fall in the picture; tools/assets/trail_map.py paints the menu's map from the pair.
    /// </summary>
    public static class MapShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            ShotCapture.Shots["trees"] = _ => TreesShot();
            ShotCapture.Shots["treeoptions"] = c => TreeOptionsShot(c.Output);
            ShotCapture.Shots["treefade"] = c => TreeFadeShot(c.Output);
            ShotCapture.Shots["trailmap"] = c => TrailMap(c.Output);
        }

        static IEnumerator Raise(Action<Mountain> up, double radius)
        {
            var mountain = Mountain.Build(LaunchArgs.Float("-ski-seed", 178));
            mountain.Radius = radius;
            while (!mountain.Core.Ready)
            {
                if (mountain.Core.Failure != null) yield break;
                yield return null;
            }
            up(mountain);
        }

        static IEnumerator Settle(Mountain mountain)
        {
            var start = Time.realtimeSinceStartup;
            yield return null;
            while ((!mountain.TilesReady || mountain.Countryside == null || !mountain.Countryside.Ready) && Time.realtimeSinceStartup - start < 140) yield return null;
            for (var i = 0; i < 40; i++) yield return null; // the forest and resort come up the frame after the core
        }

        /// <summary><c>treeoptions</c>: every tree option (or <c>-ski-only 10,14</c>; 0 is the forest as it is) in the same stand, close by and as the game sees it.</summary>
        static IEnumerator TreeOptionsShot(string output)
        {
            yield return TreesShot();
            var forest = UnityEngine.Object.FindAnyObjectByType<Forest>();
            if (forest == null) yield break;
            var camera = Stage.Camera;
            var (at, from) = (stand, camera.transform.position);
            var only = LaunchArgs.Value("-ski-only", "");
            var styles = new List<int> { 0 };
            for (var i = 0; i < Ski.Sim.Trees.TreeOptions.Options * Ski.Sim.Trees.TreeOptions.Breeds; i++) styles.Add(Ski.Sim.Trees.TreeOptions.First + i);
            styles.Add((int)Ski.Sim.Trees.TreeStyle.Laden);
            styles.Add((int)Ski.Sim.Trees.TreeStyle.Wild);
            foreach (var style in styles)
            {
                if (only != "" && Array.IndexOf(only.Split(','), style.ToString()) < 0) continue;
                forest.Restyle((Ski.Sim.Trees.TreeStyle)style);
                while (!forest.Settled) yield return null;
                foreach (var (view, back) in new[] { ("close", 1f), ("ride", LaunchArgs.Float("-ski-ride-dist", 3.2f)) })
                {
                    camera.transform.position = at + (from - at) * back;
                    camera.transform.LookAt(at);
                    for (var i = 0; i < 4; i++) yield return null;
                    yield return HudShots.Picture(output, $"{style:00}-{view}");
                }
            }
        }

        /// <summary><c>treefade</c>: the skier stood up the hill from a tall tree, so the game's camera looks through it, then
        /// under it, then clear of it: <c>behind</c>, <c>under</c>, <c>clear</c>, and <c>fade-N</c> on the way out.</summary>
        static IEnumerator TreeFadeShot(string output)
        {
            SkiPrefs.Keep = false;
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            game.Input = new ScriptedSkiInput();
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 60) yield return null;
            if (!game.Ready) yield break;
            var w = game.Session.Ground.World;
            Ski.Sim.World.Tree best = default;
            var most = -1;
            foreach (var t in w.Trees)
            {
                if (t.Debris || t.H < .3 || t.Light < .6 || t.Z < 1 || t.Form != (TreeForm)LaunchArgs.Int("-ski-form", 0)) continue;
                var near = 0;
                foreach (var o in w.Trees) if (!o.Debris && Math.Abs(o.X - t.X) < .4 && Math.Abs(o.Z - t.Z) < .4) near++;
                if (near > most && near < 9) { most = near; best = t; }
            }
            if (most < 0) { Debug.LogError("[Ski] Tree fade shot: no tree."); yield break; }
            double far = JsMath.Hypot(best.X, best.Z), ux = -best.X / far, uz = -best.Z / far;
            void Stand(double up)
            {
                double x = best.X + ux * up, z = best.Z + uz * up;
                game.FixedDt = 1.0 / 60;
                game.Session.Spawn(x, z, Math.Atan2(-ux, -uz), 0);
                game.Session.Controls.Reset();
                game.FixedDt = 1e-9;
                game.Chase.Snap(game.Session.WorldPosition());
            }
            Stand(.6);
            start = Time.realtimeSinceStartup;
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - start < 60) yield return null;
            for (var i = 0; i < 60; i++) yield return null;
            yield return HudShots.Picture(output, "clear");
            Stand(.13);
            for (var i = 0; i < 4; i++)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output, $"fade-{i}.png"));
                yield return null;
                yield return null;
            }
            for (var i = 0; i < 90; i++) yield return null;
            yield return HudShots.Picture(output, "behind");
            Stand(.05);
            for (var i = 0; i < 90; i++) yield return null;
            yield return HudShots.Picture(output, "under");
        }

        static Vector3 stand;

        static IEnumerator TreesShot()
        {
            Mountain mountain = null;
            yield return Raise(m => mountain = m, 8);
            if (mountain == null) yield break;
            while (mountain.Forest == null) yield return null;
            var want = (TreeForm)LaunchArgs.Int("-ski-form", 0);
            Ski.Sim.World.Tree best = default;
            var most = -1;
            foreach (var grove in mountain.Groves.Map.Values)
                for (var i = 0; i < grove.Length; i += 3)
                {
                    var t = grove[i];
                    if (t.Form != want || t.Debris || t.H < .16 || t.Light < .6 || t.Z < 1) continue;
                    var near = 0;
                    foreach (var o in grove)
                        if (!o.Debris && Math.Abs(o.X - t.X) < .5 && Math.Abs(o.Z - t.Z) < .5) near++;
                    near = Math.Min(near, 14);
                    if (near > most) { most = near; best = t; }
                }
            if (most < 0) { Debug.LogError($"[Ski] Trees shot: no {want}."); yield break; }
            var at = SceneUnits.Point(best.X, best.Y + best.H * .42, best.Z);
            mountain.Focus = stand = at;
            var camera = Stage.Camera;
            float d = LaunchArgs.Float("-ski-cam-dist", 4) * (float)(best.H / Units.Metre), tilt = LaunchArgs.Float("-ski-cam-tilt", 32) * Mathf.Deg2Rad;
            var down = new Vector3(at.x, 0, at.z).normalized;
            camera.fieldOfView = 40;
            camera.nearClipPlane = .5f;
            camera.transform.position = at + down * (d * Mathf.Cos(tilt)) + Vector3.up * (d * Mathf.Sin(tilt));
            camera.transform.LookAt(at);
            yield return Settle(mountain);
            Debug.Log($"[Ski] Trees shot: {Forest.Style} {want}, {most} near, {best.H / Units.Metre:0} m tall.");
        }

        /// <summary>The shape of the mountain for the painter, which lights it from the picture's left (the game's own sun
        /// stands behind the eye here, and flattens it): two square grids of the snow, the whole of it and the summit
        /// finely, each its size and then x, y, z in scene metres (not a number where it is out of the picture).</summary>
        static void Relief(string path, Camera camera, Func<double, double, double> snow)
        {
            using var file = new BinaryWriter(File.Create(path));
            foreach (var (n, reach) in new[] { (760, 150.0), (500, 30.0) })
            {
                file.Write(n);
                var cell = 2 * reach / (n - 1);
                for (var j = 0; j < n; j++)
                    for (var i = 0; i < n; i++)
                    {
                        double x = i * cell - reach, z = j * cell - reach;
                        // A rough height (45 degrees down from the summit) is enough to know what is off to the side.
                        var near = camera.WorldToViewportPoint(SceneUnits.Point(x, -JsMath.Hypot(x, z) + snow(0, 0), z));
                        var seen = near.z > 90 && near.x > -.2f && near.x < 1.2f;
                        var p = seen ? SceneUnits.Point(x, snow(x, z), z) : new Vector3(float.NaN, float.NaN, float.NaN);
                        file.Write(p.x); file.Write(p.y); file.Write(p.z);
                    }
            }
        }

        static IEnumerator TrailMap(string output)
        {
            Mountain mountain = null;
            yield return Raise(m => mountain = m, LaunchArgs.Float("-ski-map-reach", 100));
            if (mountain == null) yield break;
            while (mountain.Forest == null) yield return null;
            var summit = mountain.Summit();
            // The painter puts each tree in itself, and needs to see the rock and snow behind them.
            mountain.Forest.enabled = LaunchArgs.Has("-ski-map-trees");
            var camera = Stage.Camera;
            float turn = LaunchArgs.Float("-ski-cam-turn", 0) * Mathf.Deg2Rad, back = LaunchArgs.Float("-ski-cam-dist", 1500), up = LaunchArgs.Float("-ski-cam-up", 250);
            camera.fieldOfView = LaunchArgs.Float("-ski-fov", 50);
            camera.farClipPlane = 9000;
            camera.transform.position = summit + new Vector3(Mathf.Sin(turn) * back, up, -Mathf.Cos(turn) * back);
            camera.transform.LookAt(summit + new Vector3(0, -LaunchArgs.Float("-ski-cam-look", 330), 0));
            camera.transform.position += camera.transform.right * LaunchArgs.Float("-ski-cam-side", 0);
            // Broader than life, as painted trail maps are.
            var lens = camera.projectionMatrix;
            lens.m00 *= LaunchArgs.Float("-ski-cam-wide", 1);
            camera.projectionMatrix = lens;
            // The side that is seen, all the way down it.
            mountain.Focus = summit + new Vector3(Mathf.Sin(turn), 0, -Mathf.Cos(turn)) * 750;
            yield return Settle(mountain);
            var w = mountain.Core.World;
            var eye = camera.transform.position;
            // Where a place falls in the picture (0..1, y down) and how many of the picture's heights a metre spans
            // there, or null when the mountain stands in front of it.
            // The snow as it is skied: the superpipe is laid over the world's own ground.
            // Below the resort, off a grid of it: the trees ask some millions of times whether they are seen.
            var skied = new Ski.Sim.Mountain.SkierGround(w, mountain.Core.Axis);
            const int cells = 700;
            const double reach = 150;
            var heights = new double[cells, cells];
            var peak = w.Surface(0, 0);
            var (tx, tz) = (Math.Sin(turn), Math.Cos(turn)); // the way to the eye: only that side is asked for
            var rows0 = 0;
            var asking = new System.Threading.Tasks.Task[8];
            for (var k = 0; k < asking.Length; k++)
                asking[k] = System.Threading.Tasks.Task.Run(() =>
                {
                    // A ground each: it keeps memos.
                    var mine = new Ski.Sim.Mountain.SkierGround(w, mountain.Core.Axis, new Ski.Sim.World.Groves(), mountain.Core.Powder);
                    for (var j = System.Threading.Interlocked.Increment(ref rows0) - 1; j < cells; j = System.Threading.Interlocked.Increment(ref rows0) - 1)
                        for (var i = 0; i < cells; i++)
                        {
                            double x = i * 2 * reach / (cells - 1) - reach, z = j * 2 * reach / (cells - 1) - reach, r = JsMath.Hypot(x, z);
                            heights[j, i] = r < reach && x * tx + z * tz > .25 * r ? mine.Bare(x, z) : peak - .65 * r;
                        }
                });
            while (!System.Threading.Tasks.Task.WhenAll(asking).IsCompleted) yield return null;
            double Below(double x, double z)
            {
                double u = Math.Min(cells - 1.001, Math.Max(0, (x + reach) / (2 * reach) * (cells - 1))), v = Math.Min(cells - 1.001, Math.Max(0, (z + reach) / (2 * reach) * (cells - 1)));
                int i = (int)u, j = (int)v;
                (u, v) = (u - i, v - j);
                return (heights[j, i] * (1 - u) + heights[j, i + 1] * u) * (1 - v) + (heights[j + 1, i] * (1 - u) + heights[j + 1, i + 1] * u) * v;
            }
            double Snow(double x, double z) => !skied.InCore(x, z) ? Below(x, z) : w.Pipe != null && w.Pipe.Surface(x, z, out var y, out _, out _) ? y : w.Surface(x, z);
            List<object> At(double x, double z, double lift, bool seen = false)
            {
                if (!skied.InCore(x, z) && x * tx + z * tz <= .25 * JsMath.Hypot(x, z)) return null; // round the back
                var p = SceneUnits.Point(x, Snow(x, z), z) + Vector3.up * (float)lift;
                var v = camera.WorldToViewportPoint(p);
                if (v.z <= 0 || v.x < -.05f || v.x > 1.05f || v.y < -.05f || v.y > 1.05f) return null;
                for (var i = 1; i < 60 && !seen; i++)
                {
                    var q = Vector3.Lerp(p, eye, i / 90f * i / 60f);
                    var (mx, _, mz) = SceneUnits.ToSim(q);
                    if (SceneUnits.Point(mx, Snow(mx, mz), mz).y > q.y + 4) return null;
                }
                var metre = 1 / (2 * v.z * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2));
                return new List<object> { Math.Round(v.x, 4), Math.Round(1 - v.y, 4), Math.Round(metre, 6) };
            }
            Relief(Path.Combine(output, "relief.bin"), camera, Snow);
            var pins = new Dictionary<string, object>();
            // A start round the back of the mountain is pinned where it would be seen through it.
            void Pin(string name, double x, double z)
            {
                var at = At(x, z, 6);
                if (at == null)
                {
                    var v = camera.WorldToViewportPoint(SceneUnits.Point(x, skied.Bare(x, z), z));
                    at = new List<object> { Math.Round(Mathf.Clamp(v.x, .08f, .92f), 4), Math.Round(1 - Mathf.Clamp(v.y, .1f, .9f), 4) };
                }
                pins[name] = new List<object> { Math.Clamp((double)at[0], .08, .92), Math.Clamp((double)at[1], .1, .9) };
            }
            foreach (var (name, x, z, _) in Ski.Sim.Play.SkiSession.Presets) if (w.Original || !w.Landmarks.ContainsKey(name)) Pin(name, x, z);
            foreach (var (name, spot) in w.Landmarks) if (spot is { } q) Pin(name, q.x, q.z);
            foreach (var (name, drop) in w.Drops) Pin(name, drop.X, drop.Z);
            var runs = new List<object>();
            foreach (var run in w.Runs)
            {
                var line = new List<object>();
                for (double d = 0; d < run.Length; d += .15) 
                {
                    var r = run.At(d);
                    var at = At(r.X, r.Z, 1);
                    // And its two edges there, so it is painted as wide as it is.
                    if (at != null)
                        foreach (var side in new[] { -1, 1 })
                            if (At(r.X + side * r.Dz * r.HalfWidth, r.Z - side * r.Dx * r.HalfWidth, 1) is { } edge) { at.Add(edge[0]); at.Add(edge[1]); }
                    line.Add(at);
                }
                runs.Add(line);
            }
            // The jump lines and village streets below the resort are its runs down there.
            foreach (var p in w.Country.Places)
            {
                if (p.Kind != PlaceKind.Jumps && p.Kind != PlaceKind.Village) continue;
                var line = new List<object>();
                double half = p.Kind == PlaceKind.Jumps ? 11 : 7, end = p.Radius - 6;
                for (var s = -end; s <= end; s += 3)
                {
                    var (x, z) = p.At(s, 0);
                    var at = At(x, z, 1);
                    if (at != null)
                        foreach (var side in new[] { -1, 1 })
                        {
                            var (ex, ez) = p.At(s, side * half);
                            if (At(ex, ez, 1) is { } edge) { at.Add(edge[0]); at.Add(edge[1]); }
                        }
                    line.Add(at);
                }
                runs.Add(line);
            }
            // And the trails: every one the resort has cut, down to its villages.
            foreach (var trail in w.Country.Trails.List)
            {
                if (trail.Road) continue;
                var line = new List<object>();
                for (var k = 0; k < trail.Line.Length; k += 2)
                {
                    var q = trail.Line[k];
                    var at = At(q.X, q.Z, 1);
                    if (at != null)
                        foreach (var side in new[] { -1, 1 })
                            if (At(q.X + side * q.Dz * trail.Half, q.Z - side * q.Dx * trail.Half, 1) is { } edge) { at.Add(edge[0]); at.Add(edge[1]); }
                    line.Add(at);
                }
                runs.Add(line);
            }
            var huts = new List<object>();
            foreach (var hut in w.Cabins.Concat(w.Country.Places.SelectMany(p => p.Huts))) if (At(hut[0], hut[1], 2) is { } at) huts.Add(at);
            var lifts = new List<object>();
            foreach (var route in w.Routes.Concat(w.Country.Lifts))
            {
                var line = new List<object>();
                foreach (var t in route) line.Add(At(t.X, t.Z, 10));
                lifts.Add(line);
            }
            var lakes = new List<object>();
            foreach (var tarn in w.Ponds.List.Concat(w.Country.Ponds.List))
            {
                var ring = new List<object>();
                foreach (var q in Ponds.ShoreRing(tarn, 1)) ring.Add(At(q.x, q.z, 1));
                lakes.Add(ring);
            }
            var pipe = new List<object>();
            if (pins.ContainsKey("Pipe"))
                foreach (var side in new[] { -1, 1 })
                {
                    var lip = new List<object>();
                    for (var v = Superpipe.EntryM; v <= Superpipe.LengthM - Superpipe.ExitM; v += 4) { var (x, z) = w.Pipe.World(side * Superpipe.LipHalf, v); lip.Add(At(x, z, 2, true)); }
                    pipe.Add(lip);
                }
            var trees = new List<object>();
            foreach (var grove in mountain.Groves.Map.Values)
                foreach (var t in grove)
                    if (!t.Debris && At(t.X, t.Z, 5) is { } at) { at.Add(Math.Round(t.H / Units.Metre, 1)); at.Add((double)(int)t.Form); trees.Add(at); }
            // The lens, row by row: scene metres to the picture's clip space.
            var see = camera.projectionMatrix * camera.worldToCameraMatrix;
            var rows = new List<object>();
            for (var k = 0; k < 16; k++) rows.Add((double)see[k / 4, k % 4]);
            File.WriteAllText(Path.Combine(output, "map.json"), Json.Write(new Dictionary<string, object> { ["lens"] = rows, ["pins"] = pins, ["runs"] = runs, ["lifts"] = lifts, ["lakes"] = lakes, ["pipe"] = pipe, ["huts"] = huts, ["trees"] = trees }));
            Debug.Log($"[Ski] Trail map: {pins.Count} pins, {trees.Count} trees, {runs.Count} runs, {mountain.Tiles.Live} tiles.");
        }
    }
}
