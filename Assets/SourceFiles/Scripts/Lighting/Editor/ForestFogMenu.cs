using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Lighting.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Lighting > Apply Forest Fog: thick, dark fog for the forest maps (Forest1 etc.).
    /// Sets the open scene's fog, and swaps its sky for "Fog Sky", a sky that is exactly the fog's colour, so
    /// distant trees and mountains disappear into the fog instead of showing as outlines against a darker sky.
    /// Open the scene (not in Play mode), run it, then save. Safe to run again: change the values below to retune.
    /// </summary>
    public static class ForestFogMenu
    {
        private const string FogSkyPath = "Assets/SourceFiles/Materials/Environment/Fog Sky.mat";

        // the look, in one place
        private static readonly Color FogColor = new Color(0.17f, 0.18f, 0.21f); // misty, slightly cold grey
        // exponential squared: clear up close, then a wall. ~20 m still easy to see, ~35 m faint, ~50 m gone
        // (so the mountains stay hidden). Lower the density to see further, raise it to close in.
        private const FogMode Mode = FogMode.ExponentialSquared;
        private const float FogDensity = 0.045f;

        /// <summary>The menu item: turns on the fog with the values above and sets the sky to "Fog Sky" (undoable).</summary>
        [MenuItem("Tools/Donka Phi Pisa/Lighting/Apply Forest Fog", priority = 10)]
        public static void ApplyForestFog()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Lighting] Leave Play mode first: changes made during Play are thrown away when it stops.");
                return;
            }

            Material fogSky = AssetDatabase.LoadAssetAtPath<Material>(FogSkyPath);
            if (fogSky == null)
            {
                Debug.LogError($"[Lighting] Couldn't find {FogSkyPath}.");
                return;
            }

            var settingsMethod = typeof(RenderSettings).GetMethod("GetRenderSettings",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (settingsMethod != null && settingsMethod.Invoke(null, null) is Object settings)
                Undo.RecordObject(settings, "Apply Forest Fog");

            RenderSettings.fog = true;
            RenderSettings.fogMode = Mode;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = FogDensity;
            RenderSettings.skybox = fogSky;
            DynamicGI.UpdateEnvironment();

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Lighting] Forest fog applied. Save the scene (Cmd/Ctrl+S). " +
                      "Retune in Window > Rendering > Lighting > Environment, or the values in ForestFogMenu.cs.");
        }
    }
}
