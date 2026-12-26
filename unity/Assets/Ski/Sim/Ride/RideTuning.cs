using System;

namespace Ski.Sim.Ride
{
    /// <summary>
    /// The game's ride, laid over the baseline (the first tuning the rider had). Playtest 5 (2026-12-24) took the
    /// turns back to the baseline's; what is left is deeper-looking
    /// powder that no longer slows the skier, and a bigger jump. The knobs of playtests 2 and 3 stay, at the baseline's values. <see cref="Baseline"/>
    /// changes nothing, so the goldens ride it; the game rides <see cref="Owner"/>.
    ///
    /// Pace: everything slower, with the same lines. Speeds scale by p and the accelerations that make them
    /// by p² (gravity, the grip and brake caps, the carve's drive), so terminal speeds are p times the baseline's and every
    /// arc a speed draws keeps its radius: a turn is the same shape, ridden slower. Times the player feels at their
    /// fingers (edge in and out, swing, spin rates) are kept. In the air gravity scales by p^1.5, so a kicker throws the
    /// skier 84% as far for 19% more hang time rather than the same arc in slow motion.
    /// </summary>
    public sealed class RideTuning
    {
        /// <summary>Speed scale (1 is the baseline).</summary>
        public double Pace = 1;
        /// <summary>Deep snow, past about 0.12 m of it, is this much deeper to the skis.</summary>
        public double PowderGain = 1;
        /// <summary>Multiplies the drag of skis under the snow.</summary>
        public double PowderDragGain = 1;
        /// <summary>Multiplies floatMax: lower rides deeper.</summary>
        public double FloatGain = 1;
        /// <summary>Metres of travel over which the snow depth the skis feel follows the snow (0: at once, as the baseline).</summary>
        public double PowderBlend;
        /// <summary>How much quicker the skis answer the thumbs (playtest 3): edge, swing and pivot times are divided by it.</summary>
        public double Quick = 1;
        /// <summary>How much quicker still they answer in the first moment of a new turn (playtest 11; 0: the baseline's): the steering,
        /// the edge and the swing round, and nothing of the arc that follows. Gone over <see cref="BiteFor"/> seconds.</summary>
        public double Bite;
        /// <summary>The most a groomed run lets go of the skis as it falls away under them (0: the baseline's; 1: never lighter than
        /// standing still), and how fast at most the edge goes over (a second) and the turn changes (rad/s²): a stiff ski went from
        /// one edge to the other in a single frame, and lost its arc at every dip.</summary>
        public double Planted, EdgeMost, TurnMost;
        /// <summary>How far a groomed run may fall away under the skis .4 s ahead (m, past what they are pressed after) and still be
        /// skied and not flown (0: the baseline's). Rolls on the courses come to 2.6 or so; more, and it is a kicker or a drop: slalom turns
        /// were thrown off a roll for three seconds.</summary>
        public double RollMost;
        /// <summary>The push out of a carve, against the baseline's: a quicker edge carves for longer, and would win back in linked turns
        /// what <see cref="Pace"/> takes off.</summary>
        public double DriveGain = 1;
        public const double BiteFor = .16;
        /// <summary>Multiplies every ski's turn radius: under 1 turns tighter (playtest 3).</summary>
        public double TurnRadius = 1;
        /// <summary>How much more turn than a full (or a half) one the air must have room for before a one-legged jump winds up
        /// for it (the baseline's .9 comes round late when the air is only just enough). Below it the skis are thrown out and back.</summary>
        public double SpinRoom = .9;
        /// <summary>Multiplies the lift-off speed of a jump (playtest 5).</summary>
        public double PopGain = 1;
        /// <summary>How much longer than the baseline's a crouch takes to charge (playtest 8): long enough to watch it fill.</summary>
        public double ChargeTime = 1;
        /// <summary>A full charge, as a share of the baseline's full pop; 0 is the baseline's own jump. Above 0 the charge is shown
        /// (<see cref="RiderState.Charge"/>, <see cref="RiderState.Spring"/>), builds from a hop to this, and is not lost
        /// when the jump is flicked out of it.</summary>
        public double ChargeGain;
        /// <summary>What a crouch let go at once jumps, as a share of the baseline's full pop.</summary>
        public const double ChargeLeast = .5;
        /// <summary>How stiffly the legs hold the body over the skis (1/s; playtest 14; 0: the baseline's, which has none). The skis
        /// follow the snow; the body rides over the bumps on a spring, and sinks into a landing.</summary>
        public double Legs;
        /// <summary>How much longer than the baseline's a stretch of snow the skis bridge, and how much further it may fall away under
        /// them before they leave it: steep, broken ridges are ridden, not hopped down.</summary>
        public double Span = 1, AbsorbGain = 1;
        /// <summary>How quickly the skier answers a pull in the air (s; playtest 14; 0: the baseline's). Let go, they square up to the
        /// flight by themselves, on round the way they were turning if there is the time.</summary>
        public double AirHand;
        /// <summary>How long before the snow a skier being turned by hand is let go to square up for it (s; playtest 15).</summary>
        public double LandReady;
        /// <summary>A jump's gravity against the air's (a kicker's is as it was): with <see cref="PopGain"/>, off the snow faster and as long up there.</summary>
        public double PopPull = 1;
        /// <summary>How much harder than the baseline's a landing may be before it goes wrong: the jumps are that much higher.</summary>
        public double SoftLanding = 1;
        /// <summary>The deepest the skis ride under the snow (m; 0: as deep as it is): over it, the skier went out of sight in a turn.</summary>
        public double SinkMost;
        /// <summary>Deep snow gives a turn back (playtest 15; 0: only the baseline's small rise): turns linked in time, one as long as the last, build
        /// <see cref="RiderState.Rhythm"/>, and each change of edge then throws the skier up out of the snow and on down the hill, as far as the
        /// ski is made for it (<see cref="SkiRide.Rebound"/>). It scales the push along.</summary>
        public double Bounce;
        /// <summary>How much more a carve held clean on packed snow drives the skis on than one just begun.</summary>
        public double CleanDrive;
        /// <summary>What a clean arc gives as it is let go into the next (m/s², for about a third of a second): carving well makes speed.</summary>
        public double Pump;
        /// <summary>How much packed snow's hold and glide differ from one metre to the next, as a share: ever so slightly, and
        /// always the same in the same place.</summary>
        public double Grain;
        /// <summary>Deep snow's rebound brings the skis up through the snow, never off it.</summary>
        public bool InTheSnow;
        /// <summary>The fastest a skier turns and tips in the air (rad/s), and what the held keys ask for against the baseline's.</summary>
        public double AirSpin = 11, AirFlip = 9, KeySpin = 1;
        /// <summary>The race ski's hook damping and quick release (<see cref="SkiRide.Hook"/>).</summary>
        public bool RaceHook;

        public static readonly RideTuning Baseline = new();

        /// <summary>What the game rides.</summary>
        public static RideTuning Owner() => new()
        {
            // Deeper to look at, no slower: the drag goes down as the skis go deeper.
            PowderGain = 1.3, PowderDragGain = 0.76, SinkMost = .42, FloatGain = 0.9, PowderBlend = 4,
            // Playtest 11: "going a little too fast, 90% is what I need", and a turn that starts when the thumb lands.
            // Then "a little bit faster", with the speed to be had from carving well.
            Pace = .94, Bite = 4, Planted = .8, EdgeMost = 22, TurnMost = 40, RollMost = 3.3, DriveGain = .8, Pump = 1.6, Grain = .07,
            PopGain = 1.95, PopPull = 1.3, AirHand = .07, LandReady = .62, AirSpin = 5.8, AirFlip = 5.2, KeySpin = .78, SoftLanding = 1.25, SpinRoom = 1.25, ChargeTime = 1.45, ChargeGain = 1.3,
            Legs = 9, Span = 2.3, AbsorbGain = 1.9, Bounce = 5, InTheSnow = true, CleanDrive = .75,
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
            into.CarveDrive *= p2 * DriveGain;
            into.StableSpeed *= p;
            into.AirGravity *= air;
            into.DropGravity *= air;
            into.AirDrag *= p;
            into.PopSpeed *= p * PopGain;
            into.PopCharge *= ChargeTime;
            into.SpinRate *= KeySpin;
            into.FlipRate *= KeySpin;
            // A landing's speed into the snow goes as the root of the air's gravity.
            into.CrashImpact *= Math.Pow(p, 0.75) * SoftLanding;
            into.RockCrash *= p;
            into.TreeCrash *= p;
            into.Yardsale *= p;
            into.SkimSpeed *= p;
            into.PlaneSpeed *= p;
            into.FloatMax *= FloatGain;
            into.Absorb *= AbsorbGain;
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
