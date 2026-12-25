using System.Collections.Generic;
using Ski.Sim.Play;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// The time trial's clock on the HUD (beyond the web game): the course, the time (tenths while running, hundredths
    /// once over the line), the session's best or a new best, and the restart key. Retained: labels change only when
    /// what they say does, and each time's text is made once (a frame makes no garbage once a time has been shown).
    /// </summary>
    public sealed class HudRace
    {
        readonly RaceClock clock;
        readonly VisualElement box;
        readonly Label course, time, best, key;
        readonly Dictionary<long, string> made = new();
        readonly char[] buffer = new char[12];
        RaceClock.Phase shownPhase = (RaceClock.Phase)(-1);
        RaceClock.Course shownCourse;
        long shownTime = -1;
        bool shownVisible;
        readonly bool phone;

        public HudRace(VisualElement picture, RaceClock clock, string restartKey, bool phone = false)
        {
            this.phone = phone;
            this.clock = clock;
            box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("box");
            box.AddToClassList("race");
            course = Line("course");
            time = Line("time");
            best = Line("best");
            key = Line("key");
            key.text = restartKey + " · restart the course";
            box.style.display = DisplayStyle.None;
            picture.Add(box);
        }

        Label Line(string cls)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            box.Add(l);
            return l;
        }

        /// <summary>A time's text, made once: tenths are keyed apart from hundredths.</summary>
        string Text(double seconds, bool hundredths)
        {
            var units = hundredths ? 100 : 10;
            var k = (long)System.Math.Floor(seconds * units + 1e-9) * 2 + (hundredths ? 1 : 0);
            if (!made.TryGetValue(k, out var s)) made[k] = s = new string(buffer, 0, RaceClock.Format(seconds, hundredths, buffer));
            return s;
        }

        public void Update()
        {
            var c = clock.Active;
            // On the phone it is there for the race: at the start, and while the clock runs or has just stopped.
            var visible = c != null && (!phone || clock.State != RaceClock.Phase.Ready || clock.AtStart);
            if (visible != shownVisible)
            {
                shownVisible = visible;
                box.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!visible) return;
            var phase = clock.State;
            var finished = phase == RaceClock.Phase.Finished;
            var t = (long)System.Math.Floor(clock.Elapsed * (finished ? 100 : 10) + 1e-9);
            if (phase == shownPhase && c == shownCourse && t == shownTime) return;
            if (phase != shownPhase || c != shownCourse)
            {
                course.text = c.Name.ToUpperInvariant() + (phase == RaceClock.Phase.Ready && !phone ? " · START AT THE FIRST GATE" : "");
                box.EnableInClassList("finished", finished);
                best.EnableInClassList("new", finished && clock.NewBest);
                best.text = finished && clock.NewBest
                    ? (double.IsNaN(clock.PreviousBest) ? "FIRST TIME DOWN" : "NEW BEST · was " + Text(clock.PreviousBest, true))
                    : double.IsNaN(c.Best) ? "" : "BEST " + Text(c.Best, true);
                best.style.display = best.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            time.text = Text(clock.Elapsed, finished);
            shownPhase = phase;
            shownCourse = c;
            shownTime = t;
        }
    }
}
