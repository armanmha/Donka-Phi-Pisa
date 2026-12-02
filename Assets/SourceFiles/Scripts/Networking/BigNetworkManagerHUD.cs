using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// The start board: your name, Host Online Lobby (EOS, from anywhere), Host on Wi-Fi, and Open Lobbies (online lobbies,
    /// Wi-Fi games and Join by IP), on a rugged wooden board (MenuTheme). Grew out of Mirror's NetworkManagerHUD.
    /// Shown only until you're in a game; after that, the pause menu (Esc) has Leave Game.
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
        private OnlineLobbies _online;
        private string _nameDraft; // what's in the Name box; saved to PlayerName when you host/join/leave the page
        // the Open Lobbies page; switched only on Layout events so the layout and the drawing never disagree
        private bool _lobbyPage, _wantLobbyPage;
        private GUIStyle _button, _field, _label;

        /// <summary>Adds the Wi-Fi finder and the online lobbies on this object if the scene doesn't have them already.</summary>
        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            _lan = GetComponent<LanLobbyFinder>();
            if (_lan == null) _lan = gameObject.AddComponent<LanLobbyFinder>();
            _online = GetComponent<OnlineLobbies>();
            if (_online == null) _online = gameObject.AddComponent<OnlineLobbies>();
            _nameDraft = PlayerName.Value;
        }

        /// <summary>Draws the board (start buttons or the lobby page, then the stop buttons) until you're in a game.</summary>
        private void OnGUI()
        {
            // once you're in a game (host or client), the pause menu (Esc) has Leave Game, so this board hides.
            // A dedicated "Server Only" has no player and no pause menu, so it keeps the board and its Stop button.
            bool inGame = NetworkClient.isConnected && NetworkClient.ready;
            if (inGame || SettingsMenu.IsOpen) return;
            if (Event.current.type == EventType.Layout)
            {
                _lobbyPage = _wantLobbyPage;
                if (_online != null) _online.WantList = _lobbyPage; // keep the online list fresh while it's open
            }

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
            float y = Screen.height / s * 0.2f + offsetY;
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

        /// <summary>
        /// Not connected yet: your name, Host Online Lobby, Host on Wi-Fi, View Open Lobbies, Settings and Exit Game.
        /// While a join is in progress it's just a Cancel button; on the lobby page it draws that instead.
        /// </summary>
        private void StartButtons()
        {
            if (NetworkClient.active)
            {
                bool online = Transport.active is EpicTransport.EosTransport; // its address is a long EOS id, not worth showing
                GUILayout.Label(online ? "Connecting to the host..." : $"Connecting to {manager.networkAddress}..", _label);
                if (GUILayout.Button("Cancel Connection Attempt", _button))
                    manager.StopClient();
                return;
            }

            if (_lobbyPage) { LobbyPage(); return; }

            // your name, shown to everyone online (your lobby is "<name>'s lobby")
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", _label, GUILayout.Width(60));
            _nameDraft = GUILayout.TextField(_nameDraft, PlayerName.MaxLength, _field);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);

            // online (from anywhere, through Epic) or just on this Wi-Fi
            bool canHostOnline = _online != null && _online.Available;
            bool wasEnabled = GUI.enabled;
            GUI.enabled = canHostOnline;
            if (GUILayout.Button(canHostOnline ? "Host Online Lobby" : $"Host Online Lobby ({OnlineStatus()})", _button))
            {
                SaveName();
                _online.Host();
            }
            GUI.enabled = wasEnabled;

            if (GUILayout.Button("Host on Wi-Fi", _button))
            {
                SaveName();
                manager.StartHost();
            }

            int found = (_lan != null ? _lan.Games.Count : 0) + (_online != null ? _online.Lobbies.Count : 0);
            if (GUILayout.Button(found > 0 ? $"View Open Lobbies ({found})" : "View Open Lobbies", _button))
            {
                SaveName();
                _wantLobbyPage = true;
            }

            if (_online != null && !string.IsNullOrEmpty(_online.Message) && _online.Status != OnlineLobbies.State.SigningIn)
                GUILayout.Label(_online.Message, _label);

            GUILayout.Space(8);
            if (GUILayout.Button("Settings", _button))
                SettingsMenu.Open();
            if (GUILayout.Button("Exit Game", _button))
                PauseMenu.QuitGame();
        }

        /// <summary>
        /// Online lobbies from anywhere (OnlineLobbies, through Epic) and games hosted on the same Wi-Fi
        /// (LanLobbyFinder), one Join button each, plus joining by IP for networks where LAN discovery is blocked.
        /// </summary>
        private void LobbyPage()
        {
            GUILayout.Label("<b>ONLINE LOBBIES</b>", _label);
            if (_online == null || _online.Lobbies.Count == 0)
            {
                string status = _online == null ? "Online play unavailable"
                    : !string.IsNullOrEmpty(_online.Message) ? _online.Message
                    : "Searching...";
                GUILayout.Label(status, _label);
            }
            else
            {
                bool wasEnabled = GUI.enabled;
                foreach (OnlineLobbies.OnlineLobby lobby in _online.Lobbies)
                {
                    GUI.enabled = wasEnabled && _online.Available && !lobby.Full;
                    if (GUILayout.Button($"{lobby.name}  ({lobby.players}/{lobby.maxPlayers})", _button))
                    {
                        _online.Join(lobby);
                        _wantLobbyPage = false;
                        break; // joining changes the list
                    }
                }
                GUI.enabled = wasEnabled;
                if (_online.Status == OnlineLobbies.State.Busy && !string.IsNullOrEmpty(_online.Message))
                    GUILayout.Label(_online.Message, _label);
            }

            GUILayout.Space(8);
            GUILayout.Label("<b>ON YOUR WI-FI</b>", _label);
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
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back", _button))
                _wantLobbyPage = false;
            if (GUILayout.Button("Server Only", _button))
                manager.StartServer();
            GUILayout.EndHorizontal();
        }

        /// <summary>Why Host Online Lobby is greyed out, shown next to the button.</summary>
        private string OnlineStatus()
        {
            if (_online == null) return "unavailable";
            switch (_online.Status)
            {
                case OnlineLobbies.State.SigningIn: return "signing in...";
                case OnlineLobbies.State.Busy: return "busy...";
                default: return "unavailable";
            }
        }

        private void SaveName()
        {
            PlayerName.Value = _nameDraft;
            _nameDraft = PlayerName.Value; // cleaned up (or the old one, if the box was emptied)
        }

        /// <summary>Once started: whether we're the host, a server or a client, and over which transport.</summary>
        private void StatusLabels()
        {
            if (NetworkServer.active && NetworkClient.active)
                GUILayout.Label($"<b>Host</b>: running via {Transport.active}", _label);
            else if (NetworkServer.active)
                GUILayout.Label($"<b>Server</b>: running via {Transport.active}", _label);
            else if (NetworkClient.isConnected)
                GUILayout.Label($"<b>Client</b>: connected to {manager.networkAddress} via {Transport.active}", _label);
        }

        /// <summary>Stop Host / Stop Client / Stop Server, whichever fits what's running.</summary>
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
