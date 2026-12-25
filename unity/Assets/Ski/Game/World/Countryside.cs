using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.World;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>What stands in one of the country's places, made ready on a worker: huts, masts, ropes, rocks, a lake, kickers.</summary>
    sealed class PlaceBuild
    {
        public Place Place;
        public readonly PaintedMeshes.Batch Painted = new();
        public readonly Crags.Mesh Crags = new();
        public SponsorPaint Sponsor;
        public List<Tarns.Sheet> Lake;
        public readonly List<float> RampPos = new(), RampUv = new(), RampWeight = new();
        public readonly List<int> RampIdx = new();
        public readonly List<Lamp> Lamps = new();
        public List<(double x, double y, double z)> Windows;
        public List<NightLights.Lit> Lit;
        public SolidGrid Grid;

        public static PlaceBuild Build(Place p, SkierGround ground)
        {
            const double M = Units.Metre;
            var b = new PlaceBuild { Place = p };
            b.Painted.Name = $"{p.Name} {p.Index}";
            var solids = new List<(Painted, bool)>();
            void Add(Painted mesh, bool solid) { if (mesh == null || mesh.Empty) return; b.Painted.Add(mesh); if (solid) solids.Add((mesh, false)); }
            foreach (var hut in p.Huts)
                foreach (var layer in Cabin.Build(ground.Bare, hut[0], hut[1], hut[2], hut[3])) Add(layer, true);
            var posts = new Painter(500 + p.Index);
            foreach (var (x, z, tx, tz) in p.Masts) b.Lamps.Add(Lights.Mast(posts, ground.Bare, x, z, tx, tz));
            Add(posts.Named("Masts"), true);
            if (p.Lake != null)
            {
                b.Lake = Tarns.Sheets(new List<PondSite> { p.Lake }, ground.Bare);
                Add(Tarns.Boulders(new List<PondSite> { p.Lake }, ground.Bare), false);
                if (p.Lake.Kind != "frozen")
                {
                    var ropes = new Painter(900 + p.Index);
                    var (line, _) = Fences.OpenRing(Ponds.ShoreRing(p.Lake, 1.24), ground.Bare);
                    Fences.RopeLine(ropes, ground.Bare, line);
                    Add(ropes.Named("Rope line"), false);
                }
            }
            b.Windows = NightLights.Windows(p.Huts, ground.Bare);
            b.Lit = b.Lamps.Count > 0 ? NightLights.Drape(b.Lamps, ground.Patch(p.X, p.Z, .8 * p.Reach)) : new List<NightLights.Lit>();
            var columns = new List<Crags.Column>();
            if (p.Crags.Count > 0) Ski.Sim.World.Crags.Build(p.Crags, ground.Bare, b.Crags, columns);
            if (p.Ramps.Count > 0)
            {
                Ramps.Geometry(p.Ramps, ground.Bare, ground.GroomWeightAt, b.RampPos, b.RampUv, b.RampWeight, b.RampIdx);
                var (cx, cz) = p.At(-37, -16.5);
                b.Sponsor = SponsorPaint.Paint(p.Ramps, (cx, cz, p.Dx, p.Dz), ground.Bare);
                Add(b.Sponsor.Poles.Named("Sponsor flag poles"), false);
                Add(b.Sponsor.Solid.Named("Sponsor cans"), true);
            }
            b.Grid = SolidGrid.Build(solids, ground.Bare, .4 * M, 1.7 * M, columns);
            return b;
        }
    }

    /// <summary>One of the lifts between the places.</summary>
    sealed class LiftBuild
    {
        LiftLine line;
        readonly PaintedMeshes.Batch towers = new() { Name = "Country lift" }, chair = new() { Name = "Country chair" };
        SolidGrid grid;
        double x, z, reach;

        public static LiftBuild Build(List<LiftPoint> route, int n, SkierGround ground)
        {
            Country.Settle(route, ground.Bare);
            var b = new LiftBuild { line = LiftLine.Build(route, ground.Bare, new[] { 0x1f7f92u, 0xc6442cu, 0xd4792du }[n % 3]) };
            b.towers.Add(b.line.Mesh);
            b.chair.Add(b.line.Chair, local: true);
            b.grid = SolidGrid.Build(new List<(Painted, bool)> { (b.line.Mesh, false) }, ground.Bare, .4 * Units.Metre, 1.7 * Units.Metre);
            LiftPoint a = route[0], c = route[route.Count - 1];
            (b.x, b.z, b.reach) = ((a.X + c.X) / 2, (a.Z + c.Z) / 2, JsMath.Hypot(a.X - c.X, a.Z - c.Z) / 2 + 1);
            return b;
        }

        public void PutUp(Transform parent, SolidGrid solids, Resort resort)
        {
            PaintedMeshes.Spawn(parent, PaintedMeshes.Upload(towers));
            resort.AddLift(line, chair);
            solids.Attach(grid, x, z, reach);
        }
    }

    /// <summary>
    /// The places of the lower mountain (<see cref="Country"/>) in the scene. Their ground and trees come with the tiles;
    /// what stands on it is built here one place at a time as the skier comes within sight of it, and let go behind them.
    /// </summary>
    public sealed class Countryside : MonoBehaviour
    {
        /// <summary>How much further than the tiles a place is put up, and how much further still it is kept (units).</summary>
        const double Ahead = 5, Keep = 5;

        sealed class Standing
        {
            public GameObject Go;
            public SolidGrid Grid;
            public Material Water;
        }

        Mountain mountain;
        Country country;
        Task<PlaceBuild> work;
        // The lifts between the places: all of them, one after another once what is near is up (they are seen from far off).
        Task<LiftBuild> lift;
        int lifts;
        readonly Dictionary<Place, Standing> standing = new();
        readonly List<Place> gone = new();
        static readonly int TimeId = Shader.PropertyToID("_Time2");

        public int Count => standing.Count;
        /// <summary>Everything within reach of the focus is up.</summary>
        public bool Ready { get; private set; }

        public static Countryside Create(Mountain mountain)
        {
            if (mountain.Core.World.Country == null || LaunchArgs.Has("-ski-bare-country")) return null; // the flag is for timing what stands there
            var c = new GameObject("Countryside").AddComponent<Countryside>();
            c.transform.SetParent(mountain.transform, false);
            c.mountain = mountain;
            c.country = mountain.Core.World.Country;
            mountain.Countryside = c;
            return c;
        }

        void Update()
        {
            if (work != null && work.IsCompleted)
            {
                if (work.IsFaulted) Debug.LogError("[Ski] A place failed: " + work.Exception?.GetBaseException());
                else if (!standing.ContainsKey(work.Result.Place)) PutUp(work.Result);
                work = null;
            }
            var camera = Stage.Camera;
            if (mountain.Focus == null && camera == null) return;
            var (x, _, z) = SceneUnits.ToSim(mountain.Focus ?? camera.transform.position);
            var reach = mountain.Radius + Ahead;
            Place next = null;
            var near = double.PositiveInfinity;
            gone.Clear();
            for (var i = 0; i < country.Places.Count; i++)
            {
                var p = country.Places[i];
                double dx = p.X - x, dz = p.Z - z, d = Math.Sqrt(dx * dx + dz * dz) - p.Reach;
                var up = standing.ContainsKey(p);
                if (up && d > reach + Keep) gone.Add(p);
                if (!up && d < reach && d < near) { near = d; next = p; }
            }
            foreach (var p in gone) TakeDown(p);
            if (lift != null && lift.IsCompleted)
            {
                if (lift.IsFaulted) Debug.LogError("[Ski] A lift failed: " + lift.Exception?.GetBaseException());
                else lift.Result.PutUp(transform, mountain.Core.Resort.Grid, mountain.Resort);
                lift = null;
            }
            Ready = next == null && work == null && lift == null && lifts == country.Lifts.Count;
            // One worker at a time: the survey keeps memos.
            if (next == null && work == null && lift == null && lifts < country.Lifts.Count)
            {
                var (n, ground) = (lifts++, mountain.Core.Survey);
                lift = Task.Run(() => LiftBuild.Build(country.Lifts[n], n, ground));
            }
            if (next != null && work == null && lift == null)
            {
                var ground = mountain.Core.Survey;
                work = Task.Run(() => PlaceBuild.Build(next, ground));
            }
            foreach (var s in standing.Values) if (s.Water != null) s.Water.SetFloat(TimeId, (float)Time.timeAsDouble % 3600);
        }

        void PutUp(PlaceBuild b)
        {
            var go = new GameObject(b.Painted.Name);
            go.transform.SetParent(transform, false);
            var s = new Standing { Go = go, Grid = b.Grid };
            if (!b.Painted.Empty) PaintedMeshes.Spawn(go.transform, PaintedMeshes.Upload(b.Painted));
            if (b.Crags.Count > 0) CragField.Create(go.transform, b.Crags);
            if (b.Lake != null) s.Water = Resort.Tarn(go.transform, Resources.Load<Shader>("Shaders/Tarn"), b.Lake[0]);
            if (b.RampIdx.Count > 0)
                MountainMesh.Spawn(go.transform, MountainMesh.Build("Kickers", b.RampPos, b.RampIdx, b.RampUv, b.RampWeight), TileStreamer.RampMaterial);
            if (b.Sponsor != null) Resort.Sponsor(go.transform, b.Sponsor);
            if (b.Lamps.Count > 0 || b.Place.Huts.Count > 0) NightView.Create(go.transform, b.Lamps, b.Windows, b.Lit);
            mountain.Core.Resort.Grid.Attach(b.Grid, b.Place.X, b.Place.Z, b.Place.Reach + .5);
            standing[b.Place] = s;
        }

        void TakeDown(Place p)
        {
            var s = standing[p];
            standing.Remove(p);
            mountain.Core.Resort.Grid.Detach(s.Grid);
            foreach (var f in s.Go.GetComponentsInChildren<MeshFilter>(true)) Destroy(f.sharedMesh);
            if (s.Water != null) Destroy(s.Water);
            Destroy(s.Go);
        }
    }
}
