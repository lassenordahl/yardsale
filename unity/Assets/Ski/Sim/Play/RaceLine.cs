using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>
    /// A hand on the keys that skis a race course down its middle (captures and tests of the time trial): steers for a
    /// point a little down the run, tucks while slow. Through <see cref="SkiControls"/>, as a player's keys would go.
    /// </summary>
    public static class RaceLine
    {
        public static HeldKeys Keys(RaceClock.Course course, RiderState s, double ahead = .6, double tuckBelow = 12)
        {
            double x = s.P.X * Units.Metre, z = s.P.Z * Units.Metre;
            var st = course.Stations;
            int near = 0;
            var best = double.PositiveInfinity;
            for (var i = 0; i < st.Length; i++)
            {
                var d = (st[i].X - x) * (st[i].X - x) + (st[i].Z - z) * (st[i].Z - z);
                if (d < best) { best = d; near = i; }
            }
            var at = course.Run.At(Math.Min(course.Run.Length - .05, st[near].S + ahead));
            var want = Math.Atan2(at.X - x, at.Z - z);
            // ← and → pull the heading toward either side of the screen (SkiControls): → turns it up, ← down.
            var gap = Math.Atan2(Math.Sin(want - s.Yaw), Math.Cos(want - s.Yaw));
            return new HeldKeys { Right = gap > .06, Left = gap < -.06, Up = s.Speed > 3 && s.Speed < tuckBelow };
        }
    }
}
