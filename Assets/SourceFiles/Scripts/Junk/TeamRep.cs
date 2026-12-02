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
    /// dues). Earned by handing junk over at the van's back doors (VanShop), finishing the night's work and getting
    /// out alive; spent in the shop behind those doors; carried over from map to map, and gone when the game ends
    /// (a team wipe goes back to the main menu). Tonight's earnings are kept line by line for the ride (VanRide).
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
        private static readonly Dictionary<string, int> Delivered = new Dictionary<string, int>(); // junk handed in tonight
        private static readonly List<HaulLine> Tonight = new List<HaulLine>();
        private static bool _fullListPaid;
        private static readonly Dictionary<string, (int line, int count)> Stacked = new Dictionary<string, (int, int)>(); // repeat earnings, one line each

        /// <summary>Server: what the team earned on this map, line by line (for the ride).</summary>
        public static IReadOnlyList<HaulLine> ServerTonight => Tonight;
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

        /// <summary>Registers the junk prefabs for the new scene and, on a new map, clears tonight's wanted list and earnings (rep stays).</summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            JunkSpawner.RegisterPrefabs();
            if (mode != LoadSceneMode.Single) return;
            // a new map: tonight's list is rolled again once its junk spawns
            _serverWanted.Clear();
            _serverHave = 0;
            Delivered.Clear();
            Tonight.Clear();
            Stacked.Clear();
            _fullListPaid = false;
        }

        // ---------------- server API ----------------

        [Server]
        public static void ServerAddRep(int amount)
        {
            if (amount > 0) _serverRep += amount;
        }

        /// <summary>Server: rep earned tonight, remembered as a line for the ride ("Finished the night's work +20").</summary>
        [Server]
        public static void ServerEarn(string label, int amount)
        {
            if (amount <= 0) return;
            _serverRep += amount;
            Tonight.Add(new HaulLine { label = label, rep = amount });
        }

        /// <summary>
        /// Server: rep earned for something that can happen many times tonight. They share one line on the ride,
        /// e.g. "Passed a hazing +2", then "Passed 3 hazings +6". <paramref name="many"/> has {0} for the count.
        /// </summary>
        [Server]
        public static void ServerEarnStacking(string one, string many, int each)
        {
            if (each <= 0) return;
            _serverRep += each;
            if (Stacked.TryGetValue(one, out var s) && s.line < Tonight.Count)
            {
                int count = s.count + 1;
                Tonight[s.line] = new HaulLine { label = string.Format(many, count), rep = count * each };
                Stacked[one] = (s.line, count);
                return;
            }
            Stacked[one] = (Tonight.Count, 1);
            Tonight.Add(new HaulLine { label = one, rep = each });
        }

        /// <summary>
        /// Server: junk handed over at the van. Wanted items pay their list value until the list's amount is reached,
        /// the rest their base value; the first time the whole list is in, the brothers add the bonus.
        /// Returns the lines (also added to tonight's earnings); <paramref name="total"/> is the rep earned.
        /// </summary>
        [Server]
        public static List<HaulLine> ServerHandIn(IDictionary<string, int> junk, out int total)
        {
            var lines = new List<HaulLine>();
            total = 0;
            foreach (JunkInfo j in JunkCatalog.Junk)
            {
                if (junk == null || !junk.TryGetValue(j.id, out int n) || n <= 0) continue;
                int wantedLeft = 0;
                foreach (WantedEntry w in _serverWanted) if (w.itemId == j.id) wantedLeft += w.count;
                Delivered.TryGetValue(j.id, out int before);
                wantedLeft = Math.Max(0, wantedLeft - before);
                int atList = Math.Min(n, wantedLeft), atBase = n - atList;
                Delivered[j.id] = before + n;
                if (atList > 0) lines.Add(new HaulLine { label = (atList == 1 ? j.name : $"{j.name} x{atList}") + " (wanted)", rep = atList * j.listRep });
                if (atBase > 0) lines.Add(new HaulLine { label = atBase == 1 ? j.name : $"{j.name} x{atBase}", rep = atBase * j.rep });
            }
            if (!_fullListPaid && _serverWanted.Count > 0 && JunkCatalog.WantedHave(_serverWanted, Delivered) >= JunkCatalog.WantedTotal(_serverWanted))
            {
                _fullListPaid = true;
                lines.Add(new HaulLine { label = "The whole list", rep = JunkCatalog.FullListBonus });
            }
            foreach (HaulLine l in lines)
            {
                total += l.rep;
                _serverRep += l.rep;
                Tonight.Add(l);
            }
            return lines;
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

        /// <summary>
        /// Host: recounts how much of the wanted list the team has (updating the objectives line) and sends rep and the list
        /// to everyone when they change, or every few seconds. When the game ends it resets rep and the other per-run state.
        /// </summary>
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
                    Delivered.Clear();
                    Tonight.Clear();
                    Stacked.Clear();
                    _fullListPaid = false;
                    MapCarryOver.ServerReset();
                    DonkaPhiPisa.Levels.RunStats.ServerReset(); // forests cleared, deaths, distance...
                    VanShop.ServerReset();
                    FlashlightUpgrades.ServerReset();
                    DonkaPhiPisa.Monsters.RakeSpawner.ServerResetRun(); // the next run gets the Rake's first encounter again
                }
                return;
            }
            _serverHooked = true;

            // how much of the list the team has, for the objectives line (dropping one counts down again)
            if (_serverWanted.Count > 0 && Time.unscaledTime >= _nextRecount)
            {
                _nextRecount = Time.unscaledTime + RecountSeconds;
                PledgeVan van = FindAnyObjectByType<PledgeVan>();
                Dictionary<string, int> counts = ServerCountTeamJunk(van, onlyPlayersInVan: false);
                foreach (KeyValuePair<string, int> d in Delivered) Add(counts, d.Key, d.Value); // already handed in
                int have = JunkCatalog.WantedHave(_serverWanted, counts);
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

        /// <summary>Client: listens for the host's rep messages, and clears this game's copy once disconnected.</summary>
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

        /// <summary>Client: takes the host's rep and wanted list as this game's copy and tells the UI it changed.</summary>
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
