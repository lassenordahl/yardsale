using System;
using Ski.Sim;
using Ski.Sim.Play;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Ski.Game
{
    /// <summary>
    /// What the player is given of a jump (beyond the web game): the camera leans in while the crouch charges, is
    /// knocked back at the launch and stays down by the snow in the air (<see cref="ChaseCam"/>); a phone ticks as the
    /// charge fills, and thumps at the launch and the landing. Allocation-free.
    /// </summary>
    public sealed class JumpFeel
    {
        const double M = Units.Metre;
        const int Ticks = 4;
        int pops, landings, ticked;

        public void Frame(SkiSession session, ChaseCam chase)
        {
            var s = session.S;
            var riding = !session.WipedOut;
            var wp = session.ViewPosition();
            chase.Air = riding && !s.Grounded ? Math.Max(0, wp.Y - session.Ground.SurfaceY(wp.X, wp.Z) - SkiSession.BodyHeight * M) : 0;
            chase.Charge = riding ? s.Charge : 0;
            var tick = riding ? (int)(s.Charge * Ticks) : 0;
            if (s.Charge > 0 && ticked == 0 && tick == 0) Haptics.Ready();
            if (tick > ticked)
            {
                if (tick == Ticks) Haptics.Rigid(1);
                else Haptics.Tick();
            }
            ticked = tick;
            if (session.Pops != pops)
            {
                pops = session.Pops;
                chase.Kick(.04 + .08 * session.PopPower);
                Haptics.Heavy((float)Math.Min(1, .35 + .5 * session.PopPower));
            }
            if (session.Landings != landings)
            {
                landings = session.Landings;
                if (!riding || session.LandImpact < 1) return;
                chase.Kick(-Math.Min(.1, .016 * session.LandImpact));
                Haptics.Heavy((float)Math.Min(1, .2 + session.LandImpact / 8));
            }
        }
    }

    /// <summary>The phone's taps; nothing anywhere else.</summary>
    public static class Haptics
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void _SkiHapticsReady();
        [DllImport("__Internal")] static extern void _SkiHapticTick();
        [DllImport("__Internal")] static extern void _SkiHapticRigid(float strength);
        [DllImport("__Internal")] static extern void _SkiHapticHeavy(float strength);
        static bool ready;
        public static void Ready() { ready = true; _SkiHapticsReady(); }
        public static void Tick() { if (!ready) Ready(); _SkiHapticTick(); }
        public static void Rigid(float strength) { if (!ready) Ready(); _SkiHapticRigid(strength); }
        public static void Heavy(float strength) { if (!ready) Ready(); _SkiHapticHeavy(strength); }
#else
        public static void Ready() { }
        public static void Tick() { }
        public static void Rigid(float strength) { }
        public static void Heavy(float strength) { }
#endif
    }
}
