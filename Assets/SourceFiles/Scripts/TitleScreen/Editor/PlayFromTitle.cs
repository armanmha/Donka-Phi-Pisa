using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Pressing Play with one of the game's maps open (any scene in the build except Boot and the title screen) starts
    /// at Boot instead, like the real game: the intro (Tools > Donka Phi Pisa > Boot Intro > Play Intro In Editor turns
    /// it off) and the title screen. Hosting from there goes to the map you had open (StartFromTitle).
    /// Scenes that aren't in the build (test scenes) play as they are.
    /// Tools > Donka Phi Pisa > Title Screen > Play Maps From Title Screen turns it off (saved on your machine only).
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromTitle
    {
        private const string BootPath = "Assets/Scenes/Boot.unity";
        private const string TogglePath = "Tools/Donka Phi Pisa/Title Screen/Play Maps From Title Screen";
        private const string Pref = "DonkaPhiPisa.PlayFromTitle";

        private static bool On => EditorPrefs.GetBool(Pref, true);

        static PlayFromTitle()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.delayCall += Apply;
        }

        [MenuItem(TogglePath, priority = 60)]
        private static void Toggle()
        {
            EditorPrefs.SetBool(Pref, !On);
            Apply();
        }

        [MenuItem(TogglePath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(TogglePath, On);
            return true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode) return;
            Apply(); // decide from the scene that's open right now
        }

        private static void Apply()
        {
            Scene open = SceneManager.GetActiveScene();
            bool map = On && IsMap(open.path);
            EditorSceneManager.playModeStartScene = map ? AssetDatabase.LoadAssetAtPath<SceneAsset>(BootPath) : null;
            SessionState.SetString(StartFromTitle.SessionKey, map ? open.path : "");
        }

        /// <summary>A scene in the build that's a place you play (not Boot or the title screen).</summary>
        private static bool IsMap(string path)
        {
            if (string.IsNullOrEmpty(path) || path == BootPath || path.EndsWith("/TitleScreen.unity")) return false;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(BootPath) == null) return false;
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                if (s.enabled && s.path == path) return true;
            return false;
        }
    }
}
