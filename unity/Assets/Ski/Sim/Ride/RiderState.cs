namespace Ski.Sim.Ride
{
    /// <summary>rider.mjs <c>s</c>: where the skier is, how fast, which way the skis point, whether they are standing.
    /// Frame: metres, +y up; yaw about +y, 0 along +z, growing toward the skier's left.</summary>
    public sealed class RiderState
    {
        public double T;
        /// <summary>Between the feet, on the snow surface (not sunk).</summary>
        public V3 P, V;
        public double Yaw, YawRate;
        public bool Grounded = true, Crashed;
        public string CrashReason;
        // inputs, smoothed
        public double Steer, Slide, Tuck, TurnSign = 1;
        // ground
        /// <summary>-1..1, + is a right turn.</summary>
        public double Edge;
        public double Skid, Beta, Speed, Load = 1, Sink, SinkV, SinkSide, Pushing, Hiking, SkatePhase, Wobble, Stumble, LockT;
        /// <summary>s.nEase: null until the first eased read.</summary>
        public bool HasNEase;
        public double NEase;
        /// <summary>0..1: how much of the rock under the skis is skidded down rather than a crash (<see cref="RockSkid"/>).</summary>
        public double RockSkid;
        /// <summary>The superpipe wall (+1 / -1) a launch is held to while in the air, or 0 (<see cref="IAirGuide"/>).</summary>
        public int PipeSide;
        /// <summary>How full the crouch's charge is, 0 to 1, and the spring of a jump just made: its power, gone in a moment
        /// (beyond the web game; both stay 0 with <see cref="RideTuning.Web"/>).</summary>
        public double Charge, Spring;
        public double Backseat, CrouchTime, RockT, PoleT, Poling, SpinMomentum, SpinGoal;
        public double LandT = 9, RevertT, SpinOutT, StallT;
        public bool Rest, WasHiking, ArmSpin, ArmFlip, Tricked, Floaty;
        // air
        public double AirTime, Pitch, SpinRate, PitchRate, SpinTotal, FlipTotal;
        /// <summary>The loose snow depth the skis feel (m), blended along the path (<see cref="RideTuning.PowderBlend"/>).</summary>
        public double FeltDepth;
        public bool HasFelt;
        /// <summary>Which side was last asked for (-1, 0, +1), and how long ago it was first asked (s): a new turn is answered quickly (<see cref="RideTuning.Bite"/>).</summary>
        public double AskedSide, AskedT = 9;
        // surface under the skier, for whoever draws it
        public V3 N = V3.Up;
        public SnowAt Snow = new(0, 1);
    }
}
