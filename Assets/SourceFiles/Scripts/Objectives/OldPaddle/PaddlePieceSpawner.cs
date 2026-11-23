using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Levels;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// "The Old Paddle", step 1: when a map rolls the paddle objective, the server scatters the 4 paddle pieces
    /// at random spots on that map, different every time. Nothing to set up in the scene: it runs on its own.
    ///
    /// A spot is only used if it is:
    ///   - on open, fairly flat ground (terrain or a building floor, not a roof or a rock top) with room to stand
    ///   - inside the map: reachable in a straight line from the spawn point without crossing an invisible wall
    ///   - not in water (the lake, the river) and not in or next to a death zone (the ravine)
    ///   - far enough from the spawn point, the exit and the other pieces
    /// If a map is too tight for those distances they are relaxed step by step, so all 4 always spawn.
    ///
    /// Picking up each piece for the first time counts toward "Find the broken paddle pieces".
    /// </summary>
    public class PaddlePieceSpawner : MonoBehaviour
    {
        public const string ObjectiveId = "paddle";
        public const string ObjectiveTitle = "Find the broken paddle pieces";

        // distances, in metres (relaxed step by step if a map can't fit them)
        private const float MinFromSpawn = 25f;
        private const float MinBetweenPieces = 22f;
        private const float MinFromExit = 15f;
        private const float DeathZoneMargin = 6f;
        private const float WaterMargin = 1.5f;
        private const float EdgeMargin = 4f;      // keep away from the very edge of the terrain
        private const float MaxSlope = 30f;       // degrees
        private const float MaxAboveTerrain = 1.2f; // a building floor is fine, a roof or a boulder top isn't
        private const int TriesPerPiece = 300;
        private const float WaitForObjectives = 15f;

        private static PaddlePieceSpawner _instance;
        private static readonly HashSet<PaddlePiece.Part> FoundThisMap = new HashSet<PaddlePiece.Part>();

        /// <summary>Server: the positions the pieces were put at on this map (for debugging / gizmos).</summary>
        public static readonly List<Vector3> LastSpawned = new List<Vector3>();

        private int _sceneLoads;
        private int _spawnedForScene = -1;

        // =====================================================================
        // Start-up: one hidden object that lives for the whole game
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("[PaddlePieceSpawner]") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PaddlePieceSpawner>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RegisterPrefabs();
            if (mode != LoadSceneMode.Single) return;
            FoundThisMap.Clear();
            LastSpawned.Clear();
            StopAllCoroutines();
            StartCoroutine(SpawnWhenReady(++_sceneLoads));
        }

        /// <summary>Every game (host and clients) must know the piece prefabs to spawn them over the network.</summary>
        private static void RegisterPrefabs()
        {
            NetworkManager manager = NetworkManager.singleton != null ? NetworkManager.singleton : FindFirstObjectByType<NetworkManager>();
            foreach (string id in PaddlePiece.ItemIds)
            {
                ItemData item = ItemDatabase.Get(id);
                GameObject prefab = item != null ? item.worldPrefab : null;
                if (prefab == null) continue;
                if (manager != null && !manager.spawnPrefabs.Contains(prefab)) manager.spawnPrefabs.Add(prefab);
                if (NetworkClient.active && prefab.TryGetComponent(out NetworkIdentity identity) &&
                    !NetworkClient.prefabs.ContainsKey(identity.assetId))
                    NetworkClient.RegisterPrefab(prefab);
            }
        }

        /// <summary>Server: waits for the map's objectives to be rolled, then spawns the pieces if the paddle is one of them.</summary>
        private IEnumerator SpawnWhenReady(int sceneLoad)
        {
            float waited = 0f;
            while (waited < WaitForObjectives)
            {
                if (NetworkServer.active && ObjectiveTracker.Instance != null && ObjectiveTracker.Instance.isServer &&
                    ObjectiveTracker.Instance.objectives.Count > 0)
                    break;
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            yield return null; // let the rest of the scene's networked objects spawn first

            if (!NetworkServer.active || ObjectiveTracker.Instance == null) yield break;
            if (ObjectiveTracker.Instance.IndexOf(ObjectiveId) < 0) yield break;
            if (_spawnedForScene == sceneLoad) yield break;
            _spawnedForScene = sceneLoad;
            ServerSpawnPieces();
        }

        // =====================================================================
        // Counting pieces
        // =====================================================================

        /// <summary>Server: called by WorldItem when a player picks up a paddle piece.</summary>
        public static void ServerPiecePickedUp(PaddlePiece piece)
        {
            if (piece == null || !NetworkServer.active) return;
            // dropping a piece and picking it up again doesn't count twice
            if (FoundThisMap.Add(piece.part)) ObjectiveTracker.ServerReport(ObjectiveEvents.PaddlePieceFound);
        }

        // =====================================================================
        // Spawning
        // =====================================================================

        /// <summary>Server: puts the 4 pieces at random valid spots on the current map.</summary>
        public static void ServerSpawnPieces()
        {
            if (!NetworkServer.active) return;
            var map = new MapInfo();
            if (!map.Valid) { Debug.LogWarning("[OldPaddle] No terrain or map bounds found; can't place the paddle pieces."); return; }

            LastSpawned.Clear();
            var placed = new List<Vector3>();
            for (int i = 0; i < PaddlePiece.PieceCount; i++)
            {
                ItemData item = ItemDatabase.Get(PaddlePiece.ItemIds[i]);
                if (item == null || item.worldPrefab == null)
                {
                    Debug.LogWarning("[OldPaddle] The paddle piece items are missing. Run Tools > Donka Phi Pisa > Objectives > " +
                                     "Broken Paddle Pieces > Set Up Paddle Pieces.");
                    return;
                }

                if (!map.FindSpot(placed, out Vector3 spot))
                {
                    Debug.LogWarning($"[OldPaddle] Couldn't find a good spot for {item.displayName}; putting it near the spawn.");
                    spot = map.Spawn + Random.insideUnitSphere.Flat() * 6f;
                    if (map.Ground(spot, out RaycastHit hit)) spot = hit.point;
                }
                placed.Add(spot);
                LastSpawned.Add(spot);

                // lying flat, letters up, facing a random way
                Vector3 yaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                GameObject go = Instantiate(item.worldPrefab, spot + Vector3.up * 0.03f, Quaternion.LookRotation(Vector3.down, yaw));
                if (go.TryGetComponent(out WorldItem worldItem))
                {
                    worldItem.item = item;
                    worldItem.amount = 1;
                }
                NetworkServer.Spawn(go);
            }
            Debug.Log("[OldPaddle] Paddle pieces spawned at: " + string.Join(", ", LastSpawned));
        }

        /// <summary>What the spawner knows about the current map.</summary>
        private class MapInfo
        {
            public bool Valid;
            public Vector3 Spawn;
            private Bounds _area;
            private readonly List<Collider> _walls = new List<Collider>();
            private readonly List<Bounds> _water = new List<Bounds>();
            private readonly List<Bounds> _deathZones = new List<Bounds>();
            private readonly List<Vector3> _exits = new List<Vector3>();
            private readonly List<Vector3> _spawns = new List<Vector3>();

            public MapInfo()
            {
                // the area to pick from: the terrain(s), or else the invisible walls
                bool any = false;
                foreach (Terrain t in Terrain.activeTerrains)
                {
                    if (t == null || t.terrainData == null) continue;
                    var b = new Bounds(t.transform.position + t.terrainData.size * 0.5f, t.terrainData.size);
                    if (!any) { _area = b; any = true; } else _area.Encapsulate(b);
                }

                foreach (Transform root in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if (root.name != "InvisibleWalls") continue;
                    foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
                    {
                        if (c.isTrigger) continue;
                        _walls.Add(c);
                        if (!any) { _area = c.bounds; any = true; }
                        else if (Terrain.activeTerrains.Length == 0) _area.Encapsulate(c.bounds);
                    }
                }
                if (!any) return;
                _area.Expand(new Vector3(-EdgeMargin * 2f, 0f, -EdgeMargin * 2f));

                // spawn points
                foreach (NetworkStartPosition s in FindObjectsByType<NetworkStartPosition>(FindObjectsSortMode.None))
                    _spawns.Add(s.transform.position);
                if (_spawns.Count == 0)
                {
                    GameObject s = GameObject.Find("SpawnPoint");
                    if (s != null) _spawns.Add(s.transform.position);
                }
                if (_spawns.Count == 0 && NetworkClient.localPlayer != null) _spawns.Add(NetworkClient.localPlayer.transform.position);
                if (_spawns.Count == 0) _spawns.Add(_area.center);
                Spawn = _spawns[0];

                // exits
                foreach (LevelExitZone e in FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None))
                    _exits.Add(e.transform.position);

                // death zones (the ravine)
                foreach (KillZone k in FindObjectsByType<KillZone>(FindObjectsSortMode.None))
                    if (k.TryGetComponent(out Collider c)) _deathZones.Add(c.bounds);

                // water: anything that looks like water (by name or shader)
                foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (LooksLikeWater(r)) _water.Add(r.bounds);

                Valid = true;
            }

            private static bool LooksLikeWater(Renderer r)
            {
                string n = r.gameObject.name.ToLowerInvariant();
                if (n.Contains("water") || n.Contains("lake") || n.Contains("river")) return true;
                Material m = r.sharedMaterial;
                return m != null && m.shader != null && m.shader.name.ToLowerInvariant().Contains("water");
            }

            public bool FindSpot(List<Vector3> placed, out Vector3 spot)
            {
                // try with the full distances, then relax them if the map is too tight
                float[] relax = { 1f, 0.75f, 0.5f, 0.25f, 0f };
                foreach (float k in relax)
                {
                    for (int i = 0; i < TriesPerPiece; i++)
                    {
                        var p = new Vector3(Random.Range(_area.min.x, _area.max.x), 0f, Random.Range(_area.min.z, _area.max.z));
                        if (TryPoint(p, placed, k, out spot)) return true;
                    }
                }
                spot = default;
                return false;
            }

            private bool TryPoint(Vector3 p, List<Vector3> placed, float k, out Vector3 spot)
            {
                spot = default;
                if (!Ground(p, out RaycastHit hit)) return false;
                Vector3 q = hit.point;

                // flat enough
                if (Vector3.Angle(hit.normal, Vector3.up) > MaxSlope) return false;

                // on the ground or a floor, not on top of something tall
                Terrain terrain = TerrainAt(q);
                if (terrain != null)
                {
                    float ground = terrain.SampleHeight(q) + terrain.transform.position.y;
                    if (q.y > ground + MaxAboveTerrain || q.y < ground - 0.5f) return false;
                }

                // room to stand there and pick it up
                if (Physics.CheckCapsule(q + Vector3.up * 0.5f, q + Vector3.up * 1.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
                    return false;

                // not in water or near a death zone
                foreach (Bounds w in _water)
                {
                    Bounds b = w; b.Expand(new Vector3(WaterMargin * 2f, 0f, WaterMargin * 2f));
                    if (InsideXZ(b, q) && q.y < w.max.y + 0.5f) return false;
                }
                foreach (Bounds d in _deathZones)
                {
                    Bounds b = d; b.Expand(new Vector3(DeathZoneMargin * 2f, 0f, DeathZoneMargin * 2f));
                    if (InsideXZ(b, q)) return false;
                }

                // distances
                foreach (Vector3 s in _spawns) if (FlatDistance(s, q) < MinFromSpawn * k) return false;
                foreach (Vector3 e in _exits) if (FlatDistance(e, q) < MinFromExit * k) return false;
                foreach (Vector3 o in placed) if (FlatDistance(o, q) < MinBetweenPieces * k) return false;

                // inside the map: no invisible wall between it and the spawn point
                if (CrossesWall(Spawn + Vector3.up, q + Vector3.up)) return false;

                spot = q;
                return true;
            }

            /// <summary>The first solid thing straight below p (from high above the map).</summary>
            public bool Ground(Vector3 p, out RaycastHit ground)
            {
                var from = new Vector3(p.x, _area.max.y + 50f, p.z);
                RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, _area.size.y + 200f, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit h in hits)
                {
                    if (_walls.Contains(h.collider)) continue; // invisible walls aren't ground
                    if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) return Fail(out ground);
                    if (h.collider.GetComponentInParent<NetworkIdentity>() != null &&
                        h.collider.GetComponentInParent<PlayerHealth>() != null) return Fail(out ground);
                    ground = h;
                    return true;
                }
                return Fail(out ground);
            }

            private static bool Fail(out RaycastHit hit) { hit = default; return false; }

            private bool CrossesWall(Vector3 a, Vector3 b)
            {
                Vector3 d = b - a;
                float length = d.magnitude;
                if (length < 0.01f) return false;
                var ray = new Ray(a, d / length);
                foreach (Collider wall in _walls)
                    if (wall != null && wall.Raycast(ray, out _, length)) return true;
                return false;
            }

            private static Terrain TerrainAt(Vector3 p)
            {
                foreach (Terrain t in Terrain.activeTerrains)
                {
                    if (t == null || t.terrainData == null) continue;
                    Vector3 o = t.transform.position, s = t.terrainData.size;
                    if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t;
                }
                return null;
            }

            private static bool InsideXZ(Bounds b, Vector3 p) =>
                p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;

            private static float FlatDistance(Vector3 a, Vector3 b)
            {
                a.y = 0f; b.y = 0f;
                return Vector3.Distance(a, b);
            }
        }

        // =====================================================================
        // Testing
        // =====================================================================

        /// <summary>
        /// Server: adds The Old Paddle to this map's orders if it didn't roll, and spawns the pieces.
        /// For testing without waiting for the right random roll.
        /// </summary>
        public static void ServerForceObjective()
        {
            if (!NetworkServer.active || ObjectiveTracker.Instance == null) return;
            ObjectiveTracker tracker = ObjectiveTracker.Instance;
            if (tracker.IndexOf(ObjectiveId) < 0)
            {
                tracker.ServerAdd(new ObjectiveDefinition
                {
                    id = ObjectiveId,
                    title = ObjectiveTitle,
                    goal = PaddlePiece.PieceCount,
                    completeOn = ObjectiveEvents.PaddlePieceFound,
                });
            }
            foreach (PaddlePiece existing in FindObjectsByType<PaddlePiece>(FindObjectsSortMode.None))
                if (existing.TryGetComponent(out NetworkIdentity id) && id.isServer) NetworkServer.Destroy(existing.gameObject);
            FoundThisMap.Clear();
            ServerSpawnPieces();
        }
    }

    internal static class VectorFlatExtensions
    {
        public static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
