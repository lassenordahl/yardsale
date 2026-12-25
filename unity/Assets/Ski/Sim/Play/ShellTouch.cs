using System;

namespace Ski.Sim.Play
{
    /// <summary>
    /// view.js's touch reading (canvas pointer handlers and the touch half of readSkiInput), engine-free, speaking the
    /// keyboard's <see cref="HeldKeys"/> plus the touch-only fields so it goes through the same <see cref="SkiControls"/>:
    /// hold a side of the screen to turn toward it; drag that thumb down to slide (further is harder; in the air, flip
    /// forward); push it up to tuck (from a standstill: hike; in the air: flip back); both thumbs held is the crouch, let
    /// go to pop; both swept down when slow is a pole push. Flick a thumb up (42 px inside 140 ms) to jump: harder flicks
    /// jump higher; both thumbs (within 70 ms) is a two-legged pop, one thumb a push off one leg that starts a spin.
    /// Distances are CSS pixels: the adapter gives the device's pixels per CSS pixel. No garbage after construction.
    /// </summary>
    public sealed class ShellTouch
    {
        public const int Max = 10;
        /// <summary>How long a flick waits for the other thumb (s; view.js 70 ms).</summary>
        public const double FlickWait = .07;

        /// <summary>How far up a thumb travels inside 140 ms to be a flick (CSS px), and how long one waits for the other
        /// thumb (s). The web's by default; the phone asks for less of both (playtest 3).</summary>
        public double FlickPx = 42, FlickHold = FlickWait;
        /// <summary>The phone's: a shorter flick, let go sooner.</summary>
        public const double PhoneFlickPx = 28, PhoneFlickHold = .045;

        /// <summary>The least a flick jumps, as a share of a full pop, before its length adds to it (view.js .55). The phone's
        /// is more: a thumb's short flick is meant as a jump, not as a hop (playtest 5).</summary>
        public double FlickBase = .55;
        public const double PhoneFlickBase = .8;

        /// <summary>After a two-thumb crouch is let go, how long the thumb that lifts last is not taken for a side (s): the
        /// two never lift together, and the odd moment would throw a spin into the jump (0: the web's).</summary>
        public double LetGo;
        public const double PhoneLetGo = .16;
        bool wasBoth;
        double letGoAt = double.NegativeInfinity;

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

        /// <summary>Device pixels per CSS pixel.</summary>
        public double PixelsPerCss => pxPerCss;
        // Flicks waiting to see if the other thumb joins (view.js flicks): count, first time, sides seen, strongest.
        int flickCount;
        double flickAt, flickPower;
        bool flickLeft, flickRight, flickFirstLeft;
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
                // A flick: the thumb travels up fast. 42 px inside 140 ms; harder flicks jump higher.
                f.Push(t, y);
                while (f.Count > 1 && t - f.TrailT[f.Head] > .14) { f.Head = (f.Head + 1) % Trail; f.Count--; }
                var rise = (f.TrailY[f.Head] - y) / pxPerCss;
                if (!f.Flicked && rise > FlickPx)
                {
                    f.Flicked = true;
                    NoteFlick(f.Left, Math.Min(1, FlickBase + rise / 160), t);
                    f.Y0 = f.Y; // the flick is spent: it is not also a tuck or a flip
                    f.Head = f.Count = 0;
                    f.Push(t, y);
                }
                else if (f.Flicked && rise < 8) f.Y0 = Math.Min(f.Y0, f.Y);
                return;
            }
        }

        void NoteFlick(bool left, double power, double t)
        {
            if (flickCount == 0) { flickAt = t; flickFirstLeft = left; flickPower = 0; flickLeft = flickRight = false; }
            flickCount++;
            flickPower = Math.Max(flickPower, power);
            if (left) flickLeft = true; else flickRight = true;
        }

        public void End(int id)
        {
            for (var i = 0; i < Max; i++)
                if (fingers[i].Live && fingers[i].Id == id) fingers[i].Live = false;
        }

        public void Clear()
        {
            for (var i = 0; i < Max; i++) fingers[i].Live = false;
            flickCount = 0;
        }

        /// <summary>A finger came down since the last call (stand up from a wipeout).</summary>
        public bool TakeTap()
        {
            var t = tapped;
            tapped = false;
            return t;
        }

        /// <summary>The keys these fingers stand for at time <paramref name="t"/>; a waiting flick is let go here once
        /// (read once a frame).</summary>
        public HeldKeys Held(double t)
        {
            bool left = false, right = false, up = false;
            var downs = 0;
            double slide = 0;
            var flip = 0;
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (!f.Live) continue;
                if (f.Left) left = true; else right = true;
                var dy = (f.Y - f.Y0) / pxPerCss;
                slide = Math.Max(slide, Math.Min(1, Math.Max(0, (dy - 14) / 70)));
                if (Math.Abs(dy) > 34) flip = dy > 0 ? 1 : -1;
                if (dy < -34) up = true;
                if (dy > 30) downs++;
            }
            var both = left && right;
            if (wasBoth && !both) letGoAt = t;
            wasBoth = both;
            if (!both && t - letGoAt < LetGo) left = right = false;
            var sweep = downs >= 2;
            HeldLeft = left && !both;
            HeldRight = right && !both;
            var k = new HeldKeys
            {
                Left = HeldLeft, Right = HeldRight, Up = up, Space = both && !sweep,
                Slide = slide, Flip = flip, Sweep = sweep,
            };
            // Flicks: wait a moment for the other thumb, then jump.
            if (flickCount > 0 && ((flickLeft && flickRight) || t - flickAt > FlickHold))
            {
                k.JumpPower = flickPower;
                k.JumpSide = flickLeft && flickRight ? 0 : flickFirstLeft ? -1 : 1;
                flickCount = 0;
            }
            return k;
        }
    }
}
