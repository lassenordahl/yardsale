using System;

namespace Ski.Sim.Play
{
    /// <summary>
    /// view.js's touch reading (canvas pointer handlers and the touch half of readSkiInput), as a stub that speaks the
    /// keyboard's <see cref="HeldKeys"/> so it goes through the same <see cref="SkiControls"/>:
    /// hold a side of the screen to turn toward it; drag that thumb down to slide (and, in the air, flip forward); push
    /// it up to tuck (from a standstill: hike; in the air: flip back); both thumbs held is the crouch, let go to pop;
    /// both swept down when slow is a pole push (↓ alone). A flick up (42 px inside 140 ms) is a quick crouch and release.
    /// Distances are CSS pixels: the adapter gives the device's pixels per CSS pixel.
    /// Not yet the web's: the flick's power and one-legged side (RideInput.Jump), and the analogue slide depth.
    /// </summary>
    public sealed class ShellTouch
    {
        public const int Max = 10;
        /// <summary>How long a flick holds the crouch before letting go (s).</summary>
        public const double FlickCrouch = .22;

        sealed class Finger
        {
            public int Id;
            public bool Live, Left, Flicked;
            public double Y0, Y;
            // The trail of the last 140 ms, a ring (view.js t.trail).
            public readonly double[] TrailT = new double[Trail], TrailY = new double[Trail];
            public int Head, Count;

            public void Push(double t, double y)
            {
                if (Count == Trail) { Head = (Head + 1) % Trail; Count--; }
                var at = (Head + Count) % Trail;
                TrailT[at] = t;
                TrailY[at] = y;
                Count++;
            }
        }

        const int Trail = 32;
        readonly Finger[] fingers = new Finger[Max];
        readonly double pxPerCss;
        double flickUntil = double.NegativeInfinity;
        bool tapped;

        /// <param name="pixelsPerCss">Device pixels per CSS pixel (the thresholds are the web's CSS pixels).</param>
        public ShellTouch(double pixelsPerCss = 1)
        {
            pxPerCss = Math.Max(.5, pixelsPerCss);
            for (var i = 0; i < Max; i++) fingers[i] = new Finger();
        }

        public bool Any
        {
            get
            {
                foreach (var f in fingers) if (f.Live) return true;
                return false;
            }
        }

        /// <summary>Screen sides held this frame, for the carve hints.</summary>
        public bool HeldLeft, HeldRight;

        /// <param name="y">Pixels down the screen.</param>
        public void Begin(int id, double x, double y, double width, double t)
        {
            tapped = true;
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (f.Live) continue;
                f.Id = id;
                f.Live = true;
                f.Left = x < width * .5;
                f.Flicked = false;
                f.Y0 = f.Y = y;
                f.Head = f.Count = 0;
                f.Push(t, y);
                return;
            }
        }

        public void Move(int id, double y, double t)
        {
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (!f.Live || f.Id != id) continue;
                f.Y = y;
                // A flick: the thumb travels up fast. 42 px inside 140 ms.
                f.Push(t, y);
                while (f.Count > 1 && t - f.TrailT[f.Head] > .14) { f.Head = (f.Head + 1) % Trail; f.Count--; }
                var rise = (f.TrailY[f.Head] - y) / pxPerCss;
                if (!f.Flicked && rise > 42)
                {
                    f.Flicked = true;
                    flickUntil = t + FlickCrouch;
                    f.Y0 = f.Y; // the flick is spent: it is not also a tuck or a flip
                    f.Head = f.Count = 0;
                    f.Push(t, y);
                }
                else if (f.Flicked && rise < 8) f.Y0 = Math.Min(f.Y0, f.Y);
                return;
            }
        }

        public void End(int id)
        {
            for (var i = 0; i < Max; i++)
                if (fingers[i].Live && fingers[i].Id == id) fingers[i].Live = false;
        }

        public void Clear()
        {
            for (var i = 0; i < Max; i++) fingers[i].Live = false;
            flickUntil = double.NegativeInfinity;
        }

        /// <summary>A finger came down since the last call (stand up from a wipeout).</summary>
        public bool TakeTap()
        {
            var t = tapped;
            tapped = false;
            return t;
        }

        /// <summary>The keys these fingers stand for at time <paramref name="t"/>.</summary>
        public HeldKeys Held(double t)
        {
            bool left = false, right = false, down = false, up = false;
            var downs = 0;
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (!f.Live) continue;
                if (f.Left) left = true; else right = true;
                var dy = (f.Y - f.Y0) / pxPerCss;
                if (dy > 30) { down = true; downs++; }
                if (dy < -34) up = true;
            }
            var both = left && right;
            var sweep = downs >= 2;
            HeldLeft = left && !both;
            HeldRight = right && !both;
            return new HeldKeys
            {
                Left = HeldLeft,
                Right = HeldRight,
                Up = up,
                Down = down,
                Space = (both && !sweep) || t < flickUntil,
            };
        }
    }
}
