using System;
using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// What the phone shows while skiing, and no more: a sign at the top middle with the speed and how far is left, as a
    /// trail map labels a peak with its height, and a way to pause at the left. Set only when what it shows changes.
    /// </summary>
    public sealed class PhoneHud
    {
        static readonly string[] Numbers = new string[400];

        readonly Label speed, left;
        long kmh = -1, leftShown = -1;

        public PhoneHud(VisualElement over, Paintwork paint, Action pause)
        {
            var button = new Button(pause) { focusable = false };
            button.AddToClassList("tap");
            button.AddToClassList("pause-button");
            paint.Plate(button);
            for (var i = 0; i < 2; i++)
            {
                var bar = new VisualElement { pickingMode = PickingMode.Ignore };
                bar.AddToClassList("pause-bar");
                paint.Fill(bar, p => p.OnPlate);
                button.Add(bar);
            }
            over.Add(button);

            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            middle.AddToClassList("speed-place");
            over.Add(middle);
            var plate = new VisualElement { pickingMode = PickingMode.Ignore };
            plate.AddToClassList("speed");
            paint.Plate(plate);
            middle.Add(plate);
            Label Say(string text, string class_)
            {
                var l = new Label(text) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("say");
                l.AddToClassList(class_);
                paint.Ink(l, p => p.OnPlate);
                plate.Add(l);
                return l;
            }
            speed = Say("0", "speed-number");
            paint.Head(speed);
            speed.style.letterSpacing = 0;
            left = Say("", "speed-left");
        }

        public void Update(ShellHud shell)
        {
            if (shell.Kmh != kmh)
            {
                kmh = shell.Kmh;
                var n = (int)Math.Min(Numbers.Length - 1, Math.Max(0, kmh));
                speed.text = Numbers[n] ??= n + " km/h";
            }
            if (shell.Left == leftShown) return;
            leftShown = shell.Left;
            left.text = leftShown == ShellHud.NoLeft ? "off the map" : leftShown + " m to go";
        }
    }
}
