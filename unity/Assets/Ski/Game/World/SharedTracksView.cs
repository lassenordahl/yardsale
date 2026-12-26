using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Ski.Sim.Play;
using Ski.Sim.Snow;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Everyone's tracks, drawn under the skier's own. The mountain is shared-tracks.bin in persistentDataPath, fetched once a
    /// day; the skier's runs are written down (my-runs.bin beside it, drawn from the next start on) and queued to be sent.
    /// Without addresses (<see cref="TracksAddress"/>) nothing goes over the network, and without a file either nothing
    /// here runs. To try things: <c>-ski-tracks &lt;file&gt;</c> draws that file and does nothing else;
    /// <c>-ski-tracks-from</c> and <c>-ski-tracks-to &lt;address&gt;</c> with <c>-ski-tracks-dir &lt;folder&gt;</c> use another service.
    /// </summary>
    public sealed class SharedTracksView : MonoBehaviour
    {
        public const string Flag = "-ski-tracks";
        const string Everyone = "shared-tracks.bin", Mine = "my-runs.bin";
        /// <summary>The most of the skier's own runs kept.</summary>
        const int MostMine = 100;
        /// <summary>Seconds between looks at whether anything is due.</summary>
        const float LookEvery = 20;
        /// <summary>Painting the window anew has to look instant; two or three cores can be spared for it.</summary>
        static int Threads => Mathf.Clamp(SystemInfo.processorCount / 3, 1, 3);

        public SharedTracks Tracks { get; private set; }
        SkiSession session;
        TracksMail mail;
        readonly List<RunTrack> mine = new();
        string path, minePath;
        int mountain;
        bool failed, loading;
        float nextLook, put;
        /// <summary>A mountain that came while skiing: put down at the start of the next run.</summary>
        MountainPainter fresh;
        Task writing = Task.CompletedTask;

        /// <summary>Nothing more to wait for: a picture can be taken.</summary>
        public bool Settled => !loading && (Tracks == null || Tracks.Open == 0 && session.Snowfield.Shared == Tracks);
        /// <summary>Whether there is a service to share runs with, and so a choice to offer.</summary>
        public bool CanShare { get; private set; }

        /// <summary>Nothing is sent, or kept to be sent, before the skier has said yes (App Store guideline 5.1.1).</summary>
        public bool MustAsk { get; private set; }

        public bool Share
        {
            get => mail != null && mail.Share;
            set
            {
                if (mail == null) return;
                mail.Share = value;
                MustAsk = false;
                SkiPrefs.SaveShareTracks(value);
                // Off means now: what waits is not sent either.
                if (!value) Write(mail.Queue.Clear);
            }
        }

        /// <summary>The tracks to draw, or null when there are none and none will come.</summary>
        public static SharedTracksView Create(Transform parent, SkiSession session, double seed)
        {
            var folder = LaunchArgs.Value("-ski-tracks-dir", Application.persistentDataPath);
            var path = LaunchArgs.Value(Flag, Path.Combine(folder, Everyone));
            // Captures and play tests stay off the network unless told otherwise.
            var real = SkiPrefs.Keep && !ShotCapture.Requested && !Application.isEditor;
            string from = LaunchArgs.Value("-ski-tracks-from", real ? TracksAddress.Mountain : ""), to = LaunchArgs.Value("-ski-tracks-to", real ? TracksAddress.Service : "");
            var online = !LaunchArgs.Has(Flag) && (from != "" || to != "");
            if (!online && !File.Exists(path))
            {
                if (LaunchArgs.Has(Flag)) Debug.LogError($"[Ski] No file of runs at {path}.");
                return null;
            }
            var view = new GameObject("Shared tracks").AddComponent<SharedTracksView>();
            view.transform.SetParent(parent, false);
            view.session = session;
            view.mountain = (int)seed;
            view.path = path;
            view.minePath = Path.Combine(folder, Mine);
            if (online)
            {
                try
                {
                    var said = SkiPrefs.LoadShareTracks();
                    view.mail = new TracksMail(folder, view.mountain, to, from, new TracksLink(), () => DateTimeOffset.UtcNow.ToUnixTimeSeconds()) { Share = said == true };
                    view.CanShare = to != "";
                    view.MustAsk = view.CanShare && said == null;
                }
                // A full disk, say: ski on without.
                catch (Exception e) { Debug.LogWarning("[Ski] Shared tracks stay as they are: " + e.Message); }
            }
            session.OnDropped += view.PutDown;
            view.Load(!LaunchArgs.Has(Flag));
            return view;
        }

        async void Load(bool withMine)
        {
            loading = true;
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                if (withMine)
                {
                    await Task.Run(() =>
                    {
                        try { if (File.Exists(minePath)) mine.AddRange(RunFile.Read(File.ReadAllBytes(minePath), mountain)); }
                        catch (Exception e) when (e is IOException or InvalidDataException) { mine.Clear(); }
                    });
                    if (this == null) return;
                    session.Recorder = new RunRecorder();
                    session.Recorder.Done += Keep;
                }
                if (!File.Exists(path)) return;
                var own = mine.ToArray();
                var painter = await Task.Run(() => Painter(File.ReadAllBytes(path), own));
                if (this != null) Put(painter, watch.ElapsedMilliseconds);
            }
            catch (Exception e)
            {
                if (mail == null) Debug.LogError("[Ski] Shared tracks failed: " + e);
                else
                {
                    Debug.LogWarning("[Ski] The mountain on disk is no good, fetching it again: " + e.Message);
                    mail.Forget();
                }
            }
            finally { loading = false; }
        }

        ITrackPainter Painter(byte[] bytes, RunTrack[] own)
        {
            // Either the service's mountain, or a plain file of runs (they are gzipped).
            if (bytes.Length < 2 || bytes[0] != 0x1f || bytes[1] != 0x8b) return Painter(new MountainFile(bytes, mountain), own);
            var runs = RunFile.Read(bytes, mountain);
            runs.AddRange(own);
            return new TrackPainter(runs);
        }

        static MountainPainter Painter(MountainFile file, RunTrack[] own) => new(file, own.Length > 0 ? new TrackPainter(own) : null);

        void Put(ITrackPainter painter, long ms)
        {
            var old = Tracks;
            Tracks = new SharedTracks(painter, session.Snowfield.W, Threads);
            put = Time.realtimeSinceStartup;
            session.Snowfield.Attach(Tracks);
            Tracks.Run();
            // Its thread may be in the middle of a tile.
            if (old != null) Task.Run(old.Dispose);
            Debug.Log($"[Ski] Shared tracks: {painter.Runs} runs, {painter.LengthM / 1000:0} km drawn, {painter.Bytes / 1e6:0.0} MB and {Tracks.Bytes / 1e6:0} MB with the window, ready in {ms} ms.");
        }

        void PutDown()
        {
            if (fresh == null) return;
            var painter = fresh;
            fresh = null;
            Put(painter, 0);
        }

        /// <summary>Send and fetch what is due.</summary>
        async void Mail()
        {
            try
            {
                var (sent, watch) = (mail.Sent, System.Diagnostics.Stopwatch.StartNew());
                var file = await mail.Turn();
                if (this == null) return;
                if (mail.Trouble != null) Debug.Log($"[Ski] Tracks: {mail.Trouble}; later.");
                if (mail.Sent > sent) Debug.Log($"[Ski] Tracks: {mail.Sent - sent} runs sent, {mail.Queue.Count} waiting.");
                if (file == null) return;
#if UNITY_IOS && !UNITY_EDITOR
                // It can always be fetched again: no place in the phone's backup.
                UnityEngine.iOS.Device.SetNoBackupFlag(mail.MountainPath);
#endif
                var own = mine.ToArray();
                var painter = await Task.Run(() => Painter(file, own));
                if (this == null) return;
                Debug.Log($"[Ski] Tracks: a new mountain of {file.Runs} runs in {watch.ElapsedMilliseconds} ms.");
                // Untouched snow can be drawn on at once; tracks being skied on are not swapped under the skier.
                fresh = painter;
                if (Tracks == null) PutDown();
            }
            // Never worth stopping the game for.
            catch (Exception e) { Debug.LogWarning("[Ski] Tracks: " + e); }
        }

        void Keep(RunTrack run)
        {
            mine.Add(run);
            if (mine.Count > MostMine) mine.RemoveAt(0);
            var runs = mine.ToArray();
            var send = CanShare && mail.Share;
            Write(() =>
            {
                if (send) mail.Queue.Add(run);
                File.WriteAllBytes(minePath + ".new", RunFile.Write(runs, mountain));
                if (File.Exists(minePath)) File.Delete(minePath);
                File.Move(minePath + ".new", minePath);
            });
        }

        /// <summary>To disk, off the main thread, one after the other.</summary>
        void Write(Action act) => writing = writing.ContinueWith(_ =>
        {
            try { act(); }
            catch (Exception e) { Debug.LogWarning("[Ski] Could not keep a run: " + e.Message); }
        });

        void Update()
        {
            if (mail != null && !loading && Time.realtimeSinceStartup >= nextLook)
            {
                nextLook = Time.realtimeSinceStartup + LookEvery;
                if (mail.Due) Mail();
            }
            if (put > 0 && Settled && Tracks.Painted > 0)
            {
                Debug.Log($"[Ski] Shared tracks: the first {Tracks.Painted} tiles down in {(Time.realtimeSinceStartup - put) * 1000:0} ms, by {Threads} threads.");
                put = 0;
            }
            if (failed || Tracks?.Failure == null) return;
            failed = true;
            Debug.LogError("[Ski] Painting shared tracks failed: " + Tracks.Failure);
        }

        // On the phone a game put away may never come back: keep the run so far.
        void OnApplicationPause(bool paused) { if (paused) session?.Recorder?.End(); }

        void OnDestroy()
        {
            if (session != null) session.OnDropped -= PutDown;
            session?.Recorder?.End();
            writing.Wait(2000);
        }
    }
}
