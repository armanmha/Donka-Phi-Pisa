using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.Revive;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// Server: what the van ride carries into the next map. Every player object is made fresh on each map, so this
    /// remembers, per connection:
    ///  - what they're holding when the van leaves (including anything bought at the van's back doors): it's back in
    ///    their inventory when they spawn, or by the frat cooler if it somehow doesn't fit. Not the night's tools
    ///    (paddle pieces, teammates' paddles, the lighter), and junk is handed in before the van leaves;
    ///  - their health, so paddle swats (and every other hit) are a real trade: you start the next map where you left off;
    ///  - who's dead: a player who died and hasn't been revived stays dead on the next map too (spectating), the Camp
    ///    included, until someone hangs their paddle on a Paddle Tree;
    ///  - dead teammates' paddles that someone's carrying: they ride along and still belong to the same teammate (every
    ///    player object is new on each map, so each paddle is matched back to its owner on arrival). A paddle nobody
    ///    picked up is left behind;
    ///  - spare paddles bought: each is one more hook on the next map's Paddle Tree.
    /// The Camp is a rest stop: whatever you use up there comes back when you leave. What each player brings in and
    /// buys at the Camp is noted, and the van tops them back up to it on the way out (fire 1 of your 20 rockets at the
    /// Camp and you're in the next forest with 20 again). What's used in the forests stays used.
    /// Forgotten when the game ends. Creates itself; no scene setup.
    /// </summary>
    public class MapCarryOver : MonoBehaviour
    {
        private const float CoolerWaitSeconds = 8f; // overflow waits this long for the cooler to be placed

        private static MapCarryOver _instance;
        private static readonly Dictionary<int, List<string>> Items = new Dictionary<int, List<string>>();
        private static readonly Dictionary<int, int> HealthByConnection = new Dictionary<int, int>();
        private static readonly List<string> Overflow = new List<string>();
        // connections whose player died and wasn't revived: they arrive dead on the next map
        private static readonly HashSet<int> DeadConnections = new HashSet<int>();
        // a dead teammate's paddle while it rides along: "revive_paddle@<owner's connection id>" (matched back on arrival)
        private const string CarriedPaddle = "revive_paddle@";
        private const float OwnerWaitSeconds = 10f; // how long a carried paddle waits for its owner to show up on the new map
        private static int _spareHooks;
        // at the Camp: what each player should leave with at least (what they brought in and bought there)
        private static readonly Dictionary<int, Dictionary<string, int>> CampStock = new Dictionary<int, Dictionary<string, int>>();
        private static bool AtCamp => SceneManager.GetActiveScene().name == PledgeVanSpawner.CampScene;
        private static Scene _leftScene;   // the map the ride left from (nothing is handed out there)
        private float _sceneLoadedAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Map Carry Over");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MapCarryOver>();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => _sceneLoadedAt = Time.unscaledTime;

        // ---------------- server API ----------------

        /// <summary>Server: something bought for this player, handed to them on the next map.</summary>
        public static void ServerQueueItem(int connectionId, string itemId)
        {
            if (!Items.TryGetValue(connectionId, out List<string> list)) Items[connectionId] = list = new List<string>();
            list.Add(itemId);
        }

        /// <summary>
        /// Server: this player got these at the Camp (bought at the van's back doors), so leaving tops them back up to
        /// them. Does nothing anywhere else.
        /// </summary>
        public static void ServerNoteCampItems(int connectionId, string itemId, int count)
        {
            if (!AtCamp || count <= 0 || !Carries(itemId)) return;
            if (!CampStock.TryGetValue(connectionId, out Dictionary<string, int> stock)) CampStock[connectionId] = stock = new Dictionary<string, int>();
            stock.TryGetValue(itemId, out int had);
            stock[itemId] = had + count;
        }

        /// <summary>Server: one more hook on the next map's Paddle Tree.</summary>
        public static void ServerAddSpareHook() => _spareHooks++;

        /// <summary>Server: the van is about to leave this map. Remembers every living player's health and what they hold.</summary>
        public static void ServerLeavingMap()
        {
            bool leavingCamp = AtCamp;
            _leftScene = SceneManager.GetActiveScene();
            HealthByConnection.Clear();
            Items.Clear();
            DeadConnections.Clear();
            // whoever's dead (and not just a rejoined spectator) stays dead on the next map
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                if (p != null && p.connectionToClient != null && p.isDead && !p.rejoinedSpectator)
                    DeadConnections.Add(p.connectionToClient.connectionId);
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                // the dead don't bring anything, except someone who rejoined to spectate (their things are theirs)
                if (p == null || p.connectionToClient == null || p.isDead && !p.rejoinedSpectator) continue;
                int id = p.connectionToClient.connectionId;
                if (!p.isDead) HealthByConnection[id] = p.health; // a rejoined spectator starts the next map at full health
                if (!(p.GetComponent<PlayerInventory>() is PlayerInventory inventory)) continue;
                var holding = new Dictionary<string, int>();
                foreach (InventorySlot slot in inventory.slots)
                {
                    // a dead teammate's paddle comes along, remembered by whose it is (not this map's player object)
                    if (!slot.IsEmpty && RevivePaddleItem.IsRevivePaddle(slot.itemId))
                    {
                        PlayerHealth owner = RevivePaddleItem.OwnerOf(slot.itemId);
                        if (owner != null && owner.isDead && owner.connectionToClient != null)
                            ServerQueueItem(id, CarriedPaddle + owner.connectionToClient.connectionId);
                        continue;
                    }
                    if (slot.IsEmpty || !Carries(slot.itemId)) continue;
                    for (int n = 0; n < slot.count; n++) ServerQueueItem(id, slot.itemId);
                    holding.TryGetValue(slot.itemId, out int had);
                    holding[slot.itemId] = had + slot.count;
                }

                // leaving the Camp: anything used up there is back to what they arrived with (plus what they bought)
                if (!leavingCamp || !CampStock.TryGetValue(id, out Dictionary<string, int> stock)) continue;
                int restored = 0;
                foreach (KeyValuePair<string, int> want in stock)
                {
                    holding.TryGetValue(want.Key, out int have);
                    for (int n = have; n < want.Value; n++) { ServerQueueItem(id, want.Key); restored++; }
                }
                if (restored > 0) Debug.Log($"[CarryOver] Topped player {id} back up with {restored} item(s) used at the Camp.");
            }
            CampStock.Clear();
        }

        /// <summary>Gear rides along; the night's own things don't (pieces of the old paddle, teammates' paddles, the cooler's lighter).</summary>
        public static bool Carries(string itemId) =>
            !itemId.Contains(":") && !itemId.StartsWith("paddle_piece") && itemId != DonkaPhiPisa.Revive.RevivePaddleItem.BaseId &&
            itemId != "lighter"; // the cooler has a fresh one every map

        /// <summary>Server: forgets everything being carried over (items, health, overflow, Camp stock, spare hooks), e.g. for a new game.</summary>
        public static void ServerReset()
        {
            Items.Clear();
            HealthByConnection.Clear();
            Overflow.Clear();
            CampStock.Clear();
            DeadConnections.Clear();
            _spareHooks = 0;
            _leftScene = default;
        }

        // ---------------- handing it out on the next map ----------------

        /// <summary>
        /// Server, once on the new map: gives each player back their health and items as they spawn, drops what didn't fit
        /// by the cooler, forgets players who left, and adds the spare paddle hooks to the Paddle Tree.
        /// </summary>
        private void Update()
        {
            if (!NetworkServer.active) return;
            if (Items.Count == 0 && HealthByConnection.Count == 0 && Overflow.Count == 0 && _spareHooks == 0 && DeadConnections.Count == 0) return;
            if (SceneManager.GetActiveScene() == _leftScene) return; // still on the map we're leaving
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                if (p == null || p.connectionToClient == null) continue;
                int id = p.connectionToClient.connectionId;
                // died on an earlier map and nobody's brought them back yet: still dead here
                if (DeadConnections.Remove(id))
                {
                    p.ServerArriveDead();
                    Debug.Log($"[CarryOver] Player {id} is still dead: spectating until someone hangs their paddle on a Paddle Tree.");
                }

                if (HealthByConnection.TryGetValue(id, out int hp))
                {
                    HealthByConnection.Remove(id);
                    if (!p.isDead) p.health = Mathf.Clamp(hp, 1, p.maxHealth);
                }

                if (Items.TryGetValue(id, out List<string> bought))
                {
                    PlayerInventory inventory = p.GetComponentInChildren<PlayerInventory>();
                    if (inventory == null || inventory.slots.Count == 0) continue; // not set up yet: next frame
                    // carried paddles go back to being their owner's on this map; wait (a little) for the owners to show up
                    if (!ResolvePaddles(bought, out List<string> resolved)) continue;
                    Items.Remove(id);
                    bool spilled = false;
                    foreach (string itemId in resolved)
                    {
                        ItemData item = ItemDatabase.Get(itemId);
                        if (item == null) continue;
                        ServerNoteCampItems(id, itemId, 1); // arriving at the Camp: this is what they leave with at least
                        if (inventory.TryAdd(item, 1) > 0) { Overflow.Add(itemId); spilled = true; }
                    }
                    if (spilled) inventory.TargetShowMessage("No room for everything you brought: the rest is by the cooler.");
                }
            }

            // a connection that left takes its order with it
            CleanUp(Items);
            CleanUp(HealthByConnection);
            DeadConnections.RemoveWhere(c => !NetworkServer.connections.ContainsKey(c));

            if (Overflow.Count > 0) TryDropOverflow();

            if (_spareHooks > 0 && PaddleTree.Current != null && PaddleTree.Current.isServer)
            {
                PaddleTree.Current.ServerAddHooks(_spareHooks);
                _spareHooks = 0;
            }
        }

        /// <summary>
        /// Turns carried paddles ("revive_paddle@&lt;connection&gt;") back into their owner's paddle on this map. False while
        /// an owner hasn't spawned yet (try again next frame), for up to <see cref="OwnerWaitSeconds"/>; after that, a
        /// paddle whose owner left the game, or is somehow alive, is dropped from the list.
        /// </summary>
        private bool ResolvePaddles(List<string> items, out List<string> resolved)
        {
            resolved = new List<string>(items.Count);
            bool waiting = Time.unscaledTime - _sceneLoadedAt < OwnerWaitSeconds;
            foreach (string itemId in items)
            {
                if (!itemId.StartsWith(CarriedPaddle)) { resolved.Add(itemId); continue; }
                if (!int.TryParse(itemId.Substring(CarriedPaddle.Length), out int ownerConnection)) continue;
                PlayerHealth owner = null;
                foreach (PlayerHealth h in PlayerHealth.ServerPlayers)
                    if (h != null && h.connectionToClient != null && h.connectionToClient.connectionId == ownerConnection) { owner = h; break; }
                // the owner's still on their way in (or not marked dead yet): wait for them
                if (owner == null || !owner.isDead)
                {
                    if (waiting) return false;
                    continue;
                }
                NetworkIdentity who = owner.GetComponentInParent<NetworkIdentity>();
                if (who != null) resolved.Add(RevivePaddleItem.IdFor(who));
            }
            return true;
        }

        private static void CleanUp<T>(Dictionary<int, T> map)
        {
            if (map.Count == 0) return;
            var gone = new List<int>();
            foreach (int id in map.Keys) if (!NetworkServer.connections.ContainsKey(id)) gone.Add(id);
            foreach (int id in gone) map.Remove(id);
        }

        /// <summary>Bought items that didn't fit are set down by the frat cooler (or the spawn, if there's no cooler).</summary>
        private void TryDropOverflow()
        {
            FratCooler cooler = FindAnyObjectByType<FratCooler>();
            if (cooler == null && Time.unscaledTime - _sceneLoadedAt < CoolerWaitSeconds) return;
            Vector3 at;
            Vector3 side;
            if (cooler != null) { at = cooler.transform.position; side = cooler.transform.right; }
            else
            {
                NetworkStartPosition start = FindAnyObjectByType<NetworkStartPosition>();
                at = start != null ? start.transform.position : Vector3.zero;
                side = Vector3.right;
            }

            for (int i = 0; i < Overflow.Count; i++)
            {
                ItemData item = ItemDatabase.Get(Overflow[i]);
                if (item == null || item.worldPrefab == null) continue;
                // in a little row beside the cooler
                Vector3 p = at + side * (1.1f + 0.35f * i) + Vector3.up * 2f;
                float ground = p.y - 2f;
                if (Physics.Raycast(p, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)) ground = hit.point.y;
                GameObject go = Instantiate(item.worldPrefab, new Vector3(p.x, ground + 0.05f, p.z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                if (go.TryGetComponent(out WorldItem w))
                {
                    w.item = item;
                    w.amount = 1;
                }
                ItemPhysics.PlaceResting(go, ground);
                NetworkServer.Spawn(go);
            }
            Overflow.Clear();
        }
    }
}
