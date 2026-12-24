using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ski.Sim.Mountain;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The tests' heavy terrain sampling, spread over the cores. A <see cref="Winter"/> memoizes what it samples and so
    /// belongs to one thread: every worker gets its own. The memo never changes an answer, so neither does the split.
    /// </summary>
    public static class Cores
    {
        /// <summary>Calls <paramref name="sample"/> for 0..count, each worker with its own samplers from <paramref name="make"/>.</summary>
        public static T[] Sample<S, T>(int count, Func<S> make, Func<S, int, T> sample, Action<S> done = null)
        {
            const int batch = 16;
            var results = new T[count];
            var next = 0;
            Task.WaitAll(Enumerable.Range(0, Math.Min(Environment.ProcessorCount, 1 + count / batch)).Select(_ => Task.Run(() =>
            {
                var mine = make();
                for (int from; (from = Interlocked.Add(ref next, batch) - batch) < count;)
                    for (var k = from; k < Math.Min(from + batch, count); k++) results[k] = sample(mine, k);
                done?.Invoke(mine);
            })).ToArray());
            return results;
        }

        /// <summary><see cref="Terrain.Regenerate"/> of the whole grid, its rows shared out.</summary>
        public static float[] Regenerate(float[] data, double seed)
        {
            Sample(CoreGrid.N, () => new Winter(seed), (H, j) => Terrain.Regenerate(data, seed, H, j, j + 1));
            return data;
        }
    }
}
