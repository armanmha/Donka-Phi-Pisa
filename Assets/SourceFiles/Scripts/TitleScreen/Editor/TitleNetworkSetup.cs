using System.Linq;
using DonkaPhiPisa.Networking;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Title Screen > Set Up Networking: makes the title screen run multiplayer.
    ///
    ///  - Copies the game scene's NetworkManager (player prefab, every networked prefab, the Wi-Fi/IP transport...)
    ///    onto the title screen's, so both always agree. Run it again whenever the game's NetworkManager changes
    ///    (e.g. someone adds a new networked item).
    ///  - Online scene = the game scene (hosting or joining loads everyone there); offline scene = the title screen
    ///    (leaving a game comes back here). The game scene's own NetworkManager is then thrown away at runtime, since
    ///    only one can exist, but it still works when that scene is opened and played directly for testing.
    ///  - Turns off the old wooden start board on the title's copy (the title menu replaces it).
    ///  - Puts the title screen first in the build's scene list (after the Boot intro scene, if there is one).
    /// </summary>
    public static class TitleNetworkSetup
    {
        private const string TitlePath = "Assets/Scenes/TitleScreen.unity";
        private const string GamePath = "Assets/Scenes/FratHouse_Tutorial.unity";

        /// <summary>
        /// Opens the game scene alongside the title screen, copies its NetworkManager object's components across, fixes the
        /// scene links, then closes it again. Needs the TitleScreen scene open, out of Play mode.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Set Up Networking", priority = 41)]
        public static void SetUp()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Title Network] Leave Play mode first.");
                return;
            }
            Scene title = EditorSceneManager.GetActiveScene();
            if (title.path != TitlePath)
            {
                EditorUtility.DisplayDialog("Set Up Networking", "Open the TitleScreen scene first.", "OK");
                return;
            }

            Scene game = EditorSceneManager.OpenScene(GamePath, OpenSceneMode.Additive);
            try
            {
                NetworkManager source = Find<NetworkManager>(game);
                NetworkManager target = Find<NetworkManager>(title);
                if (source == null || target == null)
                {
                    EditorUtility.DisplayDialog("Set Up Networking",
                        $"Couldn't find a NetworkManager in {(source == null ? GamePath : TitlePath)}.", "OK");
                    return;
                }

                // copy every component's settings (NetworkManager, transport, start board...) onto the title's object
                foreach (Component from in source.GetComponents<Component>())
                {
                    if (from is Transform) continue;
                    Component to = target.GetComponent(from.GetType());
                    if (to == null) to = Undo.AddComponent(target.gameObject, from.GetType());
                    Undo.RecordObject(to, "Set Up Networking");
                    EditorUtility.CopySerialized(from, to);
                }

                // references into the game scene don't survive the copy: point them at the title's own parts
                target.transport = target.GetComponent<Transport>();
                target.offlineScene = TitlePath;
                target.onlineScene = GamePath;
                target.enabled = true;
                target.gameObject.SetActive(true);
                var board = target.GetComponent<BigNetworkManagerHUD>();
                if (board != null) board.enabled = false;
                EditorUtility.SetDirty(target);
            }
            finally
            {
                EditorSceneManager.CloseScene(game, true);
            }

            // launch on the title screen (right after the Boot intro scene, if there is one)
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == TitlePath);
            int at = scenes.FindIndex(s => s.path == BootSceneBuilder.BootPath) + 1; // 0 when there's no Boot scene
            scenes.Insert(at, new EditorBuildSettingsScene(TitlePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            EditorSceneManager.MarkSceneDirty(title);
            Debug.Log($"[Title Network] Copied {GamePath}'s NetworkManager onto the title screen and put the title screen at the start of the build's scene list. Save the scene (Ctrl+S).");
        }

        private static T Find<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}
