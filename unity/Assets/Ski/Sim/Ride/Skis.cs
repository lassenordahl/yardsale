using System.Collections.Generic;

namespace Ski.Sim.Ride
{
    /// <summary>skis.mjs ride: multipliers on the feel numbers. Absent ones in the JS (<c>?? 1</c>) are 1 here.</summary>
    public sealed class SkiRide
    {
        public double Grip = 1, GroomGrip = 1, GroomDrive = 1, EdgeMax = 1, EdgeQuick = 1, Stability = 1, Pivot = 1, Swing = 1,
            Float = 1, Pop = 1, Spin = 1;
        public bool SwitchOk;
        /// <summary>Not in skis.mjs (playtest 2, applied only under <see cref="RideTuning.RaceHook"/>): how much of the
        /// carve's turn is held back once the skis are coming round past the fall line (0 none), and how much quicker
        /// the edge is let go at the end of a turn.</summary>
        public double Hook, Release = 1;
    }

    /// <summary>skis.mjs: a pair as the rider sees it. Shape numbers come from the geometry preset (ski/presets.mjs).</summary>
    public sealed class SkiDef
    {
        public string Id, Preset, Name, Model;
        public double Length, Waist, Widest, Radius, MountOffset;
        public bool Twin;
        public SkiRide Ride;
        /// <summary>The 0-10 card: carve, float, stability, playful, pop.</summary>
        public int Carve, Float, Stability, Playful, Pop;
    }

    /// <summary>skis.mjs SKIS. The preset numbers (length, widths, sidecut, mount, tail rise) are copied from
    /// ski/presets.mjs; the full presets come across with the painted skis.</summary>
    public static class Skis
    {
        public const string DefaultSki = "allMountain";

        public static readonly SkiDef Race = new()
        {
            Id = "race", Preset = "slalom", Name = "Race", Model = "Yardsale Gatecrasher, 165 cm",
            Length = 1.65, Waist = 0.0665, Widest = 0.119, Radius = 12.4, MountOffset = -0.09, Twin = 0.008 > 0.03,
            Carve = 10, Float = 2, Stability = 9, Playful = 3, Pop = 5,
            Ride = new SkiRide
            {
                Grip = 1.3, GroomGrip = 1.35, GroomDrive = 1.6, EdgeMax = 1.34, EdgeQuick = 1.7, Stability = 1.25, Pivot = 0.7,
                Swing = 0.68, Float = 0.22, Pop = 0.85, Spin = 0.9, SwitchOk = false,
                Hook = 0.55, Release = 1.7,
            },
        };

        public static readonly SkiDef AllMountain = new()
        {
            Id = "allMountain", Preset = "enforcer94", Name = "All-mountain", Model = "Yardsale Lost Pole 94, 179 cm",
            Length = 1.79, Waist = 0.094, Widest = 0.1275, Radius = 17.5, MountOffset = -0.069, Twin = 0.022 > 0.03,
            Carve = 7, Float = 6, Stability = 8, Playful = 5, Pop = 6,
            Ride = new SkiRide { Grip = 1.0, EdgeQuick = 1.0, Stability = 1.0, Pivot = 1.0, Swing = 1.0, Float = 0.58, Pop = 1.0, Spin = 1.0, SwitchOk = false },
        };

        public static readonly SkiDef Powder = new()
        {
            Id = "powder", Preset = "bent110", Name = "Powder", Model = "Yardsale Snorkel 110, 180 cm",
            Length = 1.8, Waist = 0.11, Widest = 0.133, Radius = 18, MountOffset = -0.03, Twin = 0.064 > 0.03,
            Carve = 4, Float = 10, Stability = 5, Playful = 10, Pop = 8,
            Ride = new SkiRide { Grip = 0.76, EdgeQuick = 0.85, Stability = 0.84, Pivot = 1.4, Swing = 1.15, Float = 1.0, Pop = 1.15, Spin = 1.2, SwitchOk = true },
        };

        public static readonly SkiDef[] All = { Race, AllMountain, Powder };
        public static readonly string[] Ids = { "race", "allMountain", "powder" };

        public static SkiDef Get(string id)
        {
            foreach (var ski in All)
                if (ski.Id == id) return ski;
            throw new KeyNotFoundException("No ski " + id);
        }
    }
}
