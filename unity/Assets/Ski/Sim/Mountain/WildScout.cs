using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// Looks ahead for the wild features around the skier, for the signposts, on a thread of its own. A strip of new cells came into
    /// reach every few seconds and was worked out inside one frame (0.18 s on a Mac), and all of them after a drop (1.5 s): playtest 15's
    /// "near the end, it frequently started lagging pretty bad". What it finds is given to the skier's own field too.
    /// </summary>
    public sealed class WildScout
    {
        /// <summary>How far past the reach it looks, so the list holds until the skier has crossed a cell.</summary>
        const double Spare = 1.5 * Wild.CELL;

        sealed class Look
        {
            public readonly List<Wild.Feature> Near = new();
            public readonly List<(int i, int j, Wild.Feature f)> New = new();
        }

        readonly Func<Winter> ground;
        readonly Wild skiers;
        // What has been handed over: the scout's own field also knows cells it only passed through (Lift asks for the neighbours).
        readonly HashSet<(int, int)> given = new();
        Winter winter;
        Wild own;
        readonly double reach;
        Task<Look> work;
        int atI = int.MinValue, atJ;

        /// <summary>What is near: up to a cell or so out of date, and further off than the reach at the edges.</summary>
        public List<Wild.Feature> Near { get; private set; } = new();
        public bool Busy => work != null;

        /// <param name="ground">Makes this scout its own Winter, on its own thread: a Winter keeps memos, so no two threads may share one.</param>
        public WildScout(Func<Winter> ground, Wild skiers, double reach)
        {
            this.ground = ground;
            this.skiers = skiers;
            this.reach = reach + Spare;
        }

        /// <summary>For tests: until the look under way is done. The next <see cref="Update"/> takes it in.</summary>
        public void Wait() => work?.Wait();

        /// <summary>From the game's thread: take in what has been found, and look again once the skier is in another cell.</summary>
        public void Update(double x, double z)
        {
            if (work != null)
            {
                if (!work.IsCompleted) return;
                var done = work;
                work = null;
                var look = done.GetAwaiter().GetResult(); // throws here what went wrong there
                Near = look.Near;
                foreach (var (i, j, f) in look.New) skiers.Adopt(i, j, f);
            }
            int ci = (int)Math.Floor(x / Wild.CELL), cj = (int)Math.Floor(z / Wild.CELL);
            if (ci == atI && cj == atJ) return;
            atI = ci; atJ = cj;
            work = Task.Run(() => Find(x, z));
        }

        Look Find(double x, double z)
        {
            winter ??= ground();
            own ??= new Wild(winter);
            var look = new Look();
            for (var i = (int)Math.Floor((x - reach) / Wild.CELL); i <= Math.Floor((x + reach) / Wild.CELL); i++)
                for (var j = (int)Math.Floor((z - reach) / Wild.CELL); j <= Math.Floor((z + reach) / Wild.CELL); j++)
                {
                    if (!given.Add((i, j))) continue;
                    var f = own.Cell(i, j);
                    if (f != null) f.Y = winter.Surface(f.X, f.Z) + own.Lift(f.X, f.Z);
                    look.New.Add((i, j, f));
                }
            own.Near(x, z, reach, look.Near);
            winter.TrimCaches();
            return look;
        }
    }
}
