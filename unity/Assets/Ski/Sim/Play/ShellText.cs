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
            "←/→ turn toward that side of the screen · Shift or ↓ with them to slide and check speed · ↓ alone when slow: pole push · ↑ tuck; from a standstill hold ↑ to hike up the hill (←/→ aim) · hold Space, let go to pop · in the air ←/→ spin, ↑/↓ flip · 1 2 3 skis · B plant a beacon, R restart there (Shift+B removes it) · T summit · F feel · N night and back · M sound.";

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

        /// <summary>The phone's first-run card (beyond the web game): the web's how-to, plus the two-thumb crouch and where
        /// the menu is, for a phone held upright with nothing else on the screen.</summary>
        public static readonly (string bold, string rest)[] PhoneHowTo =
        {
            ("Hold a side", " to turn, pull it out to turn harder"), ("Drag down", " to slide and check speed"),
            ("Hold both thumbs", " to charge a jump, let go to launch"), ("One thumb first", " to push off a leg and spin"),
            ("Both thumbs down", " when slow: pole push"), ("Push a thumb up", " when stopped: hike uphill"),
            ("", "In the air: pull to turn or flip, hold still to stop"), ("Pause, top left:", " the map, skis, settings"),
            ("Top right:", " the beacon marks your spot, the skis swap skis"), ("Signs at the bottom:", " tap one to go there"),
        };

        /// <summary>What planting, not planting and removing a beacon say: the web's keys, or the phone's buttons.</summary>
        public static string BeaconPlanted(bool phone) => phone ? "Beacon left here" : "Beacon planted · R restarts here · Shift+B removes it";
        public static string BeaconNeedsSnow(bool phone) => phone ? "Land first, then leave a beacon" : "Plant a beacon while standing on snow";
        public static string BeaconRemoved(bool phone) => phone ? "Beacon removed" : "Beacon removed · R restarts at the last landmark";

        /// <summary>All a fall says: how to get up from it.</summary>
        public static string StandUp(bool phone) => phone ? "Tap to stand up" : "Space to stand up";

        /// <summary>Asked before the first run is ever sent. It says all that is sent, and the privacy policy says the same.</summary>
        public const string ShareAsk = "Everyone skis the same mountain. If you share, the lines you ski are sent without your name, and other players can ski on them. You can change this in Settings.";

        /// <summary>The same moves on the menu's How to ski sheet: what you want, and how.</summary>
        public static readonly (string what, string how, string icon)[] PhoneMoves =
        {
            ("TURN", "Hold a side. Pull it out to turn harder", "turn"), ("SLOW DOWN", "Drag that thumb down", "slow"), ("JUMP", "Hold both thumbs, then let go. One first spins you", "jump"),
            ("IN THE AIR", "Pull to turn or flip. Hold still to stop turning", "spin"), ("GET MOVING", "Drag both thumbs down", "push"), ("CLIMB", "Stopped, hold a thumb up", "climb"),
            ("TRY A LINE AGAIN", "Leave a beacon, tap the arrow", "beacon"),
        };

        /// <summary>What a ski is for, in a line.</summary>
        public static string SkiFor(string skiId) => skiId switch
        {
            "race" => "Clean carves on groomed snow make speed. Sinks in powder",
            "allMountain" => "Steady everywhere, best at speed",
            "powder" => "Link even turns in deep snow and they bounce",
            _ => "",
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
