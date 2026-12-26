using System;
using Ski.Sim.Play;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Plays what <see cref="RideSounds"/> says is heard: a fixed set of sources for the sounds that come and go, one for
    /// each loop. No garbage once built. A capture is silent, except <c>sound</c> (<see cref="SoundShots"/>) or with <c>-ski-sound</c>.
    /// </summary>
    public sealed class SoundView : MonoBehaviour
    {
        const int Voices = 16;
        static SoundView here;
        static float volume = -1;

        /// <summary>0 (off) to 1, kept with the settings.</summary>
        public static float Volume
        {
            get => volume < 0 ? volume = SkiPrefs.LoadSound() : volume;
            set { volume = value; SkiPrefs.SaveSound(value); }
        }

        /// <summary>Told of each sound as it is played, for the capture.</summary>
        public static Action<Sound, float> Heard;

        public RideSounds Ride { get; private set; }
        AudioClip[][] takes;
        int[] last;
        AudioSource[] voices, loops;
        int next;
        readonly System.Random dice = new(178);

        public static SoundView Create(Transform parent, SkiSession session)
        {
            if (ShotCapture.Requested && ShotCapture.ShotName != "sound" && !LaunchArgs.Has("-ski-sound")) return null;
            var view = new GameObject("Sound").AddComponent<SoundView>();
            view.transform.SetParent(parent, false);
            view.Build(session);
            return here = view;
        }

        static AudioClip Load(string name)
        {
            var clip = Resources.Load<AudioClip>("Sounds/" + name);
            if (clip == null) Debug.LogError($"[Ski] No sound {name}.");
            return clip;
        }

        AudioSource Source(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.loop = loop;
            return source;
        }

        void Build(SkiSession session)
        {
            Ride = new RideSounds(new SoundPlaces(session.Ground.World)) { Play = Play };
            takes = new AudioClip[SoundBank.Sounds][];
            last = new int[SoundBank.Sounds];
            for (var i = 0; i < takes.Length; i++) takes[i] = Array.ConvertAll(SoundBank.Takes((Sound)i), Load);
            voices = new AudioSource[Voices];
            for (var i = 0; i < Voices; i++) voices[i] = Source(false);
            loops = new AudioSource[SoundBank.Loops];
            for (var i = 0; i < loops.Length; i++)
            {
                loops[i] = Source(true);
                loops[i].clip = Load(SoundBank.Take((SoundLoop)i));
                loops[i].volume = 0;
            }
        }

        void OnDestroy() { if (here == this) here = null; }

        /// <summary>Each frame, after the ride's.</summary>
        public void Frame(double dt, SkiSession session, RaceClock race, bool paused)
        {
            if (paused) Ride.Pause(dt); else Ride.Step(dt, session, race);
            for (var i = 0; i < loops.Length; i++)
            {
                var source = loops[i];
                var loud = (float)Ride.Level[i] * Volume;
                // One that cannot be heard is stopped: it costs a decoder.
                if (loud < .004f) { if (source.isPlaying) source.Stop(); continue; }
                source.volume = loud;
                source.pitch = (float)Ride.Pitch[i];
                if (!source.isPlaying) source.Play();
            }
        }

        void Play(Sound sound, double loud, double pitch)
        {
            if (Volume <= 0) return;
            var from = takes[(int)sound];
            // Another take than the last one.
            var take = from.Length == 1 ? 0 : (last[(int)sound] + dice.Next(1, from.Length)) % from.Length;
            last[(int)sound] = take;
            // A quiet source, or the one that has gone on the longest.
            var at = next;
            for (var i = 0; i < Voices; i++)
                if (!voices[(next + i) % Voices].isPlaying) { at = (next + i) % Voices; break; }
            next = (at + 1) % Voices;
            var source = voices[at];
            source.Stop();
            source.clip = from[take];
            source.volume = (float)loud * Volume;
            source.pitch = (float)pitch;
            source.Play();
            Heard?.Invoke(sound, (float)loud);
        }

        /// <summary>A button's.</summary>
        public static void Tap(Sound sound = Sound.Click)
        {
            if (here != null) here.Play(sound, .7, 1);
        }
    }
}
