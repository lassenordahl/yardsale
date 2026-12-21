using System.Collections.Generic;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// feel-panel.js in UI Toolkit: one slider per number of feel.mjs, grouped as the web groups them (Speed and Turn
    /// open), each with its value, a ↺ back to the default and its about line, changed rows in yellow, applied live to
    /// the rider. Reset all, and Copy (what differs, as JSON, to the clipboard). Kept in persistentDataPath as
    /// ski-feel-v2.json half a second after the last change, with the ski the picker chose. Built on first open.
    /// </summary>
    public sealed class HudFeel
    {
        readonly VisualElement panel;
        readonly System.Func<Feel> feel;
        readonly System.Func<string> ski;
        readonly System.Action changed;

        sealed class Row
        {
            public FeelDef Def;
            public VisualElement Element;
            public Label Value;
            public Slider Slider;
            public double Shown = double.NaN;
        }

        readonly List<Row> rows = new();
        Button copy;
        float copiedUntil;

        public bool Open => !panel.ClassListContains("hidden");

        /// <param name="changed">A number moved: keep it (debounced by the caller).</param>
        public HudFeel(VisualElement parent, System.Func<Feel> feel, System.Func<string> ski, System.Action changed)
        {
            this.feel = feel;
            this.ski = ski;
            this.changed = changed;
            panel = new ScrollView(ScrollViewMode.Vertical);
            panel.AddToClassList("feel");
            panel.AddToClassList("hidden");
            parent.Add(panel);
        }

        public void Toggle() => Show(!Open);

        public void Show(bool on)
        {
            if (on && rows.Count == 0) Build();
            panel.EnableInClassList("hidden", !on);
        }

        void Build()
        {
            var head = new VisualElement();
            head.AddToClassList("feel-head");
            var title = new Label("FEEL");
            title.AddToClassList("strong");
            head.Add(title);
            head.Add(SkiHud.Chip("Reset all", () =>
            {
                ShellFeel.Reset(feel());
                Refresh();
                changed();
            }, "small"));
            copy = SkiHud.Chip("Copy", () =>
            {
                GUIUtility.systemCopyBuffer = ShellFeel.Copy(feel(), ski());
                copy.text = "Copied";
                copiedUntil = Time.unscaledTime + 1.2f;
            }, "small");
            copy.tooltip = "Copy what differs from the defaults, as JSON";
            head.Add(copy);
            panel.Add(head);

            foreach (var group in ShellFeel.Groups())
            {
                var box = new Foldout { text = group.ToUpperInvariant(), value = ShellFeel.OpenAtFirst(group) };
                box.focusable = false;
                box.Q<Toggle>().focusable = false;
                foreach (var d in Feel.Table)
                {
                    if (d.Group != group) continue;
                    box.Add(MakeRow(d));
                }
                panel.Add(box);
            }
            Refresh();
        }

        VisualElement MakeRow(FeelDef d)
        {
            var row = new Row { Def = d, Element = new VisualElement() };
            row.Element.AddToClassList("feel-row");
            row.Element.tooltip = d.About;
            var line = new VisualElement();
            line.AddToClassList("feel-line");
            var name = new Label(ShellText.Words(d.Key));
            name.AddToClassList("feel-name");
            line.Add(name);
            row.Value = new Label();
            row.Value.AddToClassList("feel-value");
            line.Add(row.Value);
            var reset = new Button(() => Set(row, row.Def.V)) { text = "↺", tooltip = "Back to " + ShellText.Fmt(d.V, d.Step), focusable = false };
            reset.AddToClassList("feel-reset");
            line.Add(reset);
            row.Element.Add(line);
            row.Slider = new Slider((float)d.Min, (float)d.Max) { focusable = false };
            row.Slider.AddToClassList("range");
            row.Slider.RegisterValueChangedCallback(e => Set(row, ShellFeel.Snap(row.Def, e.newValue)));
            row.Element.Add(row.Slider);
            var about = new Label(d.About);
            about.AddToClassList("feel-about");
            row.Element.Add(about);
            rows.Add(row);
            return row.Element;
        }

        void Set(Row row, double value)
        {
            var f = feel();
            if (row.Def.Get(f) != value)
            {
                ShellFeel.Set(f, row.Def, value);
                changed();
            }
            Paint(row);
        }

        /// <summary>Every row from the numbers (after a reset, or a load).</summary>
        public void Refresh()
        {
            foreach (var row in rows) Paint(row);
        }

        void Paint(Row row)
        {
            var v = row.Def.Get(feel());
            if (v == row.Shown) return;
            row.Shown = v;
            row.Slider.SetValueWithoutNotify((float)v);
            row.Value.text = ShellText.Fmt(v, row.Def.Step);
            row.Element.EnableInClassList("changed", v != row.Def.V);
        }

        public void Tick()
        {
            if (copiedUntil > 0 && Time.unscaledTime > copiedUntil)
            {
                copiedUntil = 0;
                copy.text = "Copy";
            }
        }
    }
}
