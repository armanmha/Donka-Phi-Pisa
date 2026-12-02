using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Lighting.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Lighting > Add Ambient Light Settings To Open Scene.
    /// Adds (or selects) the scene's AmbientLightSettings so the small light around each player can be tuned
    /// for this map. Not needed for the light to work: without it the defaults are used.
    /// </summary>
    public static class AmbientLightMenu
    {
        /// <summary>The menu item: selects the scene's AmbientLightSettings if it has one, otherwise adds one (undoable).</summary>
        [MenuItem("Tools/Donka Phi Pisa/Lighting/Add Ambient Light Settings To Open Scene", priority = 20)]
        public static void AddSettings()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Lighting] Leave Play mode first: anything added during Play is thrown away when it stops.");
                return;
            }

            AmbientLightSettings existing = Object.FindFirstObjectByType<AmbientLightSettings>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[Lighting] This scene already has Ambient Light Settings; selected it.");
                return;
            }

            GameObject go = new GameObject("Ambient Light Settings");
            go.AddComponent<AmbientLightSettings>();
            Undo.RegisterCreatedObjectUndo(go, "Add Ambient Light Settings");
            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
            Debug.Log("[Lighting] Added Ambient Light Settings. Tune it in Play mode, copy the values back, then save the scene.");
        }
    }
}
