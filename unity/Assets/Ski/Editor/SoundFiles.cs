using UnityEditor;
using UnityEngine;

namespace Ski.Editor
{
    /// <summary>How the game's sounds (Game/Resources/Sounds) are imported: the short ones ready in memory, so that they play at
    /// once; the loops kept compressed.</summary>
    public sealed class SoundFiles : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Ski/Game/Resources/Sounds/")) return;
            var loop = assetPath.EndsWith("-loop.wav");
            var audio = (AudioImporter)assetImporter;
            audio.loadInBackground = false;
            var s = audio.defaultSampleSettings;
            s.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = .6f;
            s.preloadAudioData = true;
            audio.defaultSampleSettings = s;
        }
    }
}
