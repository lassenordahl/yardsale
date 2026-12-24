using System;

namespace Ski.Sim.Play
{
    /// <summary>
    /// How one resort prints its signs and paints its map: colours 0xRRGGBB, and the faces its words are set in (first
    /// one the machine has; all of them come with an iPhone, so none is shipped). tools/assets/trail_map.py reads the
    /// last nine colours from this file and paints a map in each, so a style is added in one row here and one run of it.
    /// </summary>
    public sealed class Palette
    {
        public string Name;
        /// <summary>A headline's faces and the small print's, "family|style"; and the space between a headline's letters.</summary>
        public string[] Head, Body;
        public double Tracking;
        /// <summary>A printed sheet and its ink; the one button that matters; every other sign; a line or a number.</summary>
        public uint Paper, Ink, Primary, OnPrimary, Plate, OnPlate, Accent;
        /// <summary>The logo, over the map's sky: its lettering and its art.</summary>
        public uint LogoInk, LogoArt;
        /// <summary>The map: sky, cloud, snow in the sun and in shade, the deep shade, trees, rock.</summary>
        public uint SkyTop, SkyLow, Cloud, Snow, Shade, Deep, Fir, FirLit, Rock;
    }

    /// <summary>
    /// The sign styles to choose from. On a real trail map the mountain is painted and the signs are printed: flat
    /// colour, a thin line inside the edge, plain capitals. Each is after a map the owner named (playtest 3).
    /// </summary>
    public static class MenuTheme
    {
        public static readonly Palette[] Palettes =
        {
            // After Kirkwood's map: Futura, a teal legend bar, white cards, the orange of its boundary line.
            new() { Name = "Carson", Head = new[] { "Futura|Bold", "Futura|Condensed ExtraBold", "Avenir Next|Heavy" }, Body = new[] { "Avenir Next|Demi Bold" }, Tracking = .4, Paper = 0xfbfaf4, Ink = 0x16191d, Primary = 0xc4451d, OnPrimary = 0xffffff, Plate = 0x175566, OnPlate = 0xffffff, Accent = 0x1a6a94, LogoInk = 0xfffdf6, LogoArt = 0xbb3f1c, SkyTop = 0x2b69ad, SkyLow = 0xc4dcef, Cloud = 0xfffdf8, Snow = 0xfdfaf2, Shade = 0xa9c0e2, Deep = 0x6484bd, Fir = 0x2a4a38, FirLit = 0x6b8a54, Rock = 0x7d685c },
            // After Palisades Tahoe's: condensed capitals on navy labels, burgundy lifts, dark green forest.
            new() { Name = "Sierra", Head = new[] { "Avenir Next Condensed|Bold", "DIN Condensed|Bold" }, Body = new[] { "Avenir Next Condensed|Demi Bold", "Avenir Next|Demi Bold" }, Tracking = .5, Paper = 0xffffff, Ink = 0x1b2444, Primary = 0xa3203c, OnPrimary = 0xffffff, Plate = 0x1d3a6e, OnPlate = 0xffffff, Accent = 0x2170a6, LogoInk = 0xffffff, LogoArt = 0xa3203c, SkyTop = 0x3b7ab8, SkyLow = 0xd3e4f3, Cloud = 0xffffff, Snow = 0xffffff, Shade = 0xb7cadd, Deep = 0x7893b0, Fir = 0x1f4034, FirLit = 0x4c7860, Rock = 0x8c6a3a },
            // After Park City's: wide, light capitals, navy and brick red, a map in pale blues and spring greens.
            new() { Name = "Wasatch", Head = new[] { "Avenir Next|Medium" }, Body = new[] { "Avenir Next|Medium" }, Tracking = 3, Paper = 0xf8f8f5, Ink = 0x1b2a4e, Primary = 0x96292a, OnPrimary = 0xffffff, Plate = 0x1b2a4e, OnPlate = 0xffffff, Accent = 0x24659f, LogoInk = 0xffffff, LogoArt = 0x96292a, SkyTop = 0x2a6b9a, SkyLow = 0xdaeef1, Cloud = 0xffffff, Snow = 0xfafcf8, Shade = 0xa3cbe0, Deep = 0x5f94bc, Fir = 0x3b5c3f, FirLit = 0x93ab60, Rock = 0x78756b },
        };

        static double Channel(uint c)
        {
            var v = (c & 255) / 255.0;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }

        public static double Luminance(uint c) => .2126 * Channel(c >> 16) + .7152 * Channel(c >> 8) + .0722 * Channel(c);

        /// <summary>WCAG contrast of two colours, 1 to 21.</summary>
        public static double Contrast(uint a, uint b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }

        /// <summary>A kept choice from another version, put right.</summary>
        public static int Clamp(int style) => style >= 0 && style < Palettes.Length ? style : 0;
    }
}
