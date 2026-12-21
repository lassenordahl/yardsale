using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>The scene's fixed furniture: one camera and the sun. Later milestones hang the world off it.</summary>
    public static class Stage
    {
        static readonly int SkiKey = Shader.PropertyToID("_SkiKey"), SkiSky = Shader.PropertyToID("_SkiSky"), SkiGround = Shader.PropertyToID("_SkiGround");

        /// <summary>The key and hemisphere lights as three has them (sRGB hex, intensity), for the toon paint.</summary>
        public static void SetToonLight(Color key, float keyIntensity, Color sky, Color ground, float hemiIntensity)
        {
            Shader.SetGlobalVector(SkiKey, (Vector4)(key.linear * keyIntensity));
            Shader.SetGlobalVector(SkiSky, (Vector4)(sky.linear * hemiIntensity));
            Shader.SetGlobalVector(SkiGround, (Vector4)(ground.linear * hemiIntensity));
        }

        public static Camera Camera { get; private set; }
        public static Light Sun { get; private set; }

        public static void Build()
        {
            if (Camera != null) return;
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(0xce, 0xdd, 0xef, 0xff);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 8000;
            camera.transform.SetPositionAndRotation(new Vector3(0, 40, -80), Quaternion.Euler(20, 0, 0));
            Camera = camera;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            // world.mjs: the key light from (.9, .81, -.44), z mirrored into the scene.
            sun.transform.rotation = Quaternion.LookRotation(-new Vector3(0.9f, 0.81f, 0.44f).normalized);
            // ... and its colours for the toon paint: key 0xfff3de x 2.16, hemisphere 0xe0efff over 0x9bb7d7 x 1.65 (linear).
            SetToonLight(new Color32(0xff, 0xf3, 0xde, 0xff), 2.16f, new Color32(0xe0, 0xef, 0xff, 0xff), new Color32(0x9b, 0xb7, 0xd7, 0xff), 1.65f);
            Sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.58f);
        }
    }
}
