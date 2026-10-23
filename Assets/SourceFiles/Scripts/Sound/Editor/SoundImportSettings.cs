using System.IO;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Sound.EditorTools
{
    /// <summary>
    /// Import settings for sounds in Assets/SourceFiles/SoundFX/Ambience, /Flashlight and /Damage.
    /// The ambience tracks are minutes long; without this, Unity would hold each one
    /// uncompressed in memory (tens of MB each), even though the files themselves are small OGGs.
    ///  - everything: Vorbis-compressed at 44.1 kHz
    ///  - long files: streamed from disk instead of loaded into memory
    ///  - short files: kept compressed in memory so they play instantly
    /// </summary>
    public class SoundImportSettings : AssetPostprocessor
    {
        private static readonly string[] Folders =
        {
            "Assets/SourceFiles/SoundFX/Ambience",
            "Assets/SourceFiles/SoundFX/Flashlight",
            "Assets/SourceFiles/SoundFX/Damage",
        };

        // bigger than this on disk = a long track worth streaming (a stereo OGG is ~1.3 MB a minute)
        private const long StreamAboveBytes = 400_000;

        private void OnPreprocessAudio()
        {
            bool ours = false;
            foreach (string folder in Folders)
                if (assetPath.StartsWith(folder)) { ours = true; break; }
            if (!ours) return;

            AudioImporter importer = (AudioImporter)assetImporter;
            long bytes = new FileInfo(assetPath).Length;
            bool longTrack = bytes > StreamAboveBytes;

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = longTrack ? 0.6f : 0.8f;
            settings.loadType = longTrack ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
            settings.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            settings.sampleRateOverride = 44100;
            importer.defaultSampleSettings = settings;

            importer.loadInBackground = longTrack;
        }
    }
}
