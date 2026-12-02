using System.Collections.Generic;
using Mirror;
using Mirror.Discovery;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// Finds games on the same Wi-Fi / LAN so nobody has to type an IP. Lives next to the NetworkManager
    /// (BigNetworkManagerHUD adds it if it's missing).
    ///
    /// While you're hosting, your game answers discovery broadcasts. While you're on the start menu (not hosting or
    /// connecting), it broadcasts every few seconds and lists whoever answers in <see cref="Games"/>; call Join to connect.
    /// Uses Mirror's NetworkDiscovery (UDP broadcast on port 47777). Some networks (school/hotel Wi-Fi with
    /// "client isolation") block this; typing the host's IP still works there.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Donka Phi Pisa/LAN Lobby Finder")]
    [RequireComponent(typeof(NetworkManager))]
    public class LanLobbyFinder : MonoBehaviour
    {
        /// <summary>Only answers broadcasts from Donka Phi Pisa (other Mirror games use a different handshake).</summary>
        private const long Handshake = 0x446F6E6B61504850; // "DonkaPHP"

        [Tooltip("Seconds without an answer before a game drops off the list (games answer about every 3 s).")]
        public float forgetAfter = 7f;

        public struct LanGame
        {
            public ServerResponse response;
            public float lastSeen;
            public string Address => response.EndPoint != null ? response.EndPoint.Address.ToString() : response.uri.Host;
        }

        /// <summary>Games found on the network right now, sorted by address so the list doesn't jump around.</summary>
        public IReadOnlyList<LanGame> Games => _list;

        /// <summary>True while we're looking for games (on the start menu).</summary>
        public bool Searching => _mode == Mode.Searching;

        private enum Mode { Off, Searching, Advertising }
        private Mode _mode;

        private NetworkManager _manager;
        private NetworkDiscovery _discovery;
        private readonly Dictionary<long, LanGame> _games = new Dictionary<long, LanGame>();
        private readonly List<LanGame> _list = new List<LanGame>();
        private readonly List<long> _stale = new List<long>();

        /// <summary>Adds Mirror's NetworkDiscovery if it's missing, with our handshake so only Donka Phi Pisa games answer.</summary>
        private void Awake()
        {
            _manager = GetComponent<NetworkManager>();
            _discovery = GetComponent<NetworkDiscovery>();
            if (_discovery == null) _discovery = gameObject.AddComponent<NetworkDiscovery>();
            _discovery.secretHandshake = Handshake;
            if (_discovery.OnServerFound == null) _discovery.OnServerFound = new ServerFoundUnityEvent<ServerResponse>();
            _discovery.OnServerFound.AddListener(OnServerFound);
        }

        private void OnDestroy()
        {
            if (_discovery != null) _discovery.OnServerFound.RemoveListener(OnServerFound);
        }

        private void Update()
        {
            if (!NetworkDiscovery.SupportedOnThisPlatform) return;

            // advertise while hosting, search while on the start menu, otherwise stay quiet
            // (an online game runs over EOS, not this transport, so it isn't joinable by IP: don't advertise it)
            bool lanHost = NetworkServer.active && Transport.active == _discovery.transport;
            Mode want = lanHost ? Mode.Advertising : !NetworkServer.active && !NetworkClient.active ? Mode.Searching : Mode.Off;
            if (want != _mode) SetMode(want);

            if (_mode == Mode.Searching) Prune();
        }

        /// <summary>
        /// Switches between searching, advertising and quiet, clearing the list. Logs a warning if the discovery port is taken.
        /// </summary>
        private void SetMode(Mode mode)
        {
            _discovery.StopDiscovery(); // also stops advertising
            _games.Clear();
            _list.Clear();
            _mode = mode;
            try
            {
                if (mode == Mode.Advertising) _discovery.AdvertiseServer();
                else if (mode == Mode.Searching) _discovery.StartDiscovery();
                if (mode != Mode.Off)
                    Debug.Log($"[LanLobbyFinder] {(mode == Mode.Advertising ? "Advertising this game" : "Searching for games")} on the Wi-Fi " +
                              $"(UDP port 47777, this computer {RejoinInfo.LocalIp() ?? "has no network address"}).");
            }
            catch (System.Exception e)
            {
                // e.g. the discovery port is taken by another copy of the game on this computer
                Debug.LogWarning($"[LanLobbyFinder] Couldn't start LAN {(mode == Mode.Advertising ? "advertising" : "search")}: {e.Message}");
            }
        }

        /// <summary>Connects to a game from <see cref="Games"/>.</summary>
        public void Join(LanGame game)
        {
            _manager.networkAddress = game.Address; // so "Connecting to ..." shows it
            _manager.StartClient(game.response.uri);
        }

        private void OnServerFound(ServerResponse response)
        {
            if (_mode != Mode.Searching) return;
            if (!_games.ContainsKey(response.serverId))
                Debug.Log($"[LanLobbyFinder] Found a game on the Wi-Fi at {response.EndPoint?.Address}.");
            _games[response.serverId] = new LanGame { response = response, lastSeen = Time.unscaledTime };
            RebuildList();
        }

        /// <summary>Drops games that haven't answered for forgetAfter seconds.</summary>
        private void Prune()
        {
            _stale.Clear();
            foreach (KeyValuePair<long, LanGame> g in _games)
                if (Time.unscaledTime - g.Value.lastSeen > forgetAfter) _stale.Add(g.Key);
            if (_stale.Count == 0) return;
            foreach (long id in _stale) _games.Remove(id);
            RebuildList();
        }

        private void RebuildList()
        {
            _list.Clear();
            _list.AddRange(_games.Values);
            _list.Sort((a, b) => string.CompareOrdinal(a.Address, b.Address));
        }
    }
}
