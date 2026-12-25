using Ski.Sim;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>The mountain in the scene: the core and the streamed tiles, kept wanted around the main camera.</summary>
    public sealed class Mountain : MonoBehaviour
    {
        public CoreTerrain Core { get; private set; }
        public TileStreamer Tiles { get; private set; }
        /// <summary>Tile reach around the camera in mountain units (view.js: camera distance × aspect factor).</summary>
        public double Radius = 12;
        public bool TilesReady { get; private set; }
        /// <summary>Where tiles stream around (view.js: the camera's target, usually the skier). Null: the camera.</summary>
        public Vector3? Focus;

        public static Mountain Build(double seed)
        {
            var mountain = new GameObject("Mountain").AddComponent<Mountain>();
            mountain.Core = CoreTerrain.Create(seed);
            mountain.Core.transform.SetParent(mountain.transform, false);
            mountain.Tiles = TileStreamer.Create(mountain.Core);
            mountain.Tiles.Groves = mountain.Groves;
            mountain.Tiles.transform.SetParent(mountain.transform, false);
            GroundShading.Attach(mountain); // M8 ground: the ground shader's bakes and globals
            return mountain;
        }

        public Resort Resort { get; private set; }
        public Forest Forest { get; private set; }
        /// <summary>What stands in the places below the resort, near the focus.</summary>
        public Countryside Countryside { get; internal set; }
        /// <summary>The trees by group, for the forest and the skier both (the core's, then each tile's stands).</summary>
        public readonly Ski.Sim.World.Groves Groves = new();

        void LateUpdate()
        {
            if (Resort == null && Core.Ready && Core.Resort != null)
            {
                Resort = Resort.Create(transform, Core.Resort);
                if (!Groves.Map.ContainsKey("core")) Groves.Set("core", Core.World.Trees.ToArray());
                if (Core.Tips != null) Groves.Set("tips", Core.Tips);
                if (Core.Litter != null) DebrisField.Create(transform, Core.Litter);
                Forest = Forest.Create(transform, Groves);
                Countryside.Create(this);
                NightView.Create(transform, Core.World, Core.Resort.Lit); // M8-lights: the lamps at night
            }
            var camera = Stage.Camera;
            if (camera == null && Focus == null) return;
            var (x, _, z) = SceneUnits.ToSim(Focus ?? camera.transform.position);
            TilesReady = Tiles.Want(x, z, Radius);
        }

        /// <summary>The highest core vertex, in scene metres (summit marker for cameras and shots).</summary>
        public Vector3 Summit()
        {
            var grid = Core.Grid;
            int best = 0;
            const int n = Ski.Sim.Mountain.CoreGrid.N;
            for (var i = 1; i < n * n; i++)
                if (grid.Height(i) > grid.Height(best)) best = i;
            return SceneUnits.Point(grid.Axis(best % n), grid.Height(best), grid.Axis(best / n));
        }
    }
}
