using System.Collections.Generic;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>One shared material per colour on Resources/Shaders/Solid.shader (SRP-batcher friendly).</summary>
    public static class SolidMaterials
    {
        static readonly Dictionary<Color, Material> materials = new();
        static Shader shader;

        public static Material Get(Color color)
        {
            if (materials.TryGetValue(color, out var m) && m != null) return m;
            if (shader == null) shader = Resources.Load<Shader>("Shaders/Solid");
            if (shader == null) Debug.LogError("[Ski] Missing shader Resources/Shaders/Solid.");
            m = new Material(shader) { name = "Solid " + ColorUtility.ToHtmlStringRGB(color) };
            m.SetColor("_Color", color);
            materials[color] = m;
            return m;
        }

        /// <summary>A primitive with no collider, drawn in <paramref name="color"/>.</summary>
        public static GameObject Primitive(PrimitiveType type, Color color, string name, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = Get(color);
            return go;
        }
    }
}
