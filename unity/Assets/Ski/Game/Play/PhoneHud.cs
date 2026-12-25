using System;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// What the phone shows while skiing: the speed on a sign at the top middle; pause at its left; the flag that leaves
    /// a beacon at its right, the skis below it, and the way back to the beacon once there is one; and down the left edge the mountain as a
    /// line, summit to base, with the skier and the beacon on it. Set only when what it shows changes.
    /// </summary>
    public sealed class PhoneHud
    {
        static readonly string[] Numbers = new string[400];

        readonly Paintwork paint;
        readonly Label speed, left;
        readonly VisualElement run;
        readonly Button back;
        long kmh = -1, leftShown = -1;
        float down, beacon = -1;

        public PhoneHud(VisualElement over, Paintwork paint, Action pause, Action plant, Action goBack, Func<int> ski, Action<int> pickSki)
        {
            this.paint = paint;
            Key(over, pause, "pause-button", Topic.Ride, (p, c) => { Line(p, 3.6f, c + new Vector2(-4, -6), c + new Vector2(-4, 6)); Line(p, 3.6f, c + new Vector2(4, -6), c + new Vector2(4, 6)); });
            Key(over, plant, "beacon-button", Topic.Beacon, (p, c) =>
            {
                Line(p, 2.2f, c + new Vector2(-6, -9), c + new Vector2(-6, 9));
                Flag(p, c + new Vector2(-6, -9), 14, 10);
            });
            Key(over, () => OpenSkis(tray.ClassListContains("hidden")), "ski-button", Topic.Skis, (p, c) =>
            {
                // A pair, side by side, tips up and turned out.
                foreach (var side in new[] { -1, 1 })
                {
                    Vector2 At(float x, float y) => c + new Vector2(side * x, y);
                    p.lineWidth = 3.4f;
                    p.BeginPath(); p.MoveTo(At(3.6f, 11)); p.LineTo(At(3.6f, -5)); p.BezierCurveTo(At(3.6f, -8), At(4.4f, -10), At(7, -11.5f)); p.Stroke();
                    Line(p, 2.2f, At(6.6f, 2), At(3.6f, 2));
                }
            });
            back = Key(over, goBack, "beacon-back", Topic.Beacon, (p, c) =>
            {
                // Up and back round to the left, as an undo is drawn.
                p.lineWidth = 2.4f;
                p.BeginPath(); p.MoveTo(c + new Vector2(-4, -4)); p.LineTo(c + new Vector2(2.5f, -4)); p.Arc(c + new Vector2(2.5f, 1.5f), 5.5f, -90, 90); p.LineTo(c + new Vector2(-5, 7)); p.Stroke();
                p.BeginPath(); p.MoveTo(c + new Vector2(-10, -4)); p.LineTo(c + new Vector2(-3, -9)); p.LineTo(c + new Vector2(-3, 1)); p.ClosePath(); p.Fill();
            });

            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            middle.AddToClassList("speed-place");
            over.Add(middle);
            speed = new Label("0 km/h") { pickingMode = PickingMode.Ignore };
            speed.AddToClassList("speed");
            paint.Plate(speed);
            paint.Head(speed);
            paint.Ink(speed, p => p.OnPlate);
            middle.Add(speed);

            run = new VisualElement { pickingMode = PickingMode.Ignore };
            run.AddToClassList("run");
            run.generateVisualContent += Run;
            over.Add(run);
            left = new Label { pickingMode = PickingMode.Ignore };
            left.AddToClassList("run-left");
            paint.Fill(left, p => p.Plate, (float)MenuTheme.SignOpacity);
            paint.Ink(left, p => p.OnPlate);
            run.Add(left);
            paint.Job(run.MarkDirtyRepaint);
            Beacon = -1;

            // The skis there are, each as it is painted: tap one and it is on.
            tray = new VisualElement();
            tray.AddToClassList("ski-tray");
            paint.Sheet(tray, Topic.Skis);
            over.Add(tray);
            for (var i = 0; i < Skis.All.Length; i++)
            {
                var index = i;
                var row = new Button(() => { pickSki(index); OpenSkis(false); }) { focusable = false };
                row.AddToClassList("tap");
                row.AddToClassList("tray-ski");
                tray.Add(row);
                row.Add(Topsheet(Skis.Ids[i], 1));
                var name = new Label(Skis.All[i].Name.ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("tray-name");
                paint.Head(name);
                row.Add(name);
                void Mark()
                {
                    var on = ski() == index;
                    row.style.backgroundColor = (Color)Paintwork.Rgb(MenuTheme.Color(paint.Palette, Topic.Skis), on ? .92f : 0);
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
                run.MarkDirtyRepaint();
            }
        }

        Button Key(VisualElement over, Action tap, string place, Topic topic, Action<Painter2D, Vector2> icon)
        {
            var b = new Button(tap) { focusable = false };
            b.AddToClassList("tap");
            b.AddToClassList("key-sign");
            b.AddToClassList(place);
            paint.Plate(b, topic);
            b.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.strokeColor = p.fillColor = Paintwork.Rgb(paint.Palette.OnPlate);
                p.lineCap = LineCap.Butt;
                icon(p, b.layout.size / 2);
            };
            over.Add(b);
            return b;
        }

        static void Line(Painter2D p, float width, Vector2 a, Vector2 b)
        {
            p.lineWidth = width;
            p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.Stroke();
        }

        static void Flag(Painter2D p, Vector2 at, float long_, float tall)
        {
            p.BeginPath(); p.MoveTo(at); p.LineTo(at + new Vector2(long_, tall / 2)); p.LineTo(at + new Vector2(0, tall)); p.ClosePath(); p.Fill();
        }

        /// <summary>The line's room above and below, for the summit's mark and the dot.</summary>
        const float Top = 16, End = 8;
        float Y(float t) => Top + t * (run.layout.height - Top - End);

        /// <summary>The way down: a straight line, solid as far as it has been skied, a peak at its head.</summary>
        void Run(MeshGenerationContext ctx)
        {
            if (!(run.layout.height > Top + End)) return;
            var p = ctx.painter2D;
            const float x = 9;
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
            Trail(1, 8, Paintwork.Rgb(pal.Plate));
            Trail(1, 4, Paintwork.Rgb(pal.Paper));
            if (down > .004f) Trail(down, 4, Paintwork.Rgb(pal.Primary));
            p.fillColor = Paintwork.Rgb(pal.Plate);
            p.strokeColor = Paintwork.Rgb(pal.Paper);
            p.lineWidth = 2;
            p.lineCap = LineCap.Butt;
            p.BeginPath(); p.MoveTo(new Vector2(x, 2)); p.LineTo(new Vector2(x + 8, 15)); p.LineTo(new Vector2(x - 8, 15)); p.ClosePath(); p.Stroke(); p.Fill();
            if (beacon >= 0)
            {
                var foot = At(beacon);
                p.strokeColor = Paintwork.Rgb(pal.Ink);
                Line(p, 1.8f, foot, foot + new Vector2(0, -15));
                p.fillColor = Paintwork.Rgb(pal.Primary);
                Flag(p, foot + new Vector2(0, -15), 11, 8);
            }
            p.fillColor = Paintwork.Rgb(pal.Primary);
            p.strokeColor = Paintwork.Rgb(pal.Paper);
            p.lineWidth = 2;
            p.BeginPath(); p.Arc(At(down), 5.5f, 0, 360); p.Fill(); p.Stroke();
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
            left.style.top = Y(down) - 11;
            run.MarkDirtyRepaint();
        }
    }
}
