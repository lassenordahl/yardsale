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
    /// The phone (<see cref="Sticks"/>) has no flick: there a jump is both thumbs held and let go, and nothing else.
    /// Distances are CSS pixels: the adapter gives the device's pixels per CSS pixel. No garbage after construction.
    /// </summary>
    public sealed class ShellTouch
    {
        public const int Max = 10;
        /// <summary>How long a flick waits for the other thumb (s; view.js 70 ms).</summary>
        public const double FlickWait = .07;

        /// <summary>How far up a thumb travels inside 140 ms to be a flick (CSS px).</summary>
        const double FlickPx = 42;

        /// <summary>The phone's thumbs are the skier's feet (playtest 15; false: the web's). Both held, the legs bend; let go of,
        /// they push off. Let go of together it is one push, straight up; one after the other, the second leg swings over the
        /// first and the jump turns toward the thumb that left last, further the longer it waited. One thumb left down is a
        /// turn: the legs come up without a jump. Pulled out to its side a thumb turns harder; in the air the skier follows it.</summary>
        public bool Sticks;
        /// <summary>How far a pull starts to count and is all there is (CSS px).</summary>
        public const double PullFrom = 12, PullFull = 58;
        /// <summary>In the air: how far a thumb travels to turn the skier once round, across the screen and down it (CSS px).
        /// Held still, wherever it is, it turns them no further.</summary>
        public const double SpinPx = 125, FlipPx = 170;
        /// <summary>Thumbs that leave within this long of each other left together (s); one that stays longer than
        /// <see cref="SplitMost"/> was never going to; and both down for less than <see cref="Changing"/> is a change of sides.</summary>
        public const double Together = .06, SplitMost = .34, Changing = .2;
        bool wasBoth, waiting, quick, letDown;
        double bothAt, offAt;
        int lastSide;
        double airX, airY;
        bool airborne;
        /// <summary>Told each frame by the game. A thumb's pull is measured afresh from where it is as the skis leave the snow,
        /// and again as they come back: a pull for the one is never taken for the other.</summary>
        public bool Airborne
        {
            get => airborne;
            set
            {
                if (value == airborne) return;
                airborne = value;
                airX = airY = 0;
                if (!Sticks) return;
                for (var i = 0; i < Max; i++)
                {
                    var f = fingers[i];
                    (f.X0, f.Y0) = (f.X, f.Y);
                }
            }
        }

        static double Pull(double d, double from, double full)
        {
            var a = Math.Min(1, Math.Max(0, (Math.Abs(d) - from) / (full - from)));
            return d < 0 ? -a : a;
        }

        sealed class Finger
        {
            public int Id;
            public bool Live, Left, Flicked;
            public double Y0, Y, X0, X;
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
                f.X0 = f.X = x;
                f.Head = f.Count = 0;
                f.Push(t, y);
                return;
            }
        }

        public void Move(int id, double y, double t) => Move(id, double.NaN, y, t);

        public void Move(int id, double x, double y, double t)
        {
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (!f.Live || f.Id != id) continue;
                if (Sticks)
                {
                    if (airborne)
                    {
                        if (!double.IsNaN(x)) airX += (x - f.X) / pxPerCss / SpinPx;
                        airY += (y - f.Y) / pxPerCss / FlipPx;
                    }
                    f.Y = y;
                    if (!double.IsNaN(x)) f.X = x;
                    return;
                }
                f.Y = y;
                if (!double.IsNaN(x)) f.X = x;
                // A flick: the thumb travels up fast. 42 px inside 140 ms; harder flicks jump higher.
                f.Push(t, y);
                while (f.Count > 1 && t - f.TrailT[f.Head] > .14) { f.Head = (f.Head + 1) % Trail; f.Count--; }
                var rise = (f.TrailY[f.Head] - y) / pxPerCss;
                if (!f.Flicked && rise > FlickPx)
                {
                    f.Flicked = true;
                    NoteFlick(f.Left, Math.Min(1, .55 + rise / 160), t);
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
            wasBoth = waiting = letDown = false;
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
            double hard = 0;
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (!f.Live) continue;
                if (f.Left) left = true; else right = true;
                var dy = (f.Y - f.Y0) / pxPerCss;
                double outward = 0;
                if (Sticks)
                {
                    if (airborne) continue;
                    var dx = (f.X - f.X0) / pxPerCss;
                    outward = f.Left ? -dx : dx;
                    hard = Math.Max(hard, Math.Max(0, Pull(outward, PullFrom, PullFull)));
                }
                // A thumb pulled out and a little down is turning, not braking.
                slide = Math.Max(slide, Math.Min(1, Math.Max(0, (dy - 14 - .6 * Math.Max(0, outward)) / 70)));
                if (Math.Abs(dy) > 34) flip = dy > 0 ? 1 : -1;
                if (dy < -34) up = true;
                if (dy > 30) downs++;
            }
            var both = left && right;
            var sweep = downs >= 2;
            if (Sticks) return Feet(t, left, right, up, sweep, slide, flip, both ? 0 : hard);
            HeldLeft = left && !both;
            HeldRight = right && !both;
            var k = new HeldKeys
            {
                Left = HeldLeft, Right = HeldRight, Up = up, Space = both && !sweep,
                Slide = slide, Flip = flip, Sweep = sweep,
            };
            // Flicks: wait a moment for the other thumb, then jump.
            if (flickCount > 0 && ((flickLeft && flickRight) || t - flickAt > FlickWait))
            {
                k.JumpPower = flickPower;
                k.JumpSide = flickLeft && flickRight ? 0 : flickFirstLeft ? -1 : 1;
                flickCount = 0;
            }
            return k;
        }

        /// <summary>The phone: two thumbs, two feet (<see cref="Sticks"/>).</summary>
        HeldKeys Feet(double t, bool left, bool right, bool up, bool sweep, double slide, int flip, double hard)
        {
            bool both = left && right, crouch = both && !sweep;
            int first = 0, side = 0;
            double split = 0;
            if (both)
            {
                if (!wasBoth) bothAt = t;
                // Swept down is a pole push, not a jump let go of.
                letDown = sweep;
                waiting = false;
            }
            else if (wasBoth && (left || right))
            {
                (waiting, offAt, lastSide, quick) = (!letDown, t, left ? -1 : 1, t - bothAt < Changing);
            }
            wasBoth = both;
            if (waiting && !both)
            {
                var gap = t - offAt;
                if (!left && !right)
                {
                    // Both off.
                    waiting = false;
                    if (gap > Together && !quick) (side, split) = (lastSide, Math.Min(1, (gap - Together) / (SplitMost - Together)));
                }
                else if (gap > (quick ? Together : SplitMost)) { waiting = false; letDown = true; }
                else
                {
                    crouch = true;
                    if (!quick)
                    {
                        // One foot off, the other still pushing: no turn yet.
                        if (gap > Together) first = lastSide;
                        left = right = false;
                    }
                }
            }
            HeldLeft = left && !both;
            HeldRight = right && !both;
            var k = new HeldKeys
            {
                Left = HeldLeft, Right = HeldRight, Up = up && !crouch, Space = crouch, LetDown = letDown, FirstOff = first, OffSide = side, Split = split,
                Slide = slide, Flip = flip, Sweep = sweep, Hard = hard, Stick = airborne, AirHeld = airborne && Any, AirX = airX, AirY = airY,
            };
            if (!left && !right) letDown = false;
            return k;
        }
    }
}
