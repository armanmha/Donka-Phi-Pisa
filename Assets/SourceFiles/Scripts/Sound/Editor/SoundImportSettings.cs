using System.IO;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Sound.EditorTools
{
    /// <summary>
    /// Import settings for sounds in Assets/SourceFiles/SoundFX/Ambience, /Flashlight and /Damage, and the van, Paddle
    /// Tree, altar, footstep and voice sounds in Resources/Sounds.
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
            // the van, the Paddle Tree and the altar (SoundBank loads these by name)
            "Assets/SourceFiles/Resources/Sounds/Van",
            "Assets/SourceFiles/Resources/Sounds/Tree",
            "Assets/SourceFiles/Resources/Sounds/Altar",
            "Assets/SourceFiles/Resources/Sounds/Shop",
            "Assets/SourceFiles/Resources/Sounds/Footsteps", // player, frat brother and Wendigo steps (Footsteps)
            "Assets/SourceFiles/Resources/Sounds/Voice", // emote and frat brother voice lines (VoiceLines)
        };

        // bigger than this on disk = a long track worth streaming (a stereo OGG is ~1.3 MB a minute)
        private const long StreamAboveBytes = 400_000;

        /// <summary>Unity calls this as each sound is imported: applies the settings above to sounds in our folders only.</summary>
        private void OnPreprocessAudio()
        {
            bool ours = false;
            foreach (string folder in Folders)
                if (assetPath.StartsWith(folder)) { ours = true; break; }
            if (!ours) return;

            AudioImporter importer = (AudioImporter)assetImporter;
            long bytes = new FileInfo(assetPath).Length;
            // a WAV is about ten times the size of an OGG for the same length
            bool longTrack = bytes > (assetPath.EndsWith(".wav") ? StreamAboveBytes * 3 : StreamAboveBytes);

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
