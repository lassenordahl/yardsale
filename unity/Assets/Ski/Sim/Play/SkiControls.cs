using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>What is held this frame, from whatever device: the input adapter fills it (keyboard and touch).</summary>
    public struct HeldKeys
    {
        public bool Left, Right, Up, Down, Shift, Space;

        // The touch half of view.js readSkiInput (ShellTouch); zero from the keys.
        /// <summary>How far the deepest thumb is dragged down, 0..1: the web's analogue slide.</summary>
        public double Slide;
        /// <summary>A thumb pushed or dragged past 34 CSS px: -1 up, +1 down (in the air, a flip).</summary>
        public int Flip;
        /// <summary>How much further than a plain hold the turning thumb is pulled out to its side, 0..1 (playtest 14).</summary>
        public double Hard;
        /// <summary>In the air the skier follows the thumb (playtest 15): how far it has been pulled since the skis left the snow, in
        /// whole turns, across the screen (+ right) and down it (+ down); and whether one is down.</summary>
        public bool Stick, AirHeld;
        public double AirX, AirY;
        /// <summary>The crouch is over without a jump: a thumb stayed down to turn, or both were swept down.</summary>
        public bool LetDown;
        /// <summary>One foot has pushed off and the other has not yet: the thumb still down (-1 left, +1 right).</summary>
        public int FirstOff;
        /// <summary>As the crouch is let go: which thumb left last (0: together), and how long after the first, 0..1.</summary>
        public int OffSide;
        public double Split;
        /// <summary>Both thumbs swept down (a pole push when slow).</summary>
        public bool Sweep;
        /// <summary>A flick jump this frame: its power (0 for none) and side (the screen's -1 left, +1 right, 0 both thumbs).</summary>
        public double JumpPower;
        public int JumpSide;
    }

    /// <summary>
    /// view.js readSkiInput, the keyboard half: turns held keys into rider input. ←/→ steer toward that side of the
    /// screen whichever way the skier faces; Shift or ↓ slides; ↓ alone when slow poles; ↑ tucks, or from a standstill
    /// hikes; Space crouches and pops on release. In the air ←/→ spin and ↑/↓ flip.
    /// </summary>
    public sealed class SkiControls
    {
        bool hikeLatch, upWas, poleKeyWas, wasAir, jumpTuck, poleArmed = true;
        bool hasSteerLatch;
        double latchScreen, latchSteer;

        /// <summary>Which way the skier turns (+1 their right) for a screen side (+1 right) (view.js steerFor).</summary>
        static double SteerFor(double screen, double orbitDeg) => Math.Abs(orbitDeg) > 90 ? screen : -screen;

        /// <summary>Where a held side points the skis, radians from straight down: across, and a little up the hill.</summary>
        const double AcrossScreen = 1.6;
        /// <summary>How far ahead a turn is judged to have come round to the held side (s; 0: the web's).</summary>
        public double Settle;
        const double TooFar = .35;
        /// <summary>How much further round a hard pull asks the skis to come.</summary>
        const double HardRound = .3;
        /// <summary>How far past a traverse the screen's side may point before the snow's own traverse takes over.</summary>
        const double UphillSlack = 0.12;
        /// <summary>Off: every held side is read against the screen alone, as the web version does.</summary>
        public bool HoldOnSnow = true;
        double fallLine, snowSide;
        bool hasFallLine;

        static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>
        /// How much (0 to 1) the held side is to be read against the snow's fall line and not the screen, and which way
        /// round from the fall line (<paramref name="side"/>) the traverse is. Zero wherever the screen's side is no
        /// more than a traverse from the fall line, as on any slope that runs down the screen, and on the flat.
        /// </summary>
        double HeldOnTheSnow(double screen, double raw, double slope, double around, double dt, out double side)
        {
            side = snowSide;
            if (!HoldOnSnow || slope <= 0) { snowSide = 0; hasFallLine = false; return 0; }
            if (!hasFallLine) { fallLine = raw; hasFallLine = true; }
            else fallLine += Wrap(raw - fallLine) * (1 - Math.Exp(-dt / 0.3));
            var target = screen * AcrossScreen;
            var phi = Wrap(fallLine - around);
            var past = Math.Abs(Wrap(target - phi)) - AcrossScreen;
            var steep = Math.Min(1, Math.Max(0, (slope - 0.08) / 0.12));
            var w = Math.Min(1, Math.Max(0, past / UphillSlack)) * steep * steep * (3 - 2 * steep);
            if (w <= 0) { snowSide = 0; return 0; }
            if (snowSide == 0)
            {
                // Of the two ways along the hill, the one nearer the held side, leaning to the one down the screen.
                double a = phi + AcrossScreen, b = phi - AcrossScreen;
                snowSide = Math.Cos(a - target) + 0.5 * Math.Cos(a) >= Math.Cos(b - target) + 0.5 * Math.Cos(b) ? 1 : -1;
            }
            side = snowSide;
            return w;
        }

        public void Reset()
        {
            hikeLatch = upWas = poleKeyWas = wasAir = jumpTuck = hasSteerLatch = hasFallLine = false;
            snowSide = 0;
            poleArmed = true;
        }

        /// <param name="camAngle">The chase camera's angle round the summit (skiCamAngle), radians.</param>
        /// <param name="orbitDeg">The camera's orbit slider, degrees.</param>
        /// <param name="dt">Seconds since the last read, for easing the fall line.</param>
        /// <param name="hillHeading">The yaw straight down the hill the skier is on, taken broadly (not bump by bump).</param>
        /// <param name="hillSlope">That hill's steepness, rise over run; 0 keeps every side on the screen (the web's rule).</param>
        public RideInput Read(in HeldKeys k, RiderState st, bool wipedOut, double camAngle, double orbitDeg, double dt = 1 / 60.0, double hillHeading = 0, double hillSlope = 0)
        {
            bool screenLeft = k.Left, screenRight = k.Right, up = k.Up, down = k.Down;
            var slideKey = down || k.Shift;
            double slide = Math.Max(slideKey ? 1 : 0, k.Slide);
            double flip = down ? 1 : up ? -1 : 0;
            if (k.Flip != 0) flip = k.Flip;
            // Hiking: up pressed when nearly stopped. Kept until it is let go, however the hill then runs.
            var upHeld = up;
            if (upHeld && !upWas && st.Grounded && st.Speed < 2.2 && !wipedOut) hikeLatch = true;
            if (!upHeld || !st.Grounded || st.Speed > 7) hikeLatch = false;
            upWas = upHeld;
            if (hikeLatch) flip = 0;

            double screen = (screenRight ? 1 : 0) - (screenLeft ? 1 : 0);
            // A held side is where the skier is to go: the skis come round, through the fall line, until they point
            // across the screen to that side (a little up the hill, so a held turn still scrubs speed), and hold there.
            double steer = 0;
            if (screen != 0 && st.Grounded && !wipedOut)
            {
                var around = camAngle + orbitDeg * Math.PI / 180;
                // Heading as the screen shows it: 0 is straight down the screen, +90 degrees is to its right.
                var facing = st.Yaw - around;
                facing = Math.Atan2(Math.Sin(facing), Math.Cos(facing));
                var gap = screen * (AcrossScreen + HardRound * k.Hard) - facing;
                // On ground that falls across the screen, "across the screen" can point up the snow the skier is on:
                // held, the skis climbed, stalled, dropped and climbed again. The side is held on the snow instead:
                // no further round from its fall line than a traverse (the same little way up the hill).
                var local = HeldOnTheSnow(screen, hillHeading, hillSlope, around, dt, out var side);
                if (local > 0)
                {
                    var off = st.Yaw - fallLine;
                    off = Math.Atan2(Math.Sin(off), Math.Cos(off));
                    gap += (side * AcrossScreen - off - gap) * local;
                }
                // Still swinging, the skis will come this much further by themselves: without it they went past the side, were steered
                // back, and shook from one to the other for as long as it was held (playtest 15).
                if (Settle > 0)
                {
                    gap -= Settle * st.YawRate;
                    // A little too far round is let be: steering back is a new turn to the skis, and answered as sharply as one.
                    if (gap * screen < 0) gap = Math.Sign(gap) * Math.Max(0, Math.Abs(gap) - TooFar);
                }
                steer = -Math.Max(-1, Math.Min(1, gap / .3));
            }
            else if (k.Stick) steer = 0;
            else if (screen != 0)
            {
                // In the air a side is a spin, as it always was.
                if (!hasSteerLatch || latchScreen != screen) { hasSteerLatch = true; latchScreen = screen; latchSteer = SteerFor(screen, orbitDeg); }
                steer = latchSteer;
            }
            if (screen == 0 || st.Grounded) hasSteerLatch = false;
            if (screen == 0 || !st.Grounded || wipedOut) { snowSide = 0; hasFallLine = false; }

            // Poling: both thumbs swept down, or the slide key tapped with no turn held, while slow.
            var slow = st.Grounded && st.Speed < 7;
            var pole = false;
            if (k.Sweep && slow && poleArmed) { pole = true; poleArmed = false; }
            if (!k.Sweep) poleArmed = true;
            if (slideKey && !poleKeyWas && slow && screen == 0 && st.Speed < 4) pole = true;
            poleKeyWas = slideKey;
            if (slow && (k.Sweep || (slideKey && screen == 0 && st.Speed < 4))) slide = 0;

            // Flick jumps are touch only; the tuck they hold lasts until the landing.
            double power = k.JumpPower;
            var jumpSide = k.JumpSide;
            var jump = power > 0 && st.Grounded;
            if (jump) jumpTuck = true;
            if (!st.Grounded) wasAir = true;
            else if (wasAir) { wasAir = false; jumpTuck = false; }
            else if (jumpTuck && !jump && st.LandT > .3) jumpTuck = false;

            var stick = k.Stick && !st.Grounded;
            if (stick) flip = 0;
            return new RideInput
            {
                Hard = st.Grounded ? k.Hard : 0, Stick = stick, AirHeld = stick && k.AirHeld,
                Turned = stick ? -SteerFor(1, orbitDeg) * k.AirX : 0, Tipped = stick ? k.AirY : 0,
                LetDown = k.LetDown, FirstOff = k.FirstOff != 0 ? SteerFor(k.FirstOff, orbitDeg) : 0,
                OffSide = k.OffSide != 0 ? SteerFor(k.OffSide, orbitDeg) : 0, Split = k.Split,
                Steer = steer, Slide = slide, Hike = hikeLatch, Tuck = (!hikeLatch && up) || jumpTuck, Crouch = k.Space,
                Flip = !stick && jumpTuck && Math.Abs(flip) < 1 ? 0 : flip, Pole = pole,
                Jump = jump, JumpPower = jump ? power : 0, JumpSide = jump && jumpSide != 0 ? SteerFor(jumpSide, orbitDeg) : 0,
            };
        }
    }
}
