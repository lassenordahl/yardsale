using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Ski.Sim;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// One ground vertex as the GPU gets it: 44 bytes. Position, a 16-bit normal, then halves: snow depth, glacier,
    /// shelter and own cover (1: the ground shader reads this vertex's cover, not the core's cover map: world.mjs
    /// coverOn = 0, the outcrops), and the groom attribute as floats (world.mjs: across, along, compaction, run id; the
    /// race dye and the corduroy resolve millimetres along runs tens of units long, past what a half holds).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GroundVertex
    {
        public float3 Position;
        public short Nx, Ny, Nz, Nw;
        public half Snow, Glacier, Shelter, OwnCover;
        public float4 Groom;
    }

    /// <summary>
    /// Turns sim-frame ground arrays (mountain units: positions, normals, snow) into Unity meshes in scene metres, through
    /// the advanced Mesh API: one interleaved vertex stream packed off the main thread, uploaded in one copy with no
    /// recalculation or validation. Buffers come from a pool and go back once uploaded.
    /// The z mirror in <see cref="Units"/> turns three.js's counter-clockwise front faces into faces that point the
    /// other way, so each triangle's last two corners are swapped here.
    /// </summary>
    public static class GroundMeshes
    {
        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };

        /// <summary>The name CoreTerrain gives the lift-station outcrops' part.</summary>
        public const string Outcrops = "Outcrops";

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices |
                                      MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>Scene-ready buffers for part of a sim mesh; built off the main thread, released after upload.</summary>
        public sealed class Part
        {
            public string Name;
            public GroundVertex[] Vertices;
            public int VertexCount;
            public ushort[] Indices16;
            public int[] Indices32;
            public int IndexCount;
            public Bounds Bounds;

            public void Release()
            {
                if (Vertices != null) ArrayPool<GroundVertex>.Shared.Return(Vertices);
                if (Indices16 != null) ArrayPool<ushort>.Shared.Return(Indices16);
                if (Indices32 != null) ArrayPool<int>.Shared.Return(Indices32);
                Vertices = null; Indices16 = null; Indices32 = null;
            }
        }

        static short Snorm(float v) => (short)math.round(math.clamp(v, -1f, 1f) * 32767f);

        /// <summary>
        /// Converts <paramref name="count"/> vertices (sim indices <paramref name="map"/>, or the first count in order
        /// when it is null) and the triangles over them.
        /// </summary>
        public static Part Convert(string name, float[] p, float[] n, float[] snow, int[] map, int count, int[] triangles, int triangleCount,
            float[] groom = null, float[] glacier = null, float[] shelter = null, float[] ownCover = null)
        {
            var part = new Part { Name = name, VertexCount = count, IndexCount = triangleCount, Vertices = ArrayPool<GroundVertex>.Shared.Rent(count) };
            // world.mjs: the outcrops (benches.mjs) are drawn with coverOn = 0.
            var outcrops = name == Outcrops;
            var v = part.Vertices;
            float3 min = float.MaxValue, max = float.MinValue;
            for (var i = 0; i < count; i++)
            {
                var s = map != null ? map[i] : i;
                var position = new float3(Units.SceneX(p[3 * s]), Units.SceneY(p[3 * s + 1]), Units.SceneZ(p[3 * s + 2]));
                v[i] = new GroundVertex
                {
                    Position = position,
                    Nx = Snorm(n[3 * s]), Ny = Snorm(n[3 * s + 1]), Nz = Snorm((float)Units.SceneDirZ(n[3 * s + 2])),
                    Snow = (half)snow[s],
                    Glacier = (half)(glacier != null ? glacier[s] : 0),
                    Shelter = (half)(shelter != null ? shelter[s] : 0),
                    OwnCover = (half)(ownCover != null ? ownCover[s] : outcrops ? 1 : 0),
                };
                if (groom != null) v[i].Groom = new float4(groom[4 * s], groom[4 * s + 1], groom[4 * s + 2], groom[4 * s + 3]);
                min = math.min(min, position);
                max = math.max(max, position);
            }
            part.Bounds = new Bounds((min + max) / 2, max - min);
            if (count <= ushort.MaxValue)
            {
                var idx = part.Indices16 = ArrayPool<ushort>.Shared.Rent(triangleCount);
                for (var t = 0; t < triangleCount; t += 3)
                {
                    idx[t] = (ushort)triangles[t]; idx[t + 1] = (ushort)triangles[t + 2]; idx[t + 2] = (ushort)triangles[t + 1];
                }
            }
            else
            {
                var idx = part.Indices32 = ArrayPool<int>.Shared.Rent(triangleCount);
                for (var t = 0; t < triangleCount; t += 3)
                {
                    idx[t] = triangles[t]; idx[t + 1] = triangles[t + 2]; idx[t + 2] = triangles[t + 1];
                }
            }
            return part;
        }

        /// <summary>A copy of a sim index list with every triangle reversed, for the mirrored scene.</summary>
        public static int[] Flip(int[] triangles)
        {
            var flipped = new int[triangles.Length];
            for (var t = 0; t < triangles.Length; t += 3)
            {
                flipped[t] = triangles[t];
                flipped[t + 1] = triangles[t + 2];
                flipped[t + 2] = triangles[t + 1];
            }
            return flipped;
        }

        /// <summary>
        /// Uploads a part (main thread) into <paramref name="mesh"/>, or a new one, and releases the part's buffers.
        /// A mesh that will never be rewritten can drop its CPU copy (<paramref name="keepReadable"/> false).
        /// </summary>
        public static Mesh Upload(Part part, Mesh mesh = null, bool keepReadable = true)
        {
            if (mesh == null) mesh = new Mesh { name = part.Name };
            mesh.SetVertexBufferParams(part.VertexCount, Layout);
            mesh.SetVertexBufferData(part.Vertices, 0, 0, part.VertexCount, 0, Quiet);
            if (part.Indices16 != null)
            {
                mesh.SetIndexBufferParams(part.IndexCount, IndexFormat.UInt16);
                mesh.SetIndexBufferData(part.Indices16, 0, 0, part.IndexCount, Quiet);
            }
            else
            {
                mesh.SetIndexBufferParams(part.IndexCount, IndexFormat.UInt32);
                mesh.SetIndexBufferData(part.Indices32, 0, 0, part.IndexCount, Quiet);
            }
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, part.IndexCount) { bounds = part.Bounds, vertexCount = part.VertexCount }, Quiet);
            mesh.bounds = part.Bounds;
            if (!keepReadable) mesh.UploadMeshData(true);
            part.Release();
            return mesh;
        }

        public static GameObject Spawn(Transform parent, Mesh mesh, string name = null)
        {
            var go = new GameObject(name ?? mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = GroundMaterial.Shared;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return go;
        }
    }
}
