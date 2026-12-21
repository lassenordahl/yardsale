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
        public readonly ShellTouch Touch;
        /// <summary>Is this screen point (pixels, origin bottom left) over the shell's own controls?</summary>
        public Func<Vector2, bool> OverUi;

        readonly int[] tracked = new int[ShellTouch.Max];
        int trackedCount;

        public TouchSkiInput()
        {
            // The web's thresholds are CSS pixels; a phone's CSS pixel is about a 160-dpi pixel.
            Touch = new ShellTouch(Math.Max(1, Screen.dpi > 0 ? Screen.dpi / 160.0 : 1));
        }

        public static bool Present => Touchscreen.current != null;

        int polledFrame = -1;

        void Poll()
        {
            if (polledFrame == Time.frameCount) return;
            polledFrame = Time.frameCount;
            var screen = Touchscreen.current;
            if (screen == null)
            {
                if (trackedCount > 0) { Touch.Clear(); trackedCount = 0; }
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
                if (known) { Touch.Move(id, y, now); continue; }
                if (trackedCount == tracked.Length || (OverUi != null && OverUi(p))) continue;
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
            };
        }

        public bool Pressed(SkiCommand command) =>
            Keyboard.Pressed(command) || (TouchSkiInput.Present && Touch.Pressed(command));
    }
}
