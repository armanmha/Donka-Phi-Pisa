using System.Collections.Generic;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    // Sent from the server to clients when a new player joins
    public struct PlayerJoinedMessage : NetworkMessage
    {
        public int playerCount;
    }

    /// <summary>
    /// A "player joined" pop-up (in the title menu's style, see LobbyNotificationHUD) for everyone already in the game when someone new joins (Moustafa's join
    /// notification). It creates itself when the game starts and needs no setup in any scene, so it works with
    /// whichever NetworkManager is running (the title screen's, or a level's when that scene is played directly)
    /// and survives Title Screen > Set Up Networking re-copying the NetworkManager.
    ///
    /// The server announces a player once their character has spawned, to every other ready player (the host
    /// included). It watches the connections instead of overriding NetworkManager.OnServerConnect, so it doesn't
    /// need a NetworkManager subclass. Moving between levels doesn't announce anyone again.
    /// </summary>
    public class PlayerJoinNotifier : MonoBehaviour
    {
        private readonly HashSet<int> _announced = new HashSet<int>();
        private readonly List<int> _gone = new List<int>();
        private bool _serverHooked, _clientHooked;
        private LobbyNotificationHUD _hud;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<PlayerJoinNotifier>() != null) return;
            var go = new GameObject("Player Join Notifier");
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerJoinNotifier>();
        }

        private void Awake() => _hud = gameObject.AddComponent<LobbyNotificationHUD>();

        private void Update()
        {
            // message handlers are cleared whenever the client shuts down, so hook up again each time one starts
            if (NetworkClient.active && !_clientHooked)
            {
                NetworkClient.ReplaceHandler<PlayerJoinedMessage>(OnPlayerJoinedMessage);
                _clientHooked = true;
            }
            else if (!NetworkClient.active) _clientHooked = false;

            if (!NetworkServer.active)
            {
                _serverHooked = false;
                _announced.Clear();
                return;
            }
            if (!_serverHooked)
            {
                // whoever is already in when the server starts (the host) doesn't get announced
                _announced.Clear();
                foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values) _announced.Add(conn.connectionId);
                _serverHooked = true;
            }
            ServerAnnounceNewPlayers();
        }

        private void ServerAnnounceNewPlayers()
        {
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
            {
                if (conn == null || conn.identity == null || _announced.Contains(conn.connectionId)) continue;
                _announced.Add(conn.connectionId);

                int count = NetworkServer.connections.Count;
                Debug.Log($"[Server] Player joined. ID: {conn.connectionId}, total: {count}");
                var msg = new PlayerJoinedMessage { playerCount = count };

                // tell everyone except the player who just joined
                foreach (NetworkConnectionToClient other in NetworkServer.connections.Values)
                    if (other != conn && other.isReady) other.Send(msg);
            }

            // forget players who left, so the set doesn't grow forever
            _gone.Clear();
            foreach (int id in _announced)
                if (!NetworkServer.connections.ContainsKey(id)) _gone.Add(id);
            foreach (int id in _gone) _announced.Remove(id);
        }

        private void OnPlayerJoinedMessage(PlayerJoinedMessage msg)
        {
            Debug.Log($"[Client] Join message received. Players: {msg.playerCount}");
            _hud.ShowNotification("A player joined", $"{msg.playerCount} {(msg.playerCount == 1 ? "player" : "players")} in the lobby");
        }
    }
}
