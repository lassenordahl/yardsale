using System;
using System.Collections.Generic;

namespace Ski.Sim
{
    /// <summary>Global fixed-step simulation clock supporting ordered subscribers, seeking, and fast-forward advance.</summary>
    public static class SimClock
    {
        public const float DefaultStep = 0.02f;

        public static double Now { get; private set; }
        public static long Steps { get; private set; }
        public static bool Advancing { get; private set; }

        static readonly List<(int order, Action<float> tick)> ticks = new();
        static Action<float>[] snapshot = Array.Empty<Action<float>>();

        public static void Subscribe(Action<float> tick, int order = 0)
        {
            if (tick == null) throw new ArgumentNullException(nameof(tick));
            Unsubscribe(tick);
            var at = ticks.Count;
            while (at > 0 && ticks[at - 1].order > order) at--;
            ticks.Insert(at, (order, tick));
            snapshot = ticks.ConvertAll(t => t.tick).ToArray();
        }

        public static void Unsubscribe(Action<float> tick)
        {
            if (ticks.RemoveAll(t => t.tick == tick) > 0) snapshot = ticks.ConvertAll(t => t.tick).ToArray();
        }

        public static void Step(float dt)
        {
            if (dt <= 0) return;
            foreach (var tick in snapshot) tick(dt);
            Now += dt;
            Steps++;
        }

        public static void Advance(double seconds, float step = DefaultStep) =>
            AdvanceUntil(() => false, seconds, step);

        public static bool AdvanceUntil(Func<bool> done, double maxSeconds, float step = DefaultStep)
        {
            if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));
            var until = Now + maxSeconds;
            var outer = Advancing;
            Advancing = true;
            try
            {
                while (!done())
                {
                    var left = until - Now;
                    if (left <= 1e-9) return false;
                    Step((float)Math.Min(step, left));
                }
                return true;
            }
            finally { Advancing = outer; }
        }

        public static void Seek(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            Now = seconds;
        }

        public static void Reset()
        {
            Now = 0;
            Steps = 0;
            Advancing = false;
            ticks.Clear();
            snapshot = Array.Empty<Action<float>>();
        }
    }
}
