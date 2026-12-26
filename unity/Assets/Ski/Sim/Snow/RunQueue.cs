using System;
using System.Collections.Generic;
using System.IO;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// The skier's runs waiting to be sent, each a small file in a folder of its own, so that nothing is lost when there is
    /// no signal or the game is put away. Any thread.
    /// </summary>
    public sealed class RunQueue
    {
        /// <summary>The most that wait; past it the oldest go unsent.</summary>
        public const int Most = 200;
        /// <summary>The service refuses a line that leaps further than 400 m (a lift): it is sent as two.</summary>
        const double LeapM = 300;
        const int FewestKeys = 15;

        public struct Batch
        {
            public List<string> Files;
            public List<RunTrack> Runs;
        }

        readonly string folder;
        readonly int mountain;
        readonly object gate = new();
        readonly SortedSet<string> waiting = new(StringComparer.Ordinal);
        long next = 1;

        public int Count { get { lock (gate) return waiting.Count; } }

        public RunQueue(string folder, int mountain)
        {
            this.folder = folder; this.mountain = mountain;
            Directory.CreateDirectory(folder);
            foreach (var path in Directory.GetFiles(folder, "run-*.bin"))
            {
                var name = Path.GetFileName(path);
                if (!long.TryParse(name.Substring(4, name.Length - 8), out var n)) continue;
                waiting.Add(name);
                next = Math.Max(next, n + 1);
            }
        }

        public void Add(RunTrack run)
        {
            foreach (var part in Split(run))
                lock (gate)
                {
                    var name = $"run-{next++:D12}.bin";
                    var path = Path.Combine(folder, name);
                    File.WriteAllBytes(path + ".new", RunFile.Write(new[] { part }, mountain));
                    File.Move(path + ".new", path);
                    waiting.Add(name);
                    while (waiting.Count > Most) Remove(waiting.Min);
                }
        }

        static IEnumerable<RunTrack> Split(RunTrack run)
        {
            var from = 0;
            for (var k = 1; k <= run.Keys.Length; k++)
            {
                if (k < run.Keys.Length)
                {
                    if (!run.Keys[k].Start) continue;
                    double dx = run.Keys[k].X - run.Keys[k - 1].X, dz = run.Keys[k].Z - run.Keys[k - 1].Z;
                    if (Math.Sqrt(dx * dx + dz * dz) * RunTrack.TexelM < LeapM) continue;
                }
                if (k - from >= FewestKeys)
                {
                    var part = new RunTrack { Age = run.Age, Keys = new RunTrack.Key[k - from] };
                    Array.Copy(run.Keys, from, part.Keys, 0, k - from);
                    yield return part;
                }
                from = k;
            }
        }

        /// <summary>The oldest few, still in the queue until <see cref="Drop"/>. One that cannot be read is thrown away.</summary>
        public Batch Peek(int most, long mostBytes)
        {
            var batch = new Batch { Files = new List<string>(), Runs = new List<RunTrack>() };
            lock (gate)
            {
                foreach (var name in new List<string>(waiting))
                {
                    if (batch.Files.Count == most) break;
                    List<RunTrack> runs = null;
                    byte[] bytes = null;
                    try
                    {
                        bytes = File.ReadAllBytes(Path.Combine(folder, name));
                        runs = RunFile.Read(bytes, mountain);
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException) { }
                    if (runs == null || runs.Count == 0) { Remove(name); continue; }
                    if (batch.Files.Count > 0 && bytes.Length > mostBytes) break;
                    mostBytes -= bytes.Length;
                    batch.Files.Add(name);
                    batch.Runs.AddRange(runs);
                }
            }
            return batch;
        }

        public void Drop(IEnumerable<string> files) { lock (gate) foreach (var name in files) Remove(name); }

        public void Clear() { lock (gate) while (waiting.Count > 0) Remove(waiting.Min); }

        void Remove(string name)
        {
            waiting.Remove(name);
            File.Delete(Path.Combine(folder, name));
        }
    }
}
