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
                r.Add(line.Mesh);
                var chair = new PaintedMeshes.Batch { Name = "Chair " + i };
                chair.Add(line.Chair, local: true);
                r.Lifts.Add((line, chair));
            }
            foreach (var g in Guard.Groups(surface, w.Excluded, w.Guards)) r.Add(g);
            r.Add(Snowcat.Build(surface, w.Runs));
            foreach (var course in w.Courses) r.Add(course.Mesh);
            foreach (var c in w.Cabins)
                foreach (var layer in Cabin.Build(surface, c[0], c[1], c[2], c.Length > 3 ? c[3] : 178))
                    r.Add(layer);
            r.Add(w.Edging.Named("Piste netting and floodlights"));
            r.Add(w.Roping.Named("Rope lines"));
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
            public RenderParams Params;
        }

        readonly List<Lift> lifts = new();
        public double Seconds;
        public bool Animate = true;

        public static Resort Create(Transform parent, ResortBuild build)
        {
            var resort = new GameObject("Resort").AddComponent<Resort>();
            resort.transform.SetParent(parent, false);
            foreach (var batch in build.Static.Values)
                if (!batch.Empty) PaintedMeshes.Spawn(resort.transform, PaintedMeshes.Upload(batch));
            foreach (var (line, chair) in build.Lifts)
            {
                var mesh = PaintedMeshes.Upload(chair);
                var lift = new Lift
                {
                    Line = line,
                    Chair = mesh,
                    // Scene = mirror and metres · the line's own frame (position, yaw); chairs then sit on its path.
                    Frame = Matrix4x4.Scale(new Vector3((float)(1 / Units.Metre), (float)(1 / Units.Metre), (float)(-1 / Units.Metre))) *
                            Matrix4x4.TRS(new Vector3((float)line.Mesh.X, 0, (float)line.Mesh.Z), Quaternion.Euler(0, (float)(line.Mesh.Yaw * 180 / Math.PI), 0), Vector3.one),
                    Seats = new Matrix4x4[line.Chairs],
                    Params = new RenderParams(PaintedMeshes.Material)
                    {
                        shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                        worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000),
                    },
                };
                resort.lifts.Add(lift);
            }
            resort.Pose();
            return resort;
        }

        void Pose()
        {
            foreach (var lift in lifts)
                for (var i = 0; i < lift.Seats.Length; i++)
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
            foreach (var lift in lifts)
                if (lift.Seats.Length > 0) Graphics.RenderMeshInstanced(lift.Params, lift.Chair, 0, lift.Seats);
        }
    }
}
