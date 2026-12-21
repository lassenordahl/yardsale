using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// lights.mjs nightLights, drawn: the pools of light on the snow under every lamp on the mountain, the glows at the
    /// lamp heads, a faint haze over each pool (so a skier in it is lit too) and the cabin windows. They show as the
    /// lamps come up (<see cref="Stage.Time"/>); the wash over the whole frame is the <see cref="Stage"/>'s.
    /// Not here yet: the lamps that follow the skier over the streamed outer mountain (view.js roamLights).
    /// </summary>
    public sealed class NightView : MonoBehaviour
    {
        static readonly int GlowsId = Shader.PropertyToID("_Glows"), OpacityId = Shader.PropertyToID("_Opacity");

        MeshRenderer pools;
        readonly List<(GraphicsBuffer buffer, int count, double strength, MaterialPropertyBlock block)> glows = new();
        RenderParams rp;

        public static NightView Create(Transform parent, WorldResult world)
        {
            var view = new GameObject("Night").AddComponent<NightView>();
            view.transform.SetParent(parent, false);
            view.Build(world);
            return view;
        }

        void Build(WorldResult world)
        {
            var surface = world.Surface;
            var lamps = world.Lamps;
            var g = NightLights.BuildPools(lamps, surface);
            var n = g.Fall.Count;
            var verts = new Vector3[n];
            var uv = new Vector2[n];
            for (var i = 0; i < n; i++)
            {
                verts[i] = SceneUnits.Point(g.Pos[3 * i], g.Pos[3 * i + 1], g.Pos[3 * i + 2]);
                uv[i] = new Vector2(g.Fall[i], 0);
            }
            var mesh = new Mesh { name = "Night pools", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            mesh.SetIndices(g.Index, MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            var go = new GameObject("Pools");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            pools = go.AddComponent<MeshRenderer>();
            pools.sharedMaterial = new Material(Resources.Load<Shader>("Shaders/NightPools")) { name = "Night pools" };
            pools.shadowCastingMode = ShadowCastingMode.Off;
            pools.receiveShadows = false;
            pools.enabled = false;

            rp = new RenderParams(new Material(Resources.Load<Shader>("Shaders/Glow")) { name = "Night glows" })
            {
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };
            var (heads, haze) = NightLights.Glows(lamps);
            Glows(heads, NightLights.HeadSize, NightLights.HeadStrength);
            Glows(haze, NightLights.HazeSize, NightLights.HazeStrength);
            Glows(NightLights.Windows(world.Cabins, surface), NightLights.WindowSize, NightLights.WindowStrength);
            Debug.Log($"[Ski] Night: {lamps.Count} lamps, {heads.Count} heads, {world.Cabins.Count} windows, {n} pool vertices.");
        }

        void Glows(List<(double x, double y, double z)> points, double size, double strength)
        {
            if (points.Count == 0) return;
            var data = new Vector4[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                var p = SceneUnits.Point(points[i].x, points[i].y, points[i].z);
                data[i] = new Vector4(p.x, p.y, p.z, (float)size);
            }
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, data.Length, 16);
            buffer.SetData(data);
            var block = new MaterialPropertyBlock();
            block.SetBuffer(GlowsId, buffer);
            glows.Add((buffer, data.Length, strength, block));
        }

        void Update()
        {
            var lamps = Stage.Time.Lamps;
            pools.enabled = lamps > 0;
            if (lamps <= 0) return;
            foreach (var (_, count, strength, block) in glows)
            {
                block.SetFloat(OpacityId, (float)(lamps * strength));
                rp.matProps = block;
                Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, count);
            }
        }

        void OnDestroy()
        {
            foreach (var g in glows) g.buffer.Release();
        }
    }
}
