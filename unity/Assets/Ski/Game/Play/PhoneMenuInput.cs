using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Ski.Game
{
    /// <summary>
    /// The phone's menu (<see cref="PhoneMenu"/>) read from the touch screen through the Input System: a finger that
    /// comes down on the icon, or anywhere while the menu is open, is the menu's until it lifts; the rest are left to
    /// the picture's gestures (<see cref="TouchSkiInput"/>). Laid out from the screen, its safe area and density each
    /// time they change (<see cref="MobileTier"/>), or from <see cref="Configure"/> in tests. Polled once per Input
    /// System update. No garbage once running.
    /// </summary>
    public sealed class PhoneMenuInput : ISkiInput, ISkiMenu
    {
        public readonly PhoneMenu Menu = new();

        readonly int[] tracked = new int[ShellTouch.Max];
        int trackedCount;
        uint polled = uint.MaxValue;
        bool configured;
        int laidWidth, laidHeight, laidViews = -1;
        float laidLeft, laidTop, laidRight, laidBottom, laidDpi;

        /// <summary>How many views the menu offers (the session's landmarks).</summary>
        public int Views;

        /// <summary>Lay the menu out for a given screen, instead of reading the real one (tests, captures).</summary>
        public void Configure(int width, int height, float left, float top, float right, float bottom, float dpi)
        {
            configured = true;
            (laidWidth, laidHeight, laidLeft, laidTop, laidRight, laidBottom, laidDpi) = (width, height, left, top, right, bottom, dpi);
            Menu.Layout(width, height, left, top, right, bottom, HudScale.PixelsPerMm(dpi), laidViews = Views, Skis.All.Length);
        }

        /// <summary>Lay out again if the screen, its safe area or the views changed.</summary>
        public void Fit()
        {
            if (configured)
            {
                if (laidViews != Views)
                    Menu.Layout(laidWidth, laidHeight, laidLeft, laidTop, laidRight, laidBottom, HudScale.PixelsPerMm(laidDpi), laidViews = Views, Skis.All.Length);
                return;
            }
            var (l, t, r, b) = MobileTier.Insets;
            if (Screen.width == laidWidth && Screen.height == laidHeight && laidViews == Views
                && l == laidLeft && t == laidTop && r == laidRight && b == laidBottom) return;
            (laidWidth, laidHeight, laidViews, laidLeft, laidTop, laidRight, laidBottom) = (Screen.width, Screen.height, Views, l, t, r, b);
            Menu.Layout(Screen.width, Screen.height, l, t, r, b, HudScale.PixelsPerMm(MobileTier.Dpi), Views, Skis.All.Length);
        }

        int ScreenHeight => configured ? (int)Menu.Height : Screen.height;

        /// <summary>Is this screen point (pixels, origin bottom left, as the Input System gives it) the menu's?</summary>
        public bool Captures(Vector2 p) => Menu.Captures(p.x, ScreenHeight - p.y);

        /// <summary>Is this finger the menu's?</summary>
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
            Menu.ForgetPicks();
            var screen = Touchscreen.current;
            if (screen == null)
            {
                trackedCount = 0;
                return;
            }
            var touches = screen.touches;
            for (var k = trackedCount - 1; k >= 0; k--)
            {
                var still = false;
                for (var i = 0; i < touches.Count; i++)
                    if (touches[i].press.isPressed && touches[i].touchId.ReadValue() == tracked[k]) { still = true; break; }
                if (!still) tracked[k] = tracked[--trackedCount];
            }
            var height = ScreenHeight;
            for (var i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (!t.press.isPressed) continue;
                var id = t.touchId.ReadValue();
                var known = false;
                for (var k = 0; k < trackedCount; k++) if (tracked[k] == id) { known = true; break; }
                if (known) continue;
                // Only a finger that has just come down can be the menu's; one already down on the picture stays there.
                if (trackedCount == tracked.Length || !t.press.wasPressedThisFrame && t.phase.ReadValue() != UnityEngine.InputSystem.TouchPhase.Began) continue;
                var p = t.position.ReadValue();
                if (Menu.Begin(p.x, height - p.y)) tracked[trackedCount++] = id;
            }
        }

        /// <summary>The menu holds no keys: skiing is the picture's gestures.</summary>
        public HeldKeys Held()
        {
            Poll();
            return default;
        }

        public bool Pressed(SkiCommand command)
        {
            Poll();
            return command switch
            {
                SkiCommand.RaceRestart => Menu.Take(MenuItem.Retry),
                SkiCommand.Summit => Menu.Take(MenuItem.Lift),
                SkiCommand.CameraPanel => Menu.Take(MenuItem.Settings),
                _ => false,
            };
        }

        public bool TakeDrop(out int view)
        {
            Poll();
            view = Menu.TakeView();
            return view >= 0;
        }

        public bool TakeSki(out int ski)
        {
            Poll();
            ski = Menu.TakeSki();
            return ski >= 0;
        }

        /// <summary>The menu is open (the game pauses).</summary>
        public bool Open => Menu.Open;
    }
}
