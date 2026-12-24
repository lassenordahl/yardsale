using System;

namespace Ski.Sim.Play
{
    /// <summary>The phone's HUD scale: the shell's 11-unit type at a size that reads at arm's length on a ~6 inch screen.</summary>
    public static class HudScale
    {
        /// <summary>Millimetres a shell unit spans on a phone: 11 units of type are about 2 mm, as 13–14 pt on iOS.</summary>
        public const double PhoneMmPerUnit = .18;
        /// <summary>When the screen does not say its density: a phone's diagonal, inches.</summary>
        public const double AssumedDiagonalInches = 6.1;

        /// <summary>The largest iPhone's. A screen that comes out bigger has misreported its density (an iPhone newer than
        /// the engine says 326), which would draw the signs small and make a flick of the thumb too short.</summary>
        public const double LargestDiagonalInches = 6.9;

        /// <summary>Pixels per inch: what the screen reports, or a 6.1-inch phone's when it says nothing, and never so few
        /// that it would be bigger than any phone.</summary>
        public static double Dpi(double reported, double width, double height)
        {
            var diagonal = Math.Sqrt(width * width + height * height);
            return reported > 0 ? Math.Max(reported, diagonal / LargestDiagonalInches) : diagonal / AssumedDiagonalInches;
        }

        public static double PixelsPerMm(double dpi) => dpi / 25.4;

        /// <summary>Device pixels per shell unit on a phone (UI Toolkit's constant pixel size).</summary>
        public static double PhonePixelsPerUnit(double dpi) => Math.Max(1, dpi * PhoneMmPerUnit / 25.4);
    }

    /// <summary>What a handheld can afford, engine-free so it is tested: worker threads and bake sizes.</summary>
    public static class MobileBudget
    {
        /// <summary>Tiles generated at once: two fewer than the cores on a desktop (2–4); on a phone half its cores
        /// (1–3), so the efficiency cores are left the job workers and the device stays cool.</summary>
        public static int TileWorkers(int cores, bool mobile) =>
            mobile ? Math.Max(1, Math.Min(3, cores / 2)) : Math.Max(2, Math.Min(4, cores - 2));

        /// <summary>The ground's shade bake: 4096² (64 MB) on a desktop, 2048² (16 MB) on a phone.</summary>
        public static int ShadeBakeSize(bool mobile) => mobile ? 2048 : 4096;
    }
}
