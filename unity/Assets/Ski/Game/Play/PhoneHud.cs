using System;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// What the phone shows while skiing: the speed on a sign at the top middle; pause at its left; the avalanche beacon,
    /// which marks the spot, at its right, the skis below it, and the way back to the beacon once there is one; and down the left edge the mountain as a
    /// line, summit to base, with the skier and the beacon on it. Set only when what it shows changes.
    /// </summary>
    public sealed class PhoneHud
    {
        static readonly string[] Numbers = new string[400];

        readonly Paintwork paint;
        readonly Label speed, left;
        readonly VisualElement run, planted;
        readonly Button back;
        long kmh = -1, leftShown = -1;
        float down, beacon = -1;

        public PhoneHud(VisualElement over, Paintwork paint, Action pause, Action plant, Action goBack, Func<int> ski, Action<int> pickSki)
        {
            this.paint = paint;
            Key(over, pause, "pause-button", Topic.Ride, "pause");
            Key(over, plant, "beacon-button", Topic.Beacon, "beacon");
            Key(over, () => OpenSkis(tray.ClassListContains("hidden")), "ski-button", Topic.Skis, "skis");
            back = Key(over, goBack, "beacon-back", Topic.Beacon, "return");

            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            middle.AddToClassList("speed-place");
            over.Add(middle);
            speed = new Label("0 km/h") { pickingMode = PickingMode.Ignore };
            speed.AddToClassList("speed");
            paint.Plate(speed, Topic.Ride, true);
            paint.Head(speed);
            paint.Loud(speed);
            middle.Add(speed);

            run = new VisualElement { pickingMode = PickingMode.Ignore };
            run.AddToClassList("run");
            run.generateVisualContent += Run;
            over.Add(run);
            left = new Label { pickingMode = PickingMode.Ignore };
            left.AddToClassList("run-left");
            paint.Fill(left, p => p.Plate, (float)MenuTheme.RidingSign);
            paint.Loud(left);
            run.Add(left);
            run.Add(planted = Paintwork.Icon("beacon", BeaconSize, "run-beacon"));
            run.RegisterCallback<GeometryChangedEvent>(_ => planted.style.top = Y(beacon) - BeaconSize / 2f);
            paint.Job(run.MarkDirtyRepaint);
            Beacon = -1;

            // The skis there are, each as it is painted: tap one and it is on.
            tray = new VisualElement();
            tray.AddToClassList("ski-tray");
            paint.Sheet(tray, Topic.Skis, true);
            over.Add(tray);
            for (var i = 0; i < Skis.All.Length; i++)
            {
                var index = i;
                var row = new Button(() => { Haptics.Click(); SoundView.Tap(); pickSki(index); OpenSkis(false); }) { focusable = false };
                row.AddToClassList("tap");
                row.AddToClassList("tray-ski");
                tray.Add(row);
                row.Add(Topsheet(Skis.Ids[i], .82f));
                var name = new Label(Skis.All[i].Name.ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("tray-name");
                paint.Head(name);
                row.Add(name);
                void Mark()
                {
                    var on = ski() == index;
                    row.style.backgroundColor = (Color)Paintwork.Rgb(MenuTheme.Color(paint.Palette, Topic.Skis), on ? .85f : 0);
                    name.style.color = (Color)Paintwork.Rgb(on ? paint.Palette.OnPlate : paint.Palette.Ink);
                }
                paint.Job(Mark);
                marks += Mark;
            }
            OpenSkis(false);
        }

        readonly VisualElement tray;
        readonly Action marks;

        public void OpenSkis(bool open)
        {
            if (open) marks();
            if (tray.ClassListContains("hidden") == open) tray.EnableInClassList("hidden", !open);
        }

        /// <summary>A ski lying on its side, from its own painted art (the topsheet is the picture's first 94 rows of 320).</summary>
        public static VisualElement Topsheet(string id, float scale)
        {
            var def = Skis.Get(id);
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = (float)def.Length * 84 * scale;
            e.style.height = (float)def.Widest * 150 * scale;
            e.style.flexShrink = 0;
            e.style.backgroundImage = Resources.Load<Texture2D>("Textures/Skier/ski-" + id);
            e.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100 * 320 / 94f));
            e.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top);
            e.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
            // The tail squared off, or turned up like the tip on a twin; the tip round.
            var tail = id == "powder" ? 9 : 3;
            e.style.borderTopLeftRadius = e.style.borderBottomLeftRadius = tail * scale;
            e.style.borderTopRightRadius = e.style.borderBottomRightRadius = 11 * scale;
            return e;
        }

        /// <summary>Where the beacon is, 0 at the summit to 1 at the base; less than 0 for none.</summary>
        public float Beacon
        {
            set
            {
                beacon = value;
                back.EnableInClassList("hidden", value < 0);
                planted.EnableInClassList("hidden", value < 0);
                planted.style.top = Y(value) - BeaconSize / 2f;
            }
        }

        Button Key(VisualElement over, Action tap, string place, Topic topic, string icon)
        {
            var b = new Button(() => { Haptics.Click(); SoundView.Tap(); tap(); }) { focusable = false };
            b.AddToClassList("tap");
            b.AddToClassList("key-sign");
            b.AddToClassList(place);
            var plate = new VisualElement { pickingMode = PickingMode.Ignore };
            plate.AddToClassList("key-plate");
            paint.Plate(plate, topic, true);
            plate.Add(Paintwork.Icon(icon, icon == "pause" ? 19 : 27));
            b.Add(plate);
            over.Add(b);
            return b;
        }

        /// <summary>The line's room above and below, for the summit's mark and the dot.</summary>
        const float Top = 13, End = 6;
        const int BeaconSize = 18;
        float Y(float t) => Top + t * (run.layout.height - Top - End);

        /// <summary>The way down: a straight line, solid as far as it has been skied, a peak at its head.</summary>
        void Run(MeshGenerationContext ctx)
        {
            if (!(run.layout.height > Top + End)) return;
            var p = ctx.painter2D;
            const float x = 8;
            Vector2 At(float t) => new(x, Y(t));
            void Trail(float to, float wide, Color c)
            {
                p.strokeColor = c;
                p.lineWidth = wide;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                p.MoveTo(At(0));
                p.LineTo(At(to));
                p.Stroke();
            }
            var pal = paint.Palette;
            // Edged in the sign's colour: a white line alone is lost on snow.
            Trail(1, 6.5f, Paintwork.Rgb(pal.Plate));
            Trail(1, 3.2f, Paintwork.Rgb(pal.Paper));
            if (down > .004f) Trail(down, 3.2f, Paintwork.Rgb(pal.Primary));
            p.fillColor = Paintwork.Rgb(pal.Plate);
            p.strokeColor = Paintwork.Rgb(pal.Paper);
            p.lineWidth = 1.6f;
            p.lineCap = LineCap.Butt;
            p.BeginPath(); p.MoveTo(new Vector2(x, 2)); p.LineTo(new Vector2(x + 6.5f, 12.5f)); p.LineTo(new Vector2(x - 6.5f, 12.5f)); p.ClosePath(); p.Stroke(); p.Fill();
            p.fillColor = Paintwork.Rgb(pal.Primary);
            p.strokeColor = Paintwork.Rgb(pal.Paper);
            p.lineWidth = 1.6f;
            p.BeginPath(); p.Arc(At(down), 4.5f, 0, 360); p.Fill(); p.Stroke();
        }

        /// <param name="base_">How far the base is from the summit, metres.</param>
        public void Update(ShellHud shell, double base_)
        {
            if (shell.Kmh != kmh)
            {
                kmh = shell.Kmh;
                var n = (int)Math.Min(Numbers.Length - 1, Math.Max(0, kmh));
                speed.text = Numbers[n] ??= n + " km/h";
            }
            if (shell.Left == leftShown) return;
            leftShown = shell.Left;
            var off = leftShown == ShellHud.NoLeft;
            left.EnableInClassList("hidden", off);
            if (!off) left.text = leftShown + " m";
            down = off ? 1 : Mathf.Clamp01((float)(1 - leftShown / Math.Max(1, base_)));
            left.style.top = Y(down) - 9;
            run.MarkDirtyRepaint();
        }
    }
}
