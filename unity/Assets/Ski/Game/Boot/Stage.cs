using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>The scene's fixed furniture: one camera and the sun. Later milestones hang the world off it.</summary>
    public static class Stage
    {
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
            sun.transform.rotation = Quaternion.Euler(40, -30, 0);
            Sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.58f);
        }
    }
}
