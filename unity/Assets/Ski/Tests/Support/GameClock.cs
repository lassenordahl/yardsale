using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;

namespace Ski.Tests
{
    /// <summary>
    /// The one clock every Play Mode test runs on (<see cref="TestClockHook"/> sets it for each test). Game time steps a
    /// fixed <see cref="Step"/> per frame however long the frame takes, so a test waits as long as its game needs, not the
    /// wall. The rider steps at 1/120 s inside each frame, so a frame here is a whole number of rider steps.
    /// </summary>
    public static class GameClock
    {
        /// <summary>Game seconds per test frame: four rider steps.</summary>
        public const float Step = 1 / 30f;

        /// <summary>Game seconds per frame for a test of frame-to-frame drawing: one 120 Hz rider step.</summary>
        public const float FineStep = 1 / 120f;

        public static IEnumerator Start(float step = Step)
        {
            var gap = Time.fixedTimeAsDouble + Time.fixedDeltaTime - Time.timeAsDouble;
            Time.captureDeltaTime = (float)Math.Max(gap, 0) + 1e-5f;
            yield return null;
            Time.captureDeltaTime = step;
        }

        public static void Resume(float step = Step) => Time.captureDeltaTime = step;

        public static void Fine() => Resume(FineStep);

        public static void Stop() => Time.captureDeltaTime = 0;

        public static bool Running => Time.captureDeltaTime > 0;

        public static float Now => Running ? Time.time : Time.realtimeSinceStartup;

        public static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        public static IEnumerator Seconds(float seconds)
        {
            var at = Now + seconds;
            while (Now < at) yield return null;
        }

        /// <summary>Exactly <paramref name="seconds"/> of game time, calling <paramref name="tick"/> every frame.</summary>
        public static IEnumerator For(float seconds, Action tick)
        {
            var at = Now + seconds;
            while (Now < at)
            {
                tick();
                yield return null;
            }
            tick();
        }

        /// <summary>Wait until <paramref name="done"/> or <paramref name="seconds"/> of game time.</summary>
        public static IEnumerator Until(Func<bool> done, float seconds)
        {
            var at = Now + seconds;
            while (!done() && Now <= at)
                yield return null;
        }

        public static IEnumerator Until(Func<bool> done, string what, float seconds, Func<string> state = null)
        {
            var at = Now + seconds;
            while (!done())
            {
                if (Now > at)
                    Assert.Fail($"Timed out waiting for {what}.{(state != null ? " " + state() : "")}");
                yield return null;
            }
        }
    }
}
