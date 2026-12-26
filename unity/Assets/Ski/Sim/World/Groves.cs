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

        /// <summary>The kickers between the places, as the live tiles are drawn with them (playtest 15); a new list at each change, so it can be read while one is made.</summary>
        public List<RampSite> Kickers { get; private set; } = new();
        readonly Dictionary<string, List<RampSite>> kickers = new();
        public void SetKickers(string key, List<RampSite> sites)
        {
            if (sites == null || sites.Count == 0) { if (!kickers.Remove(key)) return; }
            else kickers[key] = sites;
            var all = new List<RampSite>();
            foreach (var list in kickers.Values) all.AddRange(list);
            Kickers = all;
        }
    }
}
