using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Ski.Game
{
    /// <summary>
    /// The phone's on-screen controls (<see cref="TouchPad"/>) read from the touch screen through the Input System:
    /// every finger that comes down on a control is the pad's; the rest are left to the picture's own gestures
    /// (<see cref="TouchSkiInput"/>). Laid out from the screen, its safe area and density each time they change
    /// (<see cref="MobileTier"/>), or from <see cref="Configure"/> in tests. Polled once per Input System update, so
    /// asking for several commands in a frame reads the fingers once. No garbage once running.
    /// </summary>
    public sealed class TouchPadInput : ISkiInput, ISkiDrops
    {
        public readonly TouchPad Pad = new();

        readonly int[] tracked = new int[TouchPad.Max];
        int trackedCount;
        uint polled = uint.MaxValue;
        bool configured;
        int laidWidth, laidHeight, laidViews = -1;
        float laidLeft, laidTop, laidRight, laidBottom;

        /// <summary>How many views the menu offers (the session's landmarks).</summary>
        public int Views;

        /// <summary>Lay the pad out for a given screen, instead of reading the real one (tests, captures).</summary>
        public void Configure(int width, int height, float left, float top, float right, float bottom, float dpi)
        {
            configured = true;
            (laidWidth, laidHeight, laidLeft, laidTop, laidRight, laidBottom, laidDpi) = (width, height, left, top, right, bottom, dpi);
            Pad.Layout(width, height, left, top, right, bottom, HudScale.PixelsPerMm(dpi), laidViews = Views);
        }

        float laidDpi;

        /// <summary>Lay out again if the screen, its safe area or the views changed.</summary>
        public void Fit()
        {
            if (configured)
            {
                if (laidViews != Views)
                    Pad.Layout(laidWidth, laidHeight, laidLeft, laidTop, laidRight, laidBottom, HudScale.PixelsPerMm(laidDpi), laidViews = Views);
                return;
            }
            var (l, t, r, b) = MobileTier.Insets;
            if (Screen.width == laidWidth && Screen.height == laidHeight && laidViews == Views
                && l == laidLeft && t == laidTop && r == laidRight && b == laidBottom) return;
            (laidWidth, laidHeight, laidViews, laidLeft, laidTop, laidRight, laidBottom) = (Screen.width, Screen.height, Views, l, t, r, b);
            Pad.Layout(Screen.width, Screen.height, l, t, r, b, HudScale.PixelsPerMm(MobileTier.Dpi), Views);
        }

        int ScreenHeight => configured ? (int)Pad.Height : Screen.height;

        /// <summary>Is this screen point (pixels, origin bottom left, as the Input System gives it) on a control?</summary>
        public bool Captures(Vector2 p) => Pad.Captures(p.x, ScreenHeight - p.y);

        /// <summary>Is this finger on one of the controls?</summary>
        public bool Claims(int id)
        {
            Poll();
            for (var k = 0; k < trackedCount; k++) if (tracked[k] == id) return true;
            return false;
        }

        void Poll()
        {
            if (polled == InputState.updateCount) return;
            polled = InputState.updateCount;
            Fit();
            Pad.ForgetTaps();
            var screen = Touchscreen.current;
            if (screen == null)
            {
                if (trackedCount > 0) { Pad.Clear(); trackedCount = 0; }
                return;
            }
            var touches = screen.touches;
            for (var k = trackedCount - 1; k >= 0; k--)
            {
                var still = false;
                for (var i = 0; i < touches.Count; i++)
                    if (touches[i].press.isPressed && touches[i].touchId.ReadValue() == tracked[k]) { still = true; break; }
                if (still) continue;
                Pad.End(tracked[k]);
                tracked[k] = tracked[--trackedCount];
            }
            var height = ScreenHeight;
            for (var i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (!t.press.isPressed) continue;
                var id = t.touchId.ReadValue();
                var p = t.position.ReadValue();
                var y = height - p.y;
                var known = false;
                for (var k = 0; k < trackedCount; k++) if (tracked[k] == id) { known = true; break; }
                if (known) { Pad.Move(id, p.x, y); continue; }
                // Only a finger that has just come down can start on a control; one already down on the picture stays there.
                if (trackedCount == tracked.Length || !t.press.wasPressedThisFrame && t.phase.ReadValue() != UnityEngine.InputSystem.TouchPhase.Began) continue;
                if (Pad.Begin(id, p.x, y)) tracked[trackedCount++] = id;
            }
        }

        public HeldKeys Held()
        {
            Poll();
            return Pad.Held();
        }

        public bool Pressed(SkiCommand command)
        {
            Poll();
            return command switch
            {
                SkiCommand.RaceRestart => Pad.Take(PadKey.Race),
                SkiCommand.Summit => Pad.Take(PadKey.Summit),
                SkiCommand.NextSki => Pad.Take(PadKey.Ski),
                SkiCommand.CameraPanel => Pad.Take(PadKey.Menu),
                // JUMP down after a wipeout stands the skier up, as Space does.
                SkiCommand.StandUp => Pad.Take(PadKey.Jump),
                _ => false,
            };
        }

        public bool TakeDrop(out int view)
        {
            Poll();
            view = Pad.TakeView();
            return view >= 0;
        }
    }
}
