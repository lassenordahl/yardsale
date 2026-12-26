using System;

namespace Ski.Game
{
    /// <summary>Command-line flags of the player and of batch Editors.</summary>
    public static class LaunchArgs
    {
        public static bool Has(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;

        public static string Value(string flag, string fallback = null)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, flag);
            // "-70" is a value; "-ski-hour" is the next flag.
            if (index >= 0 && index + 1 < args.Length && (!args[index + 1].StartsWith("-") || Number(args[index + 1], out _))) return args[index + 1];
#if UNITY_IOS && !UNITY_EDITOR
            // Unity hands on no arguments here, but iOS itself puts "-name value" among the preferences for that one start.
            if (UnityEngine.Debug.isDebugBuild) return UnityEngine.PlayerPrefs.GetString(flag.Substring(1), fallback);
#endif
            return fallback;
        }

        public static int Int(string flag, int fallback) => int.TryParse(Value(flag), out var value) ? value : fallback;

        public static float Float(string flag, float fallback) => Number(Value(flag), out var value) ? value : fallback;

        static bool Number(string text, out float value) =>
            float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }
}
