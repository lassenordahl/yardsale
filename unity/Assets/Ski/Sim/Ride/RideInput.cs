namespace Ski.Sim.Ride
{
    /// <summary>
    /// rider.mjs step input: <c>{ steer, slide, tuck, crouch, flip, jump: {power, side} once, pole: true once, hike }</c>.
    /// The default value is strips.mjs IDLE.
    /// </summary>
    public struct RideInput
    {
        /// <summary>+1 is a right turn; in the air, a spin.</summary>
        public double Steer;
        public double Slide;
        /// <summary>In the air, +1 flips one way, -1 the other.</summary>
        public double Flip;
        public bool Tuck, Crouch, Pole, Hike;
        /// <summary>How much harder than a plain held turn, 0..1: the thumb pulled out to that side (playtest 14).</summary>
        public double Hard;
        /// <summary>In the air the skier follows a thumb (playtest 15): how far round (+ to the skier's left) and over it has pulled them
        /// since the take-off, in whole turns; <see cref="AirHeld"/> while one is down.</summary>
        public bool Stick, AirHeld;
        public double Turned, Tipped;
        /// <summary>The crouch ends without a jump.</summary>
        public bool LetDown;
        /// <summary>One leg has pushed off, the other (+1 the skier's right) still stands; then, as the crouch is let go, the leg that
        /// left last (0: both at once) and how long after the first, 0..1.</summary>
        public double FirstOff, OffSide, Split;
        /// <summary>A flick jump this step (input.jump present).</summary>
        public bool Jump;
        /// <summary><c>jump.power ?? 1</c>, clamped to 0.3..1 by the rider.</summary>
        public double JumpPower;
        /// <summary><c>jump.side || 0</c>: 0 both legs, ±1 one leg.</summary>
        public double JumpSide;

        public static RideInput Flick(double power = 1, double side = 0) => new() { Jump = true, JumpPower = power, JumpSide = side };
    }
}
