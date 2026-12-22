using Ski.Sim.Play;
using UnityEngine.InputSystem;

namespace Ski.Game
{
    /// <summary>The one-shot commands of view.js's key handler (and, beyond it, RaceRestart: back to the course's start).</summary>
    public enum SkiCommand { Restart, Beacon, ClearBeacon, Summit, Feel, Night, Ski1, Ski2, Ski3, StandUp, CameraPanel, RaceRestart }

    /// <summary>Input behind an adapter: the game asks for held keys and commands (keyboard, touch: DeviceSkiInput; scripted).</summary>
    public interface ISkiInput
    {
        HeldKeys Held();
        bool Pressed(SkiCommand command);
    }

    /// <summary>An input with a menu (the phone's): a view to drop at, a ski, and whether it is open (the game pauses).
    /// The keyboard's are the footer's chips and 1 2 3.</summary>
    public interface ISkiMenu
    {
        /// <summary>A view (index into the session's views) picked since last asked.</summary>
        bool TakeDrop(out int view);
        /// <summary>A ski (index into Skis.All) picked since last asked.</summary>
        bool TakeSki(out int ski);
        bool Open { get; }
    }

    /// <summary>The keyboard, through the Input System (view.js keydown / keyup).</summary>
    public sealed class KeyboardSkiInput : ISkiInput
    {
        public HeldKeys Held()
        {
            var k = Keyboard.current;
            if (k == null) return default;
            return new HeldKeys
            {
                Left = k.leftArrowKey.isPressed || k.aKey.isPressed,
                Right = k.rightArrowKey.isPressed || k.dKey.isPressed,
                Up = k.upArrowKey.isPressed || k.wKey.isPressed,
                Down = k.downArrowKey.isPressed || k.sKey.isPressed,
                Shift = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed,
                Space = k.spaceKey.isPressed,
            };
        }

        public bool Pressed(SkiCommand command)
        {
            var k = Keyboard.current;
            if (k == null) return false;
            var shift = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
            return command switch
            {
                SkiCommand.Restart => k.rKey.wasPressedThisFrame,
                SkiCommand.Beacon => k.bKey.wasPressedThisFrame && !shift,
                SkiCommand.ClearBeacon => k.bKey.wasPressedThisFrame && shift,
                SkiCommand.Summit => k.tKey.wasPressedThisFrame,
                SkiCommand.Feel => k.fKey.wasPressedThisFrame,
                SkiCommand.Night => k.nKey.wasPressedThisFrame,
                SkiCommand.Ski1 => k.digit1Key.wasPressedThisFrame,
                SkiCommand.Ski2 => k.digit2Key.wasPressedThisFrame,
                SkiCommand.Ski3 => k.digit3Key.wasPressedThisFrame,
                SkiCommand.StandUp => k.spaceKey.wasPressedThisFrame,
                SkiCommand.CameraPanel => k.cKey.wasPressedThisFrame,
                SkiCommand.RaceRestart => k.gKey.wasPressedThisFrame,
                _ => false,
            };
        }
    }

    /// <summary>A scripted hand on the keys, for captures and play tests: frame → keys.</summary>
    public sealed class ScriptedSkiInput : ISkiInput
    {
        public System.Func<int, HeldKeys> Script;
        public int Frame;
        public HeldKeys Held() => Script?.Invoke(Frame) ?? default;
        public bool Pressed(SkiCommand command) => false;
    }
}
