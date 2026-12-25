using System;
using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ski.Game
{
    /// <summary>
    /// The touch screen, through the Input System, read into <see cref="ShellTouch"/> (view.js's canvas pointer
    /// handlers): a finger that comes down on the picture holds that side of the screen; fingers on the shell's buttons
    /// are left to the buttons. Compiled everywhere; it reads nothing where there is no touch screen.
    /// </summary>
    public sealed class TouchSkiInput : ISkiInput
    {
        ShellTouch touch;
        /// <summary>Made on first use: <see cref="SkiGame"/> builds its input in a field initializer, where iOS refuses
        /// Screen.dpi. The web's thresholds are CSS pixels; a phone's CSS pixel is about a 160-dpi pixel.</summary>
        public ShellTouch Touch => touch ??= MobileTier.Phone
            ? new ShellTouch(PixelScale()) { FlickPx = ShellTouch.PhoneFlickPx, FlickHold = ShellTouch.PhoneFlickHold, FlickBase = ShellTouch.PhoneFlickBase, LetGo = ShellTouch.PhoneLetGo, Sticks = true }
            : new ShellTouch(PixelScale());

        static double PixelScale()
        {
            var dpi = MobileTier.Phone ? MobileTier.Dpi : Screen.dpi; // a simulated phone: its density, not the desktop's
            return Math.Max(1, dpi > 0 ? dpi / 160.0 : 1);
        }
        /// <summary>Is this screen point (pixels, origin bottom left) over the shell's own controls?</summary>
        public Func<Vector2, bool> OverUi;
        readonly int[] tracked = new int[ShellTouch.Max];
        int trackedCount;
        /// <summary>Fingers that came down on the shell: its own until they lift, wherever they wander.</summary>
        readonly int[] shells = new int[16];
        int shellCount;

        public static bool Present => Touchscreen.current != null;

        uint polled = uint.MaxValue;

        void Poll()
        {
            // Once per Input System update (a frame in play; a scripted update in tests).
            if (polled == UnityEngine.InputSystem.LowLevel.InputState.updateCount) return;
            polled = UnityEngine.InputSystem.LowLevel.InputState.updateCount;
            var screen = Touchscreen.current;
            if (screen == null)
            {
                if (trackedCount > 0) { Touch.Clear(); trackedCount = 0; }
                shellCount = 0;
                return;
            }
            var now = Time.unscaledTimeAsDouble;
            // Fingers lifted since last frame.
            for (var k = trackedCount - 1; k >= 0; k--)
            {
                var still = false;
                var touches = screen.touches;
                for (var i = 0; i < touches.Count; i++)
                    if (touches[i].press.isPressed && touches[i].touchId.ReadValue() == tracked[k]) { still = true; break; }
                if (still) continue;
                Touch.End(tracked[k]);
                tracked[k] = tracked[--trackedCount];
            }
            for (var k = shellCount - 1; k >= 0; k--)
            {
                var still = false;
                var touches = screen.touches;
                for (var i = 0; i < touches.Count; i++)
                    if (touches[i].press.isPressed && touches[i].touchId.ReadValue() == shells[k]) { still = true; break; }
                if (!still) shells[k] = shells[--shellCount];
            }
            var all = screen.touches;
            for (var i = 0; i < all.Count; i++)
            {
                var t = all[i];
                if (!t.press.isPressed) continue;
                var id = t.touchId.ReadValue();
                var p = t.position.ReadValue();
                // Screen y is up; the web's is down.
                var y = Screen.height - p.y;
                var known = false;
                for (var k = 0; k < trackedCount; k++) if (tracked[k] == id) { known = true; break; }
                if (known) { Touch.Move(id, p.x, y, now); continue; }
                for (var k = 0; k < shellCount; k++) if (shells[k] == id) { known = true; break; }
                if (known) continue;
                if (OverUi != null && OverUi(p))
                {
                    if (shellCount < shells.Length) shells[shellCount++] = id;
                    continue;
                }
                if (trackedCount == tracked.Length) continue;
                tracked[trackedCount++] = id;
                Touch.Begin(id, p.x, y, Screen.width, now);
            }
        }

        public HeldKeys Held()
        {
            Poll();
            return Touch.Held(Time.unscaledTimeAsDouble);
        }

        public bool Pressed(SkiCommand command)
        {
            Poll();
            // A tap on the picture while down stands the skier up (view.js onpointerdown).
            return command == SkiCommand.StandUp && Touch.TakeTap();
        }
    }

    /// <summary>The keyboard and, where there is one, the touch screen: either can ski.</summary>
    public sealed class DeviceSkiInput : ISkiInput
    {
        public readonly KeyboardSkiInput Keyboard = new();
        public readonly TouchSkiInput Touch = new();

        public HeldKeys Held()
        {
            var k = Keyboard.Held();
            if (!TouchSkiInput.Present) return k;
            var t = Touch.Held();
            return new HeldKeys
            {
                Left = k.Left || t.Left, Right = k.Right || t.Right, Up = k.Up || t.Up, Down = k.Down || t.Down,
                Shift = k.Shift || t.Shift, Space = k.Space || t.Space,
                Slide = t.Slide, Hard = t.Hard, Stick = t.Stick, AirX = t.AirX, AirY = t.AirY, Flip = t.Flip, Sweep = t.Sweep, JumpPower = t.JumpPower, JumpSide = t.JumpSide,
            };
        }

        public bool Pressed(SkiCommand command)
        {
            var any = Keyboard.Pressed(command);
            // Asked even when the keyboard said yes, so it keeps no tap for a later frame.
            if (TouchSkiInput.Present && Touch.Pressed(command)) any = true;
            return any;
        }
    }
}
