using System.Collections.Generic;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// three's RoundedBoxGeometry(w, l, d, segments, radius) in spirit: a box whose edges and corners are rounded to the
    /// radius, smooth normals on the rounding, and each face mapped 0..1 so the paint's ink line runs round its edge.
    /// </summary>
    public static class RoundedBox
    {
        static readonly Dictionary<(int, int, int, int), Mesh> Cache = new();
        static readonly Dictionary<(int, int, int, int), Mesh> Tapered = new();

        /// <summary>A box that narrows or widens along its length: its far end (+y) is <paramref name="taper"/> of its near one.</summary>
        public static Mesh Get(float w, float l, float d, int segments, float radius, float taper)
        {
            if (Mathf.Approximately(taper, 1)) return Get(w, l, d, segments, radius);
            var key = (Mathf.RoundToInt(w * 1000), Mathf.RoundToInt(l * 1000), Mathf.RoundToInt(d * 1000), Mathf.RoundToInt(radius * 10000) * 1000 + Mathf.RoundToInt(taper * 100) * 10 + segments);
            if (Tapered.TryGetValue(key, out var mesh)) return mesh;
            mesh = Build(w, l, d, segments, radius, taper);
            return Tapered[key] = mesh;
        }

        /// <summary>One mesh per size (millimetres), shared.</summary>
        public static Mesh Get(float w, float l, float d, int segments, float radius)
        {
            var key = (Mathf.RoundToInt(w * 1000), Mathf.RoundToInt(l * 1000), Mathf.RoundToInt(d * 1000), Mathf.RoundToInt(radius * 10000) * 10 + segments);
            if (Cache.TryGetValue(key, out var mesh)) return mesh;
            mesh = Build(w, l, d, segments, radius);
            Cache[key] = mesh;
            return mesh;
        }

        // Sample points along one axis of half-size h: the rounding at each end in `segments` steps, one flat span between.
        static float[] Axis(float h, float r, int segments)
        {
            var a = new float[2 * (segments + 1)];
            for (var k = 0; k <= segments; k++)
            {
                var t = Mathf.PI / 2 * (1 - (float)k / segments);
                a[k] = -(h - r) - r * Mathf.Sin(t);
                a[a.Length - 1 - k] = -a[k];
            }
            return a;
        }

        public static Mesh Build(float w, float l, float d, int segments, float radius, float taper = 1)
        {
            var half = new Vector3(w / 2, l / 2, d / 2);
            var r = Mathf.Min(radius, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.999f);
            var core = half - Vector3.one * r;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            // Each face: normal axis n, and the two in-plane axes u, v with u x v = n.
            (int n, int u, int v)[] faces = { (0, 2, 1), (1, 0, 2), (2, 1, 0) };
            foreach (var (n, u, v) in faces)
            {
                var au = Axis(half[u], r, segments);
                var av = Axis(half[v], r, segments);
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    var start = verts.Count;
                    for (var j = 0; j < av.Length; j++)
                    for (var i = 0; i < au.Length; i++)
                    {
                        var p = Vector3.zero;
                        p[n] = sign * half[n];
                        p[u] = au[i];
                        p[v] = av[j];
                        var c = new Vector3(Mathf.Clamp(p.x, -core.x, core.x), Mathf.Clamp(p.y, -core.y, core.y), Mathf.Clamp(p.z, -core.z, core.z));
                        var dir = (p - c).normalized;
                        verts.Add(c + dir * r);
                        normals.Add(dir);
                        var uu = (au[i] + half[u]) / (2 * half[u]);
                        var vv = (av[j] + half[v]) / (2 * half[v]);
                        uvs.Add(new Vector2(sign > 0 ? uu : 1 - uu, vv));
                    }
                    var cols = au.Length;
                    // Unity's front face: Cross(b - a, c - a) points out (as RecalculateNormals reads it). Every quad of a
                    // face turns the same way, so ask the flat one in the middle.
                    int mi = start + (av.Length / 2 - 1) * cols + cols / 2 - 1;
                    var outward = Vector3.zero;
                    outward[n] = sign;
                    var front = Vector3.Dot(Vector3.Cross(verts[mi + 1] - verts[mi], verts[mi + cols] - verts[mi]), outward) >= 0;
                    for (var j = 0; j < av.Length - 1; j++)
                    for (var i = 0; i < cols - 1; i++)
                    {
                        int a = start + j * cols + i, b = a + 1, c2 = a + cols, e = c2 + 1;
                        if (front) { tris.Add(a); tris.Add(b); tris.Add(c2); tris.Add(b); tris.Add(e); tris.Add(c2); }
                        else { tris.Add(a); tris.Add(c2); tris.Add(b); tris.Add(b); tris.Add(c2); tris.Add(e); }
                    }
                }
            }
            var mesh = new Mesh { name = $"RoundedBox {w:0.###}x{l:0.###}x{d:0.###}" };
            if (taper != 1)
                for (var i = 0; i < verts.Count; i++)
                {
                    var p = verts[i];
                    var k = Mathf.Lerp(1, taper, p.y / l + .5f);
                    verts[i] = new Vector3(p.x * k, p.y, p.z * k);
                }
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
