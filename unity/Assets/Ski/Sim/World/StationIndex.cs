using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Ski.Sim.World
{
    /// <summary>
    /// groom.mjs onRun, sped up without changing its answer: the stations of a list of runs (and catwalks) bucketed
    /// on a grid, so a query looks only at the stations near enough to count. A station counts when
    /// (x - p.x)² + (z - p.z)² &lt; (p.halfWidth + pad)², exactly the JS test; the grid only skips stations that could
    /// not pass it. Indexes are kept per list and rebuilt when the list's runs change (lists grow during planning).
    /// </summary>
    public sealed class StationIndex
    {
        const double Cell = .5;
        readonly Dictionary<long, List<RunAt>> cells = new();
        double minHalf = double.PositiveInfinity, maxHalf = double.NegativeInfinity;
        readonly object[] members;

        StationIndex(object[] members, IEnumerable<RunAt[]> stations)
        {
            this.members = members;
            foreach (var line in stations)
                foreach (var p in line)
                {
                    if (!(p.Weight > 0)) continue;
                    minHalf = Math.Min(minHalf, p.HalfWidth);
                    maxHalf = Math.Max(maxHalf, p.HalfWidth);
                    var key = Key((long)Math.Floor(p.X / Cell), (long)Math.Floor(p.Z / Cell));
                    if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<RunAt>();
                    list.Add(p);
                }
        }

        static long Key(long i, long j) => (i << 32) ^ (j & 0xffffffffL);

        public bool Near(double x, double z, double pad)
        {
            if (cells.Count == 0) return false;
            var reach = Math.Max(Math.Abs(maxHalf + pad), Math.Abs(minHalf + pad));
            if (minHalf + pad < 0 && maxHalf + pad > 0) reach = Math.Max(reach, 0);
            long i0 = (long)Math.Floor((x - reach) / Cell), i1 = (long)Math.Floor((x + reach) / Cell);
            long j0 = (long)Math.Floor((z - reach) / Cell), j1 = (long)Math.Floor((z + reach) / Cell);
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    if (!cells.TryGetValue(Key(i, j), out var list)) continue;
                    foreach (var p in list)
                        if (JsMath.Pow(x - p.X, 2) + JsMath.Pow(z - p.Z, 2) < JsMath.Pow(p.HalfWidth + pad, 2)) return true;
                }
            return false;
        }

        static readonly ConditionalWeakTable<object, StationIndex> cache = new();

        bool Same(object[] now)
        {
            if (now.Length != members.Length) return false;
            for (var i = 0; i < now.Length; i++) if (!ReferenceEquals(now[i], members[i])) return false;
            return true;
        }

        /// <summary>The index for runs and (optionally) catwalks, kept against the runs list.</summary>
        public static StationIndex For(IReadOnlyList<Run> runs, IReadOnlyList<Catwalk> links = null)
        {
            var count = runs.Count + (links?.Count ?? 0);
            var now = new object[count];
            for (var i = 0; i < runs.Count; i++) now[i] = runs[i];
            for (var i = 0; i < (links?.Count ?? 0); i++) now[runs.Count + i] = links[i];
            lock (cache)
            {
                if (cache.TryGetValue(runs, out var index) && index.Same(now)) return index;
                var lines = new List<RunAt[]>();
                foreach (var run in runs) lines.Add(Groom.Stations(run));
                if (links != null) foreach (var link in links) lines.Add(link.Stations());
                index = new StationIndex(now, lines);
                cache.AddOrUpdate(runs, index);
                return index;
            }
        }
    }
}
