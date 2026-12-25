using System;
using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// skier-shadow.mjs: the whole figure drawn once a frame, flat, from the sun into a 256² texture; then a 16-cell
    /// patch of the snow where that light lands, each point looking up its own place in the silhouette, so the shadow
    /// leaves the skis at a takeoff, runs off across the slope and softens with height. The rules (where it lands, how
    /// soft) are <see cref="SkierShadow"/>'s. Allocation-free per frame.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after the rig is posed
    public sealed class SkierShadowView : MonoBehaviour
    {
        static readonly int SilhouetteId = Shader.PropertyToID("_Silhouette"), SunViewId = Shader.PropertyToID("_SunView"),
            BlurId = Shader.PropertyToID("_Blur"), StrengthId = Shader.PropertyToID("_Strength");

        const double M = Units.Metre;
        const int N = SkierShadow.Cells + 1;
        /// <summary>The figure's paints are drawn after the shadow (both still opaque things), so the shadow can be pulled clear
        /// of the snow's bumps without lying over the legs.</summary>
        public const int ShadowQueue = 2440, FigureQueue = 2445;
        (double x, double y, double z) light;
        bool lit;

        Func<double, double, double> surfaceY;
        Func<(V3 centre, double gapM, bool grounded, bool show)> where;
        Renderer[] figure;
        RenderTexture target;
        CommandBuffer commands;
        Material silhouette, material;
        Mesh patch;
        MeshRenderer patchRenderer;
        readonly Vector3[] verts = new Vector3[N * N];
        readonly Dictionary<long, double> known = new(8192);

        /// <summary>where: the middle of the figure (mountain units), how far its lowest part is over the drawn snow (metres,
        /// below 0 in it), whether it is on the snow, and whether it shows.</summary>
        public static SkierShadowView Create(Transform figureRoot, Func<double, double, double> surfaceY, Func<(V3, double, bool, bool)> where)
        {
            var view = new GameObject("Skier shadow").AddComponent<SkierShadowView>();
            view.surfaceY = surfaceY;
            view.where = where;
            view.figure = figureRoot.GetComponentsInChildren<Renderer>(true);
            // The web's skier is not in the mountain's shadows: this is its only shadow.
            foreach (var r in view.figure) r.shadowCastingMode = ShadowCastingMode.Off;
            view.Build();
            return view;
        }

        void Build()
        {
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            target = new RenderTexture(SkierShadow.Size, SkierShadow.Size, 0, format) { name = "Skier silhouette", antiAliasing = 4, useMipMap = false, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            target.Create();
            silhouette = new Material(Resources.Load<Shader>("Shaders/Silhouette")) { name = "Skier silhouette" };
            commands = new CommandBuffer { name = "Skier silhouette" };
            material = new Material(Resources.Load<Shader>("Shaders/SkierShadow")) { name = "Skier shadow" };
            material.SetTexture(SilhouetteId, target);
            material.renderQueue = ShadowQueue;
            patch = new Mesh { name = "Skier shadow patch" };
            patch.MarkDynamic();
            patch.SetVertices(verts);
            var index = new int[SkierShadow.Cells * SkierShadow.Cells * 6];
            var k = 0;
            for (var j = 0; j < SkierShadow.Cells; j++)
                for (var i = 0; i < SkierShadow.Cells; i++)
                {
                    var a = j * N + i;
                    index[k++] = a; index[k++] = a + N; index[k++] = a + 1;
                    index[k++] = a + 1; index[k++] = a + N; index[k++] = a + N + 1;
                }
            patch.SetIndices(index, MeshTopology.Triangles, 0);
            patch.bounds = new Bounds(Vector3.zero, Vector3.one * 100000);
            gameObject.AddComponent<MeshFilter>().sharedMesh = patch;
            patchRenderer = gameObject.AddComponent<MeshRenderer>();
            patchRenderer.sharedMaterial = material;
            patchRenderer.shadowCastingMode = ShadowCastingMode.Off;
            patchRenderer.receiveShadows = false;
        }

        /// <summary>The snow under the patch, kept on a fixed lattice so that nearly all of it is already known next frame.</summary>
        double GroundY(int ix, int iz)
        {
            var key = (long)ix * 131072 + iz;
            if (known.TryGetValue(key, out var y)) return y;
            if (known.Count > 6000) known.Clear();
            var cell = SkierShadow.CellM * M;
            return known[key] = surfaceY(ix * cell, iz * cell);
        }

        void LateUpdate()
        {
            var (centre, gap, grounded, show) = where();
            patchRenderer.enabled = show;
            if (!show) { lit = false; return; }
            var (nx, ny, nz) = SkierShadow.Faces(centre.X, centre.Z, M, surfaceY);
            var want = SkierShadow.Cast(nx, ny, nz);
            // The light turns with the hill, not with each roll of it.
            var ease = lit ? 1 - Math.Exp(-Time.deltaTime / .18) : 1;
            light = (light.x + (want.x - light.x) * ease, light.y + (want.y - light.y) * ease, light.z + (want.z - light.z) * ease);
            lit = true;
            var length = Math.Sqrt(light.x * light.x + light.y * light.y + light.z * light.z);
            light = (light.x / length, light.y / length, light.z / length);
            var raise = SkierShadow.Meets(gap, grounded);
            var above = Math.Max(0, gap - raise);
            var (gx, gz) = SkierShadow.Lands(centre.X, centre.Y - raise * M, centre.Z, light, surfaceY);
            var (ix0, iz0) = SkierShadow.PatchOrigin(gx, gz, M);
            var cell = SkierShadow.CellM * M;
            for (int j = 0, k = 0; j < N; j++)
                for (var i = 0; i < N; i++, k++)
                    verts[k] = SceneUnits.Point((ix0 + i) * cell, GroundY(ix0 + i, iz0 + j) + 0.02 * M, (iz0 + j) * cell);
            patch.SetVertices(verts);

            // The sun's camera: 20 m up the light from the middle of the figure, looking back down it, 4 m across.
            var (lx, ly, lz) = light;
            var c = SceneUnits.Point(centre.X, centre.Y, centre.Z);
            var toSun = SceneUnits.Direction(lx, ly, lz);
            var eye = c + toSun * 20;
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, Quaternion.LookRotation(-toSun), Vector3.one).inverse;
            var half = (float)SkierShadow.HalfM;
            var proj = Matrix4x4.Ortho(-half, half, -half, half, 0.01f, 40);
            // A point of the patch looks itself up from where the feet have the snow (and the patch lies a hair over it).
            material.SetMatrix(SunViewId, proj * view * Matrix4x4.Translate(new Vector3(0, (float)(raise - 0.02), 0)));
            var (blur, strength) = SkierShadow.Softness(above);
            material.SetFloat(BlurId, (float)blur);
            material.SetFloat(StrengthId, (float)strength);

            commands.Clear();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.SetViewProjectionMatrices(view, GL.GetGPUProjectionMatrix(proj, true));
            foreach (var r in figure)
                if (r.enabled && r.gameObject.activeInHierarchy) commands.DrawRenderer(r, silhouette, 0, 0);
            Graphics.ExecuteCommandBuffer(commands);
        }

        void OnDestroy()
        {
            commands?.Release();
            if (target != null) target.Release();
        }
    }
}
