using System;
using Ski.Sim.Paint;

namespace Ski.Sim.Look
{
    /// <summary>
    /// The hour the mountain is shown at: chosen, not read off the clock, starting at sunrise. N flips between
    /// night and the last daytime hour chosen. The sun itself does not move (its shadows are baked): an hour
    /// is told by the wash the finished frame is multiplied by and by how far up the lamps are.
    /// </summary>
    public sealed class TimeOfDay
    {
        public const double Sunrise = 6.75;
        /// <summary>The hour N goes to.</summary>
        public const double NightHour = 22;

        /// <summary>The key light's direction (toward the sun), in mountain axes.</summary>
        public static readonly (double x, double y, double z) Sun = (0.9, 0.81, -0.44);

        public double Hour { get; private set; } = Sunrise;
        double dayHour = Sunrise;

        public double R { get; private set; } = 1;
        public double G { get; private set; } = 1;
        public double B { get; private set; } = 1;
        /// <summary>How far up the lamps are, 0..1.</summary>
        public double Lamps { get; private set; }

        public TimeOfDay(double hour = Sunrise)
        {
            dayHour = IsNight(hour) ? Sunrise : hour;
            Set(hour);
        }

        /// <summary>An hour the N key treats as night.</summary>
        public static bool IsNight(double h) => h < 5.5 || h > 19;

        /// <summary>The Time slider: set the hour (0 to 24); a daytime hour is remembered for N.</summary>
        public void Choose(double hour)
        {
            if (!IsNight(hour)) dayHour = hour;
            Set(hour);
        }

        /// <summary>Night, or back to the day.</summary>
        public void ToggleNight() => Set(IsNight(Hour) ? dayHour : NightHour);

        void Set(double hour)
        {
            Hour = hour;
            var (r, g, b, lamps) = Lights.LightAt(hour);
            R = r;
            G = g;
            B = b;
            Lamps = lamps;
        }

        /// <summary>Whether anything of the night shows (a wash short of white, or lamps).</summary>
        public bool NightShows => Lamps > 0 || R < .999 || G < .999 || B < .999;

        public string Name => Lights.HourName(Hour);

        /// <summary>The slider's label: "06:45 · sunrise".</summary>
        public string Label()
        {
            var m = (int)Math.Round(Hour * 60) % 1440;
            return $"{m / 60:00}:{m % 60:00} · {Name}";
        }
    }
}
