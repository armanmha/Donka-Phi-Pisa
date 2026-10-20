using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// Mirror's NetworkManagerHUD (Host / Client / Server buttons), but scaled up so it's easy to click while testing.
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

        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
        }

        private void OnGUI()
        {
            // scale everything (buttons, text, spacing) together, relative to a 1080p screen
            float s = scale * Mathf.Max(0.5f, Screen.height / 1080f);
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            GUILayout.BeginArea(new Rect(10 + offsetX, 40 + offsetY, 300, 9999));

            if (!NetworkClient.isConnected && !NetworkServer.active)
                StartButtons();
            else
                StatusLabels();

            if (NetworkClient.isConnected && !NetworkClient.ready)
            {
                if (GUILayout.Button("Client Ready"))
                {
                    NetworkClient.Ready();
                    if (NetworkClient.localPlayer == null)
                        NetworkClient.AddPlayer();
                }
            }

            StopButtons();

            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }

        private void StartButtons()
        {
            if (!NetworkClient.active)
            {
                // Server + Client
                if (GUILayout.Button("Host (Server + Client)"))
                    manager.StartHost();

                // Client + IP (+ port)
                GUILayout.BeginHorizontal();

                if (GUILayout.Button("Client"))
                    manager.StartClient();

                manager.networkAddress = GUILayout.TextField(manager.networkAddress);
                if (Transport.active is PortTransport portTransport)
                {
                    // TryParse in case someone types non-numeric characters
                    if (ushort.TryParse(GUILayout.TextField(portTransport.Port.ToString()), out ushort port))
                        portTransport.Port = port;
                }

                GUILayout.EndHorizontal();

                if (GUILayout.Button("Server Only"))
                    manager.StartServer();
            }
            else
            {
                GUILayout.Label($"Connecting to {manager.networkAddress}..");
                if (GUILayout.Button("Cancel Connection Attempt"))
                    manager.StopClient();
            }
        }

        private void StatusLabels()
        {
            if (NetworkServer.active && NetworkClient.active)
                GUILayout.Label($"<b>Host</b>: running via {Transport.active}");
            else if (NetworkServer.active)
                GUILayout.Label($"<b>Server</b>: running via {Transport.active}");
            else if (NetworkClient.isConnected)
                GUILayout.Label($"<b>Client</b>: connected to {manager.networkAddress} via {Transport.active}");
        }

        private void StopButtons()
        {
            if (NetworkServer.active && NetworkClient.isConnected)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Stop Host"))
                    manager.StopHost();
                if (GUILayout.Button("Stop Client"))
                    manager.StopClient();
                GUILayout.EndHorizontal();
            }
            else if (NetworkClient.isConnected)
            {
                if (GUILayout.Button("Stop Client"))
                    manager.StopClient();
            }
            else if (NetworkServer.active)
            {
                if (GUILayout.Button("Stop Server"))
                    manager.StopServer();
            }
        }
    }
}
