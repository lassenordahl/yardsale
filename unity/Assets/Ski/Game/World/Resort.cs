using System;
using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Paint;
using Ski.Sim.World;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// What prepareWorld builds on the mountain, made ready off the main thread: the static painted structures
    /// (cabins, lift lines, snow guards, the snowcat, race gates, netting, masts and rope lines) merged into a few
    /// batches by area, and each lift's chair and path for <see cref="Resort"/> to animate.
    /// </summary>
    public sealed class ResortBuild
    {
        public const double Area = 16; // mountain units across one batch
        public readonly Dictionary<(int, int), PaintedMeshes.Batch> Static = new();
        public readonly List<(LiftLine line, PaintedMeshes.Batch chair)> Lifts = new();
        /// <summary>ramps.mjs rampGeometry for the core's kickers (mountain units).</summary>
        public readonly List<float> RampPos = new(), RampUv = new(), RampWeight = new();
        public readonly List<int> RampIdx = new();
        public readonly List<double[]> Banners = new();
        public Ski.Sim.Paint.SponsorPaint Sponsor;
        /// <summary>Beyond the web game: pictures on quads by texture (Resources/Textures), the finish and superpipe banners.</summary>
        public readonly Dictionary<string, List<double[]>> Signs = new();
        /// <summary>Where the floodlights' light lies on the snow (NightLights.Drape).</summary>
        public List<Ski.Sim.Look.NightLights.Lit> Lit;
        /// <summary>The superpipe's snow, a piece of the ground.</summary>
        public GroundMeshes.Part PipeSnow;
        public List<Tarns.Sheet> Tarns;
        public AnimalTracks Tracks;
        /// <summary>Each race course on its own, to be redrawn as its gates fold (gates.mjs).</summary>
        public readonly List<(RaceCourse course, PaintedMeshes.Batch batch)> Courses = new();

        /// <summary>world.mjs structures.objects less its skip list: what the solids grid reads.</summary>
        public readonly List<(Painted, bool)> Solids = new();
        /// <summary>The crags' faceted mesh (mountain units) and their columns for the solids grid.</summary>
        public readonly Ski.Sim.World.Crags.Mesh Crags = new();
        public readonly List<Ski.Sim.World.Crags.Column> CragColumns = new();
        /// <summary>solids.mjs, built on the worker from <see cref="Solids"/>.</summary>
        public SolidGrid Grid;

        void Add(Painted p, bool solid)
        {
            if (solid && p != null) Solids.Add((p, false));
            Add(p);
        }

        void Add(Painted p)
        {
            if (p == null || p.Empty) return;
            var key = ((int)Math.Floor(p.X / Area), (int)Math.Floor(p.Z / Area));
            if (p.X == 0 && p.Z == 0 && p.Count > 0)
            {
                var (x, _, z) = p.World(0);
                key = ((int)Math.Floor(x / Area), (int)Math.Floor(z / Area));
            }
            if (!Static.TryGetValue(key, out var batch)) Static[key] = batch = new PaintedMeshes.Batch { Name = $"Resort {key.Item1},{key.Item2}" };
            batch.Add(p);
        }

        public static ResortBuild Build(WorldResult w)
        {
            var r = new ResortBuild();
            var surface = w.Surface;
            for (var i = 0; i < w.Routes.Count; i++)
            {
                var line = LiftLine.Build(w.Routes[i], surface, i == 0 ? 0xc6442cu : 0xd4792du);
                r.Add(line.Mesh, solid: true);
                var chair = new PaintedMeshes.Batch { Name = "Chair " + i };
                chair.Add(line.Chair, local: true);
                r.Lifts.Add((line, chair));
            }
            foreach (var g in Guard.Groups(surface, w.Excluded, w.Guards)) r.Add(g, solid: true);
            r.Add(Snowcat.Build(surface, w.Runs), solid: true);
            foreach (var course in w.Courses)
            {
                var batch = new PaintedMeshes.Batch { Name = "Race course " + course.RunId };
                batch.Add(course.Mesh);
                r.Courses.Add((course, batch));
            }
            // Cabins stand on the ground as it was before the drifts (beyond the web game): one all under shows only its chimney.
            var ground = w.Unburied ?? surface;
            for (var i = 0; i < w.Cabins.Count; i++)
            {
                var c = w.Cabins[i];
                var burial = w.Burials?.Find(b => b.Cabin == i);
                if (burial != null && burial.Level == BuriedCabins.Level.Under)
                {
                    r.Add(BuriedCabins.Chimney(burial, surface), solid: true);
                    continue;
                }
                foreach (var layer in Cabin.Build(ground, c[0], c[1], c[2], c.Length > 3 ? c[3] : 178))
                    r.Add(layer, solid: true);
            }
            // Beyond the web game: the lift terminals' loading areas and fences.
            if (w.LiftPaint != null)
            {
                r.Add(w.LiftPaint.Solid.Named("Lift area railings and shacks"), solid: true);
                // Snow fences are skied through (soft): lath gives, and out in the powder skiers come down past them.
                var fences = w.LiftPaint.Fence.Named("Lift area snow fences");
                r.Add(fences);
                if (!fences.Empty) r.Solids.Add((fences, true));
                r.Add(w.LiftPaint.Soft.Named("Lift area maze"));
                var flat = w.LiftPaint.Flat.Named("Lift area pads and ramps");
                flat.NoShadow = true;
                r.Add(flat);
            }
            // Beyond the web game: the rock outcrops, solid as rock.
            if (w.Crags != null) Ski.Sim.World.Crags.Build(w.Crags, surface, r.Crags, r.CragColumns);
            r.Add(w.Edging.Named("Piste netting and floodlights"), solid: true);
            r.Add(w.Roping.Named("Rope lines"));
            foreach (var park in w.ParkPaints ?? new List<ParkPaint>())
            {
                r.Add(park.Solid.Named("Park fences and gate"), solid: true);
                r.Add(park.Soft.Named("Park rope lines"));
                r.Add(park.Deck.Named("Park boxes"));
                r.Banners.Add(park.Banner);
            }
            // Beyond the web game: each course's finish line, and the superpipe.
            var finish = FinishPaint.Paint(w.Courses, w.Runs, surface);
            r.Add(finish.Mesh.Named("Finish lines"));
            r.Signs["FinishBanner"] = finish.Banners;
            PipePaint.Snow pipeSnow = null;
            if (w.Pipe != null)
            {
                var pipe = PipePaint.Paint(w.Pipe, w.Lamps);
                var g = pipeSnow = pipe.Ground;
                r.PipeSnow = GroundMeshes.Convert("Superpipe", g.Position, g.Normal, g.Cover, null, g.Cover.Length, g.Index, g.Index.Length, g.Groom, ownCover: g.Own);
                r.Add(pipe.Trim.Named("Superpipe copings and posts"));
                r.Signs["PipeBanner"] = pipe.Banners;
            }
            r.Sponsor = w.Sponsor;
            if (w.Sponsor != null)
            {
                r.Add(w.Sponsor.Poles.Named("Sponsor flag poles"));
                r.Add(w.Sponsor.Solid.Named("Sponsor cans"), true);
            }
            // The floodlights' pools, on the triangles of the snow they light.
            r.Lit = w.Pipe != null ? Ski.Sim.Look.NightLights.Drape(w.Lamps, (w.Mesh.Position, w.Mesh.Index), (pipeSnow.Position, pipeSnow.Index))
                : Ski.Sim.Look.NightLights.Drape(w.Lamps, (w.Mesh.Position, w.Mesh.Index));
            r.Tracks = w.Tracks;
            r.Tarns = Ski.Sim.Paint.Tarns.Sheets(w.Ponds.List, w.BareSurface);
            r.Add(Ski.Sim.Paint.Tarns.Boulders(w.Ponds.List, w.BareSurface));
            if (w.Ramps.Count > 0) Ramps.Geometry(w.Bare, w.Ramps, true, r.RampPos, r.RampUv, r.RampWeight, r.RampIdx, groomedRunIn: true);
            // skier.mjs: cells of 0.4 m against a 1.7 m body.
            r.Grid = SolidGrid.Build(r.Solids, surface, .4 * Units.Metre, 1.7 * Units.Metre, r.CragColumns);
            return r;
        }
    }

    /// <summary>
    /// The resort in the scene: the batched structures, the chairs going round each lift (lifts.mjs carriers, drawn
    /// instanced with matrices kept in place, no allocation a frame) and the core's trees.
    /// </summary>
    public sealed class Resort : MonoBehaviour
    {
        static readonly ProfilerMarker ChairsMarker = new("Ski.Chairs");

        sealed class Lift
        {
            public LiftLine Line;
            public Mesh Chair;
            public Matrix4x4 Frame;
            public Matrix4x4[] Seats;
            /// <summary>Whether it is near enough to be drawn; always, without one.</summary>
            public Func<bool> Shown;
            public RenderParams Params;
        }

        readonly List<Lift> lifts = new();
        readonly List<Material> tarns = new();
        readonly Dictionary<RaceCourse, (Mesh mesh, PaintedVertex[] vertices)> courses = new();
        static readonly int TimeId = Shader.PropertyToID("_Time2");
        public double Seconds;
        public bool Animate = true;

        public static Resort Create(Transform parent, ResortBuild build)
        {
            var resort = new GameObject("Resort").AddComponent<Resort>();
            resort.transform.SetParent(parent, false);
            foreach (var batch in build.Static.Values)
                if (!batch.Empty) PaintedMeshes.Spawn(resort.transform, PaintedMeshes.Upload(batch));
            if (build.PipeSnow != null)
                GroundMeshes.Spawn(resort.transform, GroundMeshes.Upload(build.PipeSnow, keepReadable: false)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            foreach (var (line, chair) in build.Lifts) resort.AddLift(line, chair);
            if (build.RampIdx.Count > 0)
            {
                // Packed snow, drawn as the ground draws it (playtest 2: no painted face).
                var material = new Material(Resources.Load<Shader>("Shaders/Ramp")) { name = "Ramp" };
                MountainMesh.Spawn(resort.transform, MountainMesh.Build("Kickers", build.RampPos, build.RampIdx, build.RampUv, build.RampWeight), material);
            }
            var tarnShader = Resources.Load<Shader>("Shaders/Tarn");
            foreach (var sheet in build.Tarns ?? new List<Tarns.Sheet>())
            {
                resort.tarns.Add(Tarn(resort.transform, tarnShader, sheet));
            }
            foreach (var (course, batch) in build.Courses)
            {
                var mesh = PaintedMeshes.Upload(batch, dynamic: true);
                PaintedMeshes.Spawn(resort.transform, mesh);
                resort.courses[course] = (mesh, batch.Vertices.ToArray());
            }
            if (build.Tracks != null && build.Tracks.Idx.Count > 0)
            {
                var material = new Material(Resources.Load<Shader>("Shaders/Prints")) { name = "Animal tracks" };
                MountainMesh.Spawn(resort.transform, MountainMesh.Build("Animal tracks", build.Tracks.Pos, build.Tracks.Idx, build.Tracks.Uv, build.Tracks.Shade, normals: false), material);
            }
            if (build.Crags.Count > 0) CragField.Create(resort.transform, build.Crags);
            Pictures(resort.transform, "ParkBanner", "Park banners", build.Banners);
            if (build.Sponsor != null) Sponsor(resort.transform, build.Sponsor);
            foreach (var sign in build.Signs) Pictures(resort.transform, sign.Key, sign.Key, sign.Value);
            resort.Pose();
            return resort;
        }

        /// <summary>Sets a lift's chairs going round (its towers and rope are drawn with the rest).</summary>
        public void AddLift(LiftLine line, PaintedMeshes.Batch chair, Func<bool> shown = null) => lifts.Add(new Lift
        {
            Shown = shown,
            Line = line,
            Chair = PaintedMeshes.Upload(chair),
            // Scene = mirror and metres · the line's own frame (position, yaw); chairs then sit on its path.
            Frame = Matrix4x4.Scale(new Vector3((float)(1 / Units.Metre), (float)(1 / Units.Metre), (float)(-1 / Units.Metre))) *
                    Matrix4x4.TRS(new Vector3((float)line.Mesh.X, 0, (float)line.Mesh.Z), Quaternion.Euler(0, (float)(line.Mesh.Yaw * 180 / Math.PI), 0), Vector3.one),
            Seats = new Matrix4x4[line.Chairs],
            Params = new RenderParams(PaintedMeshes.Material)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000),
            },
        });

        /// <summary>A lake's sheet; returns the material whose water moves.</summary>
        public static Material Tarn(Transform parent, Shader shader, Tarns.Sheet sheet)
        {
            var material = new Material(shader) { name = sheet.Site.Kind + " tarn" };
            material.SetFloat("_Kind", sheet.Kind);
            material.SetVector("_Site", new Vector4((float)sheet.Site.X, (float)sheet.Site.Z, (float)sheet.Site.R, (float)sheet.Site.Phase));
            material.SetVector("_Hole", new Vector4((float)sheet.HoleX, (float)sheet.HoleZ, 0, 0));
            MountainMesh.Spawn(parent, MountainMesh.Build(material.name, sheet.Pos, sheet.Idx, sheet.Shore, normals: false), material);
            return material;
        }

        /// <summary>The sponsor's emblem on the snow, flags and cans.</summary>
        public static void Sponsor(Transform parent, Ski.Sim.Paint.SponsorPaint s)
        {
            Picture(parent, "BrownBear", "Sponsor dye", "Shaders/SnowDye", s.Dye.Pos, s.Dye.Uv, s.Dye.Idx);
            Picture(parent, "BrownBearFlag", "Sponsor flags", "Shaders/Banner", s.Flags.Pos, s.Flags.Uv, s.Flags.Idx);
            Picture(parent, "BrownBearCan", "Sponsor cans' wraps", "Shaders/Banner", s.Cans.Pos, s.Cans.Uv, s.Cans.Idx);
        }

        static readonly Dictionary<string, Material> pictures = new();

        /// <summary>Quads showing a picture from Resources/Textures (uv 0..1 across each), unlit, both sides.</summary>
        internal static void Pictures(Transform parent, string texture, string name, List<double[]> quads)
        {
            if (quads.Count == 0) return;
            var pos = new List<float>();
            var uv = new List<float>();
            var idx = new List<int>();
            foreach (var q in quads)
            {
                var first = pos.Count / 3;
                foreach (var v in q) pos.Add((float)v);
                uv.AddRange(new[] { 0f, 0, 1, 0, 1, 1, 0, 1 });
                idx.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
            Picture(parent, texture, name, "Shaders/Banner", pos, uv, idx);
        }

        static void Picture(Transform parent, string texture, string name, string shader, List<float> pos, List<float> uv, List<int> idx)
        {
            if (idx.Count == 0) return;
            if (!pictures.TryGetValue(name, out var material) || material == null)
            {
                var picture = Resources.Load<Texture2D>("Textures/" + texture);
                picture.anisoLevel = 4;
                picture.wrapMode = TextureWrapMode.Clamp;
                material = pictures[name] = new Material(Resources.Load<Shader>(shader)) { name = name };
                material.SetTexture("_MainTex", picture);
            }
            MountainMesh.Spawn(parent, MountainMesh.Build(name, pos, idx, uv, normals: false), material);
        }

        /// <summary>A race course put up somewhere below the resort: its poles give way as the resort's own do.</summary>
        internal void AddCourse(RaceCourse course, Transform parent, PaintedMeshes.Batch batch)
        {
            var mesh = PaintedMeshes.Upload(batch, dynamic: true);
            PaintedMeshes.Spawn(parent, mesh);
            courses[course] = (mesh, batch.Vertices.ToArray());
        }

        /// <summary>gates.mjs draw: the courses whose poles moved, rewritten from the sim's folded positions.</summary>
        public void Fold(Ski.Sim.Play.Gates gates)
        {
            if (gates == null) return;
            foreach (var set in gates.Changed)
            {
                if (!courses.TryGetValue(set.Course, out var drawn)) continue;
                var v = drawn.vertices;
                var o = set.Out;
                for (var k = 0; k < v.Length; k++)
                    v[k].Position = new Unity.Mathematics.float3(Units.SceneX(o[3 * k]), Units.SceneY(o[3 * k + 1]), Units.SceneZ(o[3 * k + 2]));
                PaintedMeshes.Rewrite(drawn.mesh, v);
            }
        }

        void Pose()
        {
            foreach (var lift in lifts)
                for (var i = 0; i < lift.Seats.Length && (lift.Shown == null || lift.Shown()); i++)
                {
                    var (x, y, z, yaw) = lift.Line.ChairAt(i, Seconds);
                    lift.Seats[i] = lift.Frame * Matrix4x4.TRS(new Vector3((float)x, (float)y, (float)z), Quaternion.Euler(0, (float)(yaw * 180 / Math.PI), 0), Vector3.one);
                }
        }

        void Update()
        {
            using var _ = ChairsMarker.Auto();
            if (Animate) Seconds += Time.deltaTime;
            Pose();
            foreach (var m in tarns) m.SetFloat(TimeId, (float)Seconds);
            foreach (var lift in lifts)
                if (lift.Seats.Length > 0 && (lift.Shown == null || lift.Shown())) Graphics.RenderMeshInstanced(lift.Params, lift.Chair, 0, lift.Seats);
        }
    }
}
