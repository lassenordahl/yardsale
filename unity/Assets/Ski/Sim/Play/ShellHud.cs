using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// view.js updateHud, engine-free: what the HUD line, the hike hint, the trick name and the wipeout or finish card
    /// say, every 90 ms. Each text is rebuilt only when what it shows changed (a version number says so), so a HUD that
    /// is not changing makes no garbage. The adapter (SkiHud) copies the texts into its labels.
    /// </summary>
    public sealed class ShellHud
    {
        public enum CardKind { None, Wipeout, Finish }

        /// <summary>On a phone the hints speak of thumbs (view.js PHONE).</summary>
        public bool Phone;

        public string Top { get; private set; } = "";
        public string HikeText { get; private set; } = "";
        public bool HikeShown { get; private set; }
        public string Trick { get; private set; }
        public CardKind Card { get; private set; }
        public string CardTitle { get; private set; } = "";
        public string CardText { get; private set; } = "";
        /// <summary>When the card came up (view.js wipeoutShownAt / finishedAt), seconds.</summary>
        public double CardAt { get; private set; }

        /// <summary>The line's parts, for a HUD that draws them its own way (the phone's): km/h, the snow (SnowName), tuck 1
        /// and air 2 and so on, and metres to the bottom.</summary>
        public long Kmh => kmh;
        public int Snow => snowKind;
        public int Tags => tags;
        public long Left => left;

        /// <summary>Bumped whenever the text above changes.</summary>
        public int TopVersion { get; private set; }
        public int HikeVersion { get; private set; }
        public int TrickVersion { get; private set; }
        public int CardVersion { get; private set; }

        /// <summary>Past the base ring: no "to the bottom".</summary>
        public const long NoLeft = long.MinValue;

        /// <summary>How far down the mountain a place is: 0 the summit, 1 the bottom (the phone's height line).</summary>
        public static double Down(double x, double z, double baseRadius) => Math.Min(1, JsMath.Hypot(x, z) / Math.Max(1e-9, baseRadius));

        double last = double.NegativeInfinity, slowSince;
        long kmh = long.MinValue, metres, left;
        int snowKind = -1, tags = -1;

        static readonly string[] SnowNames = { "powder", "deep powder", "groomed", "ice", "rock" };

        /// <summary>skier.mjs telemetry().snowType, as an index into the names.</summary>
        public static int SnowKind(in SnowAt snow) =>
            snow.Rock != 0 ? 4 : snow.Ice != 0 ? 3 : snow.Firm > 0.6 ? 2 : snow.Depth > 0.3 ? 1 : 0;

        public static string SnowName(int kind) => SnowNames[kind];

        /// <param name="now">Seconds, real time.</param>
        /// <returns>Whether it looked (every 90 ms, as the web does).</returns>
        public bool Update(SkiSession s, double now)
        {
            if (now - last < .09) return false;
            last = now;
            var st = s.S;
            var wiped = s.WipedOut;
            var airborne = !st.Grounded && st.AirTime > .12;
            var hiking = st.Hiking > .5;
            var slow = st.Grounded && st.Speed < 1.6;

            // The line: speed · snow · tags · distance · to the bottom.
            var wp = s.WorldPosition();
            var nowKmh = (long)JsMath.Round(st.Speed * 3.6 * s.Rider.Feel.HudScale);
            var nowMetres = (long)JsMath.Round(s.DistanceM);
            var baseLeftM = (s.BaseRadius - JsMath.Hypot(wp.X, wp.Z)) / Units.Metre;
            var nowLeft = baseLeftM > 0 ? (long)(JsMath.Round(baseLeftM / 10) * 10) : NoLeft;
            var nowSnow = SnowKind(st.Snow);
            var nowTags = (st.Tuck > .5 ? 1 : 0) | (airborne ? 2 : 0) | (hiking ? 4 : 0)
                | (st.LockT > 0 ? 8 : st.Stumble > 0 ? 16 : st.Wobble > .35 ? 32 : 0);
            if (nowKmh != kmh || nowMetres != metres || nowLeft != left || nowSnow != snowKind || nowTags != tags)
            {
                (kmh, metres, left, snowKind, tags) = (nowKmh, nowMetres, nowLeft, nowSnow, nowTags);
                Top = TopLine(kmh, SnowNames[snowKind], tags, metres, left);
                TopVersion++;
            }

            // Stopped or nearly: say how to get back up the hill.
            var stuck = slow && !hiking && !wiped && !airborne;
            if (stuck && slowSince == 0) slowSince = now;
            if (!stuck) slowSince = 0;
            var hikeShown = hiking || (stuck && now - slowSince > .7);
            var hikeText = ShellText.Hike(hiking, Phone);
            if (hikeShown != HikeShown || !ReferenceEquals(hikeText, HikeText))
            {
                HikeShown = hikeShown;
                HikeText = hikeText;
                HikeVersion++;
            }

            // skier.mjs telemetry().trick: shown 2.2 s, not while down.
            var trick = s.Trick != null && s.Clock - s.TrickAt < 2.2 && !wiped ? s.Trick : null;
            if (!ReferenceEquals(trick, Trick))
            {
                Trick = trick;
                TrickVersion++;
            }

            var card = wiped ? CardKind.Wipeout : s.Finished ? CardKind.Finish : CardKind.None;
            if (card != Card)
            {
                Card = card;
                CardAt = now;
                if (card == CardKind.Wipeout)
                {
                    CardTitle = s.Crash?.Yardsale == true ? "Yardsale" : "Wipeout";
                    CardText = SkiSession.Reason(s.Crash?.Reason);
                }
                else if (card == CardKind.Finish)
                {
                    CardTitle = "Bottom of the mountain";
                    CardText = $"{s.RunClock()} · {JsMath.Round(s.DistanceM / 10) * 10} m";
                }
                CardVersion++;
            }
            return true;
        }

        /// <summary>view.js: <c>`${kmh} km/h · ${tags.join(' · ')} · ${m} m · ↓ ${left} m to the bottom`</c>.</summary>
        public static string TopLine(long kmh, string snow, int tags, long metres, long left)
        {
            var t = snow;
            if ((tags & 1) != 0) t += " · tuck";
            if ((tags & 2) != 0) t += " · air";
            if ((tags & 4) != 0) t += " · hiking";
            if ((tags & 8) != 0) t += " · back seat";
            else if ((tags & 16) != 0) t += " · sketchy";
            else if ((tags & 32) != 0) t += " · chatter";
            return $"{kmh} km/h · {t} · {metres} m" + (left != NoLeft ? $" · ↓ {left} m to the bottom" : "");
        }
    }
}
