using System;

namespace Ski.Sim.Play
{
    /// <summary>
    /// view.js pace: holding the display's frame rate. If frames keep arriving late, the picture is drawn with fewer
    /// pixels (and stretched) until they stop; when there is room again it is sharpened back up, a step at a time.
    /// The adapter multiplies <see cref="Scale"/> by <see cref="PixelCap"/> into URP's render scale.
    /// </summary>
    public sealed class ShellPace
    {
        public double Scale { get; private set; } = 1;
        /// <summary>The display's own interval (ms): the shortest gap seen lately.</summary>
        public double Period { get; private set; } = 16.7;

        int late, counted, calm, holdOff;
        double rawLast;

        /// <summary>One frame at <paramref name="nowMs"/>. Returns true when the scale changed.</summary>
        public bool Frame(double nowMs)
        {
            var dt = nowMs - rawLast;
            rawLast = nowMs;
            if (!(dt > 2 && dt < 120)) return false; // the first frame, or back from a hidden window
            Period = Math.Min(dt, Period + .004);
            if (dt > 1.45 * Period) late++;
            if (++counted < 90) return false;
            var share = (double)late / counted;
            late = counted = 0;
            if (holdOff > 0) holdOff--;
            var next = Scale;
            if (share > .14)
            {
                next = Math.Max(.5, Scale * .85);
                // Just sharpened and it did not hold: leave it for a good while.
                if (calm < 0) holdOff = 40;
                calm = 0;
            }
            else if (share < .02 && Scale < 1 && holdOff == 0)
            {
                if (++calm >= 5) { next = Math.Min(1, Scale * 1.12); calm = -1; }
            }
            else if (calm < 0) calm = 0;
            if (next == Scale) return false;
            Scale = next;
            return true;
        }

        /// <summary>view.js resize: the picture is never drawn wider than 1500 pixels on its long side
        /// (<c>min(devicePixelRatio, 2, 1500 / max(w, h))</c>, in device pixels).</summary>
        public static double PixelCap(int width, int height) => Math.Min(1, 1500.0 / Math.Max(1, Math.Max(width, height)));
    }
}
