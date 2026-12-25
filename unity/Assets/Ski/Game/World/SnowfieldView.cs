using Ski.Sim.Snow;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// snowfield.mjs flush: the window of the skier's tracks on the GPU, a wrapping RGBA8 texture the ground shader
    /// reads as _TrackMap with _TrackFrame (window centre x, z, half-width, units per texel) and _TrackInfo (texels
    /// across, metres per unit). Changed rows go up through one 128² staging texture and a GPU copy into their slot,
    /// so a frame's upload is a few small copies, never the whole window.
    /// </summary>
    public sealed class SnowfieldView : MonoBehaviour
    {
        static readonly int MapId = Shader.PropertyToID("_TrackMap");
        static readonly int FrameId = Shader.PropertyToID("_TrackFrame");
        static readonly int InfoId = Shader.PropertyToID("_TrackInfo");

        public Snowfield Field;
        Texture2D window, staging, blank;
        Snowfield.Upload upload;

        public static SnowfieldView Create(Transform parent, Snowfield field)
        {
            var view = new GameObject("Snowfield").AddComponent<SnowfieldView>();
            view.transform.SetParent(parent, false);
            view.Field = field;
            var size = field.Size;
            view.window = new Texture2D(size, size, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.DontInitializePixels)
            {
                name = "Snowfield window", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear,
            };
            view.staging = new Texture2D(Snowfield.Tile, Snowfield.Tile, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None) { name = "Snowfield staging" };
            view.blank = new Texture2D(Snowfield.Tile, Snowfield.Tile, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None) { name = "Snowfield blank" };
            view.blank.SetPixelData(Snowfield.Blank, 0);
            view.blank.Apply(false, true);
            view.upload = view.Upload;
            // Every slot starts as untouched snow.
            for (var slot = 0; slot < field.W * field.W; slot++) view.Upload(slot, null, 0, Snowfield.Tile);
            Shader.SetGlobalTexture(MapId, view.window);
            return view;
        }

        void Upload(int slot, byte[] data, int y0, int rows)
        {
            // Untouched snow is on the GPU already: moving the window wipes a row of slots at once.
            if (data != null)
            {
                staging.SetPixelData(data, 0);
                staging.Apply(false, false);
            }
            int sx = slot % Field.W * Snowfield.Tile, sy = slot / Field.W * Snowfield.Tile;
            Graphics.CopyTexture(data != null ? staging : blank, 0, 0, 0, y0, Snowfield.Tile, rows, window, 0, 0, sx, sy + y0);
        }

        void LateUpdate()
        {
            if (Field == null) return;
            Field.Flush(upload);
            Shader.SetGlobalVector(FrameId, new Vector4((float)Field.FrameX, (float)Field.FrameZ, (float)Field.FrameHalf, (float)Field.FrameTexel));
            Shader.SetGlobalVector(InfoId, new Vector4(Field.Size, (float)(1 / Field.Metre), 0, 0));
        }

        void OnDestroy()
        {
            if (window != null) Destroy(window);
            if (staging != null) Destroy(staging);
            if (blank != null) Destroy(blank);
            Field?.Shared?.Dispose();
        }
    }
}
