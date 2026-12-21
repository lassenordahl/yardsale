using System;
using Ski.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// Turns sim-frame ground arrays (mountain units: positions, normals, snow) into Unity meshes in scene metres.
    /// The z mirror in <see cref="Units"/> turns three.js's counter-clockwise front faces into faces that point the
    /// other way, so each triangle's last two corners are swapped here (<see cref="Flip"/>).
    /// </summary>
    public static class GroundMeshes
    {
        /// <summary>Scene-ready vertex arrays for part of a sim mesh; built off the main thread.</summary>
        public sealed class Part
        {
            public Vector3[] Vertices, Normals;
            public Vector2[] Snow;
            public int[] Indices;
            public Bounds Bounds;
            public string Name;
        }

        /// <summary>Converts vertices <paramref name="map"/> (sim indices, in order) and the triangles over them.</summary>
        public static Part Convert(string name, float[] p, float[] n, float[] snow, int[] map, int[] triangles)
        {
            var count = map.Length;
            var part = new Part { Name = name, Vertices = new Vector3[count], Normals = new Vector3[count], Snow = new Vector2[count], Indices = Flip(triangles) };
            Vector3 min = new(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
            for (var i = 0; i < count; i++)
            {
                var s = map[i];
                var v = new Vector3(Units.SceneX(p[3 * s]), Units.SceneY(p[3 * s + 1]), Units.SceneZ(p[3 * s + 2]));
                part.Vertices[i] = v;
                part.Normals[i] = new Vector3(n[3 * s], n[3 * s + 1], Units.SceneDirZ(n[3 * s + 2]));
                part.Snow[i] = new Vector2(snow[s], 0);
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
            part.Bounds = new Bounds((min + max) / 2, max - min);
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

        /// <summary>Uploads a part (main thread).</summary>
        public static Mesh Upload(Part part)
        {
            var mesh = new Mesh { name = part.Name };
            mesh.indexFormat = part.Vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(part.Vertices);
            mesh.SetNormals(part.Normals);
            mesh.SetUVs(0, part.Snow);
            mesh.SetIndices(part.Indices, MeshTopology.Triangles, 0, false);
            mesh.bounds = part.Bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        public static GameObject Spawn(Transform parent, Mesh mesh)
        {
            var go = new GameObject(mesh.name);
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
