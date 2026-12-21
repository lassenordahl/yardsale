using System;
using Ski.Sim;
using Ski.Sim.Play;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// The HUD (view.js updateHud: speed, snow, distance, the trick name, the hike hint, notes, the wipeout and finish
    /// cards) and the camera sliders (C), in UI Toolkit. Retained: elements are made once, and a label's text is only
    /// rebuilt when what it shows has changed, at most every 90 ms like the web HUD, so the HUD makes no garbage
    /// while nothing changes. Milestone 9 adds the rest of the shell.
    /// </summary>
    public sealed class SkiHud : MonoBehaviour
    {
        static readonly ProfilerMarker HudMarker = new("Ski.Hud");

        public SkiGame Game;
        Label top, trick, note, hint, keys, cardTitle, cardText, cardKeys;
        VisualElement card, panel;
        float noteUntil, nextUpdate;
        bool cameraDirty;
        float saveAt;

        // What the labels last showed, to rebuild text only when it changes.
        long shownTop = long.MinValue;
        string shownTrick, shownHint;
        int shownCard = -1;

        public bool CameraPanel
        {
            get => panel != null && !panel.ClassListContains("hidden");
            set { if (panel != null) panel.EnableInClassList("hidden", !value); }
        }

        public void Note(string text)
        {
            note.text = text;
            note.RemoveFromClassList("hidden");
            noteUntil = Time.unscaledTime + 3;
        }

        public static PanelSettings Panel()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/SkiTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.clearColor = false;
            return settings;
        }

        void Awake()
        {
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = Panel();
            var root = document.rootVisualElement;
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/SkiHud"));
            root.pickingMode = PickingMode.Ignore;
            var hud = Add(root, new VisualElement(), "hud");
            hud.pickingMode = PickingMode.Ignore;
            top = Add(hud, new Label(), "line", "top");
            trick = Add(hud, new Label(), "line", "trick", "hidden");
            note = Add(hud, new Label(), "line", "note", "hidden");
            hint = Add(hud, new Label(), "line", "hint", "hidden");
            keys = Add(hud, new Label("←/→ turn · ↓/Shift slide · ↑ tuck/hike · Space pop · B beacon · R restart · T summit · 1 2 3 skis · C camera"), "keys");
            card = Add(hud, new VisualElement(), "card", "hidden");
            cardTitle = Add(card, new Label(), "title");
            cardText = Add(card, new Label());
            cardKeys = Add(card, new Label());
            panel = Add(root, new VisualElement(), "panel", "hidden");
        }

        static T Add<T>(VisualElement parent, T child, params string[] classes) where T : VisualElement
        {
            foreach (var c in classes) child.AddToClassList(c);
            parent.Add(child);
            return child;
        }

        /// <summary>The camera sliders, built once the game has its settings.</summary>
        void BuildPanel()
        {
            var cam = Game.Chase.Cam;
            void Slide(string label, Func<double> get, Action<double> set, float min, float max)
            {
                var s = new Slider(label, min, max) { value = (float)get(), showInputField = true };
                s.RegisterValueChangedCallback(e => { set(e.newValue); cameraDirty = true; });
                panel.Add(s);
            }
            Slide("Tilt", () => cam.Tilt, v => cam.Tilt = v, 15, 88);
            Slide("Orbit", () => cam.Orbit, v => cam.Orbit = v, -180, 180);
            Slide("Lens", () => cam.Lens, v => cam.Lens = v, 18, 70);
            Slide("High", () => cam.High, v => cam.High = v, -1, 1);
            Slide("Distance", () => cam.Distance, v => cam.Distance = v, 0.8f, 14);
            panel.Add(new Button(() =>
            {
                var d = new CameraSettings();
                (cam.Tilt, cam.Orbit, cam.Lens, cam.High) = (d.Tilt, d.Orbit, d.Lens, d.High);
                var sliders = panel.Query<Slider>().ToList();
                sliders[0].SetValueWithoutNotify((float)cam.Tilt);
                sliders[1].SetValueWithoutNotify((float)cam.Orbit);
                sliders[2].SetValueWithoutNotify((float)cam.Lens);
                sliders[3].SetValueWithoutNotify((float)cam.High);
                cameraDirty = true;
            }) { text = "Reset" });
        }

        void Update()
        {
            if (Game == null || !Game.Ready) return;
            using var _ = HudMarker.Auto();
            if (panel.childCount == 0) BuildPanel();
            // Saved a moment after the last change, not on every drag step.
            if (cameraDirty) { cameraDirty = false; saveAt = Time.unscaledTime + 0.5f; }
            if (saveAt > 0 && Time.unscaledTime > saveAt) { saveAt = 0; Game.SaveCamera(); }
            if (Time.unscaledTime >= noteUntil) note.EnableInClassList("hidden", true);
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + 0.09f;

            var s = Game.Session;
            var st = s.S;
            var wp = s.WorldPosition();
            var kmh = (long)Math.Round(st.Speed * 3.6 * s.Rider.Feel.HudScale);
            var metres = (long)Math.Round(s.DistanceM);
            var left = (long)(Math.Round((s.BaseRadius - JsMath.Hypot(wp.X, wp.Z)) / Units.Metre / 10) * 10);
            var snowKind = SnowKind(s);
            // Everything the top line shows, packed: rebuild its text only when one of them changes.
            var key = kmh | metres << 12 | Math.Max(0, left) << 32 | (long)snowKind << 52 | (st.Grounded ? 0L : 1L) << 56;
            if (key != shownTop)
            {
                shownTop = key;
                top.text = $"{kmh} km/h · {SnowNames[snowKind]}{(st.Grounded ? "" : " · air")} · {metres} m" + (left > 0 ? $" · ↓ {left} m to the bottom" : "");
            }

            var showTrick = s.Trick != null && s.Clock - s.TrickAt < 2.5 && !s.WipedOut ? s.Trick : null;
            if (!ReferenceEquals(showTrick, shownTrick))
            {
                shownTrick = showTrick;
                trick.text = showTrick ?? "";
                trick.EnableInClassList("hidden", showTrick == null);
            }

            var hintText = st.Hiking > 0.5 ? "Hiking · ←/→ aim · let go of ↑ to stop"
                : st.Grounded && !s.WipedOut && st.Speed < 0.3 ? "Hold ↑ to hike uphill" : null;
            if (!ReferenceEquals(hintText, shownHint))
            {
                shownHint = hintText;
                hint.text = hintText ?? "";
                hint.EnableInClassList("hidden", hintText == null);
            }

            var which = s.WipedOut && s.Crash != null ? 1 : s.Finished ? 2 : 0;
            if (which != shownCard)
            {
                shownCard = which;
                card.EnableInClassList("hidden", which == 0);
                if (which == 1)
                {
                    cardTitle.text = s.Crash.Yardsale ? "Yardsale" : "Wipeout";
                    cardText.text = SkiSession.Reason(s.Crash.Reason);
                    cardKeys.text = "Stand up here · Space     Summit · T";
                }
                else if (which == 2)
                {
                    cardTitle.text = "Bottom of the mountain";
                    cardText.text = $"{s.RunClock()} · {Math.Round(s.DistanceM / 10) * 10} m";
                    cardKeys.text = "Lift to the summit · T";
                }
            }
            keys.EnableInClassList("hidden", CameraPanel);
        }

        static readonly string[] SnowNames = { "powder", "deep powder", "groomed", "ice", "rock" };

        static int SnowKind(SkiSession s)
        {
            var snow = s.S.Snow;
            return snow.Rock != 0 ? 4 : snow.Ice != 0 ? 3 : snow.Firm > 0.6 ? 2 : snow.Depth > 0.3 ? 1 : 0;
        }
    }
}
