using System;
using System.Collections.Generic;
using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// The phone shell's design system: resort signage. An element is given a job here (a sheet, a sign, a headline, the
    /// logo, the map) and this prints it in the style that is on (<see cref="MenuTheme"/>), again whenever that changes.
    /// Layout is Yardsale.uss's; no colour, face or picture is named anywhere else. A new screen is laid out in USS and
    /// printed with these calls, and every style works on it.
    /// </summary>
    public sealed class Paintwork
    {
        public int Style { get; private set; }
        public Palette Palette => MenuTheme.Palettes[Style];

        readonly List<Action> jobs = new();
        static readonly Dictionary<string, FontAsset> faces = new();

        public Paintwork(int style) { Style = MenuTheme.Clamp(style); }

        public void Set(int style)
        {
            Style = MenuTheme.Clamp(style);
            foreach (var job in jobs) job();
        }

        /// <summary>Anything else that follows the style.</summary>
        public void Job(Action job)
        {
            jobs.Add(job);
            job();
        }

        public static Color32 Rgb(uint c, float alpha = 1) => new((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(alpha * 255));

        public static Texture2D Picture(string path) => Resources.Load<Texture2D>("UI/" + path);

        /// <summary>A flat patch of colour, its corners just rounded. No edge, no line, so a few of them together stay quiet.</summary>
        void Patch(VisualElement e, Func<Palette, uint> color, double alpha, float radius)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
            Fill(e, color, (float)alpha);
        }

        /// <summary>A printed sheet, its paper tinted by what is on it; the one button that matters; any other sign, in its
        /// topic's colour. Solid in a menu; see-through while riding.</summary>
        public void Sheet(VisualElement e, Topic topic = Topic.Ride, bool riding = false) =>
            Patch(e, p => MenuTheme.Over(MenuTheme.Color(p, topic), .10, p.Paper), riding ? MenuTheme.RidingSheet : 1, 12);
        public void Button(VisualElement e) => Patch(e, p => p.Primary, 1, 9);
        public void Plate(VisualElement e, Topic topic = Topic.Ride, bool riding = false) =>
            Patch(e, p => MenuTheme.Color(p, topic), riding ? MenuTheme.RidingSign : 1, 9);

        /// <summary>What a see-through sign says: white with an ink edge, to read on snow, rock or night;
        /// in the headline's face, heavy enough to keep its white inside the edge.</summary>
        public void Loud(Label l) => Job(() =>
        {
            Face(l, Palette.Riding ?? Palette.Head);
            l.style.color = (Color)Rgb(Palette.OnPlate);
            l.style.unityTextOutlineColor = (Color)Rgb(Palette.Ink);
            l.style.unityTextOutlineWidth = .7f;
        });

        /// <summary>One of the game's icons (art/icons, tools/assets/icons.py).</summary>
        public static VisualElement Icon(string name, float size, params string[] classes)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            foreach (var c in classes) e.AddToClassList(c);
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            e.style.backgroundImage = Picture("Icons/" + name);
            return e;
        }

        public void Ink(VisualElement e, Func<Palette, uint> color) => Job(() => e.style.color = (Color)Rgb(color(Palette)));

        public void Fill(VisualElement e, Func<Palette, uint> color, float alpha = 1) => Job(() => e.style.backgroundColor = (Color)Rgb(color(Palette), alpha));

        /// <summary>Everything under it in the small print's face, unless it is a headline.</summary>
        public void Print(VisualElement e) => Job(() => Face(e, Palette.Body));

        /// <summary>A headline: the sign's own face, spaced as it spaces it.</summary>
        public void Head(VisualElement e) => Job(() => { Face(e, Palette.Head); e.style.letterSpacing = (float)Palette.Tracking; });

        static void Face(VisualElement e, string[] names)
        {
            foreach (var name in names)
            {
                if (!faces.TryGetValue(name, out var face)) faces[name] = face = SkiHud.SystemFace(name.Split('|')[0], name.Split('|')[1]);
                if (face == null) continue;
                e.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(face));
                return;
            }
        }

        /// <summary>The painted mountain, filling the element: "title" from the superpipe's side, "map" from where every
        /// drop can be seen. A screen shorter than the picture loses sky from the map, valley from the title.</summary>
        public void Map(VisualElement e, string view)
        {
            e.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
            e.style.backgroundPositionY = new BackgroundPosition(view == "map" ? BackgroundPositionKeyword.Bottom : BackgroundPositionKeyword.Top);
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            e.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
            Job(() => e.style.backgroundImage = Picture($"Map/{view}-{Style}"));
        }

        /// <summary>The logo, painted: its art, and its lettering over it.</summary>
        public VisualElement Logo()
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("logo");
            foreach (var layer in new[] { "art", "ink" })
            {
                var e = new VisualElement { pickingMode = PickingMode.Ignore };
                e.AddToClassList("logo-layer");
                e.style.backgroundImage = Picture($"Logos/summit-{layer}");
                box.Add(e);
                Job(() => e.style.unityBackgroundImageTintColor = (Color)Rgb(layer == "art" ? Palette.LogoArt : Palette.LogoInk));
            }
            return box;
        }

        public static Color32 SignColor(TrailSign sign) => sign switch
        {
            TrailSign.Green => new Color32(0x1f, 0x8a, 0x4c, 255),
            TrailSign.Blue => new Color32(0x1b, 0x5f, 0xb4, 255),
            TrailSign.Park => new Color32(0xb8, 0x5a, 0x0c, 255),
            _ => new Color32(0x12, 0x14, 0x18, 255),
        };

        /// <summary>A trail's number on its mark, as a trail map prints it: green circle, blue square, black diamond or two,
        /// the park's orange oval. A pin on the painting has a white edge.</summary>
        public VisualElement Mark(TrailSign sign, string number, bool pin)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("mark");
            e.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.fillColor = SignColor(sign);
                p.strokeColor = new Color32(255, 255, 255, 255);
                p.lineWidth = 3;
                p.lineJoin = LineJoin.Round;
                float x = e.layout.width / 2, y = e.layout.height / 2;
                void Done(bool edge)
                {
                    p.ClosePath();
                    if (edge) p.Stroke();
                    p.Fill();
                }
                void Diamond(float cx, float a, bool edge)
                {
                    p.BeginPath();
                    p.MoveTo(new(cx, y - a)); p.LineTo(new(cx + a, y)); p.LineTo(new(cx, y + a)); p.LineTo(new(cx - a, y));
                    Done(edge);
                }
                switch (sign)
                {
                    case TrailSign.Green: p.BeginPath(); p.Arc(new(x, y), 10.5f, 0, 360); Done(pin); break;
                    case TrailSign.Blue:
                        p.BeginPath();
                        p.MoveTo(new(x - 9.5f, y - 9.5f)); p.LineTo(new(x + 9.5f, y - 9.5f)); p.LineTo(new(x + 9.5f, y + 9.5f)); p.LineTo(new(x - 9.5f, y + 9.5f));
                        Done(pin);
                        break;
                    case TrailSign.Black: Diamond(x, 13.5f, pin); break;
                    case TrailSign.DoubleBlack: Diamond(x + 7, 11, pin); Diamond(x - 1, 13.5f, true); break; // one behind the other
                    default:
                        p.BeginPath();
                        p.Arc(new(x - 4, y), 9, 90, 270);
                        p.Arc(new(x + 4, y), 9, 270, 450);
                        Done(pin);
                        break;
                }
            };
            var n = new Label(number) { pickingMode = PickingMode.Ignore };
            n.AddToClassList("mark-number");
            if (sign == TrailSign.DoubleBlack) n.style.left = -2;
            n.style.color = Color.white;
            e.Add(n);
            return e;
        }
    }
}
