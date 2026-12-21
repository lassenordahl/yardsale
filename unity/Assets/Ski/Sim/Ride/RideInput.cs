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
        /// <summary>A flick jump this step (input.jump present).</summary>
        public bool Jump;
        /// <summary><c>jump.power ?? 1</c>, clamped to 0.3..1 by the rider.</summary>
        public double JumpPower;
        /// <summary><c>jump.side || 0</c>: 0 both legs, ±1 one leg.</summary>
        public double JumpSide;

        public static RideInput Flick(double power = 1, double side = 0) => new() { Jump = true, JumpPower = power, JumpSide = side };
    }
}
