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
    ///  - what they bought in the van's shop: it lands in their inventory when they spawn, or by the frat cooler if
    ///    their slots are full;
    ///  - their health, so paddle swats (and every other hit) are a real trade: you start the next map where you left off
    ///    (a dead player who wasn't revived starts fresh);
    ///  - spare paddles bought: each is one more hook on the next map's Paddle Tree.
    /// Forgotten when the game ends. Creates itself; no scene setup.
    /// </summary>
    public class MapCarryOver : MonoBehaviour
    {
        private const float CoolerWaitSeconds = 8f; // overflow waits this long for the cooler to be placed

        private static MapCarryOver _instance;
        private static readonly Dictionary<int, List<string>> Items = new Dictionary<int, List<string>>();
        private static readonly Dictionary<int, int> HealthByConnection = new Dictionary<int, int>();
        private static readonly List<string> Overflow = new List<string>();
        private static int _spareHooks;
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

        /// <summary>Server: one more hook on the next map's Paddle Tree.</summary>
        public static void ServerAddSpareHook() => _spareHooks++;

        /// <summary>Server: the van is about to leave this map. Remembers every living player's health.</summary>
        public static void ServerLeavingMap()
        {
            _leftScene = SceneManager.GetActiveScene();
            HealthByConnection.Clear();
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                if (p != null && !p.isDead && p.connectionToClient != null) HealthByConnection[p.connectionToClient.connectionId] = p.health;
        }

        public static void ServerReset()
        {
            Items.Clear();
            HealthByConnection.Clear();
            Overflow.Clear();
            _spareHooks = 0;
            _leftScene = default;
        }

        // ---------------- handing it out on the next map ----------------

        private void Update()
        {
            if (!NetworkServer.active) return;
            if (Items.Count == 0 && HealthByConnection.Count == 0 && Overflow.Count == 0 && _spareHooks == 0) return;
            if (SceneManager.GetActiveScene() == _leftScene) return; // still on the map we're leaving

            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                if (p == null || p.connectionToClient == null) continue;
                int id = p.connectionToClient.connectionId;

                if (HealthByConnection.TryGetValue(id, out int hp))
                {
                    HealthByConnection.Remove(id);
                    if (!p.isDead) p.health = Mathf.Clamp(hp, 1, p.maxHealth);
                }

                if (Items.TryGetValue(id, out List<string> bought))
                {
                    PlayerInventory inventory = p.GetComponentInChildren<PlayerInventory>();
                    if (inventory == null || inventory.slots.Count == 0) continue; // not set up yet: next frame
                    Items.Remove(id);
                    var names = new List<string>();
                    bool spilled = false;
                    foreach (string itemId in bought)
                    {
                        ItemData item = ItemDatabase.Get(itemId);
                        if (item == null) continue;
                        names.Add(item.displayName);
                        if (inventory.TryAdd(item, 1) > 0) { Overflow.Add(itemId); spilled = true; }
                    }
                    if (names.Count > 0)
                        inventory.TargetShowMessage(spilled
                            ? $"From the van: {string.Join(", ", names)} (no room for some: they're by the cooler)"
                            : $"From the van: {string.Join(", ", names)}");
                }
            }

            // a connection that left takes its order with it
            CleanUp(Items);
            CleanUp(HealthByConnection);

            if (Overflow.Count > 0) TryDropOverflow();

            if (_spareHooks > 0 && PaddleTree.Current != null && PaddleTree.Current.isServer)
            {
                PaddleTree.Current.ServerAddHooks(_spareHooks);
                _spareHooks = 0;
            }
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
