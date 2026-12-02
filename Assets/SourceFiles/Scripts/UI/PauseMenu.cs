using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// A themed pause menu that replaces the wooden board (the title screen's style, built by
    /// Tools > Donka Phi Pisa > Title Screen > Build Pause Menu into Resources/UI/Pause Menu).
    /// </summary>
    public interface IPauseMenuSkin
    {
        void Show();
        void Hide();
        /// <summary>True while Esc belongs to the menu itself (going back from a submenu, cancelling a rebind).</summary>
        bool ConsumesEsc { get; }
    }

    /// <summary>
    /// Esc menu while in a game: Resume, Settings, Leave Game, Quit Game, on a rugged wooden board (MenuTheme).
    /// A "?" in the top-right corner of the screen flips the board to a list of every key.
    /// It's multiplayer, so the world keeps going; opening it just frees the cursor and stops your character
    /// reacting to the keyboard and mouse. Other scripts check PauseMenu.IsOpen before reading keys.
    ///
    /// Creates itself when the game starts (no scene setup needed) and only works once you're in a game.
    /// If Resources/UI/Pause Menu exists (the title screen-styled menu), that's shown instead of the board.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        /// <summary>True while the menu is up. Gameplay scripts ignore input while this is true.</summary>
        public static bool IsOpen { get; private set; }

        private const string SkinPath = "UI/Pause Menu";

        private static PauseMenu _instance;
        private IPauseMenuSkin _skin;
        private bool _skinLoaded;

        /// <summary>Closes the menu and goes back to playing (the themed menu's Resume).</summary>
        public static void Resume()
        {
            if (_instance != null && IsOpen) _instance.Close(lockCursor: true);
        }

        /// <summary>Leaves the game (or ends it, for the host). The themed menu's Leave Game.</summary>
        public static void Leave()
        {
            if (_instance != null) _instance.LeaveGame();
        }

        private IPauseMenuSkin Skin
        {
            get
            {
                if (_skinLoaded) return _skin;
                _skinLoaded = true;
                GameObject prefab = Resources.Load<GameObject>(SkinPath);
                if (prefab == null) return null;
                GameObject go = Instantiate(prefab);
                go.name = prefab.name;
                DontDestroyOnLoad(go);
                go.SetActive(false);
                _skin = go.GetComponent<IPauseMenuSkin>();
                return _skin;
            }
        }

        private void Awake() => _instance = this;

/// <summary>Makes the one Pause Menu object when the game starts; it lives across scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<PauseMenu>() != null) return;
            GameObject go = new GameObject("Pause Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<PauseMenu>();
        }

        private StarterAssetsInputs _inputs;
#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
        private bool _disabledPlayerInput;
#endif

        private static bool InGame => NetworkClient.isConnected && NetworkClient.ready && DonkaPhiPisa.Networking.LobbyMember.HasGameBody;

/// <summary>Esc opens / closes the menu, unless it belongs to something else this frame (Settings, the chat, the map,
/// or the themed menu going back a screen). Closes the menu if you leave the game.</summary>
        private void Update()
        {
            if (!InGame)
            {
                if (IsOpen) Close(lockCursor: false);
                return;
            }

            // Esc while Settings is up just closes Settings (back to this menu); Esc while typing in chat just closes the chat
            if (SettingsMenu.IsOpen || SettingsMenu.ClosedFrame == Time.frameCount) return;
            if (Networking.TextChat.IsTyping || Networking.TextChat.ClosedFrame == Time.frameCount) return;
            if (MapHUD.IsOpen || MapHUD.ClosedFrame == Time.frameCount) return; // Esc just closes the map

            if (EscPressed())
            {
                if (IsOpen && _skin != null && _skin.ConsumesEsc) { } // the themed menu is going back a screen
                else if (_showControls) _showControls = false; // Esc backs out of the controls list first
                else if (IsOpen) Close(lockCursor: true);
                else Open();
            }
        }

        private void OnDisable()
        {
            if (IsOpen) Close(lockCursor: false);
        }

        // ---------------- open / close ----------------

        private void Open()
        {
            IsOpen = true;
            _showControls = false;

            // stop the character moving and looking around while the menu is up
            NetworkIdentity player = NetworkClient.localPlayer;
            _inputs = player.GetComponentInChildren<StarterAssetsInputs>();
            if (_inputs != null)
            {
                _inputs.cursorLocked = false; // so regaining window focus doesn't re-lock the cursor
                _inputs.cursorInputForLook = false;
                _inputs.move = Vector2.zero;
                _inputs.look = Vector2.zero;
                _inputs.jump = false;
                _inputs.sprint = false;
            }
#if ENABLE_INPUT_SYSTEM
            _playerInput = player.GetComponentInChildren<PlayerInput>();
            _disabledPlayerInput = _playerInput != null && _playerInput.enabled;
            if (_disabledPlayerInput) _playerInput.enabled = false;
#endif

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Skin != null) Skin.Show();
        }

        /// <summary>Hides the menu and gives the character back its input. lockCursor is false when leaving the game,
        /// so the cursor stays free for the menus.</summary>
        private void Close(bool lockCursor)
        {
            IsOpen = false;
            if (_skin != null) _skin.Hide();

            if (_inputs != null)
            {
                _inputs.cursorLocked = true;
                _inputs.cursorInputForLook = true;
            }
#if ENABLE_INPUT_SYSTEM
            if (_disabledPlayerInput && _playerInput != null) _playerInput.enabled = true;
            _disabledPlayerInput = false;
#endif
            _inputs = null;

            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;
        }

        /// <summary>Closes the menu and disconnects: the host stops hosting (ending it for everyone), a client just leaves.</summary>
        private void LeaveGame()
        {
            Close(lockCursor: false);
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null) return;
            if (NetworkServer.active && NetworkClient.isConnected) manager.StopHost();
            else if (NetworkClient.isConnected) manager.StopClient();
        }

        /// <summary>Quits the game (or stops Play mode in the editor). Also used by the Host / Client menu.</summary>
        public static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------- drawing ----------------

/// <summary>Draws the wooden board (or the controls list behind the "?"). Skipped when the themed menu is in use.</summary>
        private void OnGUI()
        {
            if (IsOpen && !SettingsMenu.IsOpen && !_showControls && _skin == null) DrawRejoin(); // the themed menu shows its own
            if (!IsOpen || SettingsMenu.IsOpen || _skin != null) return; // the themed menu draws itself
            GUI.depth = -100; // on top of every HUD

            // darken the game behind the menu
            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = old;
            }

            float s = MenuTheme.MenuScale * 1.3f;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            // "?" in the top-right corner of the screen: flips to the controls list (and back)
            const float help = 50f, edge = 18f;
            if (GUI.Button(new Rect(Screen.width / s - help - edge, edge, help, help), _showControls ? "X" : "?", MenuTheme.Button(26)))
                _showControls = !_showControls;

            if (_showControls)
            {
                DrawControls(s);
                GUI.matrix = oldMatrix;
                return;
            }

            const float width = 320f;
            float x = (Screen.width / s - width) / 2f;
            float y = Screen.height / s * 0.26f;
            GUILayout.BeginArea(new Rect(x, y, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);

            GUILayout.Label("PAUSED", MenuTheme.Title(44));
            GUIStyle note = MenuTheme.Label(13);
            note.alignment = TextAnchor.MiddleCenter;
            GUILayout.Label("The woods don't wait. The game keeps going.", note);
            note.alignment = TextAnchor.UpperLeft;
            GUILayout.Space(10);

            GUIStyle button = MenuTheme.Button(20);
            if (GUILayout.Button("Resume", button)) Close(lockCursor: true);
            if (GUILayout.Button("Settings", button)) SettingsMenu.Open();
            // the host leaving ends the game for everyone
            if (GUILayout.Button(NetworkServer.active ? "End Game" : "Leave Game", button)) LeaveGame();
            if (GUILayout.Button("Quit Game", button)) QuitGame();

            GUILayout.Space(6);
            GUIStyle hint = MenuTheme.Label(12);
            hint.alignment = TextAnchor.MiddleCenter;
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUILayout.Label("[Esc]  Resume", hint);
            GUI.color = Color.white;
            hint.alignment = TextAnchor.UpperLeft;

            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }

        /// <summary>A small board at the bottom of the screen: how to get back into this game if you drop out (issue #267).</summary>
        private static void DrawRejoin()
        {
            string line = DonkaPhiPisa.Networking.RejoinInfo.Line();
            if (line == null) return;
            GUI.depth = -100;
            float s = HudTheme.Scale;
            GUIStyle style = HudTheme.Body(18f);
            float w = HudTheme.Width(line, style) + 48f * s, h = 40f * s;
            Rect r = new Rect((Screen.width - w) / 2f, Screen.height - h - 28f * s, w, h);
            HudTheme.Panel(r);
            HudTheme.Text(r, line, style, HudTheme.Yellow);
        }

        // ---------------- controls list (the "?") ----------------

        private bool _showControls;

        // the keys you've bound in Settings > Controls
        private static string K(GameAction action) => Keybinds.KeyName(action);

        private static string[][] ControlRows => new[]
        {
            new[] { $"{K(GameAction.MoveForward)}{K(GameAction.MoveLeft)}{K(GameAction.MoveBack)}{K(GameAction.MoveRight)}", "Move" },
            new[] { K(GameAction.Sprint), "Sprint  (uses stamina)" },
            new[] { K(GameAction.Crouch), "Crouch" },
            new[] { K(GameAction.Jump), "Jump" },
            new[] { "Mouse", "Look around" },
            new[] { K(GameAction.Interact), "Interact / pick up / charge" },
            new[] { K(GameAction.Drop), "Drop item / paddle" },
            new[] { "1 - 4", "Pick item  (or scroll)" },
            new[] { K(GameAction.Flashlight), "Flashlight  /  hold to drink" },
            new[] { K(GameAction.Reload), "Swap in a battery" },
            new[] { K(GameAction.PledgeCard), "Pledge card, objectives and players (hold)" },
            new[] { K(GameAction.Chat), "Text chat, once you die  (Enter sends)" },
            new[] { K(GameAction.PushToTalk), "Push to talk  (if it's on in Settings)" },
            new[] { "Esc", "Pause menu" },
        };

        private static string[][] DonkeyRows => new[]
        {
            new[] { K(GameAction.Interact), "Get on / get off" },
            new[] { K(GameAction.MoveForward), "Ride where you look" },
            new[] { $"{K(GameAction.MoveLeft)} / {K(GameAction.MoveRight)}", "Turn" },
            new[] { K(GameAction.Sprint), "Gallop" },
        };

        private static readonly string[][] MinigameRows =
        {
            new[] { "Space", "Push-ups: hit the zone" },
            new[] { "Space", "Chug: hold to drink" },
            new[] { "1 2 3", "Rock, paper, scissors" },
        };

        /// <summary>The "?" page: every key on foot, on a donkey and in the minigames, with a Back button.</summary>
        private void DrawControls(float menuScale)
        {
            // a bit smaller than the pause board, so the whole list fits on screen
            float s = menuScale * 0.8f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            const float width = 420f;
            float x = (Screen.width / s - width) / 2f;
            float y = Screen.height / s * 0.04f;
            GUILayout.BeginArea(new Rect(x, y, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);

            GUILayout.Label("CONTROLS", MenuTheme.Title(40));
            Section("ON FOOT");
            foreach (string[] row in ControlRows) ControlRow(row[0], row[1]);
            Section("RIDING A DONKEY");
            foreach (string[] row in DonkeyRows) ControlRow(row[0], row[1]);
            Section("HAZING MINIGAMES");
            foreach (string[] row in MinigameRows) ControlRow(row[0], row[1]);

            GUILayout.Space(12);
            if (GUILayout.Button("Back", MenuTheme.Button(20))) _showControls = false;

            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        /// <summary>A small faded heading in the controls list.</summary>
        private static void Section(string title)
        {
            GUILayout.Space(8);
            GUIStyle style = MenuTheme.Title(18);
            style.alignment = TextAnchor.MiddleLeft;
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUILayout.Label(title, style);
            GUI.color = Color.white;
            style.alignment = TextAnchor.MiddleCenter;
        }

        private static void ControlRow(string key, string action)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(key, MenuTheme.Keycap(15), GUILayout.Width(86));
            GUILayout.Label(action, MenuTheme.Label(15));
            GUILayout.EndHorizontal();
        }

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
