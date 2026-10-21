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
        private GUIStyle _button, _field, _label;

        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
        }

        private void OnGUI()
        {
            // once you're in a game (host or client), the pause menu (Esc) has Leave Game, so this board hides.
            // A dedicated "Server Only" has no player and no pause menu, so it keeps the board and its Stop button.
            bool inGame = NetworkClient.isConnected && NetworkClient.ready;
            if (inGame || SettingsMenu.IsOpen) return;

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
            if (!NetworkClient.active)
            {
                // Server + Client
                if (GUILayout.Button("Host (Server + Client)", _button))
                    manager.StartHost();

                // Client + IP (+ port)
                GUILayout.BeginHorizontal();

                if (GUILayout.Button("Client", _button))
                    manager.StartClient();

                manager.networkAddress = GUILayout.TextField(manager.networkAddress, _field);
                if (Transport.active is PortTransport portTransport)
                {
                    // TryParse in case someone types non-numeric characters
                    if (ushort.TryParse(GUILayout.TextField(portTransport.Port.ToString(), _field), out ushort port))
                        portTransport.Port = port;
                }

                GUILayout.EndHorizontal();

                if (GUILayout.Button("Server Only", _button))
                    manager.StartServer();

                GUILayout.Space(8);
                if (GUILayout.Button("Settings", _button))
                    SettingsMenu.Open();
                if (GUILayout.Button("Exit Game", _button))
                    PauseMenu.QuitGame();
            }
            else
            {
                GUILayout.Label($"Connecting to {manager.networkAddress}..", _label);
                if (GUILayout.Button("Cancel Connection Attempt", _button))
                    manager.StopClient();
            }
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
