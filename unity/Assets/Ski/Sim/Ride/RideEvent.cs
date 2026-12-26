namespace Ski.Sim.Ride
{
    /// <summary>
    /// rider.mjs events, one class for all kinds. Type is the JS type string ("crash", "brush", "takeoff", "pop",
    /// "land", "pole"); the other fields are set for the kinds that carry them.
    /// </summary>
    public sealed class RideEvent
    {
        public const string Crash = "crash", Brush = "brush", Takeoff = "takeoff", Pop = "pop", Land = "land", Pole = "pole", Plant = "plant", Rebound = "rebound";

        public string Type;
        /// <summary>crash: why. land: how (Quality).</summary>
        public string Reason, Quality, Kind;
        public double Speed, Power, Side, Nx, Nz, AirTime, Impact, SpinDeg, Flips;
        /// <summary>crash into something: how far its top stands over the feet (metres), 0 for something as tall as the skier.</summary>
        public double Top;
        public bool Yardsale, Late, Switch, HasNormal;
        /// <summary>crash after a landing: the landing that caused it.</summary>
        public RideEvent Landing;

        public override string ToString() =>
            Type + (Quality != null ? ":" + Quality : "") + (Reason != null ? ":" + Reason : "");
    }
}
