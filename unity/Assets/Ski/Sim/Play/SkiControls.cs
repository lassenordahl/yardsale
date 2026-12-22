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

        public void Reset()
        {
            hikeLatch = upWas = poleKeyWas = wasAir = jumpTuck = hasSteerLatch = false;
            poleArmed = true;
        }

        /// <param name="camAngle">The chase camera's angle round the summit (skiCamAngle), radians.</param>
        /// <param name="orbitDeg">The camera's orbit slider, degrees.</param>
        public RideInput Read(in HeldKeys k, RiderState st, bool wipedOut, double camAngle, double orbitDeg)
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
                var gap = screen * 1.6 - facing;
                steer = -Math.Max(-1, Math.Min(1, gap / .3));
            }
            else if (screen != 0)
            {
                // In the air a side is a spin, as it always was.
                if (!hasSteerLatch || latchScreen != screen) { hasSteerLatch = true; latchScreen = screen; latchSteer = SteerFor(screen, orbitDeg); }
                steer = latchSteer;
            }
            if (screen == 0 || st.Grounded) hasSteerLatch = false;

            // Poling: both thumbs swept down, or the slide key tapped with no turn held, while slow.
            var slow = st.Grounded && st.Speed < 7;
            var pole = false;
            if (k.Sweep && slow && poleArmed) { pole = true; poleArmed = false; }
            if (!k.Sweep) poleArmed = true;
            if (slideKey && !poleKeyWas && slow && screen == 0 && st.Speed < 4) pole = true;
            poleKeyWas = slideKey;
            if (slow && (k.Sweep || (slideKey && screen == 0 && st.Speed < 4))) slide = 0;

            // Flick jumps are touch only; the tuck they hold lasts until the landing.
            var jump = k.JumpPower > 0 && st.Grounded;
            if (jump) jumpTuck = true;
            if (!st.Grounded) wasAir = true;
            else if (wasAir) { wasAir = false; jumpTuck = false; }
            else if (jumpTuck && !jump && st.LandT > .3) jumpTuck = false;

            return new RideInput
            {
                Steer = steer, Slide = slide, Hike = hikeLatch, Tuck = (!hikeLatch && up) || jumpTuck, Crouch = k.Space,
                Flip = jumpTuck && Math.Abs(flip) < 1 ? 0 : flip, Pole = pole,
                Jump = jump, JumpPower = jump ? k.JumpPower : 0, JumpSide = jump && k.JumpSide != 0 ? SteerFor(k.JumpSide, orbitDeg) : 0,
            };
        }
    }
}
