using System.Collections.Generic;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    // Sent from the server to clients when a new player joins
    public struct PlayerJoinedMessage : NetworkMessage
    {
        public string name;
        public int playerCount;
    }

    // Sent from the server to everyone still in the game when a player leaves
    public struct PlayerLeftMessage : NetworkMessage
    {
        public string name;
        public int playerCount;
    }

    /// <summary>
    /// "Aaron joined" / "Aaron left" notices (see LobbyNotificationHUD; names come from PlayerRoster) for everyone
    /// else in the game (Moustafa's join notification). It creates itself when the game starts and needs no setup in any scene, so it works with
    /// whichever NetworkManager is running (the title screen's, or a level's when that scene is played directly)
    /// and survives Title Screen > Set Up Networking re-copying the NetworkManager.
    ///
    /// The server announces a player once their character has spawned, to every other ready player (the host
    /// included). It watches the connections instead of overriding NetworkManager.OnServerConnect, so it doesn't
    /// need a NetworkManager subclass. Moving between levels doesn't announce anyone again. When a player who was
    /// announced (or was there from the start) disconnects, everyone still in the game is told.
    /// </summary>
    public class PlayerJoinNotifier : MonoBehaviour
    {
        private readonly Dictionary<int, string> _announced = new Dictionary<int, string>(); // connection -> name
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

        /// <summary>
        /// Every frame: hooks up the client's message handlers when a client starts, and on the server announces joins and leaves.
        /// </summary>
        private void Update()
        {
            // message handlers are cleared whenever the client shuts down, so hook up again each time one starts
            if (NetworkClient.active && !_clientHooked)
            {
                NetworkClient.ReplaceHandler<PlayerJoinedMessage>(OnPlayerJoinedMessage);
                NetworkClient.ReplaceHandler<PlayerLeftMessage>(OnPlayerLeftMessage);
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
                foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values) _announced[conn.connectionId] = PlayerRoster.ServerNameOf(conn);
                _serverHooked = true;
            }
            ServerAnnounceNewPlayers();
        }

        /// <summary>
        /// Server: tells every other ready player about anyone whose character just spawned, and tells everyone still here
        /// about anyone announced earlier who has disconnected.
        /// </summary>
        private void ServerAnnounceNewPlayers()
        {
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
            {
                if (conn == null || conn.identity == null || _announced.ContainsKey(conn.connectionId)) continue;
                string name = PlayerRoster.ServerNameOf(conn); // they send their name on connecting, well before spawning
                _announced[conn.connectionId] = name;

                int count = NetworkServer.connections.Count;
                Debug.Log($"[Server] {name} joined. ID: {conn.connectionId}, total: {count}");
                var msg = new PlayerJoinedMessage { name = name, playerCount = count };

                // tell everyone except the player who just joined
                foreach (NetworkConnectionToClient other in NetworkServer.connections.Values)
                    if (other != conn && other.isReady) other.Send(msg);
            }

            // players who left: tell everyone still here, and forget them so the set doesn't grow forever
            _gone.Clear();
            foreach (int id in _announced.Keys)
                if (!NetworkServer.connections.ContainsKey(id)) _gone.Add(id);
            foreach (int id in _gone)
            {
                string name = _announced[id];
                _announced.Remove(id);
                int count = NetworkServer.connections.Count;
                Debug.Log($"[Server] {name} left. ID: {id}, total: {count}");
                var msg = new PlayerLeftMessage { name = name, playerCount = count };
                foreach (NetworkConnectionToClient other in NetworkServer.connections.Values)
                    if (other.isReady) other.Send(msg);
            }
        }

        private void OnPlayerJoinedMessage(PlayerJoinedMessage msg)
        {
            Debug.Log($"[Client] {msg.name} joined. Players: {msg.playerCount}");
            _hud.ShowNotification($"{OrFallback(msg.name)} joined", InLobby(msg.playerCount));
        }

        private void OnPlayerLeftMessage(PlayerLeftMessage msg)
        {
            Debug.Log($"[Client] {msg.name} left. Players: {msg.playerCount}");
            _hud.ShowNotification($"{OrFallback(msg.name)} left", InLobby(msg.playerCount));
        }

        public static string InLobby(int count) => $"{count} in lobby";

        private static string OrFallback(string name) => string.IsNullOrEmpty(name) ? PlayerRoster.Fallback : name;
    }
}
