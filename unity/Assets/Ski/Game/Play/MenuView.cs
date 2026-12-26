using System;
using System.Collections.Generic;
using System.Linq;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// The phone's screens (<see cref="MenuFlow"/> says which is up), kept to what a skier needs: the title, pause, the
    /// trail map to pick a line from, the skis, a few settings, how to ski. The painted mountain is behind them and the
    /// words are on signs, set down its middle. Built once, laid out by Yardsale.uss, printed by <see cref="Paintwork"/>.
    /// It holds no rules: a tap calls the game.
    /// </summary>
    public sealed class MenuView
    {
        public readonly MenuFlow Flow = new();
        public readonly VisualElement Root;

        readonly SkiGame game;
        readonly SkiHud hud;
        readonly Paintwork paint;
        readonly Dictionary<MenuScreen, VisualElement> screens = new();
        readonly VisualElement map, front, block;
        readonly List<Action> refresh = new();
        readonly List<VisualElement> pinMarks = new();
        VisualElement pins, legend, titleLogo;
        double[] spotX, spotY, pinX, pinY;

        public MenuView(VisualElement parent, SkiGame game, SkiHud hud, Paintwork paint)
        {
            (this.game, this.hud, this.paint) = (game, hud, paint);
            Root = Box(parent, "menus");
            paint.Print(Root);
            map = Box(Root, "fill");
            paint.Map(map, "title");
            front = Box(Root, "fill");
            paint.Map(front, "map");
            block = Box(Root, "fill"); // takes every finger that misses a button
            Title(); Pause(); Mountain(); SkiRack(); Settings(); HowTo(); Feel(); Share();
            Flow.Changed += Show;
            Show(MenuScreen.None);
        }

        // --- pieces ---

        static VisualElement Box(VisualElement parent, params string[] classes)
        {
            var e = new VisualElement();
            foreach (var c in classes) e.AddToClassList(c);
            parent.Add(e);
            return e;
        }

        VisualElement Screen_(MenuScreen screen) => screens[screen] = Box(Root, "screen", "on-" + screen.ToString().ToLowerInvariant());

        Label Say(VisualElement parent, string text, Func<Palette, uint> ink, params string[] classes)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("say");
            foreach (var c in classes) l.AddToClassList(c);
            parent.Add(l);
            if (ink != null) paint.Ink(l, ink);
            return l;
        }

        Label Head(VisualElement parent, string text, Func<Palette, uint> ink, params string[] classes)
        {
            var l = Say(parent, text, ink, classes);
            l.AddToClassList("head");
            paint.Head(l);
            return l;
        }

        static Button Tap(VisualElement parent, Action click, params string[] classes)
        {
            var sound = Array.IndexOf(classes, "back") >= 0 ? Sound.Back : Array.IndexOf(classes, "main-sign") >= 0 ? Sound.Confirm : Sound.Click;
            var b = new Button(() => { Haptics.Click(); SoundView.Tap(sound); click(); }) { focusable = false };
            b.AddToClassList("tap");
            foreach (var c in classes) b.AddToClassList(c);
            parent.Add(b);
            return b;
        }

        /// <summary>The one thing most people came to this screen to do.</summary>
        void Main(VisualElement parent, string word, Action click)
        {
            var b = Tap(parent, click, "main-sign");
            paint.Button(b);
            Head(b, word, p => p.OnPrimary);
        }

        /// <summary>A few ways off a screen, side by side, each in the colour of where it goes.</summary>
        void Strip(VisualElement parent, params (string word, string icon, Topic topic, Action click)[] ways)
        {
            var strip = Box(parent, "strip");
            foreach (var (word, icon, topic, click) in ways)
            {
                var way = Tap(strip, click, "strip-way");
                paint.Plate(way, topic);
                way.Add(Paintwork.Icon(icon, 28));
                Head(way, word, p => MenuTheme.On(p, topic));
            }
        }

        /// <summary>A screen's name across the top, the way back at its left.</summary>
        void Header(VisualElement screen, string name, string icon, Topic topic)
        {
            var bar = Box(screen, "header-sign");
            paint.Plate(bar, topic);
            Head(bar, name, p => MenuTheme.On(p, topic));
            bar.Add(Paintwork.Icon(icon, 30, "header-icon"));
            var back = Tap(bar, Flow.Back, "back");
            back.generateVisualContent += ctx =>
            {
                float x = back.layout.width / 2, y = back.layout.height / 2;
                var p = ctx.painter2D;
                p.strokeColor = Paintwork.Rgb(MenuTheme.On(paint.Palette, topic));
                p.lineWidth = 2.6f;
                p.BeginPath(); p.MoveTo(new Vector2(x + 4, y - 8)); p.LineTo(new Vector2(x - 4, y)); p.LineTo(new Vector2(x + 4, y + 8)); p.Stroke();
            };
            paint.Job(back.MarkDirtyRepaint);
        }

        /// <summary>A sheet low on the screen, so the summit and the sky (or the skier) stay in sight over it.</summary>
        VisualElement Sheet(VisualElement screen, Topic topic, params string[] classes)
        {
            var sheet = Box(Box(screen, "low"), "sheet");
            foreach (var c in classes) sheet.AddToClassList(c);
            paint.Sheet(sheet, topic);
            return sheet;
        }

        /// <summary>One of several: a faint patch, filled in when it is the one on.</summary>
        void Choice(VisualElement parent, Topic topic, Func<bool> on, Action pick, string word, string about, params string[] classes)
        {
            var b = Tap(parent, () => { pick(); Refresh(); }, classes);
            b.AddToClassList("choice");
            var words = new List<Label>();
            if (about != null) { words.Add(Head(b, word, null)); words.Add(Say(b, about, null, "small")); }
            else words.Add(Say(b, word, null));
            void Show()
            {
                var chosen = on();
                b.style.backgroundColor = (Color)Paintwork.Rgb(chosen ? MenuTheme.Color(paint.Palette, topic) : paint.Palette.Ink, chosen ? 1 : .07f);
                foreach (var w in words) w.style.color = (Color)Paintwork.Rgb(chosen ? MenuTheme.On(paint.Palette, topic) : paint.Palette.Ink);
            }
            refresh.Add(Show);
            paint.Job(Show);
        }

        void Choices(VisualElement sheet, string name, params (string word, Func<bool> on, Action pick)[] ways)
        {
            Head(sheet, name, p => p.Ink, "label");
            var row = Box(sheet, "choices");
            foreach (var (word, on, pick) in ways) Choice(row, Topic.Settings, on, pick, word, null, "segment");
        }

        void Refresh() { foreach (var r in refresh) r(); }

        void Go(Action act) { act(); Flow.Close(); }

        (string, string, Topic, Action)[] Ways() => new (string, string, Topic, Action)[]
        {
            ("TRAILS", "trails", Topic.Trails, () => Flow.Push(MenuScreen.Mountain)), ("SKIS", "skis", Topic.Skis, () => Flow.Push(MenuScreen.Skis)), ("SETTINGS", "settings", Topic.Settings, () => Flow.Push(MenuScreen.Settings)),
        };

        // --- screens ---

        void Title()
        {
            var s = Screen_(MenuScreen.Title);
            s.Add(titleLogo = paint.Logo());
            Box(s, "grow").pickingMode = PickingMode.Ignore;
            Main(s, "DROP IN", () =>
            {
                if (game.Shared != null && game.Shared.MustAsk) Flow.Push(MenuScreen.Share);
                else Flow.Close();
            });
            Strip(s, Ways());
        }

        void Pause()
        {
            var s = Screen_(MenuScreen.Pause);
            var sheet = Sheet(s, Topic.Ride, "pause-sheet");
            Head(sheet, "PAUSED", p => p.Ink, "big");
            var run = Say(sheet, "", p => p.Ink, "small");
            refresh.Add(() => run.text = $"{JsMath.Round(game.Session.DistanceM / 10) * 10:N0} m skied");
            Main(sheet, "KEEP SKIING", Flow.Close);
            Strip(sheet, Ways());
            var remove = Tap(sheet, () => { game.Session.ClearBeacon(); Refresh(); }, "link");
            Say(remove, "Remove beacon", p => p.Ink, "small");
            refresh.Add(() => remove.EnableInClassList("hidden", game.Session.Beacon == null));
        }

        void Mountain()
        {
            var s = Screen_(MenuScreen.Mountain);
            pins = Box(s, "fill");
            pins.pickingMode = PickingMode.Ignore;
            pins.generateVisualContent += Leaders;
            pins.RegisterCallback<GeometryChangedEvent>(_ => PlacePins());
            Header(s, "TRAILS", "trails", Topic.Trails);
            Box(s, "grow").pickingMode = PickingMode.Ignore;
            legend = Box(s, "legend");
            paint.Sheet(legend, Topic.Trails);
            legend.RegisterCallback<GeometryChangedEvent>(_ => PlacePins());
            var scroll = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("legend-list");
            legend.Add(scroll);
            var spots = game.Seed == TrailMap.PaintedSeed ? Json.Parse(Resources.Load<TextAsset>("UI/Map/pins").text) as Dictionary<string, object> : null;
            var xs = new List<double>();
            var ys = new List<double>();
            // Easiest first, as a legend lists them.
            var number = 0;
            foreach (var name in game.Session.Views.Select(v => v.name).OrderBy(n => TrailMap.Entry(n).sign))
            {
                var (label, sign) = TrailMap.Entry(name);
                var drop = name;
                var n = (++number).ToString();
                var row = Tap(scroll.contentContainer, () => Go(() => game.Session.Drop(drop)), "trail");
                row.Add(paint.Mark(sign, n, false));
                Say(row, label, p => p.Ink, "trail-name");
                if (spots == null || !spots.TryGetValue(name, out var o) || o is not List<object> at) continue;
                var pin = Tap(pins, () => Go(() => game.Session.Drop(drop)), "pin");
                pin.Add(paint.Mark(sign, n, true));
                pinMarks.Add(pin);
                xs.Add(Json.Num(at[0]));
                ys.Add(Json.Num(at[1]));
            }
            (spotX, spotY) = (xs.ToArray(), ys.ToArray());
        }

        /// <summary>The pins where the painted map shows their drops (it fills the screen, cropped at the sides or the
        /// top), moved apart so each can be tapped.</summary>
        void PlacePins()
        {
            float w = pins.layout.width, h = pins.layout.height;
            if (!(w > 0) || !(legend.layout.y > 0) || spotX.Length == 0) return;
            const float aspect = 900f / 1948;
            float mapW = Mathf.Max(w, h * aspect), mapH = mapW / aspect, left = (w - mapW) / 2, top = h - mapH;
            pinX = new double[spotX.Length];
            pinY = new double[spotX.Length];
            for (var i = 0; i < spotX.Length; i++) (pinX[i], pinY[i]) = (left + spotX[i] * mapW, top + spotY[i] * mapH);
            TrailMap.Spread(pinX, pinY, 34, 24, h * .19, w - 24, legend.layout.y - 20);
            for (var i = 0; i < pinMarks.Count; i++) (pinMarks[i].style.left, pinMarks[i].style.top) = ((float)pinX[i], (float)pinY[i]);
            pins.MarkDirtyRepaint();
        }

        void Leaders(MeshGenerationContext ctx)
        {
            if (pinX == null) return;
            float w = pins.layout.width, h = pins.layout.height, mapW = Mathf.Max(w, h * 900 / 1948), mapH = mapW * 1948 / 900, left = (w - mapW) / 2, top = h - mapH;
            var p = ctx.painter2D;
            for (var i = 0; i < pinX.Length; i++)
            {
                var spot = new Vector2(left + (float)spotX[i] * mapW, top + (float)spotY[i] * mapH);
                p.strokeColor = p.fillColor = Paintwork.Rgb(paint.Palette.Ink);
                p.lineWidth = 1.6f;
                p.BeginPath(); p.MoveTo(spot); p.LineTo(new Vector2((float)pinX[i], (float)pinY[i])); p.Stroke();
                p.BeginPath(); p.Arc(spot, 3, 0, 360); p.Fill();
            }
        }

        void SkiRack()
        {
            var s = Screen_(MenuScreen.Skis);
            Header(s, "SKIS", "skis", Topic.Skis);
            var sheet = Sheet(s, Topic.Skis);
            for (var i = 0; i < Skis.All.Length; i++)
            {
                var index = i;
                Choice(sheet, Topic.Skis, () => hud.SkiIndex == index, () => hud.PickSki(index), Skis.All[i].Name.ToUpperInvariant(), ShellText.SkiFor(Skis.Ids[i]), "ski");
                sheet[sheet.childCount - 1].Insert(0, PhoneHud.Topsheet(Skis.Ids[i], 1.25f));
            }
        }

        void Settings()
        {
            var s = Screen_(MenuScreen.Settings);
            Header(s, "SETTINGS", "settings", Topic.Settings);
            var sheet = Sheet(s, Topic.Settings);
            var cam = game.Chase.Cam;
            (string, Func<bool>, Action) View(string name, double scale)
            {
                var d = CameraSettings.PhoneDistance(scale);
                return (name, () => Math.Abs(cam.Distance - d) < .02, () => { cam.Distance = d; game.SaveCamera(); });
            }
            (string, Func<bool>, Action) Hour(string name, double hour) => (name, () => Math.Abs(Stage.Time.Hour - hour) < 1.5, () => Stage.SetHour(hour));
            (string, Func<bool>, Action) Signs(int k) => (MenuTheme.Palettes[k].Name, () => paint.Style == k, () => { paint.Set(k); SkiPrefs.SaveSigns(k); });
            // The one just picked, felt.
            (string, Func<bool>, Action) Taps(string name, float strength) => (name, () => Mathf.Abs(Haptics.Strength - strength) < .1f, () => { Haptics.Strength = strength; Haptics.Give(Ski.Sim.Play.Tap.Heavy, 1); });
            (string, Func<bool>, Action) Loud(string name, float volume) => (name, () => Mathf.Abs(SoundView.Volume - volume) < .1f, () => SoundView.Volume = volume);
            Choices(sheet, "CAMERA", View("Close", CameraSettings.PhoneClose), View("Medium", CameraSettings.PhoneMid), View("Far", CameraSettings.PhoneFar));
            Choices(sheet, "LIGHT", Hour("Dawn", TimeOfDay_.Dawn), Hour("Midday", TimeOfDay_.Midday), Hour("Dusk", TimeOfDay_.Dusk), Hour("Night", TimeOfDay_.Night));
            Choices(sheet, "SIGNS", Signs(0), Signs(1), Signs(2));
            Choices(sheet, "SOUND", Loud("Off", 0), Loud("Low", .4f), Loud("Full", 1));
            Choices(sheet, "VIBRATION", Taps("Off", 0), Taps("Light", .5f), Taps("Full", 1));
            if (game.Shared != null && game.Shared.CanShare)
            {
                sheet.AddToClassList("many"); // a row more than a small phone has room for
                Choices(sheet, "SHARE MY TRACKS", ("On", () => game.Shared.Share, () => game.Shared.Share = true), ("Off", () => !game.Shared.Share, () => game.Shared.Share = false));
            }
            Strip(sheet, ("HOW TO SKI", "slow", Topic.HowTo, () => Flow.Push(MenuScreen.HowTo)), ("TUNE FEEL", "turn", Topic.Ride, () => Flow.Push(MenuScreen.Feel)));
            // The App Store wants the privacy policy reachable inside the app (guideline 5.1.1).
            Say(Tap(sheet, () => Application.OpenURL(SkiHud.PrivacyPolicyUrl), "link"), "Privacy policy", p => p.Ink, "small");
        }

        /// <summary>The hours the light can be set to on the phone (a desktop has a dial).</summary>
        static class TimeOfDay_
        {
            public const double Dawn = Ski.Sim.Look.TimeOfDay.Sunrise, Midday = 12, Dusk = 18, Night = 22;
        }

        void HowTo()
        {
            var s = Screen_(MenuScreen.HowTo);
            Header(s, "HOW TO SKI", "slow", Topic.HowTo);
            var sheet = Sheet(s, Topic.HowTo);
            foreach (var (what, how, icon) in ShellText.PhoneMoves)
            {
                var row = Box(sheet, "move");
                row.Add(Paintwork.Icon(icon, 36));
                var words = Box(row, "move-words");
                Head(words, what, p => p.Ink);
                Say(words, how, p => p.Ink, "small");
            }
        }

        /// <summary>Asked once, before anything is sent. Both answers are as easy and lead to the snow.</summary>
        void Share()
        {
            var s = Screen_(MenuScreen.Share);
            var sheet = Sheet(s, Topic.Settings);
            Head(sheet, "SHARE YOUR TRACKS?", p => p.Ink, "big");
            Say(sheet, ShellText.ShareAsk, p => p.Ink, "small").style.whiteSpace = WhiteSpace.Normal;
            void Answer(bool yes) { if (game.Shared != null) game.Shared.Share = yes; Flow.Close(); }
            foreach (var (word, yes) in new[] { ("YES, SHARE", true), ("NOT NOW", false) })
            {
                Main(sheet, word, () => Answer(yes));
                sheet[sheet.childCount - 1].style.marginTop = 14;
            }
            Say(Tap(sheet, () => Application.OpenURL(SkiHud.PrivacyPolicyUrl), "link"), "Privacy policy", p => p.Ink, "small");
        }

        void Feel() => Header(Screen_(MenuScreen.Feel), "FEEL", "turn", Topic.Ride);

        // --- the frame ---

        void Show(MenuScreen screen)
        {
            Root.EnableInClassList("hidden", screen == MenuScreen.None);
            foreach (var (key, e) in screens) e.EnableInClassList("hidden", key != screen);
            // The painted mountain is behind everything but pause and the feel panel, which are over the real one.
            map.EnableInClassList("hidden", screen is MenuScreen.Pause or MenuScreen.Feel or MenuScreen.Mountain);
            front.EnableInClassList("hidden", screen != MenuScreen.Mountain);
            hud.ShowFeel(screen == MenuScreen.Feel);
            if (screen != MenuScreen.None) Refresh();
        }

        /// <summary>The logo pictures are 1024 by 640.</summary>
        public static void FitLogo(VisualElement logo, float width) => (logo.style.width, logo.style.height) = (width, width / 1.6f);

        /// <summary>The safe area, in panel units.</summary>
        public void Inset(float left, float top, float right, float bottom)
        {
            foreach (var e in screens.Values)
            {
                // The same at both sides, so the middle of a sign is the middle of the screen.
                e.style.paddingLeft = e.style.paddingRight = Mathf.Max(left, right) + 20;
                e.style.paddingTop = top + 10;
                e.style.paddingBottom = bottom + 18;
            }
            // As big as the sky over the painted summit allows, on any phone.
            float w = Root.layout.width, sky = Root.layout.height * .30f - top - 10;
            if (w > 0 && sky > 0) FitLogo(titleLogo, Mathf.Min(w * .88f, sky * 1.6f));
        }
    }
}
