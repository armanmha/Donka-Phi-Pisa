using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Esc menu while in a game: Resume, Leave Game, Quit Game, on a rugged wooden board (MenuTheme).
    /// It's multiplayer, so the world keeps going; opening it just frees the cursor and stops your character
    /// reacting to the keyboard and mouse. Other scripts check PauseMenu.IsOpen before reading keys.
    ///
    /// Creates itself when the game starts (no scene setup needed) and only works once you're in a game.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        /// <summary>True while the menu is up. Gameplay scripts ignore input while this is true.</summary>
        public static bool IsOpen { get; private set; }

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

        private static bool InGame => NetworkClient.isConnected && NetworkClient.ready && NetworkClient.localPlayer != null;

        private void Update()
        {
            if (!InGame)
            {
                if (IsOpen) Close(lockCursor: false);
                return;
            }

            if (EscPressed())
            {
                if (IsOpen) Close(lockCursor: true);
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
        }

        private void Close(bool lockCursor)
        {
            IsOpen = false;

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

        private void OnGUI()
        {
            if (!IsOpen) return;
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
