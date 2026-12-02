using System.IO;
using DonkaPhiPisa.Levels;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Editor
{
    /// <summary>Makes / fills Resources/Ending/EndingAssets (the title screen's fonts, the Rake's lurk) on its own.</summary>
    [InitializeOnLoad]
    public static class EndingAssetsSetup
    {
        private const string AssetPath = "Assets/SourceFiles/Resources/Ending/EndingAssets.asset";
        private const string Fonts = "Assets/SourceFiles/TitleScreen/UI/Fonts/";
        private const string Lurk = "Assets/SourceFiles/Characters/Monsters/Rake/Sounds/RakeLurk.mp3";

        static EndingAssetsSetup() => EditorApplication.delayCall += Fill;

        [MenuItem("Tools/Donka Phi Pisa/Ending/Set Up Ending Assets", priority = 40)]
        public static void Fill()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var asset = AssetDatabase.LoadAssetAtPath<EndingAssets>(AssetPath);
            bool made = false;
            if (asset == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
                asset = ScriptableObject.CreateInstance<EndingAssets>();
                AssetDatabase.CreateAsset(asset, AssetPath);
                made = true;
            }
            bool changed = made;
            if (asset.camcorderFont == null) { asset.camcorderFont = AssetDatabase.LoadAssetAtPath<Font>(Fonts + "VT323-Regular.ttf"); changed |= asset.camcorderFont != null; }
            if (asset.titleFont == null) { asset.titleFont = AssetDatabase.LoadAssetAtPath<Font>(Fonts + "Bloodseeker-Demo.ttf"); changed |= asset.titleFont != null; }
            if (asset.lurkSound == null) { asset.lurkSound = AssetDatabase.LoadAssetAtPath<AudioClip>(Lurk); changed |= asset.lurkSound != null; }
            if (!changed) return;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ending] Ending assets set up (title screen fonts, the Rake's lurk): " + AssetPath);
        }

        [MenuItem("Tools/Donka Phi Pisa/Ending/Flip Snapshots (if upside down)", priority = 41)]
        private static void ToggleFlip()
        {
            var asset = AssetDatabase.LoadAssetAtPath<EndingAssets>(AssetPath);
            if (asset == null) { Fill(); asset = AssetDatabase.LoadAssetAtPath<EndingAssets>(AssetPath); }
            if (asset == null) return;
            asset.invertFootageFlip = !asset.invertFootageFlip;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ending] Snapshots flipped " + (asset.invertFootageFlip ? "the other way." : "back to normal."));
        }
    }
}
