using UnityEditor;
using UnityEngine;

namespace Ski.Editor
{
    /// <summary>How the shell's painted pictures (Game/Resources/UI, made by tools/assets) are imported: at their own
    /// size, their edges clean, mipped where they are drawn small, compressed for the phone.</summary>
    public sealed class UiPictures : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            var t = (TextureImporter)assetImporter;
            if (assetPath.EndsWith("/Textures/RockStrokes.png"))
            {
                // Amounts, not colours: where the brush's paint lands and how thick (RockPaint.hlsl).
                t.sRGBTexture = false;
                t.alphaSource = TextureImporterAlphaSource.None;
                t.wrapMode = TextureWrapMode.Clamp;
                t.filterMode = FilterMode.Trilinear;
                t.mipmapEnabled = true;
                t.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "iPhone", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_5x5 });
                return;
            }
            if (!assetPath.Contains("/Ski/Game/Resources/UI/")) return;
            var map = assetPath.Contains("/Map/");
            t.npotScale = TextureImporterNPOTScale.None;
            t.alphaIsTransparency = !map;
            t.mipmapEnabled = !map;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = map ? FilterMode.Bilinear : FilterMode.Trilinear;
            t.maxTextureSize = 2048;
            t.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "iPhone", overridden = true, maxTextureSize = 2048,
                format = map ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_5x5,
            });
        }
    }
}
