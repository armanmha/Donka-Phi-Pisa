using StarterAssets;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Voice.EditorTools
{
    /// <summary>Tools > Donka Phi Pisa > Voice Chat > Add Voice Chat To PlayerRobot Prefab. Safe to run more than once.</summary>
    public static class VoiceSetupMenu
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";

/// <summary>Adds PlayerVoice next to the FirstPersonController in the PlayerRobot prefab and saves it (does nothing if it's there).</summary>
        [MenuItem("Tools/Donka Phi Pisa/Voice Chat/Add Voice Chat To PlayerRobot Prefab", priority = 0)]
        public static void AddVoiceToPlayer()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) { Debug.LogError($"[Voice] Couldn't open {PlayerPrefabPath}"); return; }
            try
            {
                FirstPersonController controller = root.GetComponentInChildren<FirstPersonController>(true);
                if (controller == null) { Debug.LogError("[Voice] No FirstPersonController in PlayerRobot prefab."); return; }
                if (controller.GetComponent<PlayerVoice>() != null) { Debug.Log("[Voice] PlayerRobot already has PlayerVoice."); return; }

                controller.gameObject.AddComponent<PlayerVoice>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log("[Voice] Added PlayerVoice to Robot in PlayerRobot.prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
