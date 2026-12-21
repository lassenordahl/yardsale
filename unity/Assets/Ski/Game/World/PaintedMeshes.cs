using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Ski.Sim;
using Ski.Sim.Paint;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>One painted vertex: position in scene metres and a linear colour as halves (20 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PaintedVertex
    {
        public float3 Position;
        public half R, G, B, A;
    }

    /// <summary>
    /// Turns the sim's painted meshes (<see cref="Painted"/>, mountain units in their own frames) into Unity meshes in
    /// scene metres. Static structures are baked into world space and merged into a few batches by area, so the whole
    /// resort is a handful of draws; a mesh drawn many times (a lift's chair) stays in its own frame for instancing.
    /// </summary>
    public static class PaintedMeshes
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Color, VertexAttributeFormat.Float16, 4),
        };

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        static Material material;

        public static Material Material
        {
            get
            {
                if (material != null) return material;
                var shader = Resources.Load<Shader>("Shaders/Painted");
                if (shader == null) Debug.LogError("[Ski] Missing shader Resources/Shaders/Painted.");
                material = new Material(shader) { name = "Painted", enableInstancing = true };
                return material;
            }
        }

        /// <summary>Scene-ready buffers, built off the main thread.</summary>
        public sealed class Batch
        {
            public string Name;
            public readonly List<PaintedVertex> Vertices = new();
            public readonly List<int> Indices = new();
            public float3 Min = float.MaxValue, Max = float.MinValue;

            /// <summary>Appends a painted mesh in world space (<paramref name="local"/>: keep its own frame, unscaled to metres).</summary>
            public void Add(Painted p, bool local = false)
            {
                var first = Vertices.Count;
                for (var i = 0; i < p.Count; i++)
                {
                    double x, y, z;
                    if (local) { x = p.Pos[3 * i]; y = p.Pos[3 * i + 1]; z = p.Pos[3 * i + 2]; }
                    else (x, y, z) = p.World(i);
                    var position = local ? new float3((float)x, (float)y, (float)z) : new float3(Units.SceneX(x), Units.SceneY(y), Units.SceneZ(z));
                    Min = math.min(Min, position);
                    Max = math.max(Max, position);
                    Vertices.Add(new PaintedVertex
                    {
                        Position = position, R = (half)p.Rgb[3 * i], G = (half)p.Rgb[3 * i + 1], B = (half)p.Rgb[3 * i + 2], A = (half)1,
                    });
                }
                // The z mirror flips the winding (drawn both sides anyway, but keep it consistent).
                for (var t = 0; t + 2 < p.Idx.Count; t += 3)
                {
                    Indices.Add(first + p.Idx[t]);
                    Indices.Add(first + p.Idx[local ? t + 1 : t + 2]);
                    Indices.Add(first + p.Idx[local ? t + 2 : t + 1]);
                }
            }

            public bool Empty => Vertices.Count == 0;
        }

        public static Mesh Upload(Batch batch, bool dynamic = false)
        {
            var mesh = new Mesh { name = batch.Name };
            if (dynamic) mesh.MarkDynamic();
            var count = batch.Vertices.Count;
            mesh.SetVertexBufferParams(count, Layout);
            var vertices = NoAllocHelpers(batch.Vertices);
            mesh.SetVertexBufferData(vertices, 0, 0, count, 0, Quiet);
            var format = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetIndexBufferParams(batch.Indices.Count, format);
            if (format == IndexFormat.UInt16)
            {
                var idx = new ushort[batch.Indices.Count];
                for (var i = 0; i < idx.Length; i++) idx[i] = (ushort)batch.Indices[i];
                mesh.SetIndexBufferData(idx, 0, 0, idx.Length, Quiet);
            }
            else mesh.SetIndexBufferData(batch.Indices, 0, 0, batch.Indices.Count, Quiet);
            var bounds = new Bounds((batch.Min + batch.Max) / 2, batch.Max - batch.Min);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, batch.Indices.Count) { bounds = bounds, vertexCount = count }, Quiet);
            mesh.bounds = bounds;
            if (!dynamic) mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Rewrites a dynamic mesh's vertices (same count and order) from <paramref name="vertices"/>.</summary>
        public static void Rewrite(Mesh mesh, PaintedVertex[] vertices)
        {
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0, Quiet);
        }

        static PaintedVertex[] NoAllocHelpers(List<PaintedVertex> list) => list.ToArray();

        public static GameObject Spawn(Transform parent, Mesh mesh, bool shadows = true)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Material;
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
    }
}
