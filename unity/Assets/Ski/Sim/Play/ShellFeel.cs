using System;
using System.Collections.Generic;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// feel-panel.js without the DOM: the feel numbers kept as the web keeps them in localStorage
    /// (<c>ski-feel-v2</c>: <c>{ v: 2, feel: { key: value, ...only what differs from default }, ski, savedAt }</c>), the
    /// slider's snapping to its step, and resetting. The game saves the same shape as JSON in persistentDataPath.
    /// </summary>
    public static class ShellFeel
    {
        public const string Store = "ski-feel-v2";
        public const int Version = 2;

        /// <summary>Whether a number differs from its default (the panel's yellow, changed row).</summary>
        public static bool Changed(Feel feel, FeelDef d) => d.Get(feel) != d.V;

        /// <summary>A range input's value: snapped to min + k·step inside [min, max], as the number it would parse as.</summary>
        public static double Snap(FeelDef d, double value)
        {
            if (double.IsNaN(value)) return d.V;
            var k = Math.Round((value - d.Min) / d.Step);
            var v = Math.Max(d.Min, Math.Min(d.Max, d.Min + k * d.Step));
            // 0.002 + 25 × 0.0005 is 0.014500000000000001; the slider's own value parses as 0.0145.
            return Math.Round(v, 6);
        }

        /// <summary>feel-panel.js set: one number, from the panel.</summary>
        public static void Set(Feel feel, FeelDef d, double value) => d.Set(feel, value);

        /// <summary>Reset all: every number back to feel.mjs's default.</summary>
        public static void Reset(Feel feel)
        {
            foreach (var d in Feel.Table) d.Set(feel, d.V);
        }

        public static int CountChanged(Feel feel)
        {
            var n = 0;
            foreach (var d in Feel.Table) if (Changed(feel, d)) n++;
            return n;
        }

        /// <summary>persist(): what is written, only the numbers that differ from their defaults.</summary>
        public static Dictionary<string, object> Save(Feel feel, string ski, double savedAtMs)
        {
            var changed = new Dictionary<string, object>();
            foreach (var d in Feel.Table)
                if (Changed(feel, d)) changed[d.Key] = d.Get(feel);
            return new Dictionary<string, object> { ["v"] = (double)Version, ["feel"] = changed, ["ski"] = ski, ["savedAt"] = savedAtMs };
        }

        /// <summary>
        /// What was saved, laid over the defaults: numbers of the same version, known keys and finite values only (as
        /// the panel takes a remote save). Returns the ski to ride, the default if none or an unknown one was saved.
        /// </summary>
        public static string Load(Dictionary<string, object> saved, Feel into)
        {
            Reset(into);
            if (saved == null) return Skis.DefaultSki;
            if (saved.TryGetValue("v", out var v) && v is double version && version != Version) return Skis.DefaultSki;
            if (saved.TryGetValue("feel", out var f) && f is Dictionary<string, object> feel)
                foreach (var pair in feel)
                {
                    var d = Feel.Find(pair.Key);
                    if (d == null || pair.Value is not double value || double.IsNaN(value) || double.IsInfinity(value)) continue;
                    d.Set(into, value);
                }
            var ski = saved.TryGetValue("ski", out var s) ? s as string : null;
            return ski != null && Array.IndexOf(Skis.Ids, ski) >= 0 ? ski : Skis.DefaultSki;
        }

        /// <summary>Copy: what differs from the defaults, as JSON (feel-panel.js's Copy button).</summary>
        public static string Copy(Feel feel, string ski)
        {
            var changed = new Dictionary<string, object>();
            foreach (var d in Feel.Table)
                if (Changed(feel, d)) changed[d.Key] = d.Get(feel);
            return Json.Write(new Dictionary<string, object> { ["ski"] = ski, ["feel"] = changed });
        }

        /// <summary>FEEL_GROUPS: the groups in the order their first number appears in feel.mjs.</summary>
        public static List<string> Groups()
        {
            var groups = new List<string>();
            foreach (var d in Feel.Table)
                if (!groups.Contains(d.Group)) groups.Add(d.Group);
            return groups;
        }

        /// <summary>The groups the panel opens with.</summary>
        public static bool OpenAtFirst(string group) => group == "Speed" || group == "Turn";
    }
}
