using System;
using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// What the phone shows while skiing: the speed on a sign at the top middle; pause at its left; the flag that leaves
    /// a beacon at its right, with the way back to it below once there is one; and down the left edge the mountain as a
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

        public PhoneHud(VisualElement over, Paintwork paint, Action pause, Action plant, Action goBack)
        {
            this.paint = paint;
            Key(over, pause, "pause-button", (p, c) => { Line(p, 3.6f, c + new Vector2(-4, -6), c + new Vector2(-4, 6)); Line(p, 3.6f, c + new Vector2(4, -6), c + new Vector2(4, 6)); });
            Key(over, plant, "beacon-button", (p, c) =>
            {
                Line(p, 2.2f, c + new Vector2(-6, -9), c + new Vector2(-6, 9));
                Flag(p, c + new Vector2(-6, -9), 14, 10);
            });
            back = Key(over, goBack, "beacon-back", (p, c) =>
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
            paint.Fill(left, p => p.Plate);
            paint.Ink(left, p => p.OnPlate);
            run.Add(left);
            paint.Job(run.MarkDirtyRepaint);
            Beacon = -1;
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

        Button Key(VisualElement over, Action tap, string place, Action<Painter2D, Vector2> icon)
        {
            var b = new Button(tap) { focusable = false };
            b.AddToClassList("tap");
            b.AddToClassList("key-sign");
            b.AddToClassList(place);
            paint.Plate(b);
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

        /// <summary>The run as the map draws one: a line of paint, solid as far as it has been skied, a peak at its head.</summary>
        void Run(MeshGenerationContext ctx)
        {
            if (!(run.layout.height > Top + End)) return;
            var p = ctx.painter2D;
            const float x = 9;
            Vector2 At(float t) => new(x + Mathf.Sin(t * 9) * 2.4f, Y(t));
            void Trail(float to, float wide, Color c)
            {
                p.strokeColor = c;
                p.lineWidth = wide;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                p.MoveTo(At(0));
                for (var i = 1; i <= 24; i++) p.LineTo(At(to * i / 24));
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

        /// <summary>A signpost at the left that wants to be at <paramref name="top"/>, moved off the metres.</summary>
        public float Clear(float top, float tall)
        {
            float a = run.layout.y + Y(down) - 14, b = a + 28;
            return top + tall > a && top < b ? b + 6 : top;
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
