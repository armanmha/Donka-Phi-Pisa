using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The Settings board (issue #51), opened from the Host / Client board or the pause menu.
    /// Audio, controls and video settings on a rugged wooden board (MenuTheme). Changes apply as you
    /// drag, and are saved on this computer when you leave the menu (Back or Esc).
    /// (The list of controls is in the pause menu, behind its "?" button.)
    ///
    /// Creates itself when the game starts. It also re-applies the settings whenever your player
    /// spawns, so things like field of view stick after joining a game.
    /// </summary>
    public class SettingsMenu : MonoBehaviour
    {
        /// <summary>True while the settings board is up.</summary>
        public static bool IsOpen { get; private set; }

        /// <summary>The frame it was closed on, so the same Esc press doesn't also close the pause menu.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<SettingsMenu>() != null) return;
            GameObject go = new GameObject("Settings Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<SettingsMenu>();
        }

        public static void Open() => IsOpen = true;

        public static void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            ClosedFrame = Time.frameCount;
            GameSettings.Save();
        }

        private NetworkIdentity _lastPlayer;

        private void Start() => GameSettings.Apply(); // now the scene is loaded, its post-processing can be found

        private void Update()
        {
            // a new local player (joined a game, or respawned as a new object): give it our FOV etc.
            if (NetworkClient.localPlayer != _lastPlayer)
            {
                _lastPlayer = NetworkClient.localPlayer;
                GameSettings.Apply();
            }

            if (IsOpen && EscPressed()) Close();
        }

        // ---------------- drawing ----------------

        private void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -200; // above the pause menu and every HUD

            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.65f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = old;
            }

            float s = MenuTheme.MenuScale * 1.2f;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            const float width = 520f;
            float x = (Screen.width / s - width) / 2f;
            float y = Screen.height / s * 0.08f;
            GUILayout.BeginArea(new Rect(x, y, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);

            GUILayout.Label("SETTINGS", MenuTheme.Title(40));
            GUI.changed = false;

            Section("AUDIO");
            Slider("Master Volume", ref GameSettings.MasterVolume, 0f, 1f, Percent(GameSettings.MasterVolume));
            Slider("Ambience Volume", ref GameSettings.AmbienceVolume, 0f, 1f, Percent(GameSettings.AmbienceVolume));
            Slider("Voice Chat Volume", ref GameSettings.VoiceVolume, 0f, 3f, Percent(GameSettings.VoiceVolume));

            Section("CONTROLS");
            Slider("Mouse Sensitivity", ref GameSettings.MouseSensitivity, 0.2f, 3f, $"x{GameSettings.MouseSensitivity:0.0}");
            Toggle("Invert Mouse Y", ref GameSettings.InvertY);

            Section("VIDEO");
            Slider("Field of View", ref GameSettings.FieldOfView, 50f, 100f, $"{Mathf.RoundToInt(GameSettings.FieldOfView)}°");
            Slider("Brightness", ref GameSettings.Brightness, -1f, 1f, $"{(GameSettings.Brightness >= 0f ? "+" : "")}{GameSettings.Brightness:0.0}");
            Slider("Head Bob", ref GameSettings.HeadBobStrength, 0f, 1f,
                GameSettings.HeadBobStrength <= 0.001f ? "Off" : Percent(GameSettings.HeadBobStrength));
            Toggle(Application.isEditor ? "Fullscreen (builds only)" : "Fullscreen", ref GameSettings.Fullscreen);

            if (GUI.changed) GameSettings.Apply();

            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            GUIStyle button = MenuTheme.Button(18);
            if (GUILayout.Button("Reset to Defaults", button))
            {
                GameSettings.ResetToDefaults();
                GameSettings.Apply();
            }
            if (GUILayout.Button("Back", button)) Close();
            GUILayout.EndHorizontal();

            GUIStyle hint = MenuTheme.Label(12);
            hint.alignment = TextAnchor.MiddleCenter;
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUILayout.Label("[Esc]  Back", hint);
            GUI.color = Color.white;
            hint.alignment = TextAnchor.UpperLeft;

            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }

        private static void Section(string title)
        {
            GUILayout.Space(10);
            GUIStyle style = MenuTheme.Title(20);
            style.alignment = TextAnchor.MiddleLeft;
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUILayout.Label(title, style);
            GUI.color = Color.white;
            style.alignment = TextAnchor.MiddleCenter;
        }

        private static void Slider(string label, ref float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, MenuTheme.Label(16), GUILayout.Width(170));
            value = GUILayout.HorizontalSlider(value, min, max, MenuTheme.SliderTrack, MenuTheme.SliderThumb, GUILayout.Width(240));
            GUILayout.Label(shown, MenuTheme.Label(16), GUILayout.Width(60));
            GUILayout.EndHorizontal();
        }

        private static void Toggle(string label, ref bool value)
        {
            value = GUILayout.Toggle(value, "  " + label, MenuTheme.Toggle(16));
        }

        private static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";

        private static bool EscPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }
}
