using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// Pressing Play with a map open (Forest1, the Camp, the frat house...) starts the game the way the real one does,
    /// at Boot and then the title screen (PlayFromTitle, in the editor, sees to that), instead of the old wooden start
    /// board. Hosting from the title screen (Host on Wi-Fi / Host Online) then takes you straight to the map you had
    /// open, so testing a map is still one Host away. In a real build this does nothing.
    /// </summary>
    public static class StartFromTitle
    {
        /// <summary>Where the editor leaves the map you pressed Play in (SessionState: just this editor session).</summary>
        public const string SessionKey = "DonkaPhiPisa.StartFromTitle.Map";

        /// <summary>The map Play was pressed in (hosting from the title screen goes there), or null.</summary>
        public static string StartedIn { get; private set; }

        /// <summary>Editor only, before the first scene loads: picks up the map Play was pressed in, and if there is one, watches for the title screen.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
#if UNITY_EDITOR
            string map = UnityEditor.SessionState.GetString(SessionKey, "");
            StartedIn = string.IsNullOrEmpty(map) ? null : map;
            if (StartedIn == null) return;
            SceneManager.sceneLoaded -= AimHosting;
            SceneManager.sceneLoaded += AimHosting;
#endif
        }

        /// <summary>Each time the title screen is up: hosting a game goes to the map you started from, not the usual first map.</summary>
        private static void AimHosting(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "TitleScreen" || string.IsNullOrEmpty(StartedIn)) return;
            if (NetworkManager.singleton == null) return;
            NetworkManager.singleton.onlineScene = StartedIn;
            Debug.Log($"[Title] Hosting from here goes to {System.IO.Path.GetFileNameWithoutExtension(StartedIn)} (the map you pressed Play in).");
        }
    }
}
