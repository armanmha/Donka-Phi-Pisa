using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// Rejoining after a disconnect (issue #269). Server only; creates itself, no scene setup.
    ///
    /// When a player drops out of a game, the server remembers them by name (the name in PlayerRoster) for
    /// <see cref="WindowSeconds"/>: which map they were on and what they were carrying. If someone with that name
    /// connects again in time (Join by IP with the address in the pause menu, or the online lobby):
    ///   - Same map: they come back as a spectator (dead, watching their teammates, no paddle to be revived with),
    ///     until the next map, where everyone starts alive. Their things are back in their inventory and ride along
    ///     to the next map like anyone's.
    ///   - The team has moved on to another map since: they come back alive, with their things.
    ///   - Nobody's left alive to watch, or this map respawns players by itself: they come back alive.
    /// Each drop is used once. Everything is forgotten when the server stops.
    /// </summary>
    public class RejoinMemory : MonoBehaviour
    {
        /// <summary>How long after dropping out a player can come back as themselves (seconds).</summary>
        public const float WindowSeconds = 5f * 60f;

        private class Dropped
        {
            public float at;
            public Scene scene;
            public readonly List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>();
        }

        private readonly Dictionary<string, Dropped> _dropped = new Dictionary<string, Dropped>(System.StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Snapshot> _live = new Dictionary<int, Snapshot>(); // connection -> latest look at them
        private readonly HashSet<int> _checked = new HashSet<int>();                     // connections already handled
        private readonly List<int> _gone = new List<int>();

        private struct Snapshot
        {
            public string name;
            public Scene scene;
            public List<KeyValuePair<string, int>> items;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<RejoinMemory>() != null) return;
            var go = new GameObject("Rejoin Memory");
            DontDestroyOnLoad(go);
            go.AddComponent<RejoinMemory>();
        }

        /// <summary>
        /// Server, every frame: keeps a fresh snapshot of every player (so there's one to remember when they vanish),
        /// remembers anyone who dropped out, and checks each newly arrived player against the remembered ones.
        /// </summary>
        private void Update()
        {
            if (!NetworkServer.active)
            {
                if (_dropped.Count > 0 || _live.Count > 0) { _dropped.Clear(); _live.Clear(); _checked.Clear(); }
                return;
            }

            try
            {
                // who's gone since last frame (not the host: the host leaving ends the game)
                _gone.Clear();
                foreach (int id in _live.Keys)
                    if (!NetworkServer.connections.ContainsKey(id)) _gone.Add(id);
                foreach (int id in _gone)
                {
                    Snapshot s = _live[id];
                    _live.Remove(id);
                    _checked.Remove(id);
                    if (string.IsNullOrEmpty(s.name) || s.name == PlayerRoster.Fallback) continue;
                    var d = new Dropped { at = Time.unscaledTime, scene = s.scene };
                    if (s.items != null) d.items.AddRange(s.items);
                    _dropped[s.name] = d;
                    Debug.Log($"[Rejoin] {s.name} dropped out; they can rejoin within {WindowSeconds / 60f:0} minutes.");
                }

                // forget drops that are too old
                _gone.Clear();
                var expired = new List<string>();
                foreach (KeyValuePair<string, Dropped> pair in _dropped)
                    if (Time.unscaledTime - pair.Value.at > WindowSeconds) expired.Add(pair.Key);
                foreach (string name in expired) _dropped.Remove(name);

                foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                {
                    if (conn == null || conn is LocalConnectionToClient || conn.identity == null) continue;
                    PlayerHealth health = conn.identity.GetComponentInChildren<PlayerHealth>();
                    if (health == null) continue;
                    string name = PlayerRoster.ServerNameOf(conn);
                    if (name == PlayerRoster.Fallback) continue; // their name hasn't arrived yet

                    if (!_checked.Contains(conn.connectionId))
                    {
                        _checked.Add(conn.connectionId);
                        if (_dropped.TryGetValue(name, out Dropped d))
                        {
                            _dropped.Remove(name);
                            Welcome(health, name, d);
                        }
                    }
                    _live[conn.connectionId] = Snap(name, health);
                }
            }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        /// <summary>What we'd remember about this player if they dropped now: name, map and what they carry.</summary>
        private static Snapshot Snap(string name, PlayerHealth health)
        {
            var snap = new Snapshot { name = name, scene = SceneManager.GetActiveScene() };
            if (health.TryGetComponent(out PlayerInventory inventory))
            {
                snap.items = new List<KeyValuePair<string, int>>();
                foreach (InventorySlot slot in inventory.slots)
                    if (!slot.IsEmpty && DonkaPhiPisa.Junk.MapCarryOver.Carries(slot.itemId))
                        snap.items.Add(new KeyValuePair<string, int>(slot.itemId, slot.count));
            }
            return snap;
        }

        /// <summary>Server: a remembered player is back. Gives back their things, and on the same map makes them a spectator.</summary>
        private static void Welcome(PlayerHealth health, string name, Dropped d)
        {
            if (health.TryGetComponent(out PlayerInventory inventory))
                foreach (KeyValuePair<string, int> item in d.items)
                {
                    ItemData data = ItemDatabase.Find(item.Key);
                    if (data != null) inventory.TryAdd(data, item.Value);
                }

            bool sameMap = d.scene == SceneManager.GetActiveScene();
            bool someoneAlive = false;
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                if (p != null && p != health && !p.isDead) { someoneAlive = true; break; }

            if (sameMap && someoneAlive && !health.autoRespawn)
            {
                health.ServerMakeRejoinSpectator();
                Debug.Log($"[Rejoin] {name} rejoined: spectating until the next map ({d.items.Count} item stack(s) given back).");
            }
            else
                Debug.Log($"[Rejoin] {name} rejoined {(sameMap ? "" : "on a new map ")}alive ({d.items.Count} item stack(s) given back).");
        }
    }
}
