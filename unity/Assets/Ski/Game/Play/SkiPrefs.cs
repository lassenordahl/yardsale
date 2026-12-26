using System.Collections.Generic;
using System.IO;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>What the web game keeps in localStorage, as JSON in persistentDataPath: the camera sliders, the beacon
    /// per seed, the Mountain size and the feel panel (ski-feel-v2).</summary>
    public static class SkiPrefs
    {
        static string PathFor(string name) => System.IO.Path.Combine(Application.persistentDataPath, name + ".json");

        static Dictionary<string, object> Read(string name)
        {
            try
            {
                var path = PathFor(name);
                return File.Exists(path) ? Json.Parse(File.ReadAllText(path)) as Dictionary<string, object> : null;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Ski] Ignoring unreadable {name}.json: {e.Message}");
                return null;
            }
        }

        static void Write(string name, object value)
        {
            try { File.WriteAllText(PathFor(name), Json.Write(value)); }
            catch (System.Exception e) { Debug.LogWarning($"[Ski] Could not save {name}.json: {e.Message}"); }
        }

        /// <summary>Where the camera sliders are kept. Version 2 (playtest 2) came with new defaults (a wider lens, the
        /// camera closer): what an install saved under the old key held the old defaults, so it is left behind.</summary>
        static string CameraStore => MobileTier.Phone ? "ski-camera-phone-v3" : "ski-camera-v2"; // v3: playtest 3 came closer

        /// <summary>The camera nobody has touched. view.js SKI_DISTANCE holds a phone twice as close as a desktop (5.5, not
        /// 11); playtest 3 brought it closer still (<see cref="CameraSettings.PhoneMid"/>).</summary>
        public static CameraSettings DefaultCamera()
        {
            var cam = new CameraSettings();
            if (MobileTier.Phone) cam.Distance = CameraSettings.PhoneDistance(CameraSettings.PhoneClose);
            return cam;
        }

        public static CameraSettings LoadCamera()
        {
            var cam = DefaultCamera();
            var kept = Read(CameraStore);
            if (kept == null) return cam;
            cam.Tilt = Json.Num(kept, "tilt", cam.Tilt);
            cam.Orbit = Json.Num(kept, "orbit", cam.Orbit);
            cam.Lens = Json.Num(kept, "lens", cam.Lens);
            cam.High = Json.Num(kept, "high", cam.High);
            cam.Distance = Json.Num(kept, "distance", cam.Distance);
            cam.Clamp();
            return cam;
        }

        public static void SaveCamera(CameraSettings cam)
        {
            if (Keep) SaveCameraNow(cam);
        }

        static void SaveCameraNow(CameraSettings cam) => Write(CameraStore, new Dictionary<string, object>
        {
            ["tilt"] = cam.Tilt, ["orbit"] = cam.Orbit, ["lens"] = cam.Lens, ["high"] = cam.High, ["distance"] = cam.Distance,
        });

        /// <summary>view.js 'ski-time': the hour last chosen, or the fallback.</summary>
        public static double LoadTime(double fallback)
        {
            var kept = Read("ski-time");
            var h = kept == null ? fallback : Json.Num(kept, "hour", fallback);
            return h >= 0 && h <= 24 ? h : fallback;
        }

        public static void SaveTime(double hour) { if (Keep) Write("ski-time", new Dictionary<string, object> { ["hour"] = hour }); }

        /// <summary>The phone's sign style (<see cref="MenuTheme"/>). A capture's is <c>-ski-signs N</c>.</summary>
        public static int LoadSigns()
        {
            var said = LaunchArgs.Int("-ski-signs", -1);
            if (said >= 0) return MenuTheme.Clamp(said);
            var kept = ShotCapture.Requested ? null : Read("ski-signs");
            return kept == null ? 0 : MenuTheme.Clamp((int)Json.Num(kept, "style", 0));
        }

        public static void SaveSigns(int style) { if (Keep) Write("ski-signs", new Dictionary<string, object> { ["style"] = (double)style }); }

        /// <summary>How strong the phone's taps are, 0 (off) to 1.</summary>
        public static float LoadHaptics()
        {
            var kept = Read("ski-haptics");
            return kept == null ? 1 : Mathf.Clamp01((float)Json.Num(kept, "strength", 1));
        }

        public static void SaveHaptics(float strength) { if (Keep) Write("ski-haptics", new Dictionary<string, object> { ["strength"] = (double)strength }); }

        /// <summary>How loud the game is, 0 (off) to 1.</summary>
        public static float LoadSound()
        {
            var kept = Read("ski-sound");
            return kept == null ? 1 : Mathf.Clamp01((float)Json.Num(kept, "volume", 1));
        }

        public static void SaveSound(float volume) { if (Keep) Write("ski-sound", new Dictionary<string, object> { ["volume"] = (double)volume }); }

        /// <summary>Whether the skier's lines are sent for everyone to ski on; null until they have been asked.</summary>
        public static bool? LoadShareTracks()
        {
            var kept = Read("ski-share-tracks");
            return kept == null ? null : Json.Num(kept, "on", 0) != 0;
        }

        public static void SaveShareTracks(bool on) { if (Keep) Write("ski-share-tracks", new Dictionary<string, object> { ["on"] = on ? 1.0 : 0.0 }); }

        /// <summary>Off for captures and play tests: what they change is not kept.</summary>
        public static bool Keep = true;

        /// <summary>The feel numbers and the ski (feel-panel.js ski-feel-v2), laid over the defaults. Returns the ski.</summary>
        public static string LoadFeel(Feel into) => ShellFeel.Load(Read(ShellFeel.Store), into);

        public static void SaveFeel(Feel feel, string ski)
        {
            if (Keep) Write(ShellFeel.Store, ShellFeel.Save(feel, ski, System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        }

        /// <summary>view.js ski-size: the Mountain slider, 25 to 300 percent.</summary>
        public static double LoadSize()
        {
            var kept = Read("ski-size");
            var v = kept == null ? double.NaN : Json.Num(kept, "pct");
            return v >= 25 && v <= 300 ? v : 100;
        }

        public static void SaveSize(double pct)
        {
            if (Keep) Write("ski-size", new Dictionary<string, object> { ["pct"] = pct });
        }

        /// <summary>The phone's gesture card has been shown and put away once (it shows on the first run only).</summary>
        public static bool HowToSeen() => Read("ski-howto") != null;

        public static void SaveHowToSeen()
        {
            if (Keep) Write("ski-howto", new Dictionary<string, object> { ["seen"] = 1.0 });
        }

        public static V3? LoadBeacon(double seed)
        {
            var b = Read($"ski-beacon-{seed}");
            if (b == null) return null;
            var v = new V3(Json.Num(b, "x"), Json.Num(b, "y"), Json.Num(b, "z"));
            return double.IsNaN(v.X) || double.IsNaN(v.Y) || double.IsNaN(v.Z) ? null : v;
        }

        public static void SaveBeacon(double seed, V3? beacon)
        {
            if (beacon is { } b) Write($"ski-beacon-{seed}", new Dictionary<string, object> { ["x"] = b.X, ["y"] = b.Y, ["z"] = b.Z });
            else File.Delete(PathFor($"ski-beacon-{seed}"));
        }
    }
}
