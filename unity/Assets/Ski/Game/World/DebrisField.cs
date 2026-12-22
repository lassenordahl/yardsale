using System.Collections.Generic;
using Ski.Sim.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// debris.mjs debrisMeshes: sticks, brush and logs lying in the open snow, one instanced draw per painted variant,
    /// and a soft blue wash under each thrown away from the sun. The fine litter (playtest 2: twigs, sprigs, specks; a
    /// few triangles each) is drawn the same way, without the wash. Static: the matrices are worked out once and drawn
    /// every frame with no garbage.
    /// </summary>
    public sealed class DebrisField : MonoBehaviour
    {
        sealed class Set { public Mesh Mesh; public Matrix4x4[] Matrices; public RenderParams Params; }
        readonly List<Set> sets = new();

        public static DebrisField Create(Transform parent, List<Debris.Item> items)
        {
            var field = new GameObject("Debris").AddComponent<DebrisField>();
            field.transform.SetParent(parent, false);
            var bounds = new Bounds(Vector3.zero, Vector3.one * 100000);
            var scene = Matrix4x4.Scale(MountainMesh.SceneScale);
            var m = new double[12];
            Matrix4x4 Placed(in Debris.Item it, double yaw, double scale)
            {
                Debris.Place(it, yaw, scale, 1, m);
                var local = new Matrix4x4(
                    new Vector4((float)m[0], (float)m[4], (float)m[8], 0),
                    new Vector4((float)m[1], (float)m[5], (float)m[9], 0),
                    new Vector4((float)m[2], (float)m[6], (float)m[10], 0),
                    new Vector4((float)m[3], (float)m[7], (float)m[11], 1));
                return scene * local;
            }
            var paintParams = new RenderParams(PaintedMeshes.Material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds };
            for (var kind = 0; kind < Debris.Variants.Length; kind++)
                for (var v = 0; v < Debris.Variants[kind]; v++)
                {
                    var list = new List<Matrix4x4>();
                    foreach (var it in items)
                        if ((int)it.Kind == kind && it.Variant == v) list.Add(Placed(it, it.Yaw, it.Scale));
                    if (list.Count == 0) continue;
                    var batch = new PaintedMeshes.Batch { Name = "debris/" + kind + "/" + v };
                    batch.Add(Debris.Piece((Debris.Kind)kind, v), local: true);
                    field.sets.Add(new Set { Mesh = PaintedMeshes.Upload(batch), Matrices = list.ToArray(), Params = paintParams });
                }
            var washed = new List<Debris.Item>();
            foreach (var it in items) if (!it.Fine) washed.Add(it); // the fine litter is too small to throw one
            if (washed.Count > 0)
            {
                // The wash keeps its direction (yaw .46): only its size follows the piece.
                var shadows = new Matrix4x4[washed.Count];
                for (var k = 0; k < washed.Count; k++)
                    shadows[k] = Placed(washed[k], .46, washed[k].Scale * (washed[k].Kind == Debris.Kind.Log ? 1.5 : 1));
                var material = new Material(Resources.Load<Shader>("Shaders/Blob")) { name = "Debris shadow", enableInstancing = true };
                field.sets.Add(new Set
                {
                    Mesh = Blob(), Matrices = shadows,
                    Params = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds },
                });
            }
            return field;
        }

        /// <summary>The wash: a fan of ten triangles; uv.x is 0 at the centre and 1 at the rim.</summary>
        static Mesh Blob()
        {
            const int steps = 10;
            var pos = new Vector3[steps + 1];
            var uv = new Vector2[steps + 1];
            var idx = new int[steps * 3];
            for (var i = 0; i < steps; i++)
            {
                var a = 2 * Mathf.PI * i / steps;
                pos[1 + i] = new Vector3(.03f * Mathf.Cos(a) - .016f, 0, .017f * Mathf.Sin(a) + .008f);
                uv[1 + i] = new Vector2(1, 0);
                idx[3 * i] = 0; idx[3 * i + 1] = 1 + (i + 1) % steps; idx[3 * i + 2] = 1 + i;
            }
            return new Mesh { name = "Debris shadow", vertices = pos, uv = uv, triangles = idx };
        }

        void Update()
        {
            foreach (var s in sets)
                for (var start = 0; start < s.Matrices.Length; start += 1023)
                    Graphics.RenderMeshInstanced(s.Params, s.Mesh, 0, s.Matrices, Mathf.Min(1023, s.Matrices.Length - start), start);
        }
    }
}
