using System.Collections.Generic;
using Ski.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// A mesh kept in mountain units, drawn under a transform that mirrors and scales it into the scene (the one place
    /// besides <see cref="Units"/> that knows the conversion: it is the same one). Shaders on such meshes read the
    /// object-space normal as the mountain's own and light in the web game's frame.
    /// </summary>
    public static class MountainMesh
    {
        public static readonly Vector3 SceneScale = new((float)(1 / Units.Metre), (float)(1 / Units.Metre), (float)(-1 / Units.Metre));

        public static Mesh Build(string name, List<float> pos, List<int> indices, List<float> uv0 = null, List<float> uv1 = null, bool normals = true)
        {
            var n = pos.Count / 3;
            var v = new Vector3[n];
            for (var i = 0; i < n; i++) v[i] = new Vector3(pos[3 * i], pos[3 * i + 1], pos[3 * i + 2]);
            var mesh = new Mesh { name = name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v);
            if (uv0 != null) mesh.SetUVs(0, Pairs(uv0));
            if (uv1 != null) mesh.SetUVs(1, Pairs(uv1));
            mesh.SetTriangles(indices, 0, true);
            if (normals) RecalculateThreeNormals(mesh, v, indices);
            return mesh;
        }

        static Vector2[] Pairs(List<float> list)
        {
            var r = new Vector2[list.Count / 2];
            for (var i = 0; i < r.Length; i++) r[i] = new Vector2(list[2 * i], list[2 * i + 1]);
            return r;
        }

        /// <summary>three's computeVertexNormals (area-weighted face normals summed per vertex), in the mountain frame.</summary>
        static void RecalculateThreeNormals(Mesh mesh, Vector3[] v, List<int> idx)
        {
            var n = new Vector3[v.Length];
            for (var t = 0; t + 2 < idx.Count; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                var face = Vector3.Cross(v[c] - v[b], v[a] - v[b]);
                n[a] += face; n[b] += face; n[c] += face;
            }
            for (var i = 0; i < n.Length; i++) n[i] = n[i].sqrMagnitude > 0 ? n[i].normalized : Vector3.up;
            mesh.normals = n;
        }

        public static GameObject Spawn(Transform parent, Mesh mesh, Material material, bool shadows = false)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = SceneScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
    }
}
