using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Screenshot-and-quit: <c>-ski-capture &lt;shot&gt; -ski-capture-out &lt;dir&gt;</c> builds the shot's scene, waits for it
    /// to settle, writes <c>&lt;shot&gt;.png</c>, <c>console.txt</c> and <c>done.txt</c>, and quits (exit 1 on logged errors).
    /// Shots register themselves in <see cref="Shots"/>; tools/capture.py launches the player with these flags.
    /// </summary>
    public sealed class ShotCapture : MonoBehaviour
    {
        public const string Flag = "-ski-capture";
        public const string OutFlag = "-ski-capture-out";

        /// <summary>A shot: sets the scene up (may take frames), then says how many frames to let it settle.</summary>
        public delegate IEnumerator Setup(ShotCapture capture);

        public static readonly Dictionary<string, Setup> Shots = new()
        {
            ["empty"] = _ => Empty(),
            ["terrain"] = _ => TerrainOverview(),
            ["midrun"] = _ => MidRun(),
            ["landmark"] = _ => Landmark(),
            ["places"] = c => Places(c),
            ["tour"] = c => Tour(c),
            ["resort"] = c => Resort(c),
            ["perf"] = c => PerfTrace.Run(c.Output),
        };

        public static bool Requested => LaunchArgs.Has(Flag);
        public static string ShotName => LaunchArgs.Value(Flag, "empty");

        public string Output { get; private set; }
        public int Errors { get; private set; }
        readonly StringBuilder console = new();

        public static void Run()
        {
            var capture = new GameObject("Shot Capture").AddComponent<ShotCapture>();
            DontDestroyOnLoad(capture.gameObject);
            capture.Output = Path.GetFullPath(LaunchArgs.Value(OutFlag, Path.Combine(Application.persistentDataPath, "Captures")));
        }

        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;

        void Log(string message, string stack, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert) Errors++;
            if (type != LogType.Log) console.Append(type).Append(": ").AppendLine(message);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Output);
            Stage.Build();
            var name = ShotName;
            if (!Shots.TryGetValue(name, out var setup))
            {
                Debug.LogError($"Unknown shot {name}. Known: {string.Join(", ", Shots.Keys)}");
                Finish("unknown shot");
                yield break;
            }
            yield return setup(this);
            for (var i = 0; i < 10; i++) yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(Output, name + ".png"));
            yield return null;
            yield return null;
            Finish("captured");
        }

        static IEnumerator Empty()
        {
            yield return null;
        }

        /// <summary>
        /// The skier mid-run on seed 178: dropped at the summit, eight seconds of linked turns at a fixed 1/60 s step
        /// (the same frames every time), then held there until the tiles round the camera are in.
        /// </summary>
        static IEnumerator MidRun()
        {
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            game.Input = new ScriptedSkiInput
            {
                Script = f => (f / 90) % 2 == 0 ? new Ski.Sim.Play.HeldKeys { Left = true } : new Ski.Sim.Play.HeldKeys { Right = true },
            };
            // -ski-slide <frame>: hold Shift from then on (a hockey stop), to see the snow the skis throw.
            var slideAt = (int)LaunchArgs.Float("-ski-slide", -1);
            if (slideAt >= 0)
            {
                var turns = ((ScriptedSkiInput)game.Input).Script;
                ((ScriptedSkiInput)game.Input).Script = f => f >= slideAt ? new Ski.Sim.Play.HeldKeys { Shift = true, Left = true } : turns(f);
            }
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 200) yield return null;
            // Closer than the web's default chase (11 units) so the skier is more than a speck.
            // -ski-cam-dist (mountain units), -ski-cam-tilt, -ski-cam-orbit (degrees) and -ski-frames move it for close looks.
            if (game.Ready)
            {
                // -ski-drop <landmark>: start there instead of the summit (view.js landmark drops).
                var drop = LaunchArgs.Value("-ski-drop", null);
                if (drop != null) game.Session.Drop(drop);
                // -ski-tree <m/s>: straight down into the nearest big tree at that speed, to see a tree crash.
                if (LaunchArgs.Has("-ski-tree")) AimAtTree(game, LaunchArgs.Float("-ski-tree", 12));
                // -ski-lake: from the shore into open water, to see a body go in.
                if (LaunchArgs.Has("-ski-lake")) OverWater(game);
                game.Chase.Cam.Distance = LaunchArgs.Float("-ski-cam-dist", 2.5f);
                game.Chase.Cam.Tilt = LaunchArgs.Float("-ski-cam-tilt", (float)game.Chase.Cam.Tilt);
                game.Chase.Cam.Orbit = LaunchArgs.Float("-ski-cam-orbit", (float)game.Chase.Cam.Orbit);
            }
            var frames = (int)LaunchArgs.Float("-ski-frames", 480);
            // -ski-crash <frame>: go down then (-ski-crash-reason edge|backslap|tree|..., -ski-yardsale), to see the ragdoll.
            var crashAt = (int)LaunchArgs.Float("-ski-crash", -1);
            var reason = LaunchArgs.Value("-ski-crash-reason", "edge");
            var yardsale = LaunchArgs.Has("-ski-yardsale");
            var standAt = (int)LaunchArgs.Float("-ski-standup", -1); // -ski-standup <frame>: back on the skis then
            while (game.Ready && game.Frames < frames)
            {
                if (crashAt >= 0 && game.Frames >= crashAt && !game.Session.WipedOut)
                {
                    game.Session.Wipeout(reason, yardsale);
                    crashAt = -1;
                }
                if (standAt >= 0 && game.Frames >= standAt && game.Session.WipedOut)
                {
                    game.Session.StandUp();
                    standAt = -1;
                }
                yield return null;
            }
            game.FixedDt = 1e-9; // hold the skier still while the picture catches up
            game.Input = new ScriptedSkiInput();
            start = Time.realtimeSinceStartup;
            while (!(game.Mountain.TilesReady && game.SharedSettled) && Time.realtimeSinceStartup - start < 200) yield return null;
            var s = game.Session;
            Debug.Log($"[Ski] Mid-run shot: {s.S.Speed:0.0} m/s, {s.SnowType()}, {s.DistanceM:0} m, wiped out {s.WipedOut}, {game.Mountain.Tiles.Live} tiles, spray {s.Spray?.Spray.Count ?? -1} in the air.");
            if (s.WipedOut)
            {
                var p = s.WorldPosition();
                Debug.Log($"[Ski] Ragdoll: holding {game.Ragdoll.Holding}, pelvis {(p.Y - s.Ground.SurfaceY(p.X, p.Z)) / Ski.Sim.Units.Metre:0.00} m above the snow.");
            }
        }

        static void OverWater(SkiGame game)
        {
            var g = game.Session.Ground;
            foreach (var pond in g.World.Ponds.List)
            {
                if (g.WaterAt(pond.X, pond.Z, out _) != Ski.Sim.World.Ponds.Water.Open) continue;
                // From the shore above it, so the body is posed and its ground sampled before the water takes it.
                double r = Ski.Sim.JsMath.Hypot(pond.X, pond.Z), k = pond.R * 1.4 / r;
                game.Session.Spawn(pond.X - pond.X * k, pond.Z - pond.Z * k, System.Math.Atan2(pond.X, pond.Z), 3);
                game.Chase.Snap(game.Session.WorldPosition());
                game.Input = new ScriptedSkiInput();
                return;
            }
            Debug.LogError("[Ski] No open water on this mountain.");
        }

        static void AimAtTree(SkiGame game, float speed)
        {
            const double M = Ski.Sim.Units.Metre;
            var s = game.Session;
            var wp = s.WorldPosition();
            Ski.Sim.World.Tree best = default;
            var bestD = double.MaxValue;
            foreach (var group in s.Ground.Groves.Map.Values)
                foreach (var t in group)
                {
                    if (t.Debris || t.H < 4 * M) continue;
                    var d = (t.X - wp.X) * (t.X - wp.X) + (t.Z - wp.Z) * (t.Z - wp.Z);
                    if (d < bestD) { bestD = d; best = t; }
                }
            var groups = 0; var total = 0; var tall = 0;
            foreach (var group in s.Ground.Groves.Map.Values) { groups++; total += group.Length; foreach (var t in group) if (t.H >= 4 * M) tall++; }
            Debug.Log($"[Ski] Trees: {groups} groups, {total} trees, {tall} tall.");
            var h = s.Ground.DownhillHeadingAt(best.X, best.Z);
            double back = 5 * M;
            s.Spawn(best.X - System.Math.Sin(h) * back, best.Z - System.Math.Cos(h) * back, h, speed / 1.6);
            game.Input = new ScriptedSkiInput();
            Debug.Log($"[Ski] Aimed at a {best.H / M:0} m tree at {speed:0} m/s.");
        }

        /// <summary>
        /// Looking down on a landmark of the world (<c>-ski-at Park</c>, Pond, Ramp, Lifts, Chute ...; the names in
        /// WorldResult.Landmarks), from <c>-ski-cam-dist</c> metres (default 120) to the south, <c>-ski-cam-tilt</c>
        /// degrees down (default 50). <c>-ski-hour</c> is kept for the look shots.
        /// </summary>
        static IEnumerator Landmark()
        {
            var mountain = Mountain.Build(LaunchArgs.Float("-ski-seed", 178));
            mountain.Radius = 12;
            while (!mountain.Core.Ready)
            {
                if (mountain.Core.Failure != null) yield break;
                yield return null;
            }
            var name = LaunchArgs.Value("-ski-at", "Park");
            if (!mountain.Core.World.Landmarks.TryGetValue(name, out var at) || at == null)
            {
                Debug.LogError($"[Ski] Landmark shot: no landmark {name}. Known: {string.Join(", ", mountain.Core.World.Landmarks.Keys)}");
                yield break;
            }
            var (x, z) = at.Value;
            var target = SceneUnits.Point(x, mountain.Core.World.Surface(x, z), z);
            mountain.Focus = target;
            float distance = LaunchArgs.Float("-ski-cam-dist", 120), tilt = LaunchArgs.Float("-ski-cam-tilt", 50) * Mathf.Deg2Rad;
            var camera = Stage.Camera;
            camera.fieldOfView = 40;
            camera.transform.position = target + new Vector3(0, distance * Mathf.Sin(tilt), -distance * Mathf.Cos(tilt));
            camera.transform.LookAt(target);
            var start = Time.realtimeSinceStartup;
            while (!mountain.TilesReady && Time.realtimeSinceStartup - start < 200) yield return null;
            for (var i = 0; i < 30; i++) yield return null; // the forest and resort come up the frame after the core
            Debug.Log($"[Ski] Landmark shot: {name} at ({x:0.00}, {z:0.00}).");
        }

        /// <summary>
        /// Skied into: from the top of one of each kind of place (<c>-ski-nth</c>) down through it, linking turns for
        /// <c>-ski-frames</c> steps, a picture each as the player sees it.
        /// </summary>
        static IEnumerator Tour(ShotCapture capture)
        {
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            game.FixedDt = 1.0 / 60;
            var start = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - start < 90) yield return null;
            var country = game.Session.Ground.World.Country;
            var nth = (int)LaunchArgs.Float("-ski-nth", 0);
            var frames = (int)LaunchArgs.Float("-ski-frames", 200);
            if (LaunchArgs.Has("-ski-cam-dist")) game.Chase.Cam.Distance = LaunchArgs.Float("-ski-cam-dist", 5);
            foreach (Ski.Sim.World.PlaceKind kind in System.Enum.GetValues(typeof(Ski.Sim.World.PlaceKind)))
            {
                var all = country.Places.FindAll(p => p.Kind == kind);
                var place = all[nth % all.Count];
                var (x, z) = Ski.Sim.World.Country.StartOf(place);
                game.FixedDt = 1.0 / 60;
                game.Session.Spawn(x, z, System.Math.Atan2(place.Dx, place.Dz), 4.5);
                game.Chase.Snap(game.Session.WorldPosition());
                var from = game.Frames;
                game.Input = new ScriptedSkiInput { Script = f => ((f - from) / 40) % 2 == 0 ? new Ski.Sim.Play.HeldKeys { Left = true } : new Ski.Sim.Play.HeldKeys { Right = true } };
                while (game.Frames - from < frames) yield return null;
                var s = game.Session;
                Debug.Log($"[Ski] Tour: {kind} {place.Index}, {s.S.Speed:0.0} m/s, {s.SnowType()}, {s.DistanceM:0} m, wiped out {s.WipedOut}.");
                game.FixedDt = 1e-9;
                start = Time.realtimeSinceStartup;
                while ((!game.Mountain.TilesReady || game.Mountain.Countryside == null || !game.Mountain.Countryside.Ready) && Time.realtimeSinceStartup - start < 20) yield return null;
                for (var i = 0; i < 8; i++) yield return null;
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(capture.Output, $"{(int)kind:00}-{kind}.png"));
                yield return null;
                yield return null;
            }
        }

        /// <summary>
        /// One of each kind of place on the lower mountain (<c>-ski-nth</c>: which of them, default the first), from the
        /// air below it, a picture each named after its kind; the last is a wide look at the hill round it. -ski-hour as ever.
        /// </summary>
        static IEnumerator Places(ShotCapture capture)
        {
            var mountain = Mountain.Build(LaunchArgs.Float("-ski-seed", 178));
            mountain.Radius = 9;
            while (!mountain.Core.Ready)
            {
                if (mountain.Core.Failure != null) yield break;
                yield return null;
            }
            var country = mountain.Core.World.Country;
            var camera = Stage.Camera;
            camera.fieldOfView = 40;
            var nth = (int)LaunchArgs.Float("-ski-nth", 0);
            IEnumerator Settle()
            {
                yield return null; // the tiles and places hear of the new focus
                yield return null;
                var start = Time.realtimeSinceStartup;
                while ((!mountain.TilesReady || mountain.Countryside == null || !mountain.Countryside.Ready) && Time.realtimeSinceStartup - start < 40) yield return null;
                for (var i = 0; i < 12; i++) yield return null;
            }
            foreach (Ski.Sim.World.PlaceKind kind in System.Enum.GetValues(typeof(Ski.Sim.World.PlaceKind)))
            {
                var all = country.Places.FindAll(p => p.Kind == kind);
                var place = all[nth % all.Count];
                var target = SceneUnits.Point(place.X, place.Y, place.Z);
                mountain.Focus = target;
                var down = new Vector3((float)place.Dx, 0, -(float)place.Dz);
                var side = Vector3.Cross(Vector3.up, down);
                var far = (float)place.Radius * 2.5f;
                camera.transform.position = target + (down * .85f + side * .3f + Vector3.up * .42f) * far;
                camera.transform.LookAt(target);
                yield return Settle();
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(capture.Output, $"{(int)kind:00}-{kind}.png"));
                yield return null;
                yield return null;
            }
            if (!LaunchArgs.Has("-ski-wide")) yield break;
            mountain.Radius = 34;
            var at = country.Places.Find(p => p.Kind == Ski.Sim.World.PlaceKind.Village);
            var here = SceneUnits.Point(at.X, at.Y, at.Z);
            mountain.Focus = here;
            var outward = new Vector3((float)at.Dx, 0, -(float)at.Dz);
            camera.transform.position = here + outward * 760 + Vector3.up * 330;
            camera.transform.LookAt(here + Vector3.up * 40);
            yield return Settle();
        }

        /// <summary>
        /// The whole resort: its villages from the air and from the snow front, the square, the car park, the road out through
        /// the forest, the summit and the range from two sides. -ski-only N takes one of them; -ski-hour as ever.
        /// </summary>
        static IEnumerator Resort(ShotCapture capture)
        {
            var mountain = Mountain.Build(LaunchArgs.Float("-ski-seed", 178));
            mountain.Radius = 14;
            while (!mountain.Core.Ready)
            {
                if (mountain.Core.Failure != null) yield break;
                yield return null;
            }
            var country = mountain.Core.World.Country;
            var camera = Stage.Camera;
            camera.fieldOfView = 50;
            Vector3 On(Ski.Sim.World.Place b, double s, double q, float up)
            {
                var (x, z) = b.At(s, q);
                return SceneUnits.Point(x, System.Math.Max(b.Y, country.Land.At(x, z)), z) + Vector3.up * up; // the survey is the workers'
            }
            Vector3 Road(double metres, double q, float up)
            {
                var p = country.Away.Line[System.Math.Min(country.Away.Line.Length - 1, (int)(metres * Ski.Sim.Units.Metre))];
                return SceneUnits.Point(p.X + q * Ski.Sim.Units.Metre * p.Dz, p.Y, p.Z - q * Ski.Sim.Units.Metre * p.Dx) + Vector3.up * up;
            }
            var home = country.Bases[0];
            var summit = mountain.Summit();
            var shots = new List<(string name, Vector3 from, Vector3 to, double radius)>
            {
                ("village", On(home, 210, 90, 95), On(home, 0, 0, 0), 22), ("front", On(home, -120, 25, 16), On(home, 10, 0, 4), 14), ("square", On(home, -36, 9, 3), On(home, 24, -4, 7), 14),
                ("parking", On(home, 118, -40, 14), On(home, 40, 30, 0), 14), ("away", Road(60, 6, 9), Road(260, 0, 0), 24), ("bend", Road(330, -7, 5), Road(480, 0, 1), 22),
                ("village2", On(country.Bases[2], 190, -80, 80), On(country.Bases[2], -20, 0, 0), 20),
                ("summit", summit + new Vector3(-120, 40, 100), summit + new Vector3(10, -14, 0), 16),
                ("range", summit + new Vector3(-1500, 60, 1100), summit + new Vector3(0, -330, 0), 110), ("range2", summit + new Vector3(1300, 160, -1300), summit + new Vector3(0, -330, 0), 110),
                ("crest", summit + new Vector3(-330, 60, 300), summit + new Vector3(0, -30, 0), 40), ("start", summit + new Vector3(16, 22, -16), summit + new Vector3(-26, 0, 26), 30),
                ("back", summit + new Vector3(300, 40, -330), summit + new Vector3(0, -40, 0), 40),
            };
            var only = (int)LaunchArgs.Float("-ski-only", -1);
            for (var k = 0; k < shots.Count; k++)
            {
                if (only >= 0 && k != only) continue;
                var (name, from, to, radius) = shots[k];
                mountain.Radius = radius;
                mountain.Focus = radius > 60 ? summit + (from - summit) * .3f : to;
                camera.farClipPlane = 9000;
                camera.transform.position = from;
                camera.transform.LookAt(to);
                yield return null;
                yield return null;
                var start = Time.realtimeSinceStartup;
                while ((!mountain.TilesReady || mountain.Countryside == null || !mountain.Countryside.Ready) && Time.realtimeSinceStartup - start < 45) yield return null;
                for (var i = 0; i < 12; i++) yield return null;
                Debug.Log($"[Ski] Resort: {name}, {Time.realtimeSinceStartup - start:0.0} s, {mountain.Countryside.Count} places up.");
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(capture.Output, $"{k:00}-{name}.png"));
                yield return null;
                yield return null;
            }
        }

        /// <summary>Seed 178 from the south-east, high, the core and its tiles in view.</summary>
        static IEnumerator TerrainOverview()
        {
            var mountain = Mountain.Build(LaunchArgs.Float("-ski-seed", 178));
            mountain.Radius = 40;
            while (!mountain.Core.Ready)
            {
                if (mountain.Core.Failure != null) yield break;
                yield return null;
            }
            var summit = mountain.Summit();
            mountain.Focus = summit;
            var camera = Stage.Camera;
            camera.fieldOfView = 40;
            // A diagnostic shot: a dark sky so the snow's silhouette and the tile ring read.
            camera.backgroundColor = new Color(0.16f, 0.2f, 0.27f);
            camera.transform.position = summit + new Vector3(500, 450, -1300);
            camera.transform.LookAt(summit + new Vector3(0, -250, 0));
            var start = Time.realtimeSinceStartup;
            while (!mountain.TilesReady && Time.realtimeSinceStartup - start < 90) yield return null;
            var took = Time.realtimeSinceStartup - start;
            if (!mountain.TilesReady) Debug.LogError($"[Ski] Terrain shot: tiles still streaming after {took:0} s.");
            Debug.Log($"[Ski] Terrain shot: summit {summit}, {mountain.Tiles.Live} tiles in {took:0.0} s.");
        }

        void Finish(string how)
        {
            File.WriteAllText(Path.Combine(Output, "console.txt"), console.ToString());
            File.WriteAllText(Path.Combine(Output, "done.txt"), how);
            Application.Quit(Errors == 0 && how == "captured" ? 0 : 1);
        }
    }
}
