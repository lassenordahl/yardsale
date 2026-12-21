namespace Ski.Sim.Look
{
    /// <summary>
    /// What a puff of snow in the air looks like and how it flies (spray.mjs emit's options; skier.mjs's kinds).
    /// Sizes are metres across, lives seconds, speeds m/s. Soft: 0 a painted dab, up to 1 a mist, below 0 a glinting
    /// grain. Shadow: how dark the shade it lays on the snow is (0 none).
    /// </summary>
    public struct SprayLook
    {
        public double SizeMin, SizeMax, LifeMin, LifeMax, Grow, Alpha, Weight, Drag, UpMin, UpMax, Jitter, Soft, VaryMin, VaryMax, Shadow;

        /// <summary>spray.mjs emit's defaults.</summary>
        public static SprayLook Default => new()
        {
            SizeMin = 0.3, SizeMax = 0.6, LifeMin = 0.34, LifeMax = 0.76, Grow = 1.2, Alpha = 0.8, Weight = 1, Drag = 1.6,
            UpMin = 1, UpMax = 3.4, Jitter = 0.5, Soft = 0, VaryMin = 1, VaryMax = 1,
        };

        static SprayLook Make(double s0, double s1, double l0, double l1, double grow, double alpha, double up0, double up1, double jitter,
            double weight = 1, double drag = 1.6, double soft = 0, double vary0 = 1, double vary1 = 1, double shadow = 0)
        {
            var l = Default;
            l.SizeMin = s0; l.SizeMax = s1; l.LifeMin = l0; l.LifeMax = l1; l.Grow = grow; l.Alpha = alpha; l.UpMin = up0; l.UpMax = up1;
            l.Jitter = jitter; l.Weight = weight; l.Drag = drag; l.Soft = soft; l.VaryMin = vary0; l.VaryMax = vary1; l.Shadow = shadow;
            return l;
        }

        // skier.mjs: what each kind of snow in the air looks like.
        /// <summary>Fine, fast, off an edge.</summary>
        public static readonly SprayLook Edge = Make(0.14, 0.3, 0.25, 0.55, 1.4, 0.85, 0.6, 2.2, 0.3);
        /// <summary>Thrown from a turn in deep snow.</summary>
        public static readonly SprayLook Plume = Make(0.35, 0.8, 0.6, 1.2, 1.8, 0.7, 1.5, 4.5, 0.7, weight: 0.55, drag: 2.2);
        /// <summary>What hangs behind.</summary>
        public static readonly SprayLook Cloud = Make(0.7, 1.5, 1.0, 2.0, 1.5, 0.3, 0.2, 1.2, 1.0, weight: 0.06, drag: 2.6, soft: 0.85);
        /// <summary>A landing, a crash.</summary>
        public static readonly SprayLook Burst = Make(0.3, 0.75, 0.5, 1.0, 1.6, 0.75, 1, 4, 0.8, weight: 0.7, drag: 2);
        /// <summary>Rock.</summary>
        public static readonly SprayLook Chips = Make(0.06, 0.14, 0.4, 0.8, 0, 1, 1, 3.4, 0.4);
        // What a ski throws, by the snow it is in.
        /// <summary>Crystals cut from groomed snow.</summary>
        public static readonly SprayLook Grain = Make(0.05, 0.12, 0.22, 0.5, 0, 0.95, 0, 0.5, 0.12, weight: 1.1, drag: 0.9, soft: -1, vary0: 0.3);
        /// <summary>Scraped off ice.</summary>
        public static readonly SprayLook Shard = Make(0.025, 0.05, 0.2, 0.4, 0, 0.9, 0, 0.3, 0.1, weight: 1.2, drag: 0.6, soft: -1, vary0: 0.5);
        /// <summary>The body of the sheet off a carving edge.</summary>
        public static readonly SprayLook Spritz = Make(0.09, 0.2, 0.25, 0.5, 1.3, 0.7, 0, 0.5, 0.15, weight: 0.8, drag: 1.8, soft: 0.2, vary0: 0.35);
        /// <summary>The body of a skid's wall.</summary>
        public static readonly SprayLook Dust = Make(0.14, 0.32, 0.35, 0.7, 1.6, 0.75, 0.1, 0.8, 0.25, weight: 0.5, drag: 1.3, soft: 0.4, vary0: 0.4);
        /// <summary>Fine snow streaming off hard-pack.</summary>
        public static readonly SprayLook Veil = Make(0.3, 0.6, 0.6, 1.3, 2.2, 0.16, 0.2, 1, 0.4, weight: 0.05, drag: 3, soft: 1);
        /// <summary>Powder parting round the legs.</summary>
        public static readonly SprayLook Wake = Make(0.2, 0.5, 0.4, 0.9, 1.5, 0.8, 0.2, 1, 0.35, weight: 0.6, drag: 2.2, soft: 0.45, vary0: 0.6, shadow: 0.1);
        /// <summary>The wall a powder turn throws.</summary>
        public static readonly SprayLook Billow = Make(0.5, 1.3, 0.9, 1.9, 1.5, 0.8, 0.3, 1.8, 0.6, weight: 0.32, drag: 2.7, soft: 0.55, vary0: 0.4, shadow: 0.15);
        /// <summary>The bright leading edge of it.</summary>
        public static readonly SprayLook Crest = Make(0.25, 0.6, 0.5, 1.1, 1.6, 0.9, 0.8, 2.6, 0.4, weight: 0.5, drag: 2.2, soft: 0.3, vary0: 0.6, vary1: 1.15);
        /// <summary>Lumps of it.</summary>
        public static readonly SprayLook Clump = Make(0.07, 0.15, 0.4, 0.9, 0.2, 0.95, 0.5, 2.2, 0.4, weight: 1, drag: 0.8, vary0: 0.5);
        /// <summary>What stays in the air.</summary>
        public static readonly SprayLook Hang = Make(1.0, 2.2, 1.8, 3.4, 1.5, 0.26, 0.1, 0.9, 1.0, weight: 0.015, drag: 3, soft: 0.9, shadow: 0.07);

        public SprayLook WithDrag(double drag) { var l = this; l.Drag = drag; return l; }
        public SprayLook WithAlpha(double alpha) { var l = this; l.Alpha = alpha; return l; }
        public SprayLook WithSize(double min, double max) { var l = this; l.SizeMin = min; l.SizeMax = max; return l; }
        public SprayLook WithShadow(double shadow) { var l = this; l.Shadow = shadow; return l; }
    }
}
