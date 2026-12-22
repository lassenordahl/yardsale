using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// Draws the phone's on-screen controls (<see cref="TouchPad"/>) on the picture: each control an element at its
    /// box (screen pixels over the panel's scale), lit while a finger holds it, the views as chips under the top row
    /// while that menu is open. Retained: a box moves only when the layout changes, a class flips only when a
    /// control's state does; no garbage in a frame. The elements take no pointer events: the pad reads the fingers.
    /// </summary>
    public sealed class TouchPadView
    {
        static readonly string[] Labels = { "", "", "TUCK", "SLIDE", "JUMP", "RETRY", "LIFT", "VIEWS", "SKI", "MENU" };

        readonly TouchPad pad;
        readonly VisualElement layer;
        readonly VisualElement[] keys = new VisualElement[TouchPad.Keys];
        readonly Label[] views = new Label[TouchPad.MaxViews];
        readonly Label skiLabel;
        readonly bool[] lit = new bool[TouchPad.Keys];
        double laidWidth, laidHeight, laidMm, laidScale;
        int laidViews = -1;
        bool shownOpen, shown = true;

        public VisualElement Layer => layer;

        public TouchPadView(VisualElement parent, TouchPad pad, string[] viewNames)
        {
            this.pad = pad;
            layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.AddToClassList("pad");
            parent.Add(layer);
            for (var i = 0; i < TouchPad.Keys; i++)
            {
                var key = (PadKey)i;
                var e = new VisualElement { pickingMode = PickingMode.Ignore };
                e.AddToClassList("pad-key");
                e.AddToClassList(TouchPad.IsHeldKey(key) ? "pad-hold" : "pad-tap");
                e.AddToClassList("pad-" + key.ToString().ToLowerInvariant());
                var label = new Label(Labels[i]) { pickingMode = PickingMode.Ignore };
                e.Add(label);
                if (key is PadKey.Left or PadKey.Right) e.Add(Arrow(key == PadKey.Left));
                if (key == PadKey.Ski) skiLabel = label;
                layer.Add(e);
                keys[i] = e;
            }
            for (var i = 0; i < TouchPad.MaxViews; i++)
            {
                var chip = new Label(i < viewNames.Length ? viewNames[i].ToUpperInvariant() : "") { pickingMode = PickingMode.Ignore };
                chip.AddToClassList("pad-key");
                chip.AddToClassList("pad-view");
                chip.AddToClassList("hidden");
                layer.Add(chip);
                views[i] = chip;
            }
        }

        /// <summary>A drawn triangle (the face may have no arrow glyphs).</summary>
        static VisualElement Arrow(bool left)
        {
            var a = new VisualElement { pickingMode = PickingMode.Ignore };
            a.AddToClassList("pad-arrow");
            a.generateVisualContent += ctx =>
            {
                var r = a.contentRect;
                float w = r.width, h = r.height, s = Mathf.Min(w, h) * .5f, cx = w * .5f, cy = h * .5f;
                var p = ctx.painter2D;
                p.fillColor = Color.white;
                p.BeginPath();
                p.MoveTo(new Vector2(cx + (left ? -s : s) * .5f, cy));
                p.LineTo(new Vector2(cx + (left ? s : -s) * .5f, cy - s * .6f));
                p.LineTo(new Vector2(cx + (left ? s : -s) * .5f, cy + s * .6f));
                p.ClosePath();
                p.Fill();
            };
            return a;
        }

        /// <summary>The ski button names the ski on.</summary>
        public void SetSki(string name) => skiLabel.text = name.ToUpperInvariant();

        /// <param name="unitPixels">Screen pixels per panel unit.</param>
        public void Update(double unitPixels)
        {
            if (shown != pad.Shown)
            {
                shown = pad.Shown;
                layer.EnableInClassList("hidden", !shown);
            }
            if (!shown || unitPixels <= 0) return;
            if (pad.Width != laidWidth || pad.Height != laidHeight || pad.PixelsPerMm != laidMm || unitPixels != laidScale || pad.ViewCount != laidViews)
            {
                (laidWidth, laidHeight, laidMm, laidScale, laidViews) = (pad.Width, pad.Height, pad.PixelsPerMm, unitPixels, pad.ViewCount);
                for (var i = 0; i < TouchPad.Keys; i++) Place(keys[i], pad.Rects[i], unitPixels);
                for (var i = 0; i < TouchPad.MaxViews; i++)
                    if (i < pad.ViewCount) Place(views[i], pad.ViewRects[i], unitPixels);
                shownOpen = !pad.ViewsOpen; // show or hide the chips below
            }
            for (var i = 0; i < TouchPad.Keys; i++)
            {
                var on = TouchPad.IsHeldKey((PadKey)i) ? pad.Down((PadKey)i) : i == (int)PadKey.Views && pad.ViewsOpen;
                if (on == lit[i]) continue;
                lit[i] = on;
                keys[i].EnableInClassList("on", on);
            }
            if (shownOpen != pad.ViewsOpen)
            {
                shownOpen = pad.ViewsOpen;
                for (var i = 0; i < TouchPad.MaxViews; i++) views[i].EnableInClassList("hidden", !shownOpen || i >= pad.ViewCount);
                for (var i = 0; i <= (int)PadKey.Jump; i++) keys[i].EnableInClassList("hidden", shownOpen);
            }
        }

        static void Place(VisualElement e, PadRect r, double unit)
        {
            e.style.left = (float)(r.X / unit);
            e.style.top = (float)(r.Y / unit);
            e.style.width = (float)(r.W / unit);
            e.style.height = (float)(r.H / unit);
            e.EnableInClassList("round", r.Round);
            if (r.Round)
            {
                var radius = (float)(r.W / unit * .5);
                e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
            }
        }
    }
}
