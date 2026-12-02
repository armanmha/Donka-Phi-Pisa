using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Networking
{
    /// <summary>Client -> server: something I typed.</summary>
    public struct ChatRequest : NetworkMessage
    {
        public string name;
        public string text;
    }

    /// <summary>Server -> everyone: a chat line to show.</summary>
    public struct ChatBroadcast : NetworkMessage
    {
        public string name;
        public string text;
    }

    /// <summary>
    /// Dead players' chat: once you die (spectating or on the death screen), press the chat key (T by default,
    /// Settings > Controls) to type, Enter to send, Esc to cancel. Only other dead players see it, so the living
    /// can't get tips from the dead. Messages show bottom-left with your name (PlayerName) and fade after a while.
    /// The chat box disappears again if you're revived.
    ///
    /// While you type, your player stops moving and the gameplay keys don't respond (Keybinds.Blocked), so typing
    /// "e" doesn't pick anything up. The server cleans each message up, limits how fast you can send, and forwards it
    /// to everyone. Uses plain Mirror messages, so nothing needs adding to the player prefab: it creates itself.
    /// </summary>
    public class TextChat : MonoBehaviour
    {
        public const int MaxLength = 120;
        private const int MaxLines = 8;            // shown at once
        private const float ShowFor = 12f;         // seconds a line stays up when the chat is closed
        private const float FadeFor = 2f;
        private const float MinSendInterval = 0.5f; // server: per player

        /// <summary>True while the chat box is open and has your keyboard.</summary>
        public static bool IsTyping { get; private set; }

        /// <summary>The frame the chat box closed on, so the same Esc doesn't also open the pause menu.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        private struct Line
        {
            public string name, text;
            public float time;
        }

        private readonly List<Line> _lines = new List<Line>();
        private readonly Dictionary<int, float> _lastSent = new Dictionary<int, float>(); // server: connectionId -> time
        private bool _serverHooked, _clientHooked;
        private string _draft = "";
        private int _openedFrame;
        private GUIStyle _wrap;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<TextChat>() != null) return;
            var go = new GameObject("Text Chat");
            DontDestroyOnLoad(go);
            go.AddComponent<TextChat>();
        }

        private static bool InGame => NetworkClient.isConnected && NetworkClient.ready && NetworkClient.localPlayer != null;

        /// <summary>Chat is only for players who have died.</summary>
        private static bool CanChat => InGame && IsDead(NetworkClient.localPlayer);

        private static bool IsDead(NetworkIdentity player)
        {
            if (player == null) return false;
            PlayerHealth health = player.GetComponentInChildren<PlayerHealth>();
            return health != null && health.isDead;
        }

        /// <summary>
        /// Hooks up the server/client message handlers when they start, opens the box on the chat key (dead only) and closes it when you
        /// can't chat.
        /// </summary>
        private void Update()
        {
            // message handlers are cleared whenever the server / client shuts down, so hook them up each time one starts
            if (NetworkServer.active && !_serverHooked) { NetworkServer.ReplaceHandler<ChatRequest>(OnServerChat); _serverHooked = true; }
            else if (!NetworkServer.active) { _serverHooked = false; _lastSent.Clear(); }
            if (NetworkClient.active && !_clientHooked) { NetworkClient.ReplaceHandler<ChatBroadcast>(OnClientChat); _clientHooked = true; }
            else if (!NetworkClient.active) { _clientHooked = false; _lines.Clear(); }

            if (IsTyping && (!CanChat || PauseMenu.IsOpen || SettingsMenu.IsOpen)) Close();
            else if (!IsTyping && CanChat && !PauseMenu.IsOpen && !SettingsMenu.IsOpen && Keybinds.Pressed(GameAction.Chat)) Open();
        }

        private void OnDisable()
        {
            if (IsTyping) Close();
        }

        // =====================================================================
        // Typing
        // =====================================================================

        /// <summary>Opens the chat box and takes the keyboard: gameplay keys and your player's movement stop until it closes.</summary>
        private void Open()
        {
            IsTyping = true;
            Keybinds.Blocked = true;
            _draft = "";
            _openedFrame = Time.frameCount;
            SetPlayerInput(false);
        }

        private void Close()
        {
            IsTyping = false;
            Keybinds.Blocked = false;
            ClosedFrame = Time.frameCount;
            SetPlayerInput(true);
        }

        /// <summary>Stops (or restarts) your player's move / look / jump input, and lets go of anything held.</summary>
        private static void SetPlayerInput(bool on)
        {
#if ENABLE_INPUT_SYSTEM
            NetworkIdentity player = NetworkClient.localPlayer;
            if (player == null) return;
            PlayerInput input = player.GetComponentInChildren<PlayerInput>();
            if (input != null)
            {
                if (on) input.ActivateInput();
                else input.DeactivateInput();
            }
            StarterAssetsInputs held = player.GetComponentInChildren<StarterAssetsInputs>();
            if (held != null && !on)
            {
                held.move = Vector2.zero;
                held.look = Vector2.zero;
                held.jump = false;
                held.sprint = false;
            }
#endif
        }

        private void Send()
        {
            string text = Clean(_draft);
            if (text.Length > 0 && NetworkClient.isConnected)
                NetworkClient.Send(new ChatRequest { name = PlayerName.Value, text = text });
            Close();
        }

        // =====================================================================
        // Network
        // =====================================================================

        /// <summary>
        /// Server: checks the sender is dead and not sending too fast, cleans the message up and forwards it to the dead players only.
        /// </summary>
        private void OnServerChat(NetworkConnectionToClient conn, ChatRequest message)
        {
            if (!IsDead(conn.identity)) return; // the living can't use it
            if (_lastSent.TryGetValue(conn.connectionId, out float last) && Time.unscaledTime - last < MinSendInterval) return;
            string text = Clean(message.text);
            if (text.Length == 0) return;
            _lastSent[conn.connectionId] = Time.unscaledTime;

            string name = PlayerName.Clean(message.name);
            if (name.Length == 0) name = "Pledge";
            // only to the dead
            var broadcast = new ChatBroadcast { name = name, text = text };
            foreach (NetworkConnectionToClient c in NetworkServer.connections.Values)
                if (c != null && c.isReady && IsDead(c.identity)) c.Send(broadcast);
        }

        private void OnClientChat(ChatBroadcast message)
        {
            _lines.Add(new Line { name = message.name, text = Clean(message.text), time = Time.unscaledTime });
            if (_lines.Count > 30) _lines.RemoveAt(0);
        }

        /// <summary>One line, no markup or control characters, at most MaxLength.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new System.Text.StringBuilder(Mathf.Min(text.Length, MaxLength));
            foreach (char c in text)
            {
                if (sb.Length >= MaxLength) break;
                if (char.IsControl(c) || c == '<' || c == '>') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // =====================================================================
        // Drawing
        // =====================================================================

        /// <summary>
        /// Dead only: the typing box (Enter sends, Esc cancels) and the recent lines above it, fading unless the box is open.
        /// </summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!CanChat) return; // hidden while you're alive
            GUI.depth = -50; // over the HUD, under the pause and settings menus

            float s = HudTheme.Scale;
            float width = 560f * s;
            float x = 24f * s;
            float bottom = Screen.height * 0.72f;
            GUIStyle nameStyle = HudTheme.Body(21f, TextAnchor.UpperLeft);
            if (_wrap == null || _wrap.fontSize != nameStyle.fontSize)
                _wrap = new GUIStyle(nameStyle) { wordWrap = true };

            // the box you type in
            if (IsTyping)
            {
                Event e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    e.Use();
                    if (Time.frameCount - _openedFrame > 1) Send(); // not the Enter that opened it (if chat is bound to Enter)
                    return;
                }
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); Close(); return; }

                float h = 36f * s;
                Rect box = new Rect(x, bottom - h, width, h);
                HudTheme.Panel(box);
                GUI.SetNextControlName("TextChatInput");
                _draft = GUI.TextField(HudTheme.Inset(box, 6f * s), _draft, MaxLength, MenuTheme.Field(Mathf.RoundToInt(17f * s)));
                GUI.FocusControl("TextChatInput");
                // the key that opened the chat can land in the box as a letter; drop it
                if (Time.frameCount - _openedFrame <= 2 && _draft.Length == 1 &&
                    string.Equals(_draft, Keybinds.KeyName(GameAction.Chat), System.StringComparison.OrdinalIgnoreCase))
                    _draft = "";

                HudTheme.Text(new Rect(x, box.yMax + 2f * s, width, 22f * s), "Enter: send    Esc: cancel",
                    HudTheme.Body(15f, TextAnchor.UpperLeft), HudTheme.WhiteDim);
                bottom = box.y - 6f * s;
            }

            // newest at the bottom; old lines fade unless the box is open
            float y = bottom;
            int shown = 0;
            for (int i = _lines.Count - 1; i >= 0 && shown < MaxLines; i--)
            {
                Line line = _lines[i];
                float age = Time.unscaledTime - line.time;
                float alpha = IsTyping ? 1f : Mathf.Clamp01((ShowFor + FadeFor - age) / FadeFor);
                if (alpha <= 0f) break;

                string name = line.name + ":";
                float nameWidth = HudTheme.Width(name + " ", nameStyle);
                float textWidth = width - nameWidth;
                float h = Mathf.Max(nameStyle.lineHeight, _wrap.CalcHeight(new GUIContent(line.text), textWidth));
                y -= h + 2f * s;

                Color nameColor = NameColor(line.name);
                nameColor.a = alpha;
                Color textColor = HudTheme.White;
                textColor.a = alpha;
                HudTheme.Text(new Rect(x, y, nameWidth, h), name, nameStyle, nameColor);
                HudTheme.Text(new Rect(x + nameWidth, y, textWidth, h), line.text, _wrap, textColor);
                shown++;
            }
        }

        private static readonly Color[] NameColors =
            { HudTheme.Yellow, HudTheme.Orange, HudTheme.Green, new Color(0.5f, 0.75f, 0.9f), new Color(0.85f, 0.55f, 0.8f) };

        /// <summary>Each name always gets the same color, so you can follow who's talking.</summary>
        private static Color NameColor(string name)
        {
            int hash = 0;
            foreach (char c in name) hash = hash * 31 + c;
            return NameColors[(hash & 0x7fffffff) % NameColors.Length];
        }
    }
}
