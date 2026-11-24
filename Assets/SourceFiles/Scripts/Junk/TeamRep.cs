using System;
using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives;
using DonkaPhiPisa.Props;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Junk
{
    // Server -> everyone: the team's rep and tonight's wanted list
    public struct RepStateMessage : NetworkMessage
    {
        public int rep;
        public WantedEntry[] wanted;
        public int have; // how many of the wanted items the team has (carried, or set down in the van)
    }

    /// <summary>
    /// Rep: the team's standing with the brothers, and the only currency (one shared wallet, like a pledge class's
    /// dues). Earned when the van leaves (VanRide counts the haul), spent in the van's shop, carried over from map to
    /// map, and gone when the game ends (a team wipe goes back to the main menu).
    ///
    /// Also tonight's wanted list: the brothers name 2-4 of the junk that spawned on this map (JunkSpawner rolls it).
    /// It's an optional line on the objectives list, "The brothers want: a trophy and 3 red cups (1/4)", and a note
    /// taped to the frat cooler (WantedNote).
    ///
    /// The host owns all of it; everyone gets a copy (Rep, Wanted, WantedHave). Creates itself; no scene setup.
    /// </summary>
    public class TeamRep : MonoBehaviour
    {
        public const string WantedObjectiveId = "wanted";
        private const float RecountSeconds = 0.5f, ResendSeconds = 3f;

        private static TeamRep _instance;

        // ---------------- everyone's copy ----------------

        public static int Rep { get; private set; }
        public static IReadOnlyList<WantedEntry> Wanted => _wanted;
        public static int WantedHave { get; private set; }
        public static event Action Changed;
        private static readonly List<WantedEntry> _wanted = new List<WantedEntry>();

        // ---------------- server ----------------

        private static int _serverRep;
        private static readonly List<WantedEntry> _serverWanted = new List<WantedEntry>();
        private static int _serverHave;
        public static int ServerRep => _serverRep;
        public static IReadOnlyList<WantedEntry> ServerWanted => _serverWanted;

        private bool _serverHooked, _clientHooked;
        private string _lastSignature;
        private float _nextResend, _nextRecount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Team Rep");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<TeamRep>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            JunkSpawner.RegisterPrefabs();
        }

        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            JunkSpawner.RegisterPrefabs();
            if (mode != LoadSceneMode.Single) return;
            // a new map: tonight's list is rolled again once its junk spawns
            _serverWanted.Clear();
            _serverHave = 0;
        }

        // ---------------- server API ----------------

        [Server]
        public static void ServerAddRep(int amount)
        {
            if (amount > 0) _serverRep += amount;
        }

        /// <summary>Takes rep from the wallet if there's enough. False (and nothing taken) if there isn't.</summary>
        [Server]
        public static bool ServerTrySpend(int amount)
        {
            if (amount < 0 || _serverRep < amount) return false;
            _serverRep -= amount;
            return true;
        }

        /// <summary>Server: tonight's wanted list (rolled by JunkSpawner). Adds it to the objectives as an optional line.</summary>
        [Server]
        public static void ServerSetWanted(IList<WantedEntry> wanted)
        {
            _serverWanted.Clear();
            if (wanted != null) _serverWanted.AddRange(wanted);
            _serverHave = 0;
            ObjectiveTracker tracker = ObjectiveTracker.Instance;
            if (_serverWanted.Count == 0 || tracker == null) return;
            if (tracker.IndexOf(WantedObjectiveId) >= 0) tracker.ServerSetTitle(WantedObjectiveId, WantedTitle(0));
            else tracker.ServerAdd(WantedObjectiveId, WantedTitle(0), goal: 0, optional: true);
            Debug.Log($"[Junk] The brothers want: {JunkCatalog.Describe(_serverWanted)}.");
        }

        private static string WantedTitle(int have) =>
            $"The brothers want: {JunkCatalog.Describe(_serverWanted)} ({have}/{JunkCatalog.WantedTotal(_serverWanted)})";

        /// <summary>
        /// Server: the junk the team has right now: in living players' pockets, plus any set down inside the van
        /// (if there is one). Junk on a dead teammate doesn't count.
        /// </summary>
        public static Dictionary<string, int> ServerCountTeamJunk(PledgeVan van, bool onlyPlayersInVan)
        {
            var counts = new Dictionary<string, int>();
            foreach (PlayerHealth player in PlayerHealth.ServerPlayers)
            {
                if (player == null || player.isDead) continue;
                if (onlyPlayersInVan && (van == null || !van.InZone(player.transform.position + Vector3.up * 0.9f))) continue;
                PlayerInventory inventory = player.GetComponentInChildren<PlayerInventory>();
                if (inventory == null) inventory = player.GetComponentInParent<PlayerInventory>();
                if (inventory == null) continue;
                foreach (InventorySlot slot in inventory.slots)
                    if (!slot.IsEmpty && JunkCatalog.IsJunk(slot.itemId)) Add(counts, slot.itemId, slot.count);
            }
            if (van != null)
                foreach (WorldItem item in FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                {
                    ItemData data = item.Item;
                    if (data == null || !JunkCatalog.IsJunk(data.itemId)) continue;
                    if (van.InZone(item.transform.position)) Add(counts, data.itemId, item.amount);
                }
            return counts;
        }

        private static void Add(Dictionary<string, int> counts, string id, int n)
        {
            counts.TryGetValue(id, out int c);
            counts[id] = c + n;
        }

        // ---------------- running ----------------

        private void Update()
        {
            UpdateServer();
            UpdateClient();
        }

        private void UpdateServer()
        {
            if (!NetworkServer.active)
            {
                if (_serverHooked)
                {
                    // the game is over (left, or a team wipe sent everyone to the menu): rep starts again from 0
                    _serverHooked = false;
                    _serverRep = 0;
                    _serverWanted.Clear();
                    _serverHave = 0;
                    _lastSignature = null;
                    MapCarryOver.ServerReset();
                }
                return;
            }
            _serverHooked = true;

            // how much of the list the team has, for the objectives line (dropping one counts down again)
            if (_serverWanted.Count > 0 && Time.unscaledTime >= _nextRecount)
            {
                _nextRecount = Time.unscaledTime + RecountSeconds;
                PledgeVan van = FindAnyObjectByType<PledgeVan>();
                int have = JunkCatalog.WantedHave(_serverWanted, ServerCountTeamJunk(van, onlyPlayersInVan: false));
                if (have != _serverHave)
                {
                    _serverHave = have;
                    if (ObjectiveTracker.Instance != null) ObjectiveTracker.Instance.ServerSetTitle(WantedObjectiveId, WantedTitle(have));
                }
            }

            string signature = Signature();
            if (signature == _lastSignature && Time.unscaledTime < _nextResend) return;
            _lastSignature = signature;
            _nextResend = Time.unscaledTime + ResendSeconds;
            var msg = new RepStateMessage { rep = _serverRep, wanted = _serverWanted.ToArray(), have = _serverHave };
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(msg);
        }

        private static string Signature()
        {
            var sb = new StringBuilder().Append(_serverRep).Append('|').Append(_serverHave).Append('|');
            foreach (WantedEntry w in _serverWanted) sb.Append(w.itemId).Append(':').Append(w.count).Append(',');
            return sb.ToString();
        }

        private void UpdateClient()
        {
            if (!NetworkClient.active)
            {
                if (_clientHooked || Rep != 0 || _wanted.Count > 0)
                {
                    _clientHooked = false;
                    Rep = 0;
                    WantedHave = 0;
                    _wanted.Clear();
                    Changed?.Invoke();
                }
                return;
            }
            // handlers are cleared whenever the client shuts down, so hook up again each time one starts
            if (_clientHooked) return;
            NetworkClient.ReplaceHandler<RepStateMessage>(OnRepState);
            _clientHooked = true;
        }

        private static void OnRepState(RepStateMessage msg)
        {
            Rep = msg.rep;
            WantedHave = msg.have;
            _wanted.Clear();
            if (msg.wanted != null) _wanted.AddRange(msg.wanted);
            Changed?.Invoke();
        }
    }
}
