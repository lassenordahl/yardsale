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
    /// A local test of everyone's tracks, with nothing sent anywhere: a file of runs or of the whole mountain (<c>-ski-tracks &lt;file&gt;</c>, or
    /// shared-tracks.bin in persistentDataPath) is drawn under the skier's own. While there is one, the skier's own runs
    /// are written down too (my-runs.bin beside it) and drawn from the next start on. With no file nothing here runs.
    /// </summary>
    public sealed class SharedTracksView : MonoBehaviour
    {
        public const string Flag = "-ski-tracks";
        const string Everyone = "shared-tracks.bin", Mine = "my-runs.bin";
        /// <summary>The most of the skier's own runs kept.</summary>
        const int MostMine = 100;

        public SharedTracks Tracks { get; private set; }
        SkiSession session;
        readonly List<RunTrack> mine = new();
        string minePath;
        int mountain;
        bool failed;
        Task writing = Task.CompletedTask;

        static string PathTo() => LaunchArgs.Value(Flag, Path.Combine(Application.persistentDataPath, Everyone));

        /// <summary>The tracks to draw, or null without a file of them.</summary>
        public static SharedTracksView Create(Transform parent, SkiSession session, double seed)
        {
            var path = PathTo();
            if (!File.Exists(path))
            {
                if (LaunchArgs.Has(Flag)) Debug.LogError($"[Ski] No file of runs at {path}.");
                return null;
            }
            var view = new GameObject("Shared tracks").AddComponent<SharedTracksView>();
            view.transform.SetParent(parent, false);
            view.session = session;
            view.mountain = (int)seed;
            view.minePath = Path.Combine(Application.persistentDataPath, Mine);
            view.Load(path, !LaunchArgs.Has(Flag));
            return view;
        }

        async void Load(string path, bool withMine)
        {
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var tracks = await Task.Run(() =>
                {
                    var bytes = File.ReadAllBytes(path);
                    // Either the service's mountain, or a plain file of runs (they are gzipped).
                    var plain = bytes.Length > 1 && bytes[0] == 0x1f && bytes[1] == 0x8b;
                    if (withMine && File.Exists(minePath)) mine.AddRange(RunFile.Read(File.ReadAllBytes(minePath), mountain));
                    if (!plain) return new SharedTracks(new MountainPainter(new MountainFile(bytes, mountain), mine.Count > 0 ? new TrackPainter(mine) : null), session.Snowfield.W);
                    var runs = RunFile.Read(bytes, mountain);
                    runs.AddRange(mine);
                    return new SharedTracks(new TrackPainter(runs), session.Snowfield.W);
                });
                if (this == null) return;
                Tracks = tracks;
                session.Snowfield.Attach(tracks);
                tracks.Run();
                if (withMine)
                {
                    session.Recorder = new RunRecorder();
                    session.Recorder.Done += Keep;
                }
                Debug.Log($"[Ski] Shared tracks: {tracks.Painter.Runs} runs, {tracks.Painter.LengthM / 1000:0} km drawn, {tracks.Painter.Bytes / 1e6:0.0} MB and {tracks.Bytes / 1e6:0} MB with the window, ready in {watch.ElapsedMilliseconds} ms.");
            }
            catch (Exception e) { Debug.LogError("[Ski] Shared tracks failed: " + e); }
        }

        void Keep(RunTrack run)
        {
            mine.Add(run);
            if (mine.Count > MostMine) mine.RemoveAt(0);
            var runs = mine.ToArray();
            writing = writing.ContinueWith(_ =>
            {
                File.WriteAllBytes(minePath + ".new", RunFile.Write(runs, mountain));
                if (File.Exists(minePath)) File.Delete(minePath);
                File.Move(minePath + ".new", minePath);
            });
        }

        void Update()
        {
            if (failed || Tracks?.Failure == null) return;
            failed = true;
            Debug.LogError("[Ski] Painting shared tracks failed: " + Tracks.Failure);
        }

        // On the phone a game put away may never come back: keep the run so far.
        void OnApplicationPause(bool paused) { if (paused) session?.Recorder?.End(); }

        void OnDestroy()
        {
            session?.Recorder?.End();
            writing.Wait(2000);
        }
    }
}
