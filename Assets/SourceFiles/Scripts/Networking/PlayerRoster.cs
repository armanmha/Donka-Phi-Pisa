using System;
using System.Collections.Generic;
using System.Text;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    // Client -> server: the name I go by (PlayerName.Value), sent when I connect and whenever it changes
    public struct PlayerNameMessage : NetworkMessage
    {
        public string name;
    }

    /// <summary>One player in the game, as the server sees them.</summary>
    public struct RosterEntry
    {
        public int connectionId; // stable for the whole session (player objects get new netIds every level)
        public uint netId;       // their player object right now, 0 while they're loading in
        public string name;
        public int pingMs;       // 0 for the host
        public bool isHost;
    }

    // Server -> everyone: the whole list, whenever it changes and every couple of seconds (for the pings)
    public struct RosterMessage : NetworkMessage
    {
        public RosterEntry[] entries;
    }

    /// <summary>
    /// Everyone's real name, on every screen. Each client tells the server its PlayerName, the server keeps them
    /// (making duplicates unique: "Aaron", "Aaron 2") and sends the list to everyone, with each player's ping.
    /// Use NameOf(...) for the name of a player object, ServerNameOf(...) on the server, Entries for the list.
    ///
    /// Creates itself when the game starts and needs no scene setup or NetworkBehaviour on the player prefab
    /// (it works with plain network messages, like PlayerJoinNotifier).
    /// </summary>
    public class PlayerRoster : MonoBehaviour
    {
        public const string Fallback = "Player";
        private const float PingRefreshSeconds = 2f;

        private static PlayerRoster _instance;
        private static readonly List<RosterEntry> _entries = new List<RosterEntry>();

        /// <summary>Everyone in the game, host first (client side; empty when not connected).</summary>
        public static IReadOnlyList<RosterEntry> Entries => _entries;

        /// <summary>Fires on clients whenever a new list arrives.</summary>
        public static event Action Changed;

        // server
        private readonly Dictionary<int, string> _names = new Dictionary<int, string>();
        private readonly List<int> _gone = new List<int>();
        private bool _serverHooked;
        private string _lastSignature;
        private float _nextBroadcast;

        // client
        private bool _clientHooked;
        private string _sentName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<PlayerRoster>() != null) return;
            var go = new GameObject("Player Roster");
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerRoster>();
        }

        private void Awake() => _instance = this;

        // ---------------- lookups ----------------

        /// <summary>The name of whoever owns this player object (client or server), or "Player" if unknown.</summary>
        public static string NameOf(NetworkIdentity player)
        {
            if (player == null) return Fallback;
            if (NetworkServer.active && player.connectionToClient != null) return ServerNameOf(player.connectionToClient);
            foreach (RosterEntry e in _entries)
                if (e.netId == player.netId) return e.name;
            return Fallback;
        }

        /// <summary>The entry for this player object, if the list has it.</summary>
        public static bool TryGet(uint netId, out RosterEntry entry)
        {
            foreach (RosterEntry e in _entries)
                if (e.netId == netId && netId != 0) { entry = e; return true; }
            entry = default;
            return false;
        }

        /// <summary>Server only: the name this connection goes by.</summary>
        public static string ServerNameOf(NetworkConnectionToClient conn)
        {
            if (conn == null || _instance == null) return Fallback;
            return _instance._names.TryGetValue(conn.connectionId, out string name) ? name : Fallback;
        }

        // ---------------- running ----------------

        private void Update()
        {
            UpdateClient();
            UpdateServer();
        }

        // client: hooks up the roster handler and sends my name whenever it changes; clears the list once the client stops
        private void UpdateClient()
        {
            if (!NetworkClient.active)
            {
                if (_clientHooked || _entries.Count > 0)
                {
                    _clientHooked = false;
                    _sentName = null;
                    _entries.Clear();
                    Changed?.Invoke();
                }
                return;
            }

            // message handlers are cleared whenever the client shuts down, so hook up again each time one starts
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<RosterMessage>(OnRosterMessage);
                _clientHooked = true;
                _sentName = null;
            }

            string mine = PlayerName.Value;
            if (NetworkClient.isConnected && _sentName != mine)
            {
                NetworkClient.Send(new PlayerNameMessage { name = mine });
                _sentName = mine;
            }
        }

        // server: drops players who left and sends everyone the list right away when it changes, else every couple of seconds for the pings
        private void UpdateServer()
        {
            if (!NetworkServer.active)
            {
                _serverHooked = false;
                _names.Clear();
                _lastSignature = null;
                return;
            }
            if (!_serverHooked)
            {
                NetworkServer.ReplaceHandler<PlayerNameMessage>(OnPlayerNameMessage);
                _names.Clear();
                _serverHooked = true;
            }

            // forget players who left
            _gone.Clear();
            foreach (int id in _names.Keys)
                if (!NetworkServer.connections.ContainsKey(id)) _gone.Add(id);
            foreach (int id in _gone) _names.Remove(id);

            RosterEntry[] entries = BuildEntries();
            string signature = Signature(entries);
            if (signature == _lastSignature && Time.unscaledTime < _nextBroadcast) return;
            _lastSignature = signature;
            _nextBroadcast = Time.unscaledTime + PingRefreshSeconds;

            var msg = new RosterMessage { entries = entries };
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(msg);
        }

        // server: one entry per connection with their name and ping, host first
        private RosterEntry[] BuildEntries()
        {
            var list = new List<RosterEntry>(NetworkServer.connections.Count);
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
            {
                if (conn == null) continue;
                bool host = conn is LocalConnectionToClient;
                list.Add(new RosterEntry
                {
                    connectionId = conn.connectionId,
                    netId = conn.identity != null ? conn.identity.netId : 0,
                    name = _names.TryGetValue(conn.connectionId, out string name) ? name : Fallback,
                    pingMs = host ? 0 : Mathf.RoundToInt((float)(conn.rtt * 1000.0)),
                    isHost = host,
                });
            }
            // host first, then in the order people joined
            list.Sort((a, b) => a.isHost != b.isHost ? (a.isHost ? -1 : 1) : a.connectionId.CompareTo(b.connectionId));
            return list.ToArray();
        }

        // everything but the pings: a change here is sent straight away
        private static string Signature(RosterEntry[] entries)
        {
            var sb = new StringBuilder();
            foreach (RosterEntry e in entries) sb.Append(e.connectionId).Append(':').Append(e.netId).Append(':').Append(e.name).Append('|');
            return sb.ToString();
        }

        private void OnPlayerNameMessage(NetworkConnectionToClient conn, PlayerNameMessage msg)
        {
            var taken = new List<string>();
            foreach (KeyValuePair<int, string> pair in _names)
                if (pair.Key != conn.connectionId) taken.Add(pair.Value);
            _names[conn.connectionId] = MakeUnique(PlayerName.Clean(msg.name), taken);
        }

        /// <summary>The name itself, or "Name 2", "Name 3"... if someone already has it (case-insensitive).</summary>
        public static string MakeUnique(string name, IList<string> taken)
        {
            if (string.IsNullOrEmpty(name)) name = Fallback;
            bool Taken(string candidate)
            {
                foreach (string t in taken)
                    if (string.Equals(t, candidate, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            if (!Taken(name)) return name;
            for (int n = 2; ; n++)
            {
                string suffix = " " + n;
                string candidate = name.Length + suffix.Length > PlayerName.MaxLength
                    ? name.Substring(0, PlayerName.MaxLength - suffix.Length) + suffix
                    : name + suffix;
                if (!Taken(candidate)) return candidate;
            }
        }

        private static void OnRosterMessage(RosterMessage msg)
        {
            _entries.Clear();
            if (msg.entries != null) _entries.AddRange(msg.entries);
            Changed?.Invoke();
        }
    }
}
