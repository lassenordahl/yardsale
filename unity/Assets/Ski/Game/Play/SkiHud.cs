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

        VisualElement root, header, footer, main, over, topLeft, finishCard, skis, skiCard, howto;
        Label hudLine, trick, hike, note, down, finishTitle, finishText, sizeValue, distanceValue, hintLeft, hintRight;
        Label skiModel, skiBlurb;
        readonly Label[] cameraValues = new Label[4];
        readonly Slider[] cameraSliders = new Slider[4];
        Slider sizeSlider, distanceSlider;
        Button feelChip;
        readonly List<Button> skiChips = new();
        readonly VisualElement[] skiBars = new VisualElement[5];
        VisualElement crash;
        readonly Guide[] guides = new Guide[2];
        HudFeel feel;
        HudResolution resolution;

        readonly ShellHud shell = new();
        readonly ShellGuides signposts = new();
        readonly List<BuiltMark> surveyed = new();
        Ski.Sim.Mountain.WildScout scout;
        View view;
        TouchSkiInput touch;
        // The phone layout: held upright, no visible controls (the picture's gestures), a menu at the top left, the HUD
        // at a phone's scale inside the safe area (MobileTier.Phone).
        readonly bool phone = MobileTier.Phone;
        PanelSettings panelSettings;
        /// <summary>The phone's shell beyond the web game: how it is painted, its screens and its HUD (null on a desktop).</summary>
        Paintwork paint;
        MenuView menu;
        PhoneHud phoneHud;
        int scaledWidth, scaledHeight;
        float insetsShown = -1;
        /// <summary>On the phone, the highest a signpost may sit (over's units): under the HUD.</summary>
        bool howtoFading;

        int topShown = -1, hikeShown = -1, trickShown = -1, cardShown = -1, guidesShown = -1;
        float guideAt = float.NegativeInfinity, noteUntil, saveCameraAt, saveFeelAt, saveSizeAt, howtoUntil, surveyedAt;
        double distanceShown = double.NaN;
        readonly double[] cameraShown = { double.NaN, double.NaN, double.NaN, double.NaN };
        bool built, chrome = !ShotCapture.Requested && !MobileTier.Phone;
        string ski = Skis.DefaultSki;

        sealed class Guide
        {
            public VisualElement Element, Arrow;
            public Color32 ArrowColor = new(0xff, 0xd2, 0x3f, 0xff);
            /// <summary>The phone's: the place's picture; its arrow has the icons' dark edge.</summary>
            public VisualElement Icon;
            public Label Kind, Metres;
            /// <summary>The kind of place it points at, as signposts name it.</summary>
            public string Place = "";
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
        public bool CameraPanel
        {
            get => menu != null ? menu.Flow.Open : Chrome;
            set
            {
                if (menu == null) Chrome = value;
                else if (value) menu.Flow.Show(MenuScreen.Pause);
                else menu.Flow.Close();
            }
        }

        public bool FeelOpen => feel != null && feel.Open;

        /// <summary>The picture's element, between header and footer.</summary>
        public VisualElement Picture => main;

        /// <summary>The column under the HUD line, top left, for HUD pieces beyond the web game (<see cref="HudRace"/>).</summary>
        public VisualElement TopLeft => topLeft;

        /// <summary>The phone's screens (null off the phone layout).</summary>
        public MenuFlow Menu => menu?.Flow;

        /// <summary>What prints the phone's signs (null off the phone layout).</summary>
        public Paintwork Paint => paint;

        /// <summary>On the phone, the game stops while any screen is up (a desktop never pauses: its chrome sits round the
        /// picture).</summary>
        public bool Paused => menu != null && menu.Flow.Open;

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

        /// <summary>The phone's ski tray, open (captures).</summary>
        public void OpenSkis() => phoneHud?.OpenSkis(true);

        /// <summary>1 2 3 and the picker's chips: the ski, kept with the feel.</summary>
        public void PickSki(int index)
        {
            if (index < 0 || index >= Skis.Ids.Length || !built) return;
            var id = Skis.Ids[index];
            if (id == ski) return;
            ski = id;
            Game.Session.Rider.Ski = Skis.Get(id);
            PaintPicker();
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
            if (phone) root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Yardsale"));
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
            down = Text(over, ShellText.StandUp(phone).ToUpperInvariant(), "box", "hike", "hidden");
            finishCard = Add(over, new VisualElement(), "card", "hidden");
            finishTitle = Text(finishCard, "", "strong");
            finishText = Text(finishCard, "");
            Add(finishCard, new VisualElement(), "buttons").Add(Chip(phone ? "Lift to the summit" : "Lift to the summit · T", () => Game.Session.Summit()));
        }

        Guide MakeGuide(int side)
        {
            var g = new Guide { Element = Add(over, new VisualElement(), "guide", side == 0 ? "left" : "right", "hidden") };
            // On the phone the sign is the way there (playtest 15); the web's only points.
            // Its corner is where the thumbs steer from: a thumb put down there steers, and only a tap goes.
            if (phone)
            {
                var (at, from) = (float.NegativeInfinity, Vector3.zero);
                g.Element.RegisterCallback<PointerDownEvent>(e => (at, from) = (Time.unscaledTime, e.position));
                g.Element.RegisterCallback<PointerUpEvent>(e => { if (Time.unscaledTime - at < .3f && (e.position - from).sqrMagnitude < 200) GoToSign(side); });
            }
            else g.Element.pickingMode = PickingMode.Ignore;
            g.Arrow = Add(g.Element, new VisualElement(), "arrow");
            // A CSS triangle: border-left 16px solid #ffd23f over 8px transparent above and below.
            g.Arrow.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.fillColor = g.ArrowColor;
                p.strokeColor = new Color32(0x14, 0x20, 0x2c, 0xff);
                p.lineWidth = 3;
                p.lineJoin = LineJoin.Round;
                p.BeginPath();
                p.MoveTo(new Vector2(0, 0));
                var size = g.Arrow.layout.width;
                p.LineTo(new Vector2(size, size / 2));
                p.LineTo(new Vector2(0, size));
                p.ClosePath();
                if (g.Icon != null) p.Stroke();
                p.Fill();
            };
            if (phone) g.Icon = Add(g.Element, Paintwork.Icon("summit", 25), "place");
            var words = Add(g.Element, new VisualElement(), "words");
            g.Kind = Text(words, "", "kind");
            g.Metres = Text(words, "", "metres");
            return g;
        }

        /// <summary>To where a signpost points, and what it is called.</summary>
        public void GoToSign(int side)
        {
            ref readonly var to = ref signposts.Side(side);
            if (!to.Shown || Paused || Game.Session.WipedOut) return;
            Haptics.Click();
            var name = signposts.KindName(to.Kind);
            Game.Session.GoTo(to.GoX, to.GoZ, to.Heading);
            Note(name);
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
            if (s.Ground.World != null) { signposts.AddWorld(s.Ground.World); signposts.AddCountry(s.Ground.World.Country); }
            view = new View(this);

            // Touch, where there is a touch screen.
            if (Game.Input is DeviceSkiInput device)
            {
                touch = device.Touch;
                touch.OverUi = OverUi;
            }
            shell.Phone = TouchSkiInput.Present || phone;
            s.Phone = phone;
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

            if (phone) BuildPhone();
            resolution = gameObject.AddComponent<HudResolution>();
            resolution.Game = Game;
        }

        /// <summary>The phone's own shell over the web's pieces: its screens, its HUD, and the paint on all of it.</summary>
        void BuildPhone()
        {
            paint = new Paintwork(SkiPrefs.LoadSigns());
            menu = new MenuView(main, Game, this, paint);
            phoneHud = new PhoneHud(over, paint, () => menu.Flow.Show(MenuScreen.Pause), Game.Session.PlantBeacon, Game.Session.Restart, () => SkiIndex, PickSki);
            Game.Session.OnBeaconChanged += _ => ShowBeacon();
            ShowBeacon();
            menu.Flow.Changed += screen => over.EnableInClassList("hidden", screen != MenuScreen.None && screen != MenuScreen.Feel);
            paint.Print(over);
            foreach (var card in new[] { finishCard, howto })
            {
                if (card == null) continue;
                paint.Sheet(card, card == howto ? Topic.HowTo : Topic.Race, true);
                paint.Print(card);
                card.Query<Label>().ForEach(l => paint.Ink(l, p => p.Ink));
                card.Query<Label>(className: "strong").ForEach(paint.Head);
                card.Query<Button>().ForEach(b => { paint.Button(b); paint.Ink(b, p => p.OnPrimary); });
            }
            foreach (var plate in new VisualElement[] { trick, hike, note, down, topLeft.Q(className: "race") })
            {
                if (plate == null) continue;
                paint.Plate(plate, plate == down ? Topic.Beacon : plate == trick ? Topic.Park : plate.ClassListContains("race") ? Topic.Race : Topic.Ride, true);
                plate.Query<Label>().ForEach(paint.Loud); // itself, if it is one, and all in it
            }
            foreach (var g in guides)
            {
                paint.Plate(g.Element, Topic.Ride, true);
                paint.Head(g.Kind);
                paint.Loud(g.Kind);
                paint.Loud(g.Metres);
                paint.Job(() => PaintGuide(g));
            }
            paint.Head(trick);
            paint.Loud(trick);
            crash = Add(over, Paintwork.Icon("crash", 36), "crash", "hidden"); // its own, over the sign: a label with a child is not sized by its words
            topLeft.Q(className: "race").Add(Paintwork.Icon("clock", 20, "on-corner"));
            if (!ShotCapture.Requested) menu.Flow.Show(MenuScreen.Title);
        }

        /// <summary>A signpost in the colour of the kind of place it points at.</summary>
        void PaintGuide(Guide g)
        {
            var p = paint.Palette;
            var topic = MenuTheme.Of(g.Place);
            g.Element.style.backgroundColor = (Color)Paintwork.Rgb(MenuTheme.Color(p, topic), (float)MenuTheme.RidingSign);
            g.ArrowColor = Paintwork.Rgb(p.OnPlate);
            g.Icon.style.backgroundImage = Paintwork.Picture("Icons/" + MenuTheme.Icon(g.Place));
            g.Arrow.MarkDirtyRepaint();
        }

        /// <summary>The phone's beacon: its place on the height line, and the way back to it.</summary>
        void ShowBeacon()
        {
            var s = Game.Session;
            phoneHud.Beacon = s.Beacon is { } b ? (float)s.DownAt(b.X, b.Z) : -1;
        }

        Slider timeSlider;
        Label timeValue;
        double shownHour = -1;

        public static string TimeText(double h)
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
            skiModel.text = def.Model;
            int[] n = { def.Carve, def.Float, def.Stability, def.Playful, def.Pop };
            for (var k = 0; k < 5; k++) skiBars[k].style.width = Length.Percent(n[k] * 10);
            skiBlurb.text = ShellText.Blurb(ski);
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
            if (root?.panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            var picked = root.panel.Pick(p);
            foreach (var g in guides) if (picked != null && (picked == g.Element || g.Element.Contains(picked))) return false;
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
            if (howto != null && !Paused && (now > howtoUntil || (touch != null && touch.Touch.Any))) PutHowToAway(now);
            if (phone) Phone(now);
            if (phoneHud != null && touch != null && touch.Touch.Any) phoneHud.OpenSkis(false);
            feel.Tick();
            Wheel();
            Sliders();

            if (shell.Update(s, now))
            {
                if (shell.TopVersion != topShown)
                {
                    topShown = shell.TopVersion;
                    if (phoneHud == null) hudLine.text = shell.Top;
                    else phoneHud.Update(shell, s.WholeM);
                }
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
                    down.EnableInClassList("hidden", shell.Card != ShellHud.CardKind.Wipeout);
                    crash?.EnableInClassList("hidden", shell.Card != ShellHud.CardKind.Wipeout);
                    if (shell.Card == ShellHud.CardKind.Wipeout)
                    {
                        // Down in the snow there is one thing to do: nothing else is said, and the ski tray shuts.
                        noteUntil = 0;
                        note.AddToClassList("hidden");
                        phoneHud?.OpenSkis(false);
                    }
                    finishCard.EnableInClassList("hidden", shell.Card != ShellHud.CardKind.Finish);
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

        /// <summary>The phone layout's frame: the scale and safe area when the screen changes, the how-to put away by the menu.</summary>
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
                menu.Inset(l / unit, t / unit, r / unit, b / unit);
            }
            if (howto != null && !howtoFading)
            {
                // It waits behind the title, and its time runs once skiing.
                howto.EnableInClassList("hidden", menu.Flow.Open);
                if (menu.Flow.Open) howtoUntil = now + 12;
            }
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
            ScaleForPhone(panelSettings);
        }

        public static void ScaleForPhone(PanelSettings panel)
        {
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = (float)HudScale.PhonePixelsPerUnit(MobileTier.Dpi);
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
                Groom.SurveyedRuns(ground.SurveyKey, surveyed);
            }
            if (now - guideAt < .25f) return;
            guideAt = now;
            scout ??= ground.Scout(42);
            scout.Update(wp.X, wp.Z);
            var onGroomed = ShellHud.SnowKind(s.S.Snow) == 2;
            if (!signposts.Update(now, wp, s.WipedOut, onGroomed, s.ToValley ? double.PositiveInfinity : s.BaseRadius, view, surveyed, scout.Near, ground)) return;
            if (signposts.Version == guidesShown) return;
            guidesShown = signposts.Version;
            for (var k = 0; k < 2; k++)
            {
                var pick = signposts.Side(k);
                var g = guides[k];
                g.Element.EnableInClassList("hidden", !pick.Shown);
                if (!pick.Shown) continue;
                // The phone's stay along the bottom (Yardsale.uss): the arrow does the pointing.
                if (!phone) g.Element.style.top = (float)pick.Top;
                g.Arrow.style.rotate = new Rotate(new Angle((float)pick.Angle, AngleUnit.Radian));
                var place = signposts.KindName(pick.Kind);
                g.Kind.text = place.ToUpperInvariant();
                if (paint != null && place != g.Place) { g.Place = place; PaintGuide(g); }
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
        public static void Font(VisualElement root)
        {
            if (!faceTried)
            {
                faceTried = true;
                // On the phone this is only what shows before a sign style has been read (Paintwork).
                face = MobileTier.Phone ? SystemFace("Avenir Next", "Demi Bold") ?? SystemFace("Helvetica Neue", "Medium") : SystemFace("Berkeley Mono") ?? SystemFace("Menlo");
                if (face != null)
                {
                    var symbols = SystemFace("Apple Symbols");
                    if (symbols != null) face.fallbackFontAssetTable = new List<FontAsset> { symbols };
                }
            }
            if (face != null) root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(face));
        }

        /// <summary>A face the machine has, or null.</summary>
        public static FontAsset SystemFace(string family, string style = "Regular")
        {
            try { return FontAsset.CreateFontAsset(family, style); }
            catch (Exception) { return null; }
        }
    }
}
