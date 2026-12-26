using Ski.Sim.Look;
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

        static readonly int SkiWash = Shader.PropertyToID("_SkiWash"), SkiLamps = Shader.PropertyToID("_SkiLamps");

        /// <summary>
        /// The hour the mountain is shown at (lights.mjs, view.js). The sun does not move, as on the web: an hour is the
        /// wash over the finished frame and how far up the lamps are. Starts at sunrise, or at the hour last chosen,
        /// or at <c>-ski-time &lt;hour&gt;</c>.
        /// </summary>
        public static TimeOfDay Time { get; private set; } = new();

        /// <summary>The Time slider: show the mountain at an hour (0 to 24); kept across launches.</summary>
        public static void SetHour(double hour)
        {
            Time.Choose(hour);
            ApplyTime();
            SkiPrefs.SaveTime(Time.Hour);
        }

        /// <summary>N: night, and back to the daytime hour last chosen.</summary>
        public static void ToggleNight()
        {
            Time.ToggleNight();
            ApplyTime();
            SkiPrefs.SaveTime(Time.Hour);
        }

        /// <summary>Hand the hour to the shaders: the wash (decoded to linear, see Wash.shader) and the lamps.</summary>
        static void ApplyTime()
        {
            Shader.SetGlobalVector(SkiWash, new Vector4(Mathf.GammaToLinearSpace((float)Time.R), Mathf.GammaToLinearSpace((float)Time.G), Mathf.GammaToLinearSpace((float)Time.B), 1));
            Shader.SetGlobalFloat(SkiLamps, (float)Time.Lamps);
        }

        /// <summary>Draws the wash over the whole frame whenever there is one.</summary>
        sealed class WashPass : MonoBehaviour
        {
            RenderParams rp;

            void Awake() => rp = new RenderParams(new Material(Resources.Load<Shader>("Shaders/Wash")) { name = "Wash" })
            {
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 1000000), camera = GetComponent<Camera>(),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };

            void Update()
            {
                if (Time.NightShows) Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 3);
            }
        }

        public static void Build()
        {
            if (Camera != null) return;
            Shader.SetGlobalTexture("_RockStrokes", Resources.Load<Texture2D>("Textures/RockStrokes")); // the brush of RockPaint.hlsl
            Shader.SetGlobalFloat("_RockPlain", LaunchArgs.Has("-ski-rock-plain") ? 1 : 0);
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.gameObject.AddComponent<AudioListener>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(0xce, 0xdd, 0xef, 0xff);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 8000;
            camera.transform.SetPositionAndRotation(new Vector3(0, 40, -80), Quaternion.Euler(20, 0, 0));
            Camera = camera;
            var hour = LaunchArgs.Float("-ski-time", LaunchArgs.Float("-ski-hour", ShotCapture.Requested ? (float)TimeOfDay.Sunrise : (float)SkiPrefs.LoadTime(TimeOfDay.Sunrise)));
            Time = new TimeOfDay(hour >= 0 && hour <= 24 ? hour : TimeOfDay.Sunrise);
            ApplyTime();
            camera.gameObject.AddComponent<WashPass>();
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
