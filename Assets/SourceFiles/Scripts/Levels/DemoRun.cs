using System.Collections;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    // Server -> everyone: the demo is over (the van left Forest2)
    public struct DemoCompleteMessage : NetworkMessage { }

    /// <summary>
    /// The demo run (the main menu's demo button calls <see cref="HostDemo"/>): a fixed, two-map game for showing off.
    ///   1. Fade in from black on Forest1. Its objective is always Find the Broken Pledge Paddle Pieces.
    ///   2. The van takes the team to Forest2 (the usual ride and rep count). Its objective is always TP the Trees.
    ///   3. When the van leaves Forest2: after the rep count, the screen stays black, "DEMO COMPLETE" comes up, and
    ///      everyone goes back to the main menu.
    /// Everything else (frat brothers, the Paddle Tree, junk, the shop) works like a normal game. A team wipe still
    /// sends everyone back to the menu. Creates itself; no scene setup.
    /// </summary>
    public class DemoRun : MonoBehaviour
    {
        public const string FirstMap = "Forest1", LastMap = "Forest2";
        private const string FirstMapPath = "Assets/Scenes/Forest1.unity";
        /// <summary>How long "DEMO COMPLETE" stays up before everyone goes back to the menu.</summary>
        private const float TitleSeconds = 6f;

        /// <summary>True (on the host) while a demo game is running.</summary>
        public static bool Active { get; private set; }

        private static DemoRun _instance;
        private static string _savedOnlineScene;
        private static bool _serverStarted, _finishing;
        private bool _clientHooked;
        private float _titleShownAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = false;
            _savedOnlineScene = null;
            _serverStarted = _finishing = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Demo Run");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DemoRun>();
        }

        // =====================================================================
        // Starting
        // =====================================================================

        /// <summary>
        /// Host a demo game: fades to black, then hosts straight into Forest1 (not the tutorial). Call it from the main
        /// menu's demo button. Others join it the normal way.
        /// </summary>
        public static void HostDemo()
        {
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null || NetworkServer.active || NetworkClient.active || Active) return;
            Active = true;
            _serverStarted = _finishing = false;
            _savedOnlineScene = manager.onlineScene;
            manager.onlineScene = FirstMapPath;
            ScreenFader.FadeOut(0.6f, fadeInOnNextScene: true, fadeInSeconds: 2.5f);
            if (_instance == null) Create();
            _instance.StartCoroutine(_instance.HostAfterFade(manager));
        }

        /// <summary>
        /// Marks the next game hosted as a demo (it starts on Forest1) without hosting it: the title screen then hosts
        /// online or on Wi-Fi, through the lobby. <see cref="Cancel"/> if hosting didn't start.
        /// </summary>
        public static void Prepare()
        {
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null || NetworkServer.active || NetworkClient.active || Active) return;
            Active = true;
            _serverStarted = _finishing = false;
            _savedOnlineScene = manager.onlineScene;
            manager.onlineScene = FirstMapPath;
            if (_instance == null) Create();
        }

        /// <summary>Undoes <see cref="Prepare"/> when hosting didn't start.</summary>
        public static void Cancel()
        {
            if (Active && !NetworkServer.active) EndDemo();
        }

        private IEnumerator HostAfterFade(NetworkManager manager)
        {
            yield return new WaitForSecondsRealtime(0.7f);
            if (manager != null && !NetworkServer.active) manager.StartHost();
        }

        /// <summary>Server: the objective a demo map always rolls (null = not a demo, or not a demo map: roll as usual).</summary>
        public static string ObjectiveForThisMap()
        {
            if (!Active) return null;
            string scene = SceneManager.GetActiveScene().name;
            if (scene == FirstMap) return DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner.ObjectiveId;
            if (scene == LastMap) return DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.ObjectiveId;
            return null;
        }

        /// <summary>Server: true when the van is leaving the demo's last map (so the demo ends instead of loading a map).</summary>
        public static bool EndsHere => Active && SceneManager.GetActiveScene().name == LastMap;

        // =====================================================================
        // Ending
        // =====================================================================

        /// <summary>Server: the van left Forest2: the run's won (the win ending and the credits, then the menu).</summary>
        [Server]
        public static void ServerFinish()
        {
            RunEnding.ServerEnd(true);
        }

        /// <summary>The old ending: "DEMO COMPLETE" on black, then back to the menu. (Replaced by RunEnding.)</summary>
        [Server]
        public static void ServerFinishOld()
        {
            if (_finishing || _instance == null) return;
            _finishing = true;
            Debug.Log("[Demo] The van left the last map: demo complete.");
            NetworkServer.SendToAll(new DemoCompleteMessage());
            _instance.StartCoroutine(_instance.BackToMenu());
        }

        /// <summary>Server: after the title has been up a while, stops the host (or server), which takes everyone to the menu.</summary>
        private IEnumerator BackToMenu()
        {
            yield return new WaitForSecondsRealtime(TitleSeconds);
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null) yield break;
            // leaving takes everyone to the offline scene (the title screen), which fades in
            if (NetworkServer.active && NetworkClient.isConnected) manager.StopHost();
            else if (NetworkServer.active) manager.StopServer();
        }

        private void OnDemoComplete(DemoCompleteMessage _)
        {
            _titleShownAt = Time.unscaledTime;
            ScreenFader.FadeOut(0.01f, fadeInOnNextScene: true, fadeInSeconds: 1.5f); // black now; the menu fades in after
        }

        // =====================================================================
        // Running
        // =====================================================================

        /// <summary>Notices when the demo's game has ended (so hosting goes back to normal) and hooks the demo-complete message.</summary>
        private void Update()
        {
            // a demo ends when its game does (finished, a team wipe, or the host left): normal hosting again after
            if (Active)
            {
                if (NetworkServer.active) _serverStarted = true;
                else if (_serverStarted) EndDemo();
            }

            if (!NetworkClient.active)
            {
                _clientHooked = false;
                if (_titleShownAt >= 0f && Time.unscaledTime - _titleShownAt > TitleSeconds + 3f) _titleShownAt = -1f;
                return;
            }
            if (_clientHooked) return;
            NetworkClient.ReplaceHandler<DemoCompleteMessage>(OnDemoComplete);
            _clientHooked = true;
        }

        /// <summary>Clears the demo flags and puts the NetworkManager's online scene back to what it was before the demo.</summary>
        private static void EndDemo()
        {
            Active = false;
            _serverStarted = _finishing = false;
            NetworkManager manager = NetworkManager.singleton;
            if (manager != null && _savedOnlineScene != null) manager.onlineScene = _savedOnlineScene;
            _savedOnlineScene = null;
        }

        /// <summary>Every game: draws "DEMO COMPLETE" over black, fading in, then out as the menu comes in.</summary>
        private void OnGUI()
        {
            if (_titleShownAt < 0f) return;
            float t = Time.unscaledTime - _titleShownAt;
            if (t > TitleSeconds + 1.5f) return;
            GUI.depth = -10002; // over the black fade and the rep count
            // fades in, holds, fades out with the screen
            float a = Mathf.Clamp01(t / 1.2f) * Mathf.Clamp01((TitleSeconds + 1f - t) / 1f);
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01((TitleSeconds + 1.5f - t) / 1.5f)); // lifts as the menu fades in
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            float s = HudTheme.Scale;
            Color white = HudTheme.White, dim = HudTheme.WhiteDim;
            white.a *= a;
            dim.a *= a;
            GUI.color = Color.white;
            HudTheme.Text(new Rect(0f, Screen.height * 0.4f, Screen.width, 70f * s), "DEMO COMPLETE", HudTheme.Heading(56f), white);
            HudTheme.Text(new Rect(0f, Screen.height * 0.4f + 76f * s, Screen.width, 36f * s), "You survived the night. Thanks for playing Donka Phi Pisa.", HudTheme.Body(24f), dim);
        }
    }
}
