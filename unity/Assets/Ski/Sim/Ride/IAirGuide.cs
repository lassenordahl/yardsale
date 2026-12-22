namespace Ski.Sim.Ride
{
    /// <summary>
    /// Ground that steers a flight once in a while (the superpipe holds a launch off its wall in the pipe's plane).
    /// The rider asks the terrain for it (a terrain that is not one never guides), once a sub-step in the air, after
    /// the spin and before gravity. Beyond the web game.
    /// </summary>
    public interface IAirGuide
    {
        /// <summary>Whether a grounded rider leaves the snow here now (before the rider's own look-ahead decides).</summary>
        /// <param name="v">Their velocity along the snow this sub-step, metres a second.</param>
        bool Launch(RiderState s, V3 v);

        /// <param name="s">The rider in the air: velocity, yaw and <see cref="RiderState.PipeSide"/> may be changed.</param>
        /// <param name="h">The sub-step, seconds.</param>
        void GuideAir(RiderState s, double h);
    }
}
