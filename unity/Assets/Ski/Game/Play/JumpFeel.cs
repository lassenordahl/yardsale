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
    /// knocked back at the launch and stays down by the snow in the air (<see cref="ChaseCam"/>). What the hand feels is
    /// <see cref="RideTaps"/>'. Allocation-free.
    /// </summary>
    public sealed class JumpFeel
    {
        const double M = Units.Metre;
        int pops, landings;

        public void Frame(SkiSession session, ChaseCam chase)
        {
            var s = session.S;
            var riding = !session.WipedOut;
            var wp = session.ViewPosition();
            chase.Air = riding && !s.Grounded ? Math.Max(0, wp.Y - session.Ground.SurfaceY(wp.X, wp.Z) - SkiSession.BodyHeight * M) : 0;
            chase.Charge = riding ? s.Charge : 0;
            if (session.Pops != pops)
            {
                pops = session.Pops;
                chase.Kick(.04 + .08 * session.PopPower);
            }
            if (session.Landings != landings)
            {
                landings = session.Landings;
                if (!riding || session.LandImpact < 1) return;
                chase.Kick(-Math.Min(.1, .016 * session.LandImpact));
            }
        }
    }

    /// <summary>The phone's taps, as strong as the player likes them; nothing anywhere else.</summary>
    public static class Haptics
    {
        static float strength = -1;
        /// <summary>0 (off) to 1, kept with the settings.</summary>
        public static float Strength
        {
            get => strength < 0 ? strength = SkiPrefs.LoadHaptics() : strength;
            set { strength = value; SkiPrefs.SaveHaptics(value); }
        }

        public static void Give(Tap tap, double hard)
        {
            var by = (float)hard * Strength;
            if (by <= .01f) return;
#if UNITY_IOS && !UNITY_EDITOR
            _SkiHaptic((int)tap, by);
#endif
        }

        /// <summary>The ride's hum (<see cref="RideTaps.Hum"/>): how strong, and how fine its grain; 0 stops it.</summary>
        public static void Hum(double strength, double grain)
        {
#if UNITY_IOS && !UNITY_EDITOR
            _SkiHum((float)strength * Strength, (float)grain);
#endif
        }

        /// <summary>A button's click.</summary>
        public static void Click() => Give(Tap.Tick, 1);

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void _SkiHaptic(int kind, float strength);
        [DllImport("__Internal")] static extern void _SkiHum(float strength, float grain);
#endif
    }
}
