using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// Mirror's NetworkManagerHUD (Host / Client / Server buttons), but scaled up and on a rugged wooden board (MenuTheme).
    /// Shown only until you're in a game; after that, the pause menu (Esc) has Leave Game.
    /// Same buttons and behaviour as Mirror's version; Mirror's own file is left untouched so updates don't wipe this.
    /// Temporary until the main menu (#8) replaces it.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Donka Phi Pisa/Big Network Manager HUD")]
    [RequireComponent(typeof(NetworkManager))]
    public class BigNetworkManagerHUD : MonoBehaviour
    {
        [Tooltip("How much bigger than Mirror's default HUD. Also grows with screen resolution (1 = normal size at 1080p).")]
        [Range(1f, 4f)] public float scale = 2f;

        public int offsetX;
        public int offsetY;

        private NetworkManager manager;
        private LanLobbyFinder _lan;
        // the Open Lobbies page; switched only on Layout events so the layout and the drawing never disagree
        private bool _lobbyPage, _wantLobbyPage;
        private GUIStyle _button, _field, _label;

        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            _lan = GetComponent<LanLobbyFinder>();
            if (_lan == null) _lan = gameObject.AddComponent<LanLobbyFinder>();
        }

        private void OnGUI()
        {
            // once you're in a game (host or client), the pause menu (Esc) has Leave Game, so this board hides.
            // A dedicated "Server Only" has no player and no pause menu, so it keeps the board and its Stop button.
            bool inGame = NetworkClient.isConnected && NetworkClient.ready;
            if (inGame || SettingsMenu.IsOpen) return;
            if (Event.current.type == EventType.Layout) _lobbyPage = _wantLobbyPage;

            // scale everything (buttons, text, spacing) together, relative to a 1080p screen
            float s = scale * MenuTheme.MenuScale;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            // rugged wooden board from MenuTheme (sizes here are raw: GUI.matrix does the scaling)
            _button = MenuTheme.Button(17);
            _field = MenuTheme.Field(15);
            _label = MenuTheme.Label(15);

            const float width = 340f;
            float x = (Screen.width / s - width) / 2f + offsetX;
            float y = Screen.height / s * 0.28f + offsetY;
            GUILayout.BeginArea(new Rect(x, y, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);
            GUILayout.Label("DONKA PHI PISA", MenuTheme.Title(34));
            GUILayout.Space(6);

            if (!NetworkClient.isConnected && !NetworkServer.active)
                StartButtons();
            else
                StatusLabels();

            if (NetworkClient.isConnected && !NetworkClient.ready)
            {
                if (GUILayout.Button("Client Ready", _button))
                {
                    NetworkClient.Ready();
                    if (NetworkClient.localPlayer == null)
                        NetworkClient.AddPlayer();
                }
            }

            StopButtons();

            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }

        private void StartButtons()
        {
            if (NetworkClient.active)
            {
                GUILayout.Label($"Connecting to {manager.networkAddress}..", _label);
                if (GUILayout.Button("Cancel Connection Attempt", _button))
                    manager.StopClient();
                return;
            }

            if (_lobbyPage) { LobbyPage(); return; }

            // Server + Client
            if (GUILayout.Button("Host (Server + Client)", _button))
                manager.StartHost();

            int found = _lan != null ? _lan.Games.Count : 0;
            if (GUILayout.Button(found > 0 ? $"View Open Lobbies ({found})" : "View Open Lobbies", _button))
                _wantLobbyPage = true;

            if (GUILayout.Button("Server Only", _button))
                manager.StartServer();

            GUILayout.Space(8);
            if (GUILayout.Button("Settings", _button))
                SettingsMenu.Open();
            if (GUILayout.Button("Exit Game", _button))
                PauseMenu.QuitGame();
        }

        /// <summary>
        /// Games hosted on the same Wi-Fi (found by LanLobbyFinder), one Join button each,
        /// plus joining by IP for networks where LAN discovery is blocked.
        /// </summary>
        private void LobbyPage()
        {
            GUILayout.Label("<b>OPEN LOBBIES</b>  (on your Wi-Fi)", _label);
            if (_lan == null || _lan.Games.Count == 0)
            {
                GUILayout.Label(_lan != null && _lan.Searching ? "Searching for games..." : "LAN search unavailable", _label);
            }
            else
            {
                foreach (LanLobbyFinder.LanGame game in _lan.Games)
                    if (GUILayout.Button($"Join {game.Address}", _button))
                    {
                        _lan.Join(game);
                        _wantLobbyPage = false;
                        break; // the list clears once we're connecting
                    }
            }

            // Client + IP (+ port)
            GUILayout.Space(8);
            GUILayout.Label("<b>JOIN BY IP</b>", _label);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Join", _button))
            {
                manager.StartClient();
                _wantLobbyPage = false;
            }
            manager.networkAddress = GUILayout.TextField(manager.networkAddress, _field);
            if (Transport.active is PortTransport portTransport)
            {
                // TryParse in case someone types non-numeric characters
                if (ushort.TryParse(GUILayout.TextField(portTransport.Port.ToString(), _field), out ushort port))
                    portTransport.Port = port;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8);
            if (GUILayout.Button("Back", _button))
                _wantLobbyPage = false;
        }

        private void StatusLabels()
        {
            if (NetworkServer.active && NetworkClient.active)
                GUILayout.Label($"<b>Host</b>: running via {Transport.active}", _label);
            else if (NetworkServer.active)
                GUILayout.Label($"<b>Server</b>: running via {Transport.active}", _label);
            else if (NetworkClient.isConnected)
                GUILayout.Label($"<b>Client</b>: connected to {manager.networkAddress} via {Transport.active}", _label);
        }

        private void StopButtons()
        {
            if (NetworkServer.active && NetworkClient.isConnected)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Stop Host", _button))
                    manager.StopHost();
                if (GUILayout.Button("Stop Client", _button))
                    manager.StopClient();
                GUILayout.EndHorizontal();
            }
            else if (NetworkClient.isConnected)
            {
                if (GUILayout.Button("Stop Client", _button))
                    manager.StopClient();
            }
            else if (NetworkServer.active)
            {
                if (GUILayout.Button("Stop Server", _button))
                    manager.StopServer();
            }
        }
    }
}
