using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// view.js groves: the trees on the mountain by group (the core, then each streamed tile's stands), shared by the
    /// forest that draws them and the skier who runs into them. <see cref="Version"/> moves whenever a group comes or goes.
    /// </summary>
    public sealed class Groves
    {
        public readonly Dictionary<string, Tree[]> Map = new();
        public int Version { get; private set; }

        public void Set(string key, Tree[] trees)
        {
            Map[key] = trees;
            Version++;
        }

        public void Remove(string key)
        {
            if (Map.Remove(key)) Version++;
        }
    }
}
