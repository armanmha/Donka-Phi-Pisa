using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// Server: scatters party junk over a forest map, fresh every map. Most of it lies around the landmarks
    /// (Campsite, Abandoned Site, Scrapyard...), with a few pieces in between. Cans and cups are common; the rare
    /// things (the trophy, the disposable camera) turn up 0 or 1 times a map. Then the brothers name tonight's wanted
    /// list from what actually spawned (TeamRep), so it's always possible.
    ///
    /// The junk items are made by Tools > Donka Phi Pisa > Party Junk > Build Party Junk. Missing ones are skipped.
    /// Called by PaddlePieceSpawner once the map's objectives, cooler, van and Paddle Tree are placed.
    /// </summary>
    public static class JunkSpawner
    {
        /// <summary>Root objects whose names contain one of these are landmarks (same words as the spawn area tool).</summary>
        private static readonly string[] LandmarkWords = { "campsite", "camp", "site", "scrapyard", "yard", "cabin", "shack" };

        private const int PerLandmarkMin = 3, PerLandmarkMax = 5;    // junk around each landmark
        private const int ScatteredMin = 4, ScatteredMax = 6;        // and in between
        private const float RareChance = 0.6f;                       // each rare item: 0 or 1 a map
        private const float LandmarkPad = 4f, MaxLandmarkRadius = 22f;
        private const float MinBetween = 3f, ScatterMinFromSpawn = 25f;
        private const float UncommonShare = 0.4f;

        /// <summary>Server: how many of each junk spawned on this map.</summary>
        public static readonly Dictionary<string, int> SpawnedThisMap = new Dictionary<string, int>();

        /// <summary>
        /// Server: scatters this map's junk (rare things first, then a handful round each landmark, then a few in the woods)
        /// and has the brothers pick tonight's wanted list from what spawned. Does nothing if no junk items are built.
        /// </summary>
        [Server]
        public static void ServerSpawn()
        {
            SpawnedThisMap.Clear();
            var available = new List<JunkInfo>();
            foreach (JunkInfo j in JunkCatalog.Junk)
            {
                if (!j.spawns) continue;
                ItemData item = ItemDatabase.Find(j.id);
                if (item != null && item.worldPrefab != null) available.Add(j);
            }
            if (available.Count == 0)
            {
                Debug.LogWarning("[Junk] No party junk items yet. Run Tools > Donka Phi Pisa > Party Junk > Build Party Junk.");
                return;
            }

            var map = new PaddlePieceSpawner.MapInfo();
            if (!map.Valid) return;
            List<(Vector3 centre, float radius)> landmarks = FindLandmarks();
            var placed = new List<Vector3>();

            // the rare things first, each at a landmark if there is one
            foreach (JunkInfo j in available)
            {
                if (j.rarity != JunkRarity.Rare || Random.value > RareChance) continue;
                if (landmarks.Count > 0)
                {
                    (Vector3 c, float r) = landmarks[Random.Range(0, landmarks.Count)];
                    if (map.FindSpotNear(c, r, placed, MinBetween, out Vector3 spot)) { Spawn(j.id, spot, placed); continue; }
                }
                if (map.FindSpotAnywhere(placed, ScatterMinFromSpawn, MinBetween, out Vector3 any)) Spawn(j.id, any, placed);
            }

            // a handful around every landmark
            foreach ((Vector3 c, float r) in landmarks)
            {
                int n = Random.Range(PerLandmarkMin, PerLandmarkMax + 1);
                for (int i = 0; i < n; i++)
                    if (map.FindSpotNear(c, r, placed, MinBetween, out Vector3 spot)) Spawn(PickEveryday(available), spot, placed);
            }

            // and a few out in the woods
            int scattered = Random.Range(ScatteredMin, ScatteredMax + 1) + (landmarks.Count == 0 ? 6 : 0);
            for (int i = 0; i < scattered; i++)
                if (map.FindSpotAnywhere(placed, ScatterMinFromSpawn, MinBetween, out Vector3 spot)) Spawn(PickEveryday(available), spot, placed);

            var log = new List<string>();
            foreach (KeyValuePair<string, int> pair in SpawnedThisMap) log.Add($"{pair.Key} x{pair.Value}");
            Debug.Log($"[Junk] Party junk around {landmarks.Count} landmark(s): {string.Join(", ", log)}.");

            TeamRep.ServerSetWanted(JunkCatalog.RollWanted(SpawnedThisMap, new System.Random(Random.Range(0, int.MaxValue))));
        }

        /// <summary>A common or uncommon piece of junk (commons more often).</summary>
        private static string PickEveryday(List<JunkInfo> available)
        {
            var common = new List<string>();
            var uncommon = new List<string>();
            foreach (JunkInfo j in available)
            {
                if (j.rarity == JunkRarity.Common) common.Add(j.id);
                else if (j.rarity == JunkRarity.Uncommon) uncommon.Add(j.id);
            }
            List<string> from = (Random.value < UncommonShare && uncommon.Count > 0) || common.Count == 0 ? uncommon : common;
            return from.Count > 0 ? from[Random.Range(0, from.Count)] : available[0].id;
        }

        /// <summary>Server: spawns one piece of junk resting at <paramref name="spot"/> at a random angle, and counts it for this map.</summary>
        private static void Spawn(string id, Vector3 spot, List<Vector3> placed)
        {
            ItemData item = ItemDatabase.Get(id);
            if (item == null || item.worldPrefab == null) return;
            GameObject go = Object.Instantiate(item.worldPrefab, spot + Vector3.up * 0.03f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            if (go.TryGetComponent(out WorldItem worldItem))
            {
                worldItem.item = item;
                worldItem.amount = 1;
            }
            ItemPhysics.PlaceResting(go, spot.y); // resting on the ground, asleep, so it stays put
            NetworkServer.Spawn(go);
            placed.Add(spot);
            SpawnedThisMap.TryGetValue(id, out int n);
            SpawnedThisMap[id] = n + 1;
        }

        /// <summary>The map's landmarks: where each one is and how far around it junk can lie.</summary>
        private static List<(Vector3, float)> FindLandmarks()
        {
            var list = new List<(Vector3, float)>();
            foreach (GameObject g in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (!g.activeInHierarchy) continue;
                string n = g.name.ToLowerInvariant();
                if (n.Contains("lake") || n.Contains("river") || n == "map" || n.Contains("spawn")) continue;
                bool landmark = false;
                foreach (string w in LandmarkWords) if (n.Contains(w)) { landmark = true; break; }
                if (!landmark) continue;
                Renderer[] rs = g.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                Bounds b = rs[0].bounds;
                foreach (Renderer r in rs) b.Encapsulate(r.bounds);
                float radius = Mathf.Min(MaxLandmarkRadius, Mathf.Max(b.extents.x, b.extents.z) + LandmarkPad);
                list.Add((new Vector3(b.center.x, b.min.y, b.center.z), radius));
            }
            return list;
        }

        /// <summary>Every game (host and clients) must know the junk prefabs to spawn them over the network.</summary>
        public static void RegisterPrefabs()
        {
            NetworkManager manager = NetworkManager.singleton != null ? NetworkManager.singleton : Object.FindFirstObjectByType<NetworkManager>();
            foreach (JunkInfo j in JunkCatalog.Junk) Register(manager, j.id);
            foreach (ShopEntry s in JunkCatalog.Shop) Register(manager, s.itemId); // bought items that don't fit are set down
        }

        /// <summary>
        /// Adds one item's world prefab to the NetworkManager's spawn list, and registers it with the client straight away if connected.
        /// </summary>
        private static void Register(NetworkManager manager, string id)
        {
            ItemData item = ItemDatabase.Find(id);
            GameObject prefab = item != null ? item.worldPrefab : null;
            if (prefab == null) return;
            if (manager != null && !manager.spawnPrefabs.Contains(prefab)) manager.spawnPrefabs.Add(prefab);
            if (NetworkClient.active && prefab.TryGetComponent(out NetworkIdentity identity) && !NetworkClient.prefabs.ContainsKey(identity.assetId))
                NetworkClient.RegisterPrefab(prefab);
        }
    }
}
