using System;
using DonkaPhiPisa.Voice;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The Settings board (issue #51), opened from the Host / Client board or the pause menu.
    /// Three tabs on a rugged wooden board (MenuTheme):
    ///   Audio &amp; Voice - volumes, a left/right speaker test, which microphone, mic volume, push-to-talk or voice activation (with a live mic
    ///                     meter and a "hear myself" test while you're in a game)  (issue #122)
    ///   Controls      - mouse, and every rebindable key: click one, then press the new key  (Keybinds)
    ///   Video         - field of view, brightness, head bob, fullscreen, ping / FPS readout
    /// Changes apply straight away, and are saved on this computer when you leave the menu (Back or Esc).
    /// (The list of controls is in the pause menu, behind its "?" button.)
    ///
    /// Creates itself when the game starts. It also re-applies the settings whenever your player
    /// spawns, so things like field of view and your keys stick after joining a game.
    /// </summary>
    public class SettingsMenu : MonoBehaviour
    {
        /// <summary>True while the settings board is up.</summary>
        public static bool IsOpen { get; private set; }

        /// <summary>The frame it was closed on, so the same Esc press doesn't also close the pause menu.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        private enum Tab { AudioVoice, Controls, Video }
        private static readonly string[] TabNames = { "Audio & Voice", "Controls", "Video" };
        private static Tab _tab, _wantTab;
        // what decides which controls exist, read once per frame (on Layout) so layout and drawing always agree
        private static bool _pushToTalk, _inGameVoice;

        // Controls tab: the action waiting for its new key (Esc cancels)
        private static GameAction? _rebinding;

/// <summary>Makes the one Settings Menu object when the game starts; it lives across scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<SettingsMenu>() != null) return;
            GameObject go = new GameObject("Settings Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<SettingsMenu>();
        }

        public static void Open() => IsOpen = true;

        /// <summary>Closes the board, cancels any rebind and saves the settings. Remembers the frame so the pause menu
        /// ignores this Esc.</summary>
        public static void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _rebinding = null;
            ClosedFrame = Time.frameCount;
            GameSettings.Save();
        }

        private NetworkIdentity _lastPlayer;

        private void Start() => GameSettings.Apply(); // now the scene is loaded, its post-processing can be found

/// <summary>Re-applies the settings whenever a new local player shows up; while open, listens for a rebind key or Esc.</summary>
        private void Update()
        {
            // a new local player (joined a game, or respawned as a new object): give it our FOV, keys etc.
            if (NetworkClient.localPlayer != _lastPlayer)
            {
                _lastPlayer = NetworkClient.localPlayer;
                GameSettings.Apply();
            }

            if (!IsOpen) return;
            if (_rebinding.HasValue) { ListenForKey(); return; } // Esc cancels the rebind, not the menu
            if (EscPressed()) Close();
        }

        /// <summary>Controls tab: the next key pressed becomes the new key (Esc cancels; 1-9 belong to the hotbar).</summary>
        private static void ListenForKey()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame) { _rebinding = null; return; }
            foreach (KeyControl key in k.allKeys)
            {
                if (key == null || !key.wasPressedThisFrame) continue;
                if (key.keyCode >= Key.Digit1 && key.keyCode <= Key.Digit9) continue; // the hotbar
                Keybinds.Set(_rebinding.Value, key.keyCode);
                _rebinding = null;
                GameSettings.ApplyKeybinds();
                return;
            }
#endif
        }

        // ---------------- drawing ----------------

/// <summary>Draws the board: tabs, the current tab's controls, Reset and Back. Applies the settings whenever anything changed.</summary>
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

            const float width = 560f;
            float x = (Screen.width / s - width) / 2f;
            float y = Screen.height / s * 0.05f;
            GUILayout.BeginArea(new Rect(x, y, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);

            if (Event.current.type == EventType.Layout)
            {
                _tab = _wantTab;
                _pushToTalk = PlayerVoice.PushToTalk;
                _inGameVoice = PlayerVoice.Local != null;
            }

            GUILayout.Label("SETTINGS", MenuTheme.Title(40));
            Tabs();
            GUI.changed = false;

            switch (_tab)
            {
                case Tab.AudioVoice: AudioVoiceTab(); break;
                case Tab.Controls: ControlsTab(); break;
                default: VideoTab(); break;
            }

            if (GUI.changed) GameSettings.Apply();

            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            GUIStyle button = MenuTheme.Button(18);
            if (GUILayout.Button(_tab == Tab.Controls ? "Reset Keys" : "Reset to Defaults", button))
            {
                if (_tab == Tab.Controls) { Keybinds.ResetToDefaults(); GameSettings.ApplyKeybinds(); }
                else { GameSettings.ResetToDefaults(); GameSettings.Apply(); }
            }
            if (GUILayout.Button("Back", button)) Close();
            GUILayout.EndHorizontal();

            GUIStyle hint = MenuTheme.Label(12);
            hint.alignment = TextAnchor.MiddleCenter;
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUILayout.Label(_rebinding.HasValue ? "Press a key...   [Esc]  Cancel" : "[Esc]  Back", hint);
            GUI.color = Color.white;
            hint.alignment = TextAnchor.UpperLeft;

            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }

        /// <summary>The row of tab buttons; the current one is full brightness. Switching tabs cancels a rebind.</summary>
        private static void Tabs()
        {
            GUILayout.BeginHorizontal();
            GUIStyle style = MenuTheme.Button(16);
            for (int i = 0; i < TabNames.Length; i++)
            {
                bool selected = (int)_tab == i;
                Color old = GUI.color;
                if (!selected) GUI.color = new Color(1f, 1f, 1f, 0.6f);
                if (GUILayout.Button(TabNames[i], style) && !selected)
                {
                    _wantTab = (Tab)i;
                    _rebinding = null;
                }
                GUI.color = old;
            }
            GUILayout.EndHorizontal();
        }

        // ---------------- Audio & Voice ----------------

        /// <summary>Volumes, the speaker test, microphone, mic volume, push-to-talk or mic sensitivity, and the mic meter.</summary>
        private static void AudioVoiceTab()
        {
            Section("AUDIO");
            Slider("Master Volume", ref GameSettings.MasterVolume, 0f, 1f, Percent(GameSettings.MasterVolume));
            Slider("Ambience Volume", ref GameSettings.AmbienceVolume, 0f, 1f, Percent(GameSettings.AmbienceVolume));
            Slider("Voice Lines Volume", ref GameSettings.VoiceLinesVolume, 0f, 3f, Percent(GameSettings.VoiceLinesVolume)); // emotes, frat brothers
            SpeakerTest();
            Note("Sound plays on your computer's default output. Change speakers or headphones in its sound settings.");

            Section("VOICE CHAT");
            Slider("Voice Chat Volume", ref GameSettings.VoiceVolume, 0f, 3f, Percent(GameSettings.VoiceVolume));
            MicrophonePicker();
            Slider("Mic Volume", ref GameSettings.MicVolume, 0f, 2f,
                GameSettings.MicVolume < 0.01f ? "Muted" : Percent(GameSettings.MicVolume));

            bool wanted = GUILayout.Toggle(_pushToTalk, $"  Push to Talk  (hold {Keybinds.KeyName(GameAction.PushToTalk)})", MenuTheme.Toggle(16));
            if (wanted != _pushToTalk) PlayerVoice.PushToTalk = wanted;
            if (!_pushToTalk)
                Slider("Mic Sensitivity", ref GameSettings.MicSensitivity, 0.25f, 4f, $"x{GameSettings.MicSensitivity:0.0}");

            MicMeter();
        }

        // ---------------- speaker test ----------------

        private static AudioSource _testSource;
        private static AudioClip _testClip;

        /// <summary>"Test Speakers": a chime in the left speaker, then the right, at the current Master Volume.</summary>
        private static void SpeakerTest()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Output", MenuTheme.Label(16), GUILayout.Width(170));
            bool playing = _testSource != null && _testSource.isPlaying;
            if (GUILayout.Button(playing ? "Playing...  (left, then right)" : "Test Speakers", MenuTheme.Button(16), GUILayout.Width(250)))
                PlaySpeakerTest();
            GUILayout.EndHorizontal();
        }

        /// <summary>Plays the left-then-right chime on a 2D source that keeps playing while the game's paused. Made on first use.</summary>
        public static void PlaySpeakerTest()
        {
            if (_testSource == null)
            {
                var go = new GameObject("Speaker Test") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                _testSource = go.AddComponent<AudioSource>();
                _testSource.spatialBlend = 0f; // 2D: straight to your speakers
                _testSource.playOnAwake = false;
                _testSource.ignoreListenerPause = true; // the pause menu may pause other sounds
            }
            if (_testClip == null) _testClip = MakeTestClip();
            _testSource.Stop();
            _testSource.PlayOneShot(_testClip, 0.8f);
        }

        /// <summary>Two soft two-note chimes, the first only in the left channel and the second only in the right.</summary>
        private static AudioClip MakeTestClip()
        {
            const int rate = 44100;
            const float chime = 0.55f, gap = 0.2f;
            int chimeLen = (int)(chime * rate), gapLen = (int)(gap * rate);
            int frames = chimeLen * 2 + gapLen;
            float[] data = new float[frames * 2]; // interleaved stereo

            void Chime(int start, int channel)
            {
                for (int i = 0; i < chimeLen; i++)
                {
                    float t = i / (float)rate;
                    float freq = t < chime * 0.4f ? 660f : 880f; // E5 then A5
                    float local = t < chime * 0.4f ? t : t - chime * 0.4f;
                    float env = Mathf.Min(1f, local * 200f) * Mathf.Exp(-local * 7f); // quick attack, bell-like fade
                    float v = 0.35f * env * (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * freq * t));
                    data[(start + i) * 2 + channel] = v;
                }
            }

            Chime(0, 0);
            Chime(chimeLen + gapLen, 1);
            AudioClip clip = AudioClip.Create("Speaker Test", frames, 2, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>"&lt; MacBook Pro Microphone &gt;": Automatic, then every mic on this computer.</summary>
        private static void MicrophonePicker()
        {
            string[] devices = Microphone.devices;
            string chosen = PlayerVoice.ChosenMicrophone;
            int index = string.IsNullOrEmpty(chosen) ? -1 : Array.IndexOf(devices, chosen); // -1 = Automatic

            GUILayout.BeginHorizontal();
            GUILayout.Label("Microphone", MenuTheme.Label(16), GUILayout.Width(170));
            GUIStyle arrow = MenuTheme.Button(16);
            int step = 0;
            if (GUILayout.Button("<", arrow, GUILayout.Width(34))) step = -1;
            string shown = index < 0 ? $"Automatic{(PlayerVoice.Local != null && PlayerVoice.Local.CurrentMicrophone != null ? $" ({PlayerVoice.Local.CurrentMicrophone})" : "")}" : devices[index];
            GUIStyle name = MenuTheme.Label(14);
            name.alignment = TextAnchor.MiddleCenter;
            GUILayout.Label(Shorten(shown, 34), name, GUILayout.Width(250));
            name.alignment = TextAnchor.UpperLeft;
            if (GUILayout.Button(">", arrow, GUILayout.Width(34))) step = 1;
            GUILayout.EndHorizontal();

            if (devices.Length == 0) Note("No microphone found. Plug one in, or check your computer's privacy settings.");
            else if (index >= 0 && PlayerVoice.IsBluetoothMic(devices[index]))
                Note("Bluetooth mics (AirPods etc.) can make game audio quiet or muted on a Mac.");
            if (step == 0 || devices.Length == 0) return;

            // Automatic -> each mic -> back to Automatic
            int next = index + step;
            if (next < -1) next = devices.Length - 1;
            if (next >= devices.Length) next = -1;
            string pick = next < 0 ? "" : devices[next];
            if (PlayerVoice.Local != null) PlayerVoice.Local.UseMicrophone(pick);
            else PlayerVoice.ChosenMicrophone = pick;
        }

        /// <summary>How loud your mic is right now, with a mark at the level that opens it. Only while in a game.</summary>
        private static void MicMeter()
        {
            PlayerVoice voice = PlayerVoice.Local;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Mic Level", MenuTheme.Label(16), GUILayout.Width(170));
            if (!_inGameVoice || voice == null)
            {
                GUILayout.Label("Join a game to test your mic", MenuTheme.Label(14));
                GUILayout.EndHorizontal();
                return;
            }

            Rect bar = GUILayoutUtility.GetRect(240f, 16f, GUILayout.Width(240));
            GUILayout.EndHorizontal();
            if (Event.current.type == EventType.Repaint)
            {
                // a log-ish scale so quiet talking still moves the bar
                float Fill(float rms) => Mathf.Clamp01(Mathf.Sqrt(rms / 0.12f));
                bool sending = voice.IsTransmitting;
                bar.y += 4f;
                HudTheme.Fill(bar, new Color(0f, 0f, 0f, 0.45f));
                HudTheme.Fill(new Rect(bar.x, bar.y, bar.width * Fill(voice.MicLevel), bar.height), sending ? HudTheme.Green : HudTheme.WhiteDim);
                if (!PlayerVoice.PushToTalk)
                    HudTheme.Fill(new Rect(bar.x + bar.width * Fill(voice.ActivationLevel) - 1f, bar.y - 3f, 2f, bar.height + 6f), HudTheme.Yellow);
            }

            bool hear = GUILayout.Toggle(voice.HearMyself, "  Hear Myself  (test, wear headphones)", MenuTheme.Toggle(16));
            if (hear != voice.HearMyself) voice.HearMyself = hear;
            Note(voice.CurrentMicrophone == null ? "Your mic isn't working, so others can't hear you."
                : PlayerVoice.PushToTalk ? "Green while you hold the push-to-talk key and talk."
                : "Green = others can hear you. Talk past the yellow mark; raise Mic Sensitivity if it stays grey.");
        }

        // ---------------- Controls ----------------

        /// <summary>Mouse sensitivity, invert Y, and a button per rebindable key (click it, then press the new key).</summary>
        private static void ControlsTab()
        {
            Section("MOUSE");
            Slider("Mouse Sensitivity", ref GameSettings.MouseSensitivity, 0.2f, 3f, $"x{GameSettings.MouseSensitivity:0.0}");
            Toggle("Invert Mouse Y", ref GameSettings.InvertY);

            Section("KEYS");
#if ENABLE_INPUT_SYSTEM
            GUIStyle label = MenuTheme.Label(15);
            GUIStyle key = MenuTheme.Button(15);
            foreach (GameAction action in Keybinds.All)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(Keybinds.Label(action), label, GUILayout.Width(300));
                bool waiting = _rebinding == action;
                if (GUILayout.Button(waiting ? "Press a key..." : Keybinds.KeyName(action), key, GUILayout.Width(200)))
                    _rebinding = waiting ? (GameAction?)null : action;
                GUILayout.EndHorizontal();
            }
            Note("Click a key, then press the new one. Taking a key another action uses swaps them. 1-9 stay on the hotbar.");
#endif
        }

        // ---------------- Video ----------------

        /// <summary>Field of view, brightness, head bob, fullscreen, ping / FPS, plus colorblind mode (click to cycle)
        /// and Reduce Flashing.</summary>
        private static void VideoTab()
        {
            Section("VIDEO");
            Slider("Field of View", ref GameSettings.FieldOfView, 50f, 100f, $"{Mathf.RoundToInt(GameSettings.FieldOfView)}°");
            Slider("Brightness", ref GameSettings.Brightness, -1f, 1f, $"{(GameSettings.Brightness >= 0f ? "+" : "")}{GameSettings.Brightness:0.0}");
            Slider("Head Bob", ref GameSettings.HeadBobStrength, 0f, 1f,
                GameSettings.HeadBobStrength <= 0.001f ? "Off" : Percent(GameSettings.HeadBobStrength));
            Toggle(Application.isEditor ? "Fullscreen (builds only)" : "Fullscreen", ref GameSettings.Fullscreen);
            Toggle("Show Ping / FPS", ref GameSettings.ShowStats);

            Section("ACCESSIBILITY");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Colorblind Mode", MenuTheme.Label(16), GUILayout.Width(170));
            if (GUILayout.Button($"<  {GameSettings.Colorblind}  >", MenuTheme.Label(16), GUILayout.Width(240)))
            {
                int count = System.Enum.GetValues(typeof(ColorblindMode)).Length;
                GameSettings.Colorblind = (ColorblindMode)(((int)GameSettings.Colorblind + 1) % count);
            }
            GUILayout.EndHorizontal();
            Toggle("Reduce Flashing", ref GameSettings.ReduceFlashing);
        }

        // ---------------- widgets ----------------

/// <summary>A faded heading between groups of settings.</summary>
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

        /// <summary>One settings row: label, slider and the value as text.</summary>
        private static void Slider(string label, ref float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, MenuTheme.Label(16), GUILayout.Width(170));
            value = GUILayout.HorizontalSlider(value, min, max, MenuTheme.SliderTrack, MenuTheme.SliderThumb, GUILayout.Width(240));
            GUILayout.Label(shown, MenuTheme.Label(16), GUILayout.Width(70));
            GUILayout.EndHorizontal();
        }

        private static void Toggle(string label, ref bool value)
        {
            value = GUILayout.Toggle(value, "  " + label, MenuTheme.Toggle(16));
        }

        /// <summary>A small, dim line of help text.</summary>
        private static void Note(string text)
        {
            GUIStyle style = MenuTheme.Label(12);
            bool wrap = style.wordWrap;
            style.wordWrap = true;
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUILayout.Label(text, style);
            GUI.color = Color.white;
            style.wordWrap = wrap;
        }

        private static string Shorten(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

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
