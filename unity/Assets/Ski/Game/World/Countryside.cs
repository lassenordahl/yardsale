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

        /// <summary>The web's huts are a toy's size beside the skier; here people live in them.</summary>
        const double HutSize = 2.7;

        public static PlaceBuild Build(Place p, SkierGround ground)
        {
            const double M = Units.Metre;
            var b = new PlaceBuild { Place = p };
            b.Painted.Name = $"{p.Name} {p.Index}";
            var solids = new List<(Painted, bool)>();
            void Add(Painted mesh, bool solid) { if (mesh == null || mesh.Empty) return; b.Painted.Add(mesh); if (solid) solids.Add((mesh, false)); }
            foreach (var hut in p.Huts)
                foreach (var layer in Cabin.Build(ground.Bare, hut[0], hut[1], hut[2], hut[3])) { layer.Scale *= HutSize; layer.Y -= .012; Add(layer, true); }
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
            if (p.Kind == PlaceKind.Base)
            {
                var village = VillagePaint.Paint(p, ground.Bare);
                Add(village.Solid.Named("Village"), true);
                Add(village.Soft.Named("Village, soft"), false);
                b.Lamps.AddRange(village.Lamps);
                b.Windows.AddRange(village.Windows);
            }
            else if (p.Small)
            {
                var (hard, loose, glow) = PropPaint.Paint(p, ground.Bare);
                Add(hard, true);
                Add(loose, false);
                foreach (var g in glow) b.Windows.Add((g.X, g.Y, g.Z));
                if (p.Kind == PlaceKind.Fences)
                    foreach (var (s, q, bays) in new[] { (-6.0, -4.0, 3), (3.0, 5.0, 3), (11.0, -5.0, 2) })
                    {
                        var (x, z) = p.At(s, q);
                        var fence = Guard.SnowGuard(ground.Bare, x, z, Math.Atan2(p.Dx, p.Dz) * 180 / Math.PI, bays, p.Seed % 9973, p.Seed % 2 == 0 ? "steel" : "timber");
                        Add(fence, true);
                    }
            }
            b.Lit = b.Lamps.Count > 0 ? NightLights.Drape(b.Lamps, ground.Patch(p.X, p.Z, (p.Small ? 1 : .8) * p.Reach)) : new List<NightLights.Lit>();
            var columns = new List<Crags.Column>();
            if (p.Crags.Count > 0) Ski.Sim.World.Crags.Build(p.Crags, ground.Bare, b.Crags, columns);
            if (p.Ramps.Count > 0)
            {
                Ramps.Geometry(p.Ramps, ground.Bare, ground.GroomWeightAt, b.RampPos, b.RampUv, b.RampWeight, b.RampIdx);
                var (cx, cz) = p.At(-37, -16.5);
                b.Sponsor = SponsorPaint.Paint(p.Ramps, p.Kind == PlaceKind.Kicker ? null : (cx, cz, p.Dx, p.Dz), ground.Bare);
                Add(b.Sponsor.Poles.Named("Sponsor flag poles"), false);
                Add(b.Sponsor.Solid.Named("Sponsor cans"), true);
            }
            b.Grid = SolidGrid.Build(solids, ground.Bare, .4 * M, 1.7 * M, columns);
            ground.TrimCaches();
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
        LiftPoint from, to;
        GameObject stand;

        /// <summary>Drawn while any of it stands on ground that is there.</summary>
        public void Show(double px, double pz, double radius)
        {
            double dx = to.X - from.X, dz = to.Z - from.Z, t = Math.Min(1, Math.Max(0, ((px - from.X) * dx + (pz - from.Z) * dz) / (dx * dx + dz * dz)));
            var near = JsMath.Hypot(px - from.X - t * dx, pz - from.Z - t * dz) < radius;
            if (stand.activeSelf != near) stand.SetActive(near);
        }

        public static LiftBuild Build(List<LiftPoint> route, int n, SkierGround ground)
        {
            Country.Settle(route, ground.Bare);
            var b = new LiftBuild { line = LiftLine.Build(route, ground.Bare, new[] { 0x1f7f92u, 0xc6442cu, 0xd4792du }[n % 3]) };
            b.towers.Add(b.line.Mesh);
            b.chair.Add(b.line.Chair, local: true);
            b.grid = SolidGrid.Build(new List<(Painted, bool)> { (b.line.Mesh, false) }, ground.Bare, .4 * Units.Metre, 1.7 * Units.Metre);
            ground.TrimCaches();
            LiftPoint a = route[0], c = route[route.Count - 1];
            (b.from, b.to) = (a, c);
            (b.x, b.z, b.reach) = ((a.X + c.X) / 2, (a.Z + c.Z) / 2, JsMath.Hypot(a.X - c.X, a.Z - c.Z) / 2 + 1);
            return b;
        }

        public void PutUp(Transform parent, SolidGrid solids, Resort resort)
        {
            stand = new GameObject("Country lift");
            stand.transform.SetParent(parent, false);
            PaintedMeshes.Spawn(stand.transform, PaintedMeshes.Upload(towers));
            resort.AddLift(line, chair, () => stand.activeSelf);
            solids.Attach(grid, x, z, reach);
        }
    }

    /// <summary>
    /// What lines the ways below the resort: the roads in stretches and the signs by the trails, shown as far out as the
    /// ground is, and the cars on the roads.
    /// </summary>
    sealed class Wayside
    {
        const int Stretch = 14;
        readonly List<(PaintedMeshes.Batch batch, double x, double z, double reach)> built = new();
        readonly List<(RaceCourse course, PaintedMeshes.Batch gates, PaintedMeshes.Batch finish, List<double[]> banners)> races = new();
        readonly PaintedMeshes.Batch[] models = new PaintedMeshes.Batch[Traffic.Models];
        Traffic traffic;
        GameObject[] shown;
        Mesh[] cars;
        Matrix4x4[][] at;
        int[] count;
        RenderParams look;
        static readonly Matrix4x4 Frame = Matrix4x4.Scale(new Vector3((float)(1 / Units.Metre), (float)(1 / Units.Metre), (float)(-1 / Units.Metre)));

        public static Wayside Build(Country country, SkierGround ground)
        {
            var w = new Wayside { traffic = new Traffic(country) };
            void Add(Painted p, Trail t, int from, int to)
            {
                if (p.Empty) return;
                var b = new PaintedMeshes.Batch { Name = p.Name };
                b.Add(p);
                Trail.Point a = t.Line[from], c = t.Line[Math.Min(to, t.Line.Length - 1)], m = t.Line[Math.Min((from + to) / 2, t.Line.Length - 1)];
                w.built.Add((b, m.X, m.Z, 1 + Math.Max(JsMath.Hypot(a.X - m.X, a.Z - m.Z), JsMath.Hypot(c.X - m.X, c.Z - m.Z))));
            }
            foreach (var t in country.Trails.List)
            {
                bool Open(double x, double z)
                {
                    foreach (var b in country.Bases) { var (s, q) = b.Frame(x, z); if (Math.Abs(q) < 8 && s > 100 && s < Country.ToRoad + (b.Rank == 2 ? 16 : -2)) return true; }
                    return false;
                }
                if (t.Road) for (var k = 0; k + 1 < t.Line.Length; k += Stretch) Add(VillagePaint.Road(t, k, k + Stretch, Open), t, k, k + Stretch);
                else Add(VillagePaint.Signs(new[] { t }, ground.Bare), t, 0, t.Line.Length - 1);
            }
            // The race courses and where each ends; they are shown and hidden as the signs are.
            foreach (var course in country.Courses)
            {
                var gates = new PaintedMeshes.Batch { Name = "Race course " + course.RunId };
                gates.Add(course.Mesh);
                var end = FinishPaint.Paint(new[] { course }, country.RaceRuns, ground.Bare);
                var finish = new PaintedMeshes.Batch { Name = "Finish line " + course.RunId };
                finish.Add(end.Mesh.Named("Finish line"));
                w.races.Add((course, gates, finish, end.Banners));
                double lx = 1e9, hx = -1e9, lz = 1e9, hz = -1e9;
                foreach (var f in course.Feet) { lx = Math.Min(lx, f.X); hx = Math.Max(hx, f.X); lz = Math.Min(lz, f.Z); hz = Math.Max(hz, f.Z); }
                w.built.Add((null, (lx + hx) / 2, (lz + hz) / 2, JsMath.Hypot(hx - lx, hz - lz) / 2 + 2));
            }
            for (var k = 0; k < w.models.Length; k++) (w.models[k] = new PaintedMeshes.Batch { Name = "Car " + k }).Add(VillagePaint.DrivenCar(k), local: true);
            ground.TrimCaches();
            return w;
        }

        public void PutUp(Transform parent, Resort resort)
        {
            shown = new GameObject[built.Count];
            var first = built.Count - races.Count;
            for (var k = 0; k < built.Count; k++)
            {
                shown[k] = new GameObject(k < first ? built[k].batch.Name : races[k - first].gates.Name);
                shown[k].transform.SetParent(parent, false);
                if (k < first) PaintedMeshes.Spawn(shown[k].transform, PaintedMeshes.Upload(built[k].batch));
                else
                {
                    var r = races[k - first];
                    resort.AddCourse(r.course, shown[k].transform, r.gates);
                    PaintedMeshes.Spawn(shown[k].transform, PaintedMeshes.Upload(r.finish));
                    Resort.Pictures(shown[k].transform, "FinishBanner", "Finish banner", r.banners);
                }
                shown[k].SetActive(false);
                built[k] = (null, built[k].x, built[k].z, built[k].reach); // uploaded: let its lists go
            }
            races.Clear();
            cars = new Mesh[models.Length];
            at = new Matrix4x4[models.Length][];
            count = new int[models.Length];
            for (var k = 0; k < models.Length; k++) { cars[k] = PaintedMeshes.Upload(models[k]); at[k] = new Matrix4x4[traffic.Count]; }
            look = new RenderParams(PaintedMeshes.Material)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000),
            };
        }

        public void Update(double x, double z, double radius, double seconds)
        {
            for (var k = 0; k < shown.Length; k++)
            {
                double dx = built[k].x - x, dz = built[k].z - z, far = radius + built[k].reach;
                var on = dx * dx + dz * dz < far * far;
                if (shown[k].activeSelf != on) shown[k].SetActive(on);
            }
            for (var k = 0; k < count.Length; k++) count[k] = 0;
            for (var k = 0; k < traffic.Count; k++)
            {
                var p = traffic.At(k, seconds);
                if (p.Size <= 0 || (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) > radius * radius) continue;
                var m = traffic.ModelOf(k);
                at[m][count[m]++] = Frame * Matrix4x4.TRS(new Vector3((float)p.X, (float)p.Y, (float)p.Z), Quaternion.LookRotation(new Vector3((float)p.Dx, (float)p.Dy, (float)p.Dz)), Vector3.one * (float)p.Size);
            }
            for (var m = 0; m < count.Length; m++) if (count[m] > 0) Graphics.RenderMeshInstanced(look, cars[m], 0, at[m], count[m]);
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
        Task<Wayside> laying;
        Wayside wayside;
        readonly List<LiftBuild> up = new();
        bool roadsTried;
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
            if (laying != null && laying.IsCompleted)
            {
                if (laying.IsFaulted) Debug.LogError("[Ski] The roads failed: " + laying.Exception?.GetBaseException());
                else (wayside = laying.Result).PutUp(transform, mountain.Resort);
                laying = null;
            }
            for (var k = 0; k < up.Count; k++) up[k].Show(x, z, mountain.Radius);
            wayside?.Update(x, z, mountain.Radius, mountain.Resort.Seconds);
            if (lift != null && lift.IsCompleted)
            {
                if (lift.IsFaulted) Debug.LogError("[Ski] A lift failed: " + lift.Exception?.GetBaseException());
                else { lift.Result.PutUp(transform, mountain.Core.Resort.Grid, mountain.Resort); up.Add(lift.Result); }
                lift = null;
            }
            Ready = next == null && work == null && lift == null && laying == null && wayside != null && lifts == country.Lifts.Count;
            // One worker at a time: the survey keeps memos.
            if (next == null && work == null && lift == null && laying == null && wayside == null && !roadsTried)
            {
                roadsTried = true;
                var ground = mountain.Core.Survey;
                laying = Task.Run(() => Wayside.Build(country, ground));
            }
            if (next == null && work == null && lift == null && laying == null && lifts < country.Lifts.Count)
            {
                var (n, ground) = (lifts++, mountain.Core.Survey);
                lift = Task.Run(() => LiftBuild.Build(country.Lifts[n], n, ground));
            }
            if (next != null && work == null && lift == null && laying == null)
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
            if (b.Lamps.Count > 0 || b.Windows.Count > 0) NightView.Create(go.transform, b.Lamps, b.Windows, b.Lit);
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
