using System;
using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// The game's shell, as /tools/ski/ draws it around and over the picture (index.html, view.js, feel-panel.js), in
    /// UI Toolkit: the header (Mountain size, Feel), the footer (landmark drops, distance, the camera sliders, the help
    /// line), and on the picture the HUD line, the ski picker, the trick name, the hike hint, notes, the wipeout and
    /// finish cards, the signposts, the touch hints and the feel panel. The picture is drawn between header and footer
    /// (the camera's rect), as the web's canvas sits in its main. C hides the chrome. Retained: what the shell says is
    /// worked out engine-free (<see cref="ShellHud"/>, <see cref="ShellGuides"/>) and a label's text is only set when
    /// that changes, so a shell with nothing new to say makes no garbage.
    /// </summary>
    public sealed class SkiHud : MonoBehaviour
    {
        static readonly ProfilerMarker HudMarker = new("Ski.Hud");

        public SkiGame Game;

        VisualElement root, header, footer, main, over, topLeft, wipeoutCard, finishCard, skis, skiCard, howto;
        Label hudLine, trick, hike, note, wipeTitle, wipeText, finishTitle, finishText, sizeValue, distanceValue, hintLeft, hintRight;
        Label skiModel, skiBlurb;
        readonly Label[] cameraValues = new Label[4];
        readonly Slider[] cameraSliders = new Slider[4];
        Slider sizeSlider, distanceSlider;
        Button feelChip;
        readonly List<Button> skiChips = new();
        readonly VisualElement[] skiBars = new VisualElement[5];
        readonly Guide[] guides = new Guide[2];
        HudFeel feel;
        HudResolution resolution;

        readonly ShellHud shell = new();
        readonly ShellGuides signposts = new();
        readonly List<BuiltMark> surveyed = new();
        readonly List<Ski.Sim.Mountain.Wild.Feature> wild = new();
        View view;
        TouchSkiInput touch;
        // The phone layout: held upright, no visible controls (the picture's gestures), a menu at the top left, the HUD
        // at a phone's scale inside the safe area (MobileTier.Phone).
        readonly bool phone = MobileTier.Phone;
        PanelSettings panelSettings;
        PhoneMenuInput menu;
        PhoneMenuView menuView;
        int scaledWidth, scaledHeight;
        float insetsShown = -1, skisPeekUntil, menuLaid = -1;
        /// <summary>On the phone, the highest a signpost may sit (over's units): under the menu icon and the HUD column.</summary>
        float guideCeiling = float.NegativeInfinity;
        bool menuShown, howtoFading;

        int topShown = -1, hikeShown = -1, trickShown = -1, cardShown = -1, guidesShown = -1;
        float guideAt = float.NegativeInfinity, noteUntil, saveCameraAt, saveFeelAt, saveSizeAt, howtoUntil, surveyedAt;
        double distanceShown = double.NaN;
        readonly double[] cameraShown = { double.NaN, double.NaN, double.NaN, double.NaN };
        bool built, chrome = !ShotCapture.Requested && !MobileTier.Phone;
        string ski = Skis.DefaultSki;

        sealed class Guide
        {
            public VisualElement Element, Arrow;
            public Label Kind, Metres;
        }

        /// <summary>The page docs/store/privacy.html is published at; the App Store listing names the same one.</summary>
        public const string PrivacyPolicyUrl = "https://lassenordahl.com/yardsale/privacy";

        /// <summary>The page around the picture: header and footer (C).</summary>
        public bool Chrome
        {
            get => chrome;
            set
            {
                chrome = value;
                header?.EnableInClassList("hidden", !value);
                footer?.EnableInClassList("hidden", !value);
                main?.EnableInClassList("chrome-open", value);
            }
        }

        /// <summary>C, as milestone 3 named it: the camera sliders live in the footer.</summary>
        public bool CameraPanel { get => Chrome; set => Chrome = value; }

        public bool FeelOpen => feel != null && feel.Open;

        /// <summary>The picture's element, between header and footer.</summary>
        public VisualElement Picture => main;

        /// <summary>The column under the HUD line, top left, for HUD pieces beyond the web game (<see cref="HudRace"/>).</summary>
        public VisualElement TopLeft => topLeft;

        /// <summary>The phone's menu (null off the phone layout).</summary>
        public PhoneMenuInput Menu => menu;

        /// <summary>On the phone, the game stops while the menu, the settings or the feel panel are up (a desktop never
        /// pauses: its chrome sits round the picture).</summary>
        public bool Paused => phone && built && (menu != null && menu.Menu.Open || Chrome || FeelOpen);

        /// <summary>The ski on, as an index into <see cref="Skis.Ids"/>.</summary>
        public int SkiIndex => Math.Max(0, Array.IndexOf(Skis.Ids, ski));

        public void Note(string text)
        {
            note.text = text.ToUpperInvariant();
            note.RemoveFromClassList("hidden");
            noteUntil = Time.unscaledTime + 2.6f;
        }

        public void ToggleFeel()
        {
            if (!built) return;
            feel.Toggle();
            feelChip.EnableInClassList("on", feel.Open);
            main.EnableInClassList("feel-open", feel.Open);
        }

        public void ShowFeel(bool on)
        {
            if (!built) Build();
            feel.Show(on);
            feelChip.EnableInClassList("on", on);
            main.EnableInClassList("feel-open", on);
        }

        /// <summary>1 2 3 and the picker's chips: the ski, kept with the feel.</summary>
        public void PickSki(int index)
        {
            if (index < 0 || index >= Skis.Ids.Length || !built) return;
            var id = Skis.Ids[index];
            if (id == ski) return;
            ski = id;
            Game.Session.Rider.Ski = Skis.Get(id);
            PaintPicker();
            // On the phone the picker card is put away; it shows for a moment when the ski changes (picked in the menu).
            if (phone) { skis.AddToClassList("peek"); main.AddToClassList("ski-peek"); skisPeekUntil = Time.unscaledTime + 2.5f; }
            saveFeelAt = Time.unscaledTime + 0.5f;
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

        /// <summary>An ld-chip.</summary>
        public static Button Chip(string text, Action click, params string[] classes)
        {
            var b = new Button(click) { text = text, focusable = false };
            b.AddToClassList("chip");
            foreach (var c in classes) b.AddToClassList(c);
            return b;
        }

        static T Add<T>(VisualElement parent, T child, params string[] classes) where T : VisualElement
        {
            foreach (var c in classes) child.AddToClassList(c);
            parent.Add(child);
            return child;
        }

        static Label Text(VisualElement parent, string text, params string[] classes)
        {
            var l = Add(parent, new Label(text), classes);
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        void Awake()
        {
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panelSettings = Panel();
            root = document.rootVisualElement;
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/SkiHud"));
            root.pickingMode = PickingMode.Ignore;
            Font(root);
            var page = Add(root, new VisualElement(), "shell");
            page.pickingMode = PickingMode.Ignore;
            page.EnableInClassList("phone", phone);
            if (phone) ScaleForPhone();

            header = Add(page, new VisualElement(), "chrome", "header");
            footer = Add(page, new VisualElement(), "chrome", "footer");
            main = new VisualElement();
            main.AddToClassList("main");
            main.pickingMode = PickingMode.Ignore;
            page.Insert(1, main);
            main.RegisterCallback<GeometryChangedEvent>(_ => FitCamera());
            Chrome = chrome;

            // On the picture, inside the safe area (the whole picture on a desktop).
            over = Add(main, new VisualElement(), "over");
            over.pickingMode = PickingMode.Ignore;
            topLeft = Add(over, new VisualElement(), "top-left");
            topLeft.pickingMode = PickingMode.Ignore;
            hudLine = Text(topLeft, "", "box", "hud");
            skis = Add(over, new VisualElement(), "skis");
            trick = Text(over, "", "trick", "hidden");
            hike = Text(over, "", "box", "hike", "hidden");
            note = Text(over, "", "note", "hidden");
            for (var k = 0; k < 2; k++) guides[k] = MakeGuide(k);
            hintLeft = Text(over, "← CARVE", "touch-hint", "hint-left");
            hintRight = Text(over, "CARVE →", "touch-hint", "hint-right");
            wipeoutCard = Add(over, new VisualElement(), "card", "hidden");
            wipeTitle = Text(wipeoutCard, "", "strong");
            wipeText = Text(wipeoutCard, "");
            var wipeButtons = Add(wipeoutCard, new VisualElement(), "buttons");
            wipeButtons.Add(Chip(phone ? "Stand up · tap" : "Stand up here · Space", () => { if (Game.Session.WipedOut) Game.Session.StandUp(); }));
            wipeButtons.Add(Chip(phone ? "Summit" : "Summit · T", () => Game.Session.Summit()));
            finishCard = Add(over, new VisualElement(), "card", "hidden");
            finishTitle = Text(finishCard, "", "strong");
            finishText = Text(finishCard, "");
            Add(finishCard, new VisualElement(), "buttons").Add(Chip(phone ? "Lift to the summit" : "Lift to the summit · T", () => Game.Session.Summit()));
        }

        Guide MakeGuide(int side)
        {
            var g = new Guide { Element = Add(over, new VisualElement(), "guide", side == 0 ? "left" : "right", "hidden") };
            g.Element.pickingMode = PickingMode.Ignore;
            g.Arrow = Add(g.Element, new VisualElement(), "arrow");
            // A CSS triangle: border-left 16px solid #ffd23f over 8px transparent above and below.
            g.Arrow.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.fillColor = new Color32(0xff, 0xd2, 0x3f, 0xff);
                p.BeginPath();
                p.MoveTo(new Vector2(0, 0));
                p.LineTo(new Vector2(16, 8));
                p.LineTo(new Vector2(0, 16));
                p.ClosePath();
                p.Fill();
            };
            g.Kind = Text(g.Element, "", "kind");
            g.Metres = Text(g.Element, "", "metres");
            return g;
        }

        /// <summary>What needs the game: the landmarks, the sliders' values, the saved feel, ski and size.</summary>
        void Build()
        {
            built = true;
            var s = Game.Session;
            var cam = Game.Chase.Cam;

            // The kept feel and ski, and the Mountain size; captures and play tests ride the defaults and keep nothing.
            if (ShotCapture.Requested) SkiPrefs.Keep = false;
            else
            {
                ski = SkiPrefs.LoadFeel(s.Rider.Feel);
                s.Rider.Ski = Skis.Get(ski);
                s.SizePct = SkiPrefs.LoadSize();
            }

            // Header: the title, the Mountain dial, Feel.
            Text(header, Application.productName, "title");
            var dials = Add(header, new VisualElement(), "dials");
            Text(dials, "Mountain");
            sizeSlider = Range(dials, 25, 300, (float)s.SizePct, v =>
            {
                s.SizePct = Math.Round(v / 5) * 5;
                sizeValue.text = ShellText.Size(s.SizePct, SkiSession.BaseRadiusFull);
                saveSizeAt = Time.unscaledTime + 0.5f;
            });
            sizeValue = Text(dials, ShellText.Size(s.SizePct, SkiSession.BaseRadiusFull), "value");
            // view.js Time: the hour the mountain is shown at, kept across launches; N flips night and back.
            Text(dials, "Time");
            timeSlider = Range(dials, 0, 24, (float)Stage.Time.Hour, v => Stage.SetHour(Math.Round(v * 4) / 4));
            timeValue = Text(dials, TimeText(Stage.Time.Hour), "value");
            shownHour = Stage.Time.Hour;
            var actions = Add(header, new VisualElement(), "actions");
            feelChip = Chip("Feel", ToggleFeel);
            feelChip.tooltip = "Every number behind how the skier feels (F)";
            actions.Add(feelChip);
            // The App Store wants the privacy policy reachable inside the app (guideline 5.1.1).
            if (phone) actions.Add(Chip("Privacy", () => Application.OpenURL(PrivacyPolicyUrl)));
            // The phone has no C key: Done puts the menu (and the feel panel) away.
            if (phone) actions.Add(Chip("Done", () => { if (FeelOpen) ToggleFeel(); Chrome = false; }));

            // Footer: the landmarks, the distance, the camera, the help line.
            var nav = Add(footer, new VisualElement(), "nav");
            foreach (var v in s.Views)
            {
                var name = v.name;
                nav.Add(Chip(name, () => s.Drop(name)));
            }
            var distance = Add(footer, new VisualElement(), "row");
            Text(distance, "Distance");
            distanceSlider = Range(distance, 0.8f, 14, (float)cam.Distance, v =>
            {
                cam.Distance = Math.Round(v * 10) / 10;
                saveCameraAt = Time.unscaledTime + 0.5f;
            });
            distanceValue = Text(distance, "", "value");
            distance.Add(Chip("Reset", () => s.Drop(s.ActiveLandmark), "small"));
            var camera = Add(footer, new VisualElement(), "row");
            string[] names = { "Tilt", "Orbit", "Lens", "Height" };
            float[] lo = { 15, -180, 18, -1 }, hi = { 88, 180, 70, 1 };
            double[] step = { .1, 1, 1, .05 };
            for (var k = 0; k < 4; k++)
            {
                var key = k;
                Text(camera, names[k]);
                cameraSliders[k] = Range(camera, lo[k], hi[k], (float)CameraValue(cam, k), v =>
                {
                    SetCameraValue(cam, key, Math.Round(v / step[key]) * step[key]);
                    saveCameraAt = Time.unscaledTime + 0.5f;
                });
                cameraValues[k] = Text(camera, "", "value");
            }
            camera.Add(Chip("Reset camera", () =>
            {
                var d = SkiPrefs.DefaultCamera();
                (cam.Tilt, cam.Orbit, cam.Lens, cam.High, cam.Distance) = (d.Tilt, d.Orbit, d.Lens, d.High, d.Distance);
                saveCameraAt = Time.unscaledTime + 0.5f;
            }, "small"));
            Text(footer, ShellText.Help, "help");

            // The ski picker.
            var chips = Add(skis, new VisualElement(), "ski-chips");
            for (var i = 0; i < Skis.All.Length; i++)
            {
                var index = i;
                var chip = Chip(Skis.All[i].Name, () => PickSki(index));
                chip.tooltip = $"{Skis.All[i].Model} ({i + 1})";
                chips.Add(chip);
                skiChips.Add(chip);
            }
            skiCard = Add(skis, new VisualElement(), "ski-card");
            skiModel = Text(skiCard, "", "ski-model");
            string[] stats = { "Carve", "Float", "Stability", "Playful", "Pop" };
            for (var k = 0; k < 5; k++)
            {
                var row = Add(skiCard, new VisualElement(), "ski-stat");
                Text(row, stats[k]);
                var bar = Add(row, new VisualElement(), "ski-bar");
                skiBars[k] = Add(bar, new VisualElement(), "ski-bar-fill");
            }
            skiBlurb = Text(skiCard, "", "ski-blurb");
            PaintPicker();

            feel = new HudFeel(over, () => Game.Session.Rider.Feel, () => ski, () => saveFeelAt = Time.unscaledTime + 0.5f);

            // Signposts: the places of the prepared world; a view of the picture to aim them.
            if (s.Ground.World != null) signposts.AddWorld(s.Ground.World);
            view = new View(this);

            // Touch, where there is a touch screen.
            if (Game.Input is DeviceSkiInput device)
            {
                touch = device.Touch;
                touch.OverUi = OverUi;
                menu = device.Menu;
            }
            // A capture of the phone layout draws the menu without a finger on it.
            if (menu == null && phone) menu = new PhoneMenuInput();
            if (menu != null)
            {
                var viewNames = new string[s.Views.Count];
                for (var i = 0; i < viewNames.Length; i++) viewNames[i] = s.Views[i].name;
                menu.Views = viewNames.Length;
                menuView = new PhoneMenuView(over, menu.Menu, viewNames);
                menuView.SetSki(SkiIndex);
            }
            shell.Phone = TouchSkiInput.Present || phone;
            // The how-to card: the web's on a touch screen every time; the phone's own (no buttons to read instead) on
            // the first run only, until the first thumb or a while of skiing, then it fades. Captures show it on asking.
            var showHowTo = phone ? ShotCapture.Requested ? LaunchArgs.Has("-ski-howto") : !SkiPrefs.HowToSeen() : shell.Phone;
            if (showHowTo)
            {
                howto = Add(main, new VisualElement(), "howto");
                howto.pickingMode = PickingMode.Ignore;
                foreach (var (bold, rest) in phone ? ShellText.PhoneHowTo : ShellText.HowTo) Text(howto, bold.Length > 0 ? $"<b>{bold}</b>{rest}" : rest);
                howtoUntil = Time.unscaledTime + (phone ? 12 : 6);
                main.EnableInClassList("howto-on", phone); // the signposts wait until it goes
            }

            resolution = gameObject.AddComponent<HudResolution>();
            resolution.Game = Game;
        }

        Slider timeSlider;
        Label timeValue;
        double shownHour = -1;

        static string TimeText(double h)
        {
            var m = (int)Math.Round(h * 60) % 1440;
            return $"{m / 60:00}:{m % 60:00} · {Ski.Sim.Paint.Lights.HourName(h)}";
        }

        /// <summary>The Time dial follows the hour when N (or anything else) changes it.</summary>
        void ShowHour()
        {
            var h = Stage.Time.Hour;
            if (h == shownHour || timeValue == null) return;
            shownHour = h;
            timeValue.text = TimeText(h);
            timeSlider.SetValueWithoutNotify((float)h);
        }

        Slider Range(VisualElement parent, float min, float max, float value, Action<float> changed)
        {
            var slider = new Slider(min, max) { value = value, focusable = false };
            slider.AddToClassList("range");
            slider.RegisterValueChangedCallback(e => changed(e.newValue));
            parent.Add(slider);
            return slider;
        }

        static double CameraValue(CameraSettings cam, int k) => k switch { 0 => cam.Tilt, 1 => cam.Orbit, 2 => cam.Lens, _ => cam.High };

        static void SetCameraValue(CameraSettings cam, int k, double v)
        {
            switch (k)
            {
                case 0: cam.Tilt = v; break;
                case 1: cam.Orbit = v; break;
                case 2: cam.Lens = v; break;
                default: cam.High = v; break;
            }
        }

        static readonly string[] CameraKeys = { "tilt", "orbit", "lens", "high" };

        void PaintPicker()
        {
            var def = Skis.Get(ski);
            for (var i = 0; i < skiChips.Count; i++) skiChips[i].EnableInClassList("on", Skis.Ids[i] == ski);
            skiModel.text = phone ? def.Name.ToUpperInvariant() + " · " + def.Model : def.Model; // the phone has no chips naming it
            int[] n = { def.Carve, def.Float, def.Stability, def.Playful, def.Pop };
            for (var k = 0; k < 5; k++) skiBars[k].style.width = Length.Percent(n[k] * 10);
            skiBlurb.text = ShellText.Blurb(ski);
            menuView?.SetSki(SkiIndex);
        }

        /// <summary>The picture is drawn in main, between header and footer.</summary>
        void FitCamera()
        {
            var camera = Stage.Camera;
            var full = root.worldBound;
            var r = main.worldBound;
            if (camera == null || full.width <= 0 || full.height <= 0) return;
            camera.rect = new Rect(r.xMin / full.width, 1 - r.yMax / full.height, r.width / full.width, r.height / full.height);
        }

        bool OverUi(Vector2 screen)
        {
            if (menu != null && menu.Captures(screen)) return true;
            if (root?.panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            var picked = root.panel.Pick(p);
            return picked != null && picked.pickingMode == PickingMode.Position && picked != root;
        }

        void Update()
        {
            if (Game == null || !Game.Ready) return;
            using var _ = HudMarker.Auto();
            if (!built) Build();
            var now = Time.unscaledTime;
            var s = Game.Session;

            Keep(now);
            ShowHour();
            if (now >= noteUntil) note.EnableInClassList("hidden", true);
            if (howto != null && (now > howtoUntil || (touch != null && touch.Touch.Any))) PutHowToAway(now);
            if (phone) Phone(now);
            feel.Tick();
            Wheel();
            Sliders();

            if (shell.Update(s, now))
            {
                if (shell.TopVersion != topShown) { topShown = shell.TopVersion; hudLine.text = shell.Top; }
                if (shell.HikeVersion != hikeShown)
                {
                    hikeShown = shell.HikeVersion;
                    hike.text = shell.HikeText.ToUpperInvariant();
                    hike.EnableInClassList("hidden", !shell.HikeShown);
                }
                if (shell.TrickVersion != trickShown)
                {
                    trickShown = shell.TrickVersion;
                    trick.text = shell.Trick?.ToUpperInvariant() ?? "";
                    trick.EnableInClassList("hidden", shell.Trick == null);
                }
                if (shell.CardVersion != cardShown)
                {
                    cardShown = shell.CardVersion;
                    wipeoutCard.EnableInClassList("hidden", shell.Card != ShellHud.CardKind.Wipeout);
                    finishCard.EnableInClassList("hidden", shell.Card != ShellHud.CardKind.Finish);
                    if (shell.Card == ShellHud.CardKind.Wipeout) { wipeTitle.text = shell.CardTitle.ToUpperInvariant(); wipeText.text = shell.CardText; }
                    if (shell.Card == ShellHud.CardKind.Finish) { finishTitle.text = shell.CardTitle.ToUpperInvariant(); finishText.text = shell.CardText; }
                }
            }
            Guides(now, s);
            if (touch != null && !phone)
            {
                hintLeft.EnableInClassList("on", touch.Touch.HeldLeft);
                hintRight.EnableInClassList("on", touch.Touch.HeldRight);
            }
        }

        /// <summary>The how-to goes: at once on a desktop (the web's), with a fade on the phone, and is then not shown again.</summary>
        void PutHowToAway(float now)
        {
            if (!phone) { howto.RemoveFromHierarchy(); howto = null; return; }
            if (howtoFading) { if (now > howtoUntil) { howto.RemoveFromHierarchy(); howto = null; } return; }
            howtoFading = true;
            howto.AddToClassList("gone");
            main.RemoveFromClassList("howto-on");
            howtoUntil = now + .8f;
            SkiPrefs.SaveHowToSeen();
        }

        /// <summary>The phone layout's frame: the scale and safe area when the screen changes, the menu, the HUD column
        /// beside its icon, the signposts kept under them.</summary>
        void Phone(float now)
        {
            if (Screen.width != scaledWidth || Screen.height != scaledHeight) ScaleForPhone();
            var (l, t, r, b) = MobileTier.Insets;
            var unit = UnitPixels();
            var key = l * 7 + t * 131 + r * 1031 + b * 7919 + unit;
            if (key != insetsShown && unit > 0)
            {
                insetsShown = key;
                over.style.left = l / unit;
                over.style.top = t / unit;
                over.style.right = r / unit;
                over.style.bottom = b / unit;
                // The settings' header and footer keep clear of the Dynamic Island and the home bar.
                header.style.paddingTop = 10 + t / unit;
                footer.style.paddingBottom = 10 + b / unit;
            }
            if (skisPeekUntil > 0 && now > skisPeekUntil) { skisPeekUntil = 0; skis.RemoveFromClassList("peek"); main.RemoveFromClassList("ski-peek"); }
            if (menu == null) return;
            var m = menu.Menu;
            m.Shown = !Chrome && !FeelOpen;
            menu.Fit();
            if (unit > 0)
            {
                // The menu is laid out in screen pixels; over starts at the safe area's corner.
                menuView.Layer.style.left = -l / unit;
                menuView.Layer.style.top = -t / unit;
                menuView.Update(unit);
                // The HUD line and the race clock: a column right of the icon, as wide as the rest of the row.
                var iconRight = (float)(m.Icon.Right - l) / unit;
                var iconTop = (float)(m.Icon.Y - t) / unit;
                var laid = iconRight * 7 + iconTop * 131 + over.layout.width;
                if (laid != menuLaid && over.layout.width > 0)
                {
                    menuLaid = laid;
                    topLeft.style.left = iconRight + 8;
                    topLeft.style.top = iconTop;
                    topLeft.style.width = Mathf.Max(80, over.layout.width - iconRight - 8 - 8);
                }
                var column = topLeft.layout;
                guideCeiling = float.IsNaN(column.yMax) ? float.NegativeInfinity : Mathf.Max(column.yMax, (float)(m.Icon.Bottom - t) / unit) + 22;
            }
            if (m.Open != menuShown)
            {
                // The menu covers the signposts, the cards and the how-to.
                menuShown = m.Open;
                main.EnableInClassList("menu-open", menuShown);
            }
            if (howto != null && m.Open) PutHowToAway(now);
        }

        /// <summary>Screen pixels per panel unit (0 before the first layout).</summary>
        float UnitPixels()
        {
            var w = root.layout.width;
            return w > 0 && !float.IsNaN(w) ? Screen.width / w : 0;
        }

        /// <summary>The shell's units at a phone's size: about 0.18 mm each, so its 11-unit type reads at arm's length.</summary>
        void ScaleForPhone()
        {
            (scaledWidth, scaledHeight) = (Screen.width, Screen.height);
            panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            panelSettings.scale = (float)HudScale.PhonePixelsPerUnit(MobileTier.Dpi);
        }

        /// <summary>Saved a moment after the last change, not on every drag step.</summary>
        void Keep(float now)
        {
            if (saveCameraAt > 0 && now > saveCameraAt) { saveCameraAt = 0; Game.SaveCamera(); }
            if (saveFeelAt > 0 && now > saveFeelAt) { saveFeelAt = 0; SkiPrefs.SaveFeel(Game.Session.Rider.Feel, ski); }
            if (saveSizeAt > 0 && now > saveSizeAt) { saveSizeAt = 0; SkiPrefs.SaveSize(Game.Session.SizePct); }
        }

        /// <summary>The wheel sets the distance while skiing (view.js wheel → chooseDistance).</summary>
        void Wheel()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            var y = mouse.scroll.ReadValue().y;
            if (y == 0 || OverUi(mouse.position.ReadValue())) return;
            var cam = Game.Chase.Cam;
            cam.Distance = Math.Min(14, Math.Max(.8, cam.Distance * Math.Exp(-y * .005)));
            saveCameraAt = Time.unscaledTime + 0.5f;
        }

        /// <summary>The sliders follow the numbers they show (the wheel, Reset camera, a drop).</summary>
        void Sliders()
        {
            if (!chrome) return;
            var cam = Game.Chase.Cam;
            if (cam.Distance != distanceShown)
            {
                distanceShown = cam.Distance;
                distanceSlider.SetValueWithoutNotify((float)cam.Distance);
                distanceValue.text = cam.Distance.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            }
            for (var k = 0; k < 4; k++)
            {
                var v = CameraValue(cam, k);
                if (v == cameraShown[k]) continue;
                cameraShown[k] = v;
                cameraSliders[k].SetValueWithoutNotify((float)v);
                cameraValues[k].text = ShellText.Camera(CameraKeys[k], v);
            }
        }

        void Guides(float now, SkiSession s)
        {
            var wp = s.WorldPosition();
            var ground = s.Ground;
            if (now - surveyedAt > 2)
            {
                // The outer mountain's surveyed runs grow as the tiles are made; read them now and then.
                surveyedAt = now;
                Groom.SurveyedRuns(ground.World?.Seed ?? Game.Seed, surveyed);
            }
            if (now - guideAt < .25f) return;
            guideAt = now;
            ground.Wild.Near(wp.X, wp.Z, 42, wild);
            var onGroomed = ShellHud.SnowKind(s.S.Snow) == 2;
            if (!signposts.Update(now, wp, s.WipedOut, onGroomed, s.BaseRadius, view, surveyed, wild, ground)) return;
            if (signposts.Version == guidesShown) return;
            guidesShown = signposts.Version;
            for (var k = 0; k < 2; k++)
            {
                var pick = signposts.Side(k);
                var g = guides[k];
                g.Element.EnableInClassList("hidden", !pick.Shown);
                if (!pick.Shown) continue;
                g.Element.style.top = Math.Max((float)pick.Top, guideCeiling);
                g.Arrow.style.rotate = new Rotate(new Angle((float)pick.Angle, AngleUnit.Radian));
                g.Kind.text = signposts.KindName(pick.Kind).ToUpperInvariant();
                g.Metres.text = pick.Metres + " m";
            }
        }

        /// <summary>Where the camera draws a mountain point, in main's own units (three's project, for the signposts).</summary>
        sealed class View : IGuideView
        {
            readonly SkiHud hud;
            public View(SkiHud hud) { this.hud = hud; }
            public double Width => hud.main.layout.width;
            public double Height => hud.main.layout.height;

            public void Project(double x, double y, double z, out double sx, out double sy)
            {
                var camera = Stage.Camera;
                var p = camera.WorldToScreenPoint(SceneUnits.Point(x, y, z));
                var r = camera.pixelRect;
                sx = (p.x - r.x) * Width / Math.Max(1, r.width);
                sy = (r.yMax - p.y) * Height / Math.Max(1, r.height);
            }
        }

        // --- the face ---

        static FontAsset face;
        static bool faceTried;

        /// <summary>ld.css's one monospace face, Berkeley Mono, where this machine has it (it is not ours to ship);
        /// else Menlo; else Unity's own. Arrows and ↺ fall back to Apple Symbols.</summary>
        static void Font(VisualElement root)
        {
            if (!faceTried)
            {
                faceTried = true;
                face = SystemFace("Berkeley Mono") ?? SystemFace("Menlo");
                if (face != null)
                {
                    var symbols = SystemFace("Apple Symbols");
                    if (symbols != null) face.fallbackFontAssetTable = new List<FontAsset> { symbols };
                }
            }
            if (face != null) root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(face));
        }

        static FontAsset SystemFace(string family)
        {
            try { return FontAsset.CreateFontAsset(family, "Regular"); }
            catch (Exception) { return null; }
        }
    }
}
