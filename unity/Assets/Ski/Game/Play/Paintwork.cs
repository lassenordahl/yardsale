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

        static Texture2D Picture(string path) => Resources.Load<Texture2D>("UI/" + path);

        /// <summary>A sign: flat colour, corners just rounded, and a thin line inside the edge in <paramref name="line"/>.</summary>
        public void Sign(VisualElement e, Func<Palette, uint> color, Func<Palette, uint> line, float radius = 7)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
            Job(() => { e.style.backgroundColor = (Color)Rgb(color(Palette)); e.MarkDirtyRepaint(); });
            e.generateVisualContent += ctx =>
            {
                const float inset = 4;
                float w = e.layout.width, h = e.layout.height, r = Mathf.Max(1, radius - 3);
                if (!(w > 3 * inset) || !(h > 3 * inset)) return;
                var p = ctx.painter2D;
                p.strokeColor = Rgb(line(Palette));
                p.lineWidth = 1.4f;
                float x0 = inset, y0 = inset, x1 = w - inset, y1 = h - inset;
                p.BeginPath();
                p.MoveTo(new Vector2(x0 + r, y0));
                p.ArcTo(new Vector2(x1, y0), new Vector2(x1, y1), r);
                p.ArcTo(new Vector2(x1, y1), new Vector2(x0, y1), r);
                p.ArcTo(new Vector2(x0, y1), new Vector2(x0, y0), r);
                p.ArcTo(new Vector2(x0, y0), new Vector2(x1, y0), r);
                p.ClosePath();
                p.Stroke();
            };
        }

        /// <summary>A printed sheet; the one button that matters; any other sign.</summary>
        public void Sheet(VisualElement e) => Sign(e, p => p.Paper, p => p.Ink, 9);
        public void Button(VisualElement e) => Sign(e, p => p.Primary, p => p.OnPrimary);
        public void Plate(VisualElement e) => Sign(e, p => p.Plate, p => p.OnPlate);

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

        /// <summary>The painted trail map, filling the element.</summary>
        public void Map(VisualElement e)
        {
            e.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
            e.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top);
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            e.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
            Job(() => e.style.backgroundImage = Picture($"Map/map-{Style}"));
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
            TrailSign.Park => new Color32(0xe0, 0x7a, 0x1f, 255),
            _ => new Color32(0x12, 0x14, 0x18, 255),
        };

        /// <summary>A trail's mark: green circle, blue square, black diamond or two, the park's orange oval. All take the
        /// same width, so names line up.</summary>
        public static VisualElement Mark(TrailSign sign, float size)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = size * 1.7f;
            e.style.height = size;
            e.style.flexShrink = 0;
            e.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.fillColor = SignColor(sign);
                float cx = size * .85f, h = size / 2;
                void Shape(params Vector2[] q)
                {
                    p.BeginPath();
                    p.MoveTo(q[0]);
                    for (var i = 1; i < q.Length; i++) p.LineTo(q[i]);
                    p.ClosePath();
                    p.Fill();
                }
                void Diamond(float x, float a) => Shape(new(x, h - a), new(x + a, h), new(x, h + a), new(x - a, h));
                switch (sign)
                {
                    case TrailSign.Green: p.BeginPath(); p.Arc(new(cx, h), h * .86f, 0, 360); p.ClosePath(); p.Fill(); break;
                    case TrailSign.Blue: { var a = h * .76f; Shape(new(cx - a, h - a), new(cx + a, h - a), new(cx + a, h + a), new(cx - a, h + a)); break; }
                    case TrailSign.Black: Diamond(cx, h); break;
                    case TrailSign.DoubleBlack: Diamond(cx - h * .8f, h * .92f); Diamond(cx + h * .8f, h * .92f); break;
                    default:
                        p.BeginPath();
                        p.Arc(new(cx - h * .5f, h), h * .62f, 90, 270);
                        p.Arc(new(cx + h * .5f, h), h * .62f, 270, 450);
                        p.ClosePath(); p.Fill();
                        break;
                }
            };
            return e;
        }
    }
}
