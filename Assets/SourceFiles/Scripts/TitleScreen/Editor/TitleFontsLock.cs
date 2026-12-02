using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Title Screen > Lock Menu Fonts (Static).
    ///
    /// The menu fonts (Bloodseeker SDF, VT323 SDF) were "dynamic": TextMesh Pro added each new character to them as
    /// text drew it and re-saved the font files, so they showed up as changed in git all the time (and blocked
    /// switching branches). This fills each one once with every character the menus use (all keyboard characters,
    /// accented letters for player and lobby names, and the menus' symbols) and makes it static, so nothing rewrites
    /// it any more. Run it again only if a menu starts using a new symbol (add it to <see cref="Extra"/> first).
    /// </summary>
    public static class TitleFontsLock
    {
        private static readonly string[] FontPaths =
        {
            "Assets/SourceFiles/TitleScreen/UI/Fonts/Bloodseeker SDF.asset",
            "Assets/SourceFiles/TitleScreen/UI/Fonts/VT323 SDF.asset",
        };

        /// <summary>Symbols the menus use, plus a few common ones.</summary>
        private const string Extra = "▶◀●°…ΔΦΠ←↑→↓" +
                                     "–—‘’“”•×​";

        /// <summary>Rebuilds each menu font with exactly the character set above, then switches it to static and saves it.</summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Lock Menu Fonts (Static)", priority = 45)]
        public static void Lock()
        {
            var characters = new StringBuilder();
            for (int c = 32; c <= 126; c++) characters.Append((char)c);  // every keyboard character
            for (int c = 160; c <= 255; c++) characters.Append((char)c); // accented letters
            characters.Append(Extra);

            foreach (string path in FontPaths)
            {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (font == null)
                {
                    Debug.LogWarning($"[Fonts] Couldn't load {path}.");
                    continue;
                }

                // rebuild the atlas from scratch with exactly this set, then stop it growing
                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                font.ClearFontAssetData(true);
                font.TryAddCharacters(characters.ToString(), out string missing);
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                EditorUtility.SetDirty(font);

                Debug.Log($"[Fonts] {font.name}: locked with {font.characterTable.Count} characters" +
                          (string.IsNullOrEmpty(missing) ? "." : $" (the font file itself doesn't have: {missing.Trim()} — they fall back to the other font)."));
            }
            AssetDatabase.SaveAssets();
        }
    }
}
