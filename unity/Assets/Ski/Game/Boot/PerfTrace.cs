using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Ski.Sim;
using Ski.Sim.Play;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace Ski.Game
{
    /// <summary>
    /// The perf trace (<c>tools/dev capture perf</c>): seed 178, the skier dropped at the summit and skied with linked
    /// turns for <see cref="Seconds"/> of real time, unpaced (no vsync), standing back up after any fall. Each frame's
    /// FrameTimingManager times (whole frame, main thread, GPU) go into percentiles in <c>trace.json</c> beside the
    /// shot, with the managed heap's growth (every thread: Mono in a release player counts no per-thread allocations,
    /// and the profiler's "GC Allocated In Frame" is development-only) and the collections it caused.
    /// With <c>-ski-perf-phases</c> the run is cut in four to find where garbage comes from: everything, then tile
    /// streaming paused, then the HUD too, then the game loop too; each phase's heap growth is logged.
    /// </summary>
    public static class PerfTrace
    {
        public const double Seconds = 30;

        public static IEnumerator Run(string output)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var game = SkiGame.Create(LaunchArgs.Float("-ski-seed", 178));
            var script = new ScriptedSkiInput();
            var turnAt = 0f;
            var left = true;
            script.Script = _ =>
            {
                if (Time.unscaledTime > turnAt) { turnAt = Time.unscaledTime + 1.5f; left = !left; }
                return left ? new HeldKeys { Left = true } : new HeldKeys { Right = true };
            };
            game.Input = script;
            var started = Time.realtimeSinceStartup;
            while (!game.Ready && Time.realtimeSinceStartup - started < 60) yield return null;
            // Let the first tiles in before timing anything.
            while (!game.Mountain.TilesReady && Time.realtimeSinceStartup - started < 60) yield return null;
            for (var i = 0; i < 30; i++) yield return null;

            var frame = new List<double>(8192);
            var main = new List<double>(8192);
            var gpu = new List<double>(8192);
            var garbage = new List<double>(8192);
            var timings = new FrameTiming[1];
            using var gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            var gcCount = GC.CollectionCount(0);
            var t0 = Time.realtimeSinceStartup;
            var downSince = -1f;
            long lastHeap = Profiler.GetMonoUsedSizeLong(), grown = 0;
            var phases = LaunchArgs.Has("-ski-perf-phases");
            var hudComponent = game.GetComponent<SkiHud>();
            var phaseGrowth = new long[4];
            var phaseFrames = new int[4];
            while (Time.realtimeSinceStartup - t0 < Seconds)
            {
                yield return null;
                var phase = phases ? (int)Math.Min(3, (Time.realtimeSinceStartup - t0) / (Seconds / 4)) : 0;
                if (phases)
                {
                    game.Mountain.Tiles.enabled = phase == 0;
                    game.Mountain.enabled = phase == 0;
                    hudComponent.enabled = phase < 2;
                    game.enabled = phase < 3;
                }
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) == 1)
                {
                    frame.Add(timings[0].cpuFrameTime);
                    main.Add(timings[0].cpuMainThreadFrameTime);
                    if (timings[0].gpuFrameTime > 0) gpu.Add(timings[0].gpuFrameTime);
                }
                else frame.Add(Time.unscaledDeltaTime * 1000);
                var heap = Profiler.GetMonoUsedSizeLong();
                var growth = Math.Max(0, heap - lastHeap);
                grown += growth;
                phaseGrowth[phase] += growth;
                phaseFrames[phase]++;
                garbage.Add(gcRecorder.Valid ? gcRecorder.LastValue : growth);
                lastHeap = heap;
                if (game.Session.WipedOut)
                {
                    if (downSince < 0) downSince = Time.realtimeSinceStartup;
                    else if (Time.realtimeSinceStartup - downSince > 1) { game.Session.StandUp(); downSince = -1; }
                }
                if (game.Session.Finished) game.Session.Summit();
            }
            for (var p = 0; p < 4; p++)
                Debug.Log($"[Ski] Perf phase {p}: {phaseGrowth[p] / 1024.0 / (Seconds / 4):0} KB/s, {phaseFrames[p]} frames, {phaseGrowth[p] / Math.Max(1.0, phaseFrames[p]):0} B/frame");
            var s = game.Session;
            var wp = s.WorldPosition();
            var trace = new Dictionary<string, object>
            {
                ["seconds"] = Seconds,
                ["frames"] = (double)frame.Count,
                ["screen"] = new List<object> { (double)Screen.width, (double)Screen.height },
                ["device"] = SystemInfo.deviceModel + " · " + SystemInfo.graphicsDeviceName,
                ["frameMs"] = Stats(frame),
                ["mainThreadMs"] = Stats(main),
                ["gpuMs"] = Stats(gpu),
                ["gcBytesPerFrame"] = Stats(garbage),
                ["gcSource"] = gcRecorder.Valid ? "profiler, main thread" : "heap growth, all threads",
                ["heapGrowthKBPerSecond"] = Math.Round(grown / 1024.0 / Seconds, 1),
                ["heapMB"] = Math.Round(Profiler.GetMonoUsedSizeLong() / 1048576.0, 1),
                ["gcCollections"] = (double)(GC.CollectionCount(0) - gcCount),
                ["tilesLive"] = (double)game.Mountain.Tiles.Live,
                ["distanceM"] = Math.Round(s.DistanceM),
                ["reachedRadius"] = Math.Round(JsMath.Hypot(wp.X, wp.Z), 2),
            };
            File.WriteAllText(Path.Combine(output, "trace.json"), Json.Write(trace) + "\n");
            Debug.Log($"[Ski] Perf trace: {frame.Count} frames, p50 {Percentile(frame, .5):0.00} ms, p99 {Percentile(frame, .99):0.00} ms, " +
                      $"GPU p50 {Percentile(gpu, .5):0.00} ms, heap growth {grown / 1024.0 / Seconds:0} KB/s, {GC.CollectionCount(0) - gcCount} collections.");
        }

        static Dictionary<string, object> Stats(List<double> v) => new()
        {
            ["p50"] = Math.Round(Percentile(v, .5), 3), ["p95"] = Math.Round(Percentile(v, .95), 3),
            ["p99"] = Math.Round(Percentile(v, .99), 3), ["max"] = Math.Round(Percentile(v, 1), 3),
            ["mean"] = v.Count == 0 ? 0 : Math.Round(Mean(v), 3),
        };

        static double Mean(List<double> v) { double s = 0; foreach (var x in v) s += x; return s / v.Count; }

        static double Percentile(List<double> v, double p)
        {
            if (v.Count == 0) return 0;
            var sorted = new List<double>(v);
            sorted.Sort();
            return sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(p * sorted.Count))];
        }
    }
}
