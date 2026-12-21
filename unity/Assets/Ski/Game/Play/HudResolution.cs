using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Ski.Game
{
    /// <summary>
    /// view.js pace and resize, on URP: the picture is drawn at most 1500 pixels on its long side, and with fewer
    /// pixels still while frames keep arriving late (<see cref="ShellPace"/>), through the pipeline asset's render
    /// scale. Captures and play tests draw at full scale (<c>-ski-adaptive</c> paces a capture too; <c>-ski-full-res</c>
    /// turns pacing off in play). The asset's own value is put back on exit.
    /// </summary>
    public sealed class HudResolution : MonoBehaviour
    {
        public SkiGame Game;
        public readonly ShellPace Pace = new();
        /// <summary>The render scale now asked of the pipeline.</summary>
        public float Scale { get; private set; } = 1;

        UniversalRenderPipelineAsset asset;
        float original;
        int width, height;
        bool fullRes;

        void OnEnable()
        {
            asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != null) original = asset.renderScale;
            // Captures (perf traces included) draw every pixel unless asked, so they compare across machines and slices.
            fullRes = LaunchArgs.Has("-ski-full-res") || (ShotCapture.Requested && !LaunchArgs.Has("-ski-adaptive"));
        }

        void OnDisable()
        {
            if (asset != null) asset.renderScale = original;
        }

        void Update()
        {
            if (asset == null || Game == null || !Game.Ready) return;
            var paced = Game.FixedDt <= 0 && !fullRes;
            var changed = paced && Pace.Frame(Time.realtimeSinceStartupAsDouble * 1000);
            if (!changed && Screen.width == width && Screen.height == height && (paced || Scale == 1)) return;
            width = Screen.width;
            height = Screen.height;
            Scale = paced ? Mathf.Clamp((float)(Pace.Scale * ShellPace.PixelCap(width, height)), 0.1f, 1f) : 1f;
            if (!Mathf.Approximately(asset.renderScale, Scale)) asset.renderScale = Scale;
        }
    }
}
