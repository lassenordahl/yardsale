using System;

namespace Ski.Sim.Ride
{
    /// <summary>
    /// Bare rock that is not steep: the skis skid down it on their bases with little say in where they go, instead of
    /// the web's rule (any rock at speed is a crash). Steep rock keeps that rule. Beyond the web game, asked for by
    /// the owner: "I should be able to skid down flatter rock faces just minimal turning."
    /// </summary>
    public static class RockSkid
    {
        /// <summary>Rock up to this pitch is skidded down whole (degrees).</summary>
        public const double SkidUpToDeg = 32;
        /// <summary>From this pitch on rock is the web's crash again (degrees).</summary>
        public const double CrashFromDeg = 40;
        /// <summary>How much of the steering is left on rock that is skidded whole.</summary>
        public const double SteerLeft = 0.15;
        /// <summary>The sideways hold of the bases on rock, as the share of a ski's carving grip on firm snow.</summary>
        public const double Grip = 0.3;
        /// <summary>Rock rubs harder than snow: the glide friction, times this.</summary>
        public const double Rub = 2.5;

        /// <summary>
        /// 0..1: how much of rock with this surface normal is skidded (1, flat enough) rather than the web's crash (0,
        /// steep). <paramref name="normalY"/> is the up component of the unit surface normal.
        /// </summary>
        public static double Amount(double normalY)
        {
            var deg = Math.Acos(Math.Max(-1, Math.Min(1, normalY))) * 180 / Math.PI;
            var t = Math.Max(0, Math.Min(1, (CrashFromDeg - deg) / (CrashFromDeg - SkidUpToDeg)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>The steering left (scales the rider's control) at a skid amount.</summary>
        public static double Steering(double amount) => 1 - (1 - SteerLeft) * amount;

        /// <summary>Whether staying on rock this long at this speed still throws the skier (the web's rule) at a skid amount.</summary>
        public static bool Throws(double amount, double rockSeconds, double speed, double rockCrash) =>
            amount < 0.5 && rockSeconds > 0.16 && speed > rockCrash;
    }
}
