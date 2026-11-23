using Mirror;
using UnityEngine;
using DonkaPhiPisa.UI;

namespace DonkaPhiPisa.Networking
{
    // Sent from the server to clients when a new player connects
    public struct PlayerJoinedMessage : NetworkMessage
    {
        public int playerCount;
    }

    public class LobbyNetworkManager : NetworkManager
    {
        [Header("UI")]
        [SerializeField] private LobbyNotificationHUD notificationHUD;

        // ---------- SERVER SIDE ----------

        public override void OnServerConnect(NetworkConnectionToClient conn)
        {
            base.OnServerConnect(conn);

            int count = NetworkServer.connections.Count;
            Debug.Log($"[Server] Player connected. ID: {conn.connectionId}, total: {count}");

            var msg = new PlayerJoinedMessage { playerCount = count };

            // Tell everyone except the player who just joined
            foreach (NetworkConnectionToClient other in NetworkServer.connections.Values)
            {
                if (other != conn)
                    other.Send(msg);
            }
        }

        // ---------- CLIENT SIDE ----------

        public override void OnStartClient()
        {
            base.OnStartClient();
            NetworkClient.RegisterHandler<PlayerJoinedMessage>(OnPlayerJoinedMessage);
        }

        private void OnPlayerJoinedMessage(PlayerJoinedMessage msg)
        {
            Debug.Log($"[Client] Join message received. Players: {msg.playerCount}");

            if (notificationHUD != null)
                notificationHUD.ShowNotification($"A player joined! ({msg.playerCount} in lobby)");
            else
                Debug.LogWarning("LobbyNetworkManager: notificationHUD is not assigned in the Inspector.");
        }
    }
}