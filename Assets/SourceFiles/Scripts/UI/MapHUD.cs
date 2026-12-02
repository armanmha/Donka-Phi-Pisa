using System.Collections.Generic;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Press M (Settings > Controls > "Map (Forest)") to open the paper map of the forest you're in.
    /// Only Forest1 and Forest2 have maps: pressing M anywhere else does nothing.
    /// M or Esc closes it. It also closes when the pause menu opens, a cutscene locks input, or the map changes.
    ///
    /// The pictures are Resources/Maps/&lt;Scene&gt;_Map.png. Local only, nothing networked.
    /// You can still walk while it's open, so checking the map in the dark is a risk.
    /// </summary>
    public class MapHUD : MonoBehaviour
    {
        /// <summary>Scenes that have a map (scene name -> Resources path).</summary>
        private static readonly Dictionary<string, string> Maps = new Dictionary<string, string>
        {
            { "Forest1", "Maps/Forest1_Map" },
            { "Forest2", "Maps/Forest2_Map" },
        };

        public static bool IsOpen { get; private set; }
        /// <summary>The frame the map was closed with Esc, so the pause menu doesn't also open on that press.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        private const float FadeTime = 0.15f;

        private Texture2D _map;
        private string _mapScene;
        private float _shown; // 0..1 fade
        private FirstPersonController _localFpc;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<MapHUD>() != null) return;
            GameObject go = new GameObject("Map HUD");
            DontDestroyOnLoad(go);
            go.AddComponent<MapHUD>();
        }

        private void OnEnable() => SceneManager.activeSceneChanged += OnSceneChanged;
        private void OnDisable() => SceneManager.activeSceneChanged -= OnSceneChanged;

        private void OnSceneChanged(Scene from, Scene to)
        {
            Close();
            _shown = 0f;
            _localFpc = null;
        }

        private static bool InGame => NetworkClient.isConnected && NetworkClient.ready && NetworkClient.localPlayer != null;

        private void Update()
        {
            bool canUse = InGame && !PauseMenu.IsOpen && !SettingsMenu.IsOpen && !InputLocked() && CurrentMap() != null;

            if (IsOpen)
            {
                if (!canUse) Close();
                else if (EscPressed()) { Close(); ClosedFrame = Time.frameCount; }
                else if (Keybinds.Pressed(GameAction.Map)) Close();
            }
            else if (canUse && Keybinds.Pressed(GameAction.Map))
            {
                IsOpen = true;
            }

            _shown = Mathf.MoveTowards(_shown, IsOpen ? 1f : 0f, Time.unscaledDeltaTime / FadeTime);
        }

        private void Close() => IsOpen = false;

        /// <summary>This scene's map picture, or null if the scene has no map.</summary>
        private Texture2D CurrentMap()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene == _mapScene) return _map;
            _mapScene = scene;
            _map = Maps.TryGetValue(scene, out string path) ? Resources.Load<Texture2D>(path) : null;
            if (Maps.ContainsKey(scene) && _map == null) Debug.LogWarning($"[MapHUD] No map picture at Resources/{path}.");
            return _map;
        }

        private bool InputLocked()
        {
            if (_localFpc == null && NetworkClient.localPlayer != null)
                _localFpc = NetworkClient.localPlayer.GetComponentInChildren<FirstPersonController>();
            return _localFpc != null && _localFpc.InputLocked;
        }

        private static bool EscPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        private void OnGUI()
        {
            if (_shown <= 0.001f || _map == null) return;
            float a = Mathf.SmoothStep(0f, 1f, _shown);
            float s = HudTheme.Scale;
            Color old = GUI.color;

            // darken the game behind it
            HudTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.6f * a));

            // the paper, as big as fits, popping in slightly
            float size = Mathf.Min(Screen.height * 0.86f, Screen.width * 0.9f) * Mathf.Lerp(0.96f, 1f, a);
            Rect r = new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f - 18f * s, size, size);
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.DrawTexture(r, _map, ScaleMode.ScaleToFit);

            // how to close it
            GUI.color = new Color(1f, 1f, 1f, a);
            HudTheme.Prompts(Screen.width / 2f, r.yMax + 12f * s, 34f, TextAnchor.MiddleCenter,
                Keybinds.KeyName(GameAction.Map), "Close");
            GUI.color = old;
        }
    }
}
