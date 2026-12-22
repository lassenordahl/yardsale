using System;
using System.Globalization;
using System.Text;

namespace Ski.Sim.Play
{
    /// <summary>The shell's words: view.js's help line and hints, feel-panel.js's names and number format, skis.mjs's
    /// blurbs. Kept engine-free so the tests can hold them to the web's text.</summary>
    public static class ShellText
    {
        /// <summary>view.js updateModeUI, the ski help line.</summary>
        public const string Help =
            "←/→ turn toward that side of the screen · Shift or ↓ with them to slide and check speed · ↓ alone when slow: pole push · ↑ tuck; from a standstill hold ↑ to hike up the hill (←/→ aim) · hold Space, let go to pop · in the air ←/→ spin, ↑/↓ flip · 1 2 3 skis · B plant a beacon, R restart there (Shift+B removes it) · T summit · F feel · N night and back.";

        /// <summary>Beyond the web game: the help line for the phone's on-screen controls.</summary>
        public const string PhoneHelp =
            "◀ ▶ turn toward that side of the screen, spin in the air · hold JUMP to crouch, let go to pop · TUCK for speed; from a standstill, hike up the hill · SLIDE with a side to check speed, alone when slow to push · TUCK or SLIDE in the air to flip · VIEWS drops you somewhere else · RETRY restarts the course · LIFT goes to the summit.";

        /// <summary>view.js updateHud's hike line, keyboard and phone.</summary>
        public static string Hike(bool hiking, bool phone) => hiking
            ? phone ? "Hiking · hold a side to aim · let go to stop" : "Hiking · ←/→ aim · let go of ↑ to stop"
            : phone ? "Push a thumb up and hold to hike uphill" : "Hold ↑ to hike uphill";

        /// <summary>view.js's phone how-to card, line by line (bold part, rest).</summary>
        public static readonly (string bold, string rest)[] HowTo =
        {
            ("Hold a side", " to turn that way"), ("Drag down", " to slide and check speed"),
            ("Flick up", " to jump: both thumbs straight, one to spin"), ("Both thumbs down", " when slow: pole push"),
            ("Push a thumb up", " when stopped: hike uphill"), ("", "In the air: press a side to spin, drag to flip"),
        };

        /// <summary>Beyond the web game: the same first-run card for the phone's on-screen controls.</summary>
        public static readonly (string bold, string rest)[] PhoneHowTo =
        {
            ("Hold ◀ or ▶", " to turn that way"), ("SLIDE", " with a side to check speed"), ("Hold JUMP", ", let go to pop"),
            ("TUCK", " to go fast, or to hike when stopped"), ("", "In the air: ◀ ▶ to spin, TUCK or SLIDE to flip"),
        };

        /// <summary>skis.mjs blurbs (SkiDef has no blurb: the card is the shell's).</summary>
        public static string Blurb(string skiId) => skiId switch
        {
            "race" => "Short, narrow, full camber. A 12 m sidecut laid right over: quick, tight arcs that grip groomed snow hardest of all. Sinks in anything soft.",
            "allMountain" => "Damp and strong with some tip rocker. Does everything; best at speed through chopped snow.",
            "powder" => "Wide, light, rockered twin mounted near centre. Floats and slashes; washes out on hard snow.",
            _ => "",
        };

        /// <summary>feel-panel.js words: <c>key.replace(/([A-Z])/g, ' $1').replace(/ Deg$/, ' °').toLowerCase()</c>.</summary>
        public static string Words(string key)
        {
            var b = new StringBuilder(key.Length + 6);
            foreach (var c in key)
            {
                if (c >= 'A' && c <= 'Z') b.Append(' ');
                b.Append(c);
            }
            var s = b.ToString();
            if (s.EndsWith(" Deg", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 4) + " °";
            return s.ToLowerInvariant();
        }

        /// <summary>feel-panel.js fmt: <c>v.toFixed(max(0, min(4, -floor(log10(step)))))</c>.</summary>
        public static string Fmt(double v, double step)
        {
            // JS toFixed rounds a tie away from zero (12.25 → "12.3"); .NET's "F" rounds it to even.
            var digits = Decimals(step);
            var rounded = Math.Round((decimal)v, digits, MidpointRounding.AwayFromZero);
            return rounded.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        public static int Decimals(double step) => Math.Max(0, Math.Min(4, -(int)Math.Floor(Math.Log10(step))));

        /// <summary>view.js showSize: "100% · 1.3 km".</summary>
        public static string Size(double pct, double baseRadiusFull) =>
            $"{JsMath.Round(pct)}% · {(baseRadiusFull * pct / 100 / Units.Metre / 1000).ToString("F1", CultureInfo.InvariantCulture)} km";

        /// <summary>view.js showCamera: degrees for tilt, orbit and lens; two places for height.</summary>
        public static string Camera(string key, double v) => key == "high"
            ? v.ToString("F2", CultureInfo.InvariantCulture)
            : JsMath.Round(v).ToString(CultureInfo.InvariantCulture) + "°";

        public static string Upper(string s) => s?.ToUpperInvariant();
    }
}
