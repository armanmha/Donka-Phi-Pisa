using System.Collections.Generic;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Networking
{
    // Client -> server: I'm ready (or not any more)
    public struct LobbyReadyMessage : NetworkMessage { public bool ready; }

    // Server -> everyone: the lobby's state (sent on every change, and every second for anyone who just joined)
    public struct LobbyStateMessage : NetworkMessage
    {
        public bool open;       // still in the lobby (false = the game is starting)
        public int[] ready;     // connection ids of the players who are ready
        public string map;      // the map the game starts on, e.g. "FratHouse_Tutorial"
        public float startsIn;  // seconds until the game starts (everyone's ready), or -1
    }

    /// <summary>
    /// The ready-up lobby (issue #288). Hosting from the title screen (Host Online or Host on Wi-Fi, any game mode) no
    /// longer drops everyone straight into the map: the host stays on the title screen in a lobby that friends can
    /// find and join (online lobbies and Wi-Fi both list it the whole time). Everyone can talk (voice chat works in the
    /// lobby), sees who's in and who's ready, and readies up, host included. Once everyone is ready a
    /// <see cref="CountdownSeconds"/>-second countdown starts (like Fortnite); anyone un-readying (or someone new
    /// joining) stops it. At zero everyone goes to the map together.
    ///
    /// How: when hosting from the title screen, <see cref="PrepareHost"/> points the NetworkManager's online scene at
    /// the title screen itself (so Mirror doesn't change scene) and turns off the automatic player. Each connection
    /// gets a <see cref="LobbyMember"/> instead: an invisible player with just PlayerVoice, so voice chat works. Clients
    /// that join wait for the server to name a scene, so nobody gets a body in the lobby. Start Game removes the
    /// stand-ins, puts the NetworkManager back and changes scene, and every player's character is made on the map as
    /// usual. Joining once the game has started works as before.
    /// The title screen shows the lobby as one of its own screens (TitleLobbyScreen); anywhere else (no title menu)
    /// a plain board is drawn instead. Creates itself; no scene setup.
    /// </summary>
    public class ReadyLobby : MonoBehaviour
    {
        /// <summary>Network id of the lobby stand-in "prefab" (made in code on every computer).</summary>
        private const uint MemberAssetId = 0x10BB1E5;

        /// <summary>Seconds from everyone being ready to the game starting.</summary>
        public const float CountdownSeconds = 5f;

        private static ReadyLobby _instance;

        // server
        private static bool _prepared, _serverOpen;
        private static string _targetScene;
        private static NetworkManager _preparedManager;
        private readonly HashSet<int> _ready = new HashSet<int>();
        private float _nextBroadcast;
        private bool _serverHooked;
        private float _startAt = -1f; // server: Time.unscaledTime the countdown ends, or -1

        // client
        private bool _clientHooked, _clientOpen, _iAmReady;
        private readonly HashSet<int> _clientReady = new HashSet<int>();
        private string _clientMap;
        private float _clientStartAt = -1f;

        /// <summary>Set by the title screen's Lobby screen while it shows the lobby (so the plain board isn't drawn too).</summary>
        public static bool ScreenShowing { get; set; }

        /// <summary>True on this game while it's sitting in the lobby (host or client).</summary>
        public static bool InLobby => _instance != null && (_serverOpen && NetworkServer.active || _instance._clientOpen && NetworkClient.active);

        /// <summary>
        /// Start Game was pressed and the map is loading: no longer in the lobby, but the lobby screen should stay up
        /// (rather than flashing the main title screen) until the map has loaded.
        /// </summary>
        public static bool Starting { get; private set; }

        /// <summary>This game is the host of the lobby.</summary>
        public static bool IsHost => NetworkServer.active;

        /// <summary>The map the game starts on ("FratHouse_Tutorial", "Forest1"...).</summary>
        public static string Map => _instance == null ? "" : IsHost ? System.IO.Path.GetFileNameWithoutExtension(_targetScene ?? "") : _instance._clientMap;

        /// <summary>Whether this (local) player has said they're ready.</summary>
        public static bool LocalReady => _instance != null && _instance._iAmReady;

        /// <summary>Whether the player on this connection is ready.</summary>
        public static bool IsReady(RosterEntry e) =>
            _instance != null && (IsHost ? _instance._ready.Contains(e.connectionId) : _instance._clientReady.Contains(e.connectionId));

        /// <summary>Seconds left until the game starts (everyone's ready), or -1 while still waiting.</summary>
        public static float SecondsToStart
        {
            get
            {
                if (_instance == null || !InLobby) return -1f;
                float at = IsHost ? _instance._startAt : _instance._clientStartAt;
                return at < 0f ? -1f : Mathf.Max(0f, at - Time.unscaledTime);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _prepared = _serverOpen = false;
            _targetScene = null;
            _preparedManager = null;
            ScreenShowing = false;
            Starting = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Ready Lobby");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ReadyLobby>();
            SceneManager.sceneLoaded += (_, mode) => { if (mode == LoadSceneMode.Single) Starting = false; }; // the map is here
        }

        /// <summary>A lobby stand-in: an invisible player with voice chat (see LobbyMember).</summary>
        private static GameObject MakeMember(Vector3 position)
        {
            var go = new GameObject("Lobby Member");
            go.SetActive(false); // add everything before the NetworkIdentity wakes up and looks for its behaviours
            go.transform.position = position;
            go.AddComponent<NetworkIdentity>();
            go.AddComponent<DonkaPhiPisa.Voice.PlayerVoice>();
            go.AddComponent<LobbyMember>();
            go.SetActive(true);
            return go;
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>
        /// Call right before StartHost. If we're hosting from the title screen, the game waits in a lobby instead of
        /// loading the map straight away (the map it would have loaded is where Start Game goes). Returns whether it did.
        /// </summary>
        public static bool PrepareHost(NetworkManager manager)
        {
            if (manager == null || NetworkServer.active) return false;
            string here = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(manager.offlineScene) || here != manager.offlineScene) return false; // not on the title screen
            if (string.IsNullOrWhiteSpace(manager.onlineScene) || manager.onlineScene == manager.offlineScene) return false;

            _targetScene = manager.onlineScene;
            _preparedManager = manager;
            manager.onlineScene = manager.offlineScene; // StartHost stays on the title screen
            manager.autoCreatePlayer = false;           // and nobody gets a body yet (they get a LobbyMember)
            _prepared = true;
            Debug.Log($"[Lobby] Hosting a lobby; Start Game goes to {System.IO.Path.GetFileNameWithoutExtension(_targetScene)}.");
            return true;
        }

        /// <summary>Server: everyone in the lobby (host included) is ready.</summary>
        public static bool EveryoneReady
        {
            get
            {
                if (_instance == null) return false;
                int players = 0;
                foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                {
                    if (conn == null || !conn.isAuthenticated) continue;
                    players++;
                    if (!_instance._ready.Contains(conn.connectionId)) return false;
                }
                return players > 0;
            }
        }

        /// <summary>How many players are ready, and how many there are (host included).</summary>
        public static (int ready, int total) ReadyCount
        {
            get
            {
                int ready = 0, total = 0;
                if (_instance == null) return (0, 0);
                foreach (RosterEntry e in PlayerRoster.Entries)
                {
                    total++;
                    if (IsReady(e)) ready++;
                }
                return (ready, total);
            }
        }

        /// <summary>Server: everyone to the map (the countdown ran out). Removes the lobby stand-ins, puts the NetworkManager back and changes scene.</summary>
        private static void StartGame()
        {
            if (!_serverOpen || _preparedManager == null || _instance == null) return;
            NetworkManager manager = _preparedManager;
            _serverOpen = false;
            _instance._startAt = -1f;
            Starting = true;
            _instance.Broadcast(); // "starting": everyone fades out

            foreach (NetworkConnectionToClient conn in new List<NetworkConnectionToClient>(NetworkServer.connections.Values))
                if (conn != null && conn.identity != null && conn.identity.GetComponent<LobbyMember>() != null)
                    NetworkServer.RemovePlayerForConnection(conn, RemovePlayerOptions.Destroy);

            Restore(manager);
            Debug.Log($"[Lobby] Starting: everyone to {System.IO.Path.GetFileNameWithoutExtension(_targetScene)}.");
            manager.ServerChangeScene(_targetScene);
        }

        /// <summary>Leaves the lobby: the host closes it for everyone, a player just disconnects.</summary>
        public static void Leave()
        {
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null) return;
            if (NetworkServer.active) manager.StopHost();
            else manager.StopClient();
        }

        /// <summary>Puts the NetworkManager's online scene and automatic player back the way they were.</summary>
        private static void Restore(NetworkManager manager)
        {
            if (manager != null)
            {
                if (!string.IsNullOrEmpty(_targetScene)) manager.onlineScene = _targetScene;
                manager.autoCreatePlayer = true;
            }
            _prepared = false;
        }

        private void UpdateServer()
        {
            if (!NetworkServer.active)
            {
                // the lobby was closed, or hosting failed (PrepareHost runs right before StartHost, which starts the
                // server at once, so a frame later with no server means it didn't start): back to normal
                if (_serverOpen || _prepared) { Restore(_preparedManager); _serverOpen = false; }
                _serverHooked = false;
                _ready.Clear();
                _startAt = -1f;
                return;
            }
            if (_prepared && !_serverOpen) { _serverOpen = true; _ready.Clear(); _startAt = -1f; _nextBroadcast = 0f; }
            if (!_serverHooked)
            {
                NetworkServer.ReplaceHandler<LobbyReadyMessage>(OnReadyMessage);
                _serverHooked = true;
            }
            if (!_serverOpen) return;

            // everyone in the lobby gets a stand-in, so they can talk
            foreach (NetworkConnectionToClient conn in new List<NetworkConnectionToClient>(NetworkServer.connections.Values))
            {
                if (conn == null || !conn.isAuthenticated || conn.identity != null) continue;
                try { NetworkServer.AddPlayerForConnection(conn, MakeMember(Vector3.zero), MemberAssetId); }
                catch (System.Exception e) { Debug.LogException(e); }
            }

            // forget anyone who left; send the state now and then (and straight away on changes)
            _ready.RemoveWhere(id => !NetworkServer.connections.ContainsKey(id));

            // everyone ready: count down (anyone un-readying, or someone new joining, stops it)
            bool all = EveryoneReady;
            if (all && _startAt < 0f) { _startAt = Time.unscaledTime + CountdownSeconds; Broadcast(); }
            else if (!all && _startAt >= 0f) { _startAt = -1f; Broadcast(); }
            if (_startAt >= 0f && Time.unscaledTime >= _startAt) { StartGame(); return; }

            if (Time.unscaledTime >= _nextBroadcast) Broadcast();
        }

        private void OnReadyMessage(NetworkConnectionToClient conn, LobbyReadyMessage msg)
        {
            if (!_serverOpen) return;
            if (msg.ready) _ready.Add(conn.connectionId); else _ready.Remove(conn.connectionId);
            Broadcast();
        }

        private void Broadcast()
        {
            _nextBroadcast = Time.unscaledTime + 1f;
            var ids = new int[_ready.Count];
            _ready.CopyTo(ids);
            var msg = new LobbyStateMessage
            {
                open = _serverOpen, ready = ids, map = System.IO.Path.GetFileNameWithoutExtension(_targetScene ?? ""),
                startsIn = _startAt < 0f ? -1f : Mathf.Max(0f, _startAt - Time.unscaledTime),
            };
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(msg);
        }

        // =====================================================================
        // Client
        // =====================================================================

        private void Update()
        {
            try
            {
                UpdateServer();
                UpdateClient();
            }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        private void UpdateClient()
        {
            if (!NetworkClient.active && !NetworkServer.active) Starting = false; // left (or the game ended) mid-load
            if (!NetworkClient.active)
            {
                _clientHooked = false;
                _clientOpen = _iAmReady = false;
                _clientStartAt = -1f;
                _clientReady.Clear();
                return;
            }
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<LobbyStateMessage>(OnStateMessage);
                // the lobby stand-in isn't a real prefab: every computer makes it the same way
                NetworkClient.RegisterSpawnHandler(MemberAssetId, (position, assetId) => MakeMember(position), Destroy);
                _clientHooked = true;
            }

            // A player who joins a lobby never becomes "ready": their NetworkManager waits for the map scene before
            // saying it is, and the lobby has no scene change. Mirror silently drops commands from a client that isn't
            // ready, voice included, so nobody could hear them. Once the lobby says it's open, say we're ready. (When the
            // game starts the server sets everyone not ready, then they ready up again once the map has loaded.)
            if (_clientOpen && !NetworkServer.active && NetworkClient.isConnected && !NetworkClient.ready)
            {
                Debug.Log("[Lobby] In the lobby: telling the host we're ready to send (voice chat).");
                NetworkClient.Ready();
            }
        }

        private void OnStateMessage(LobbyStateMessage msg)
        {
            bool wasOpen = _clientOpen;
            _clientOpen = msg.open;
            _clientMap = msg.map;
            _clientStartAt = msg.startsIn < 0f ? -1f : Time.unscaledTime + msg.startsIn;
            _clientReady.Clear();
            if (msg.ready != null) foreach (int id in msg.ready) _clientReady.Add(id);
            if (wasOpen && !msg.open)
            {
                Starting = true; // keep the lobby screen up while the map loads
                ScreenFader.FadeOut(0.4f, fadeInOnNextScene: true, fadeInSeconds: 1.5f); // off to the map
            }
        }

        /// <summary>Tells the host this player is (or isn't) ready.</summary>
        public static void SetReady(bool ready)
        {
            if (_instance == null || !NetworkClient.isConnected) return;
            _instance._iAmReady = ready;
            NetworkClient.Send(new LobbyReadyMessage { ready = ready });
        }

        /// <summary>Is the player with this roster entry talking right now (their lobby stand-in's voice)?</summary>
        public static bool Speaking(RosterEntry e)
        {
            if (e.netId == 0 || !NetworkClient.spawned.TryGetValue(e.netId, out NetworkIdentity id) || id == null) return false;
            return id.TryGetComponent(out DonkaPhiPisa.Voice.PlayerVoice voice) && voice.Speaking;
        }

        /// <summary>A map name the way players say it.</summary>
        public static string Pretty(string scene) => scene switch
        {
            "FratHouse_Tutorial" => "the Frat House (tutorial)",
            "Forest1" => "the Forest",
            "Forest2" => "the Forest (2)",
            "Camp" => "the Camp",
            _ => scene,
        };

        // =====================================================================
        // The plain board (only where there's no title menu to show the lobby)
        // =====================================================================

        /// <summary>A plain lobby board, for when the lobby isn't on the title screen's menu (TitleLobbyScreen).</summary>
        private void OnGUI()
        {
            if (!InLobby || ScreenShowing) return;
            bool host = IsHost;
            GUI.depth = -50;

            float s = MenuTheme.MenuScale * 1.2f;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            const float width = 460f;
            GUILayout.BeginArea(new Rect((Screen.width / s - width) / 2f, Screen.height / s * 0.16f, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);

            GUILayout.Label("LOBBY", MenuTheme.Title(40));
            GUIStyle note = MenuTheme.Label(14);
            note.alignment = TextAnchor.MiddleCenter;
            if (!string.IsNullOrEmpty(Map)) GUILayout.Label($"Starting on: {Pretty(Map)}", note);
            note.alignment = TextAnchor.UpperLeft;
            GUILayout.Space(10);

            GUIStyle row = MenuTheme.Label(18);
            foreach (RosterEntry e in PlayerRoster.Entries)
            {
                bool ready = IsReady(e);
                GUILayout.BeginHorizontal();
                GUILayout.Label(e.name + (e.isHost ? " (host)" : "") + (Speaking(e) ? "  (talking)" : ""), row);
                GUILayout.FlexibleSpace();
                Color old = GUI.contentColor;
                GUI.contentColor = ready ? MenuTheme.Moss : MenuTheme.Rust;
                GUILayout.Label(ready ? "READY" : "NOT READY", row);
                GUI.contentColor = old;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(12);

            GUIStyle button = MenuTheme.Button(20);
            float left = SecondsToStart;
            if (left >= 0f) GUILayout.Label($"Starting in {Mathf.CeilToInt(left)}...", MenuTheme.Title(30));
            if (GUILayout.Button(LocalReady ? "Not Ready" : "Ready Up", button)) SetReady(!LocalReady);
            if (GUILayout.Button(host ? "Close Lobby" : "Leave Lobby", button)) Leave();

            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = oldMatrix;
        }
    }
}
