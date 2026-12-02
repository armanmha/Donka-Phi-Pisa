using UnityEditor;

namespace DonkaPhiPisa.Health.EditorTools
{
    /// <summary>
    /// Import settings for HUD images in Assets/SourceFiles/Resources/HUD:
    /// GUI texture type (no resizing to power-of-two sizes, no mipmaps, no blur),
    /// with transparent edges kept clean. Without this, Unity would squash the paddle images.
    /// </summary>
    public class HudTextureImporter : AssetPostprocessor
    {
        private const string HudFolder = "Assets/SourceFiles/Resources/HUD";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(HudFolder)) return;
            Apply((TextureImporter)assetImporter);
        }

        /// <summary>Sets the HUD import settings on one texture (doesn't reimport it).</summary>
        private static void Apply(TextureImporter importer)
        {
            importer.textureType = TextureImporterType.GUI;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            importer.filterMode = UnityEngine.FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }

        /// <summary>Re-applies the settings in case the images were imported before this script compiled.</summary>
        public static void ReimportHudTextures()
        {
            if (!AssetDatabase.IsValidFolder(HudFolder)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { HudFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.GUI)
                {
                    Apply(importer);
                    importer.SaveAndReimport();
                }
            }
        }
    }
}
