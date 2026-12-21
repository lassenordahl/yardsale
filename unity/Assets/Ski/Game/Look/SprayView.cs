using Ski.Sim.Look;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Draws a <see cref="Spray"/> pool (spray.mjs's points): its three float arrays go up to the GPU as they are, only
    /// the slots in use and only on a frame they changed, and one instanced draw makes a camera-facing square of each.
    /// Allocation-free per frame.
    /// </summary>
    public sealed class SprayView : MonoBehaviour
    {
        static readonly int PosId = Shader.PropertyToID("_SprayPos"), InfoId = Shader.PropertyToID("_SprayInfo"), TintId = Shader.PropertyToID("_SprayTint");

        Spray spray;
        GraphicsBuffer pos, info, tint;
        RenderParams rp;
        int uploaded = -1;

        /// <summary>queue: render queue; the shade under a cloud goes in before the snow in the air (the web's order 2 and 3).</summary>
        public static SprayView Create(Transform parent, Spray spray, int queue, string name)
        {
            var view = new GameObject(name).AddComponent<SprayView>();
            view.transform.SetParent(parent, false);
            view.spray = spray;
            view.pos = new GraphicsBuffer(GraphicsBuffer.Target.Structured, spray.Max * 3, 4);
            view.info = new GraphicsBuffer(GraphicsBuffer.Target.Structured, spray.Max * 4, 4);
            view.tint = new GraphicsBuffer(GraphicsBuffer.Target.Structured, spray.Max * 2, 4);
            var material = new Material(Resources.Load<Shader>("Shaders/Spray")) { name = name, renderQueue = queue };
            var block = new MaterialPropertyBlock();
            block.SetBuffer(PosId, view.pos);
            block.SetBuffer(InfoId, view.info);
            block.SetBuffer(TintId, view.tint);
            view.rp = new RenderParams(material)
            {
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000), matProps = block,
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false,
            };
            return view;
        }

        void LateUpdate()
        {
            if (spray.Count == 0 || spray.Used == 0) return;
            if (uploaded != spray.Version)
            {
                uploaded = spray.Version;
                var used = spray.Used;
                pos.SetData(spray.Pos, 0, 0, used * 3);
                info.SetData(spray.Info, 0, 0, used * 4);
                tint.SetData(spray.Tint, 0, 0, used * 2);
            }
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, spray.Used);
        }

        void OnDestroy()
        {
            pos?.Release();
            info?.Release();
            tint?.Release();
        }
    }
}
