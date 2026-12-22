using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// Draws the phone's menu (<see cref="PhoneMenu"/>): the icon (three bars) at the top left, and while open the panel
    /// under it with RETRY · LIFT · SETTINGS, the views as chips and the skis as rows (name and model, the one on
    /// inverted). Retained: boxes move only when the layout changes, a class flips only when a state does; no garbage
    /// in a frame. The elements take no pointer events: the menu reads the fingers itself.
    /// </summary>
    public sealed class PhoneMenuView
    {
        readonly PhoneMenu menu;
        readonly VisualElement layer, icon, panel, retry, lift, settings;
        readonly Label actionsHead, viewsHead, skisHead;
        readonly Label[] views = new Label[PhoneMenu.MaxViews];
        readonly VisualElement[] skis = new VisualElement[PhoneMenu.MaxSkis];
        double laidWidth, laidHeight, laidMm, laidScale;
        int laidViews = -1, skiOn = -1;
        bool open, shown = true;

        public VisualElement Layer => layer;

        public PhoneMenuView(VisualElement parent, PhoneMenu menu, string[] viewNames)
        {
            this.menu = menu;
            layer = Ignore(new VisualElement(), "menu");
            parent.Add(layer);
            icon = Ignore(new VisualElement(), "menu-icon");
            for (var i = 0; i < 3; i++) icon.Add(Ignore(new VisualElement(), "menu-bar"));
            layer.Add(icon);
            panel = Ignore(new VisualElement(), "menu-panel", "hidden");
            layer.Add(panel);
            actionsHead = Head("RUN");
            retry = Button("RETRY");
            lift = Button("LIFT");
            settings = Button("SETTINGS");
            viewsHead = Head("DROP AT");
            for (var i = 0; i < PhoneMenu.MaxViews; i++)
            {
                var chip = Ignore(new Label(i < viewNames.Length ? viewNames[i].ToUpperInvariant() : ""), "menu-item", "menu-view");
                layer.Add(chip);
                views[i] = chip;
            }
            skisHead = Head("SKIS");
            for (var i = 0; i < PhoneMenu.MaxSkis; i++)
            {
                var row = Ignore(new VisualElement(), "menu-item", "menu-ski");
                if (i < Skis.All.Length)
                {
                    row.Add(Ignore(new Label(Skis.All[i].Name.ToUpperInvariant()), "menu-ski-name"));
                    row.Add(Ignore(new Label(Skis.All[i].Model), "menu-ski-model"));
                }
                layer.Add(row);
                skis[i] = row;
            }
            SetOpen(false);
        }

        static T Ignore<T>(T e, params string[] classes) where T : VisualElement
        {
            e.pickingMode = PickingMode.Ignore;
            foreach (var c in classes) e.AddToClassList(c);
            return e;
        }

        Label Head(string text)
        {
            var l = Ignore(new Label(text), "menu-head");
            layer.Add(l);
            return l;
        }

        VisualElement Button(string text)
        {
            var b = Ignore(new Label(text), "menu-item", "menu-action");
            layer.Add(b);
            return b;
        }

        /// <summary>Marks the ski on.</summary>
        public void SetSki(int index)
        {
            if (index == skiOn) return;
            skiOn = index;
            for (var i = 0; i < PhoneMenu.MaxSkis; i++) skis[i].EnableInClassList("on", i == index);
        }

        void SetOpen(bool on)
        {
            open = on;
            icon.EnableInClassList("on", on);
            panel.EnableInClassList("hidden", !on);
            actionsHead.EnableInClassList("hidden", !on);
            viewsHead.EnableInClassList("hidden", !on);
            skisHead.EnableInClassList("hidden", !on);
            retry.EnableInClassList("hidden", !on);
            lift.EnableInClassList("hidden", !on);
            settings.EnableInClassList("hidden", !on);
            for (var i = 0; i < PhoneMenu.MaxViews; i++) views[i].EnableInClassList("hidden", !on || i >= menu.ViewCount);
            for (var i = 0; i < PhoneMenu.MaxSkis; i++) skis[i].EnableInClassList("hidden", !on || i >= menu.SkiCount);
        }

        /// <param name="unitPixels">Screen pixels per panel unit.</param>
        public void Update(double unitPixels)
        {
            if (shown != menu.Shown)
            {
                shown = menu.Shown;
                layer.EnableInClassList("hidden", !shown);
            }
            if (!shown || unitPixels <= 0) return;
            if (menu.Width != laidWidth || menu.Height != laidHeight || menu.PixelsPerMm != laidMm || unitPixels != laidScale || menu.ViewCount != laidViews)
            {
                (laidWidth, laidHeight, laidMm, laidScale, laidViews) = (menu.Width, menu.Height, menu.PixelsPerMm, unitPixels, menu.ViewCount);
                Place(icon, menu.Icon, unitPixels);
                Place(panel, menu.Panel, unitPixels);
                Place(actionsHead, menu.ActionsHead, unitPixels);
                Place(retry, menu.Retry, unitPixels);
                Place(lift, menu.Lift, unitPixels);
                Place(settings, menu.Settings, unitPixels);
                Place(viewsHead, menu.ViewsHead, unitPixels);
                Place(skisHead, menu.SkisHead, unitPixels);
                for (var i = 0; i < menu.ViewCount; i++) Place(views[i], menu.ViewRects[i], unitPixels);
                for (var i = 0; i < menu.SkiCount; i++)
                {
                    Place(skis[i], menu.SkiRects[i], unitPixels);
                    skis[i].EnableInClassList("compact", !menu.SkisInRows); // chips on a short screen: names only
                }
                SetOpen(menu.Open);
            }
            if (open != menu.Open) SetOpen(menu.Open);
        }

        static void Place(VisualElement e, MenuRect r, double unit)
        {
            e.style.left = (float)(r.X / unit);
            e.style.top = (float)(r.Y / unit);
            e.style.width = (float)(r.W / unit);
            e.style.height = (float)(r.H / unit);
        }
    }
}
