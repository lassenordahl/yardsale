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
        public ShellTouch Touch => touch ??= new ShellTouch(Math.Max(1, Screen.dpi > 0 ? Screen.dpi / 160.0 : 1));
        /// <summary>Is this screen point (pixels, origin bottom left) over the shell's own controls?</summary>
        public Func<Vector2, bool> OverUi;
        /// <summary>Has another reader (the phone's on-screen controls) taken this finger?</summary>
        public Func<int, bool> Claimed;

        readonly int[] tracked = new int[ShellTouch.Max];
        int trackedCount;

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
                if (trackedCount == tracked.Length || (OverUi != null && OverUi(p)) || (Claimed != null && Claimed(id))) continue;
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

    /// <summary>The keyboard and, where there is one, the touch screen (the picture's gestures, and on the phone layout
    /// the on-screen controls): any of them can ski.</summary>
    public sealed class DeviceSkiInput : ISkiInput, ISkiDrops
    {
        public readonly KeyboardSkiInput Keyboard = new();
        public readonly TouchSkiInput Touch = new();
        /// <summary>The on-screen controls, on the phone layout only (<see cref="MobileTier.Phone"/>); else null.</summary>
        public readonly TouchPadInput Pad;

        public DeviceSkiInput() : this(MobileTier.Phone ? new TouchPadInput() : null) { }

        /// <param name="pad">The on-screen controls, or null for none.</param>
        public DeviceSkiInput(TouchPadInput pad)
        {
            Pad = pad;
            if (Pad != null) Touch.Claimed = Pad.Claims;
        }

        public HeldKeys Held()
        {
            var k = Keyboard.Held();
            if (!TouchSkiInput.Present) return k;
            var p = Pad?.Held() ?? default; // the controls first: the picture leaves their fingers alone
            var t = Touch.Held();
            return new HeldKeys
            {
                Left = k.Left || t.Left || p.Left, Right = k.Right || t.Right || p.Right, Up = k.Up || t.Up || p.Up,
                Down = k.Down || t.Down || p.Down, Shift = k.Shift || t.Shift || p.Shift, Space = k.Space || t.Space || p.Space,
            };
        }

        public bool Pressed(SkiCommand command)
        {
            var any = Keyboard.Pressed(command);
            if (!TouchSkiInput.Present) return any;
            // Every reader is asked (the controls first), so none keeps a tap for a later frame.
            if (Pad != null && Pad.Pressed(command)) any = true;
            if (Touch.Pressed(command)) any = true;
            return any;
        }

        public bool TakeDrop(out int view)
        {
            view = -1;
            return Pad != null && TouchSkiInput.Present && Pad.TakeDrop(out view);
        }
    }
}
