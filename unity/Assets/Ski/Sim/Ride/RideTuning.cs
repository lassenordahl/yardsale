using System;

namespace Ski.Sim.Ride
{
    /// <summary>
    /// The owner's departures from the web feel (playtest 2, 2026-12-21), laid over the faithful port. <see cref="Web"/>
    /// changes nothing, so the parity goldens still ride the JS rider; the game rides <see cref="Owner"/>.
    ///
    /// Pace: everything about 30% slower, with the same lines. Speeds scale by p and the accelerations that make them
    /// by p² (gravity, the grip and brake caps, the carve's drive), so terminal speeds are p times the web's and every
    /// arc a speed draws keeps its radius: a turn is the same shape, ridden slower. Times the player feels at their
    /// fingers (edge in and out, swing, spin rates) are kept. In the air gravity scales by p^1.5, so a kicker throws the
    /// skier 84% as far for 19% more hang time rather than the same arc in slow motion.
    /// </summary>
    public sealed class RideTuning
    {
        /// <summary>Speed scale (1 is the web).</summary>
        public double Pace = 1;
        /// <summary>Deep snow, past about 0.12 m of it, is this much deeper to the skis.</summary>
        public double PowderGain = 1;
        /// <summary>Multiplies the drag of skis under the snow.</summary>
        public double PowderDragGain = 1;
        /// <summary>Multiplies feel.mjs floatMax: lower rides deeper.</summary>
        public double FloatGain = 1;
        /// <summary>Metres of travel over which the snow depth the skis feel follows the snow (0: at once, as the web).</summary>
        public double PowderBlend;
        /// <summary>How much quicker the skis answer the thumbs (playtest 3): edge, swing and pivot times are divided by it.</summary>
        public double Quick = 1;
        /// <summary>Multiplies every ski's turn radius: under 1 turns tighter (playtest 3).</summary>
        public double TurnRadius = 1;
        /// <summary>The race ski's hook damping and quick release (<see cref="SkiRide.Hook"/>).</summary>
        public bool RaceHook;

        public static readonly RideTuning Web = new();

        /// <summary>What the game rides.</summary>
        public static RideTuning Owner() => new()
        {
            Pace = 0.7, PowderGain = 1.3, PowderDragGain = 1.1, FloatGain = 0.9, PowderBlend = 4, RaceHook = true,
            Quick = 1.6, TurnRadius = 0.75,
        };

        /// <summary>The feel the rider rides: <paramref name="from"/> (what the feel panel edits) paced, into
        /// <paramref name="into"/>. Writes every number; allocates nothing.</summary>
        public void Apply(Feel from, Feel into)
        {
            foreach (var d in Feel.Table) d.Set(into, d.Get(from));
            double p = Pace, p2 = p * p, air = Math.Pow(p, 1.5);
            into.Gravity *= p2;
            into.PowderDrag *= p * PowderDragGain;
            into.SkateSpeed *= p;
            into.SkatePush *= p2;
            into.PolePush *= p;
            into.PoleSpeed *= p;
            into.PivotFade *= p;
            into.GripCarve *= p2;
            into.GripFlat *= p2;
            into.GripTau /= p;
            into.SlideBrake *= p2;
            into.CarveDrive *= p2;
            into.StableSpeed *= p;
            into.AirGravity *= air;
            into.DropGravity *= air;
            into.AirDrag *= p;
            into.PopSpeed *= p;
            // A landing's speed into the snow goes as the root of the air's gravity.
            into.CrashImpact *= Math.Pow(p, 0.75);
            into.RockCrash *= p;
            into.TreeCrash *= p;
            into.Yardsale *= p;
            into.SkimSpeed *= p;
            into.PlaneSpeed *= p;
            into.FloatMax *= FloatGain;
            into.EdgeIn /= Quick;
            into.EdgeOut /= Quick;
            into.EdgeCross /= Quick;
            into.Swing /= Quick;
            into.PivotRate *= Quick;
            into.RadiusScale *= TurnRadius;
            // A tighter arc at the same speed asks the edge for that much more hold.
            into.GripCarve /= TurnRadius;
        }

        static double Smooth(double a, double b, double x) { var t = Math.Min(1, Math.Max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        /// <summary>The depth deep snow is felt at: packed snow as it is, deep snow <see cref="PowderGain"/> deeper.</summary>
        public double Deepen(double depth) => depth * (1 + (PowderGain - 1) * Smooth(0.12, 0.4, depth));
    }
}
