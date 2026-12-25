using System.Collections.Generic;
using Ski.Sim.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// The crags (beyond the web game) in the scene: their faceted mesh cut into a few static batches by area, kept in
    /// mountain units under the mirroring transform (<see cref="MountainMesh"/>), drawn with Rock.shader, which paints
    /// each plane with a brush. A handful of draws; nothing moves, nothing is made a frame.
    /// </summary>
    public static class CragField
    {
        const double Area = 16;

        static Material material;

        public static void Create(Transform parent, Crags.Mesh crags)
        {
            if (material == null)
            {
                var shader = Resources.Load<Shader>("Shaders/Rock");
                if (shader == null) { Debug.LogError("[Ski] Missing shader Resources/Shaders/Rock."); return; }
                material = new Material(shader) { name = "Crags" };
            }
            var root = new GameObject("Crags").transform;
            root.SetParent(parent, false);
            var buckets = new Dictionary<(int, int), List<int>>();
            for (var t = 0; t < crags.Count; t += 3)
            {
                // A piece's triangles all go to the batch under their first vertex's area (they are small next to it).
                var key = ((int)System.Math.Floor(crags.Pos[3 * t] / Area), (int)System.Math.Floor(crags.Pos[3 * t + 2] / Area));
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<int>();
                list.Add(t);
            }
            foreach (var pair in buckets)
            {
                var tris = pair.Value;
                var n = tris.Count * 3;
                var v = new Vector3[n];
                var nrm = new Vector3[n];
                var attr = new Vector4[n];
                var edge = new Vector2[n];
                var idx = new int[n];
                var k = 0;
                foreach (var t in tris)
                    for (var e = 0; e < 3; e++, k++)
                    {
                        var i = t + e;
                        v[k] = new Vector3(crags.Pos[3 * i], crags.Pos[3 * i + 1], crags.Pos[3 * i + 2]);
                        nrm[k] = new Vector3(crags.Nrm[3 * i], crags.Nrm[3 * i + 1], crags.Nrm[3 * i + 2]);
                        attr[k] = new Vector4(crags.Attr[4 * i], crags.Attr[4 * i + 1], crags.Attr[4 * i + 2], crags.Attr[4 * i + 3]);
                        edge[k] = new Vector2(crags.Edge[i], 0);
                        idx[k] = k;
                    }
                var mesh = new Mesh { name = $"Crags {pair.Key.Item1},{pair.Key.Item2}", indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(v);
                mesh.SetNormals(nrm);
                mesh.SetUVs(0, attr);
                mesh.SetUVs(1, edge);
                mesh.SetTriangles(idx, 0, true);
                mesh.UploadMeshData(true);
                var go = MountainMesh.Spawn(root, mesh, material, shadows: true);
                go.GetComponent<MeshRenderer>().receiveShadows = true;
            }
        }
    }
}
