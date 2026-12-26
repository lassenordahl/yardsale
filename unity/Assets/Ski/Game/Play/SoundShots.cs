using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ski.Sim.Play;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The <c>sound</c> capture: skis for half a minute in real time (turns, a hockey stop, a charged jump, powder, by a lift, a
    /// yardsale) and writes what was heard to <c>sound.wav</c>, with each sound and loop in the log. The machine itself stays silent.
    /// </summary>
    public static class SoundShots
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register() => ShotCapture.Shots["sound"] = c => Run(c.Output);

        static IEnumerator Run(string output)
        {
            SkiGame game = null;
            yield return HudShots.Start(_ => default, g => game = g);
            if (game == null) yield break;
            SoundView.Volume = 1;
            var tape = Stage.Camera.gameObject.AddComponent<Tape>();
            var heard = new List<string>();
            var loudest = new double[SoundBank.Loops];
            var began = Time.realtimeSinceStartup;
            SoundView.Heard = (s, loud) => heard.Add($"{Time.realtimeSinceStartup - began:0.0} {s} {loud:0.00}");
            game.FixedDt = 0;
            var session = game.Session;
            HeldKeys Turns(float t) => (int)(t / 1.3f) % 2 == 0 ? new HeldKeys { Left = true } : new HeldKeys { Right = true };
            IEnumerator Ride(string start, float seconds, Func<float, HeldKeys> keys)
            {
                heard.Add($"{Time.realtimeSinceStartup - began:0.0} -- {start}");
                if (start != null) session.Drop(start);
                var from = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - from < seconds)
                {
                    var t = Time.realtimeSinceStartup - from;
                    game.Input = new ScriptedSkiInput { Script = _ => keys(t) };
                    for (var i = 0; i < loudest.Length; i++) loudest[i] = Math.Max(loudest[i], game.Sound.Ride.Level[i]);
                    yield return null;
                }
            }
            yield return Ride("Course", 8, t => t < 6.5f ? Turns(t) : new HeldKeys { Shift = true, Left = true });
            yield return Ride("Course", 7, t => new HeldKeys { Space = t > 1.5f && t < 2.4f });
            yield return Ride("Powder", 6, Turns);
            yield return Ride("Lifts", 5, _ => default);
            session.Wipeout("edge", true);
            var end = Time.realtimeSinceStartup + 3;
            while (Time.realtimeSinceStartup < end) yield return null;
            SoundView.Heard = null;
            tape.Write(Path.Combine(output, "sound.wav"), out var seconds, out var peak, out var rms);
            Debug.Log("[Ski] Sound shot: " + string.Join("; ", heard));
            Debug.Log("[Ski] Sound shot, loops at their loudest: " + string.Join(", ", loudest.Select((l, i) => $"{(SoundLoop)i} {l:0.00}")));
            Debug.Log($"[Ski] Sound shot: {seconds:0.0} s, peak {20 * Math.Log10(peak + 1e-9):0.0} dB, rms {20 * Math.Log10(rms + 1e-9):0.0} dB.");
            if (rms < 1e-4) Debug.LogError("[Ski] Sound shot: nothing was heard.");
        }

        /// <summary>Writes down what the listener hears, and keeps it off the speakers.</summary>
        sealed class Tape : MonoBehaviour
        {
            readonly List<float> kept = new(48000 * 2 * 60);
            int rate, wide = 2;

            void Awake() => rate = AudioSettings.outputSampleRate;

            void OnAudioFilterRead(float[] data, int channels)
            {
                lock (kept) { wide = channels; kept.AddRange(data); }
                Array.Clear(data, 0, data.Length);
            }

            public void Write(string path, out double seconds, out double peak, out double rms)
            {
                float[] all;
                lock (kept) all = kept.ToArray();
                double sum = 0;
                peak = 0;
                using var w = new BinaryWriter(File.Create(path));
                w.Write(0x46464952); w.Write(36 + all.Length * 2); w.Write(0x45564157); w.Write(0x20746d66); w.Write(16);
                w.Write((short)1); w.Write((short)wide); w.Write(rate); w.Write(rate * wide * 2); w.Write((short)(wide * 2)); w.Write((short)16);
                w.Write(0x61746164); w.Write(all.Length * 2);
                foreach (var v in all)
                {
                    peak = Math.Max(peak, Math.Abs(v));
                    sum += v * v;
                    w.Write((short)(Math.Max(-1, Math.Min(1, v)) * 32767));
                }
                seconds = all.Length / (double)(rate * wide);
                rms = Math.Sqrt(sum / Math.Max(1, all.Length));
            }
        }
    }
}
