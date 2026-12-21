using UnityEngine;

namespace Ski.Game
{
    /// <summary>The one ground material (Resources/Shaders/Ground.shader), shared by the core chunks and the tiles.</summary>
    public static class GroundMaterial
    {
        static Material material;

        public static Material Shared
        {
            get
            {
                if (material != null) return material;
                var shader = Resources.Load<Shader>("Shaders/Ground");
                if (shader == null) Debug.LogError("[Ski] Missing shader Resources/Shaders/Ground.");
                material = new Material(shader) { name = "Ground", enableInstancing = false };
                return material;
            }
        }
    }
}
