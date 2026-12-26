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
        /// <summary>The headline's on a see-through sign, where its own is too thin to hold an edge; else null.</summary>
        public string[] Riding;
        public double Tracking;
        /// <summary>A printed sheet and its ink; the one button that matters; every other sign; a line or a number.</summary>
        public uint Paper, Ink, Primary, OnPrimary, Plate, OnPlate, Accent;
        /// <summary>The logo, over the map's sky: its lettering and its art.</summary>
        public uint LogoInk, LogoArt;
        /// <summary>The map: sky, cloud, snow in the sun and in shade, the deep shade, trees, rock.</summary>
        public uint SkyTop, SkyLow, Cloud, Snow, Shade, Deep, Fir, FirLit, Rock;
    }

    /// <summary>What a sign is about. Each has its own colour in every style, so a sign is known before it is read: the
    /// ride (speed, pause), the trails, the skis, the settings, the how-to, the beacon, a race, a danger, the park's
    /// jumps, deep snow and lakes.</summary>
    public enum Topic { Ride, Trails, Skis, Settings, HowTo, Beacon, Race, Danger, Park, Snow }

    /// <summary>
    /// The sign styles to choose from. On a real trail map the mountain is painted and the signs are printed: flat
    /// colour, plain capitals. Each is after a map the owner named (playtest 3).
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
            new() { Name = "Wasatch", Head = new[] { "Avenir Next|Medium" }, Riding = new[] { "Avenir Next|Bold" }, Body = new[] { "Avenir Next|Medium" }, Tracking = 3, Paper = 0xf8f8f5, Ink = 0x1b2a4e, Primary = 0x96292a, OnPrimary = 0xffffff, Plate = 0x1b2a4e, OnPlate = 0xffffff, Accent = 0x24659f, LogoInk = 0xffffff, LogoArt = 0x96292a, SkyTop = 0x2a6b9a, SkyLow = 0xdaeef1, Cloud = 0xffffff, Snow = 0xfafcf8, Shade = 0xa3cbe0, Deep = 0x5f94bc, Fir = 0x3b5c3f, FirLit = 0x93ab60, Rock = 0x78756b },
        };

        /// <summary>How solid the signs and the sheets over the snow are while skiing, so the line shows through them; a menu,
        /// with the game waiting behind it, is solid. Light adds up in linear colour: over snow these look fainter than
        /// the numbers, so what is said on a sign is white with an ink edge (as the icons are), and reads on anything.</summary>
        public const double RidingSign = .42, RidingSheet = .58;

        /// <summary>A topic's colour. The ride's is the style's own.</summary>
        public static uint Color(Palette p, Topic topic) => topic switch
        {
            Topic.Trails => 0x1b5131,
            Topic.Skis => 0x58307a,
            Topic.Settings => 0x3c4654,
            Topic.HowTo => 0x5f410f,
            Topic.Beacon => 0x81280c,
            Topic.Race => 0x7e1b3c,
            Topic.Danger => 0xffc62e,
            Topic.Park => 0x6c3800,
            Topic.Snow => 0x0e4980,
            _ => p.Plate,
        };

        /// <summary>The words on it: white, but dark on a danger's yellow, as on the road.</summary>
        public static uint On(Palette p, Topic topic) => topic == Topic.Danger ? p.Ink : p.OnPlate;

        /// <summary>A signpost's topic, from the kind of place it points at.</summary>
        public static Topic Of(string place) => place switch
        {
            "Cliff drop" or "Drop" or "Ice chute" or "Snow fences" => Topic.Danger,
            "Terrain park" or "Kicker" or "Knoll" or "Rollers" or "Superpipe" or "Ski jump" or "Log jump" => Topic.Park,
            "Giant slalom" or "Slalom" or "Downhill" => Topic.Race,
            "Powder field" or "Pillows" or "Moguls" or "Frozen lake" => Topic.Snow,
            "Groomed run" or "Catwalk" or "Old forest" or "Aspen grove" => Topic.Trails,
            "Village" or "Base village" or "Warming hut" or "Yurt camp" or "Ski patrol" or "Igloos" or "Snowmen" or "Campfire" => Topic.Beacon,
            _ => Topic.Ride,
        };

        /// <summary>The icon of a signpost's place (Resources/UI/Icons, drawn by tools/assets/icons.py).</summary>
        public static string Icon(string place) => place switch
        {
            "Cliff drop" or "Drop" => "cliff",
            "Ice chute" => "ice",
            "Terrain park" => "park",
            "Kicker" or "Ski jump" or "Log jump" => "kicker",
            "Superpipe" => "pipe",
            "Giant slalom" or "Slalom" or "Downhill" => "gate",
            "Powder field" or "Pillows" => "powder",
            "Moguls" or "Knoll" or "Rollers" => "moguls",
            "Frozen lake" => "lake",
            "Groomed run" or "Catwalk" => "groomed",
            "Old forest" or "Aspen grove" => "forest",
            "Village" or "Base village" or "Warming hut" or "Yurt camp" or "Ski patrol" or "Igloos" or "Snowmen" or "Campfire" => "village",
            "Canyon" => "canyon",
            "Boulder field" or "Rock spine" or "Rock tower" => "boulders",
            _ => "summit",
        };

        /// <summary>One colour laid over another at an opacity, as the screen does it (in linear light).</summary>
        public static uint Over(uint top, double alpha, uint under)
        {
            uint Mix(int shift)
            {
                var v = Channel(top >> shift) * alpha + Channel(under >> shift) * (1 - alpha);
                return (uint)Math.Round(255 * (v <= .0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - .055));
            }
            return Mix(16) << 16 | Mix(8) << 8 | Mix(0);
        }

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
