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
    /// Picking up each piece for the first time counts toward "Find the broken pledge paddle pieces".
    /// The objective then has its next steps on the HUD: place the pieces on the altar, light the candles, finish the
    /// ritual, find the exit (StoneAltar and PledgeVan tick them off).
    /// </summary>
    public class PaddlePieceSpawner : MonoBehaviour
    {
        public const string ObjectiveId = "paddle";
        public const string ObjectiveTitle = "Find the broken pledge paddle pieces";
        /// <summary>The heading this objective's steps are listed under (Tab).</summary>
        public const string ObjectiveGroup = "The Old Paddle";

        // the steps after finding the pieces, in order (ticked off by StoneAltar and PledgeVan)
        public const string PlaceStepId = "paddle_place", CandlesStepId = "paddle_candles", RitualStepId = "paddle_ritual", ExitStepId = ObjectiveTracker.ExitId;
        public const int CandleCount = 4; // the altar's candles
        private static readonly (string id, string title, int goal)[] Steps =
        {
            (PlaceStepId, "Place the broken pledge paddle pieces onto the stone altar", 1),
            (CandlesStepId, "Light the candles with a lighter", CandleCount), // shown as 0/4
            (RitualStepId, "Finish the ritual", 1),
        };

        /// <summary>Server: "Find the exit", the last order on every forest map (after every objective's steps).</summary>
        public static void ServerAddExit(ObjectiveTracker tracker)
        {
            if (tracker == null || tracker.IndexOf(ExitStepId) >= 0) return;
            tracker.ServerAdd(new ObjectiveDefinition { id = ExitStepId, title = "Find the exit", goal = 1 });
        }

        /// <summary>The heading when the paddle isn't this map's objective (the steps are there, but optional).</summary>
        public const string OptionalGroup = ObjectiveGroup; // the steps themselves say "Optional:"

        /// <summary>Server: puts the objective's later steps on the list, right after "find the pieces".</summary>
        private static void ServerAddSteps(ObjectiveTracker tracker, bool optional)
        {
            string after = ObjectiveId;
            foreach ((string id, string title, int goal) in Steps)
            {
                tracker.ServerInsertAfter(after, new ObjectiveDefinition
                {
                    id = id, title = title, goal = goal, optional = optional, group = optional ? OptionalGroup : ObjectiveGroup,
                });
                after = id;
            }
        }

        /// <summary>
        /// Server: on a map where the paddle isn't the objective, the first piece someone finds puts its steps on the list,
        /// all optional (they never stop the team leaving): find the pieces, place them, light the candles, finish the ritual.
        /// </summary>
        private static void ServerAddOptionalSteps()
        {
            ObjectiveTracker tracker = ObjectiveTracker.Instance;
            if (tracker == null || !tracker.isServer || tracker.IndexOf(ObjectiveId) >= 0) return;
            tracker.ServerAdd(new ObjectiveDefinition
            {
                id = ObjectiveId,
                title = ObjectiveTitle,
                goal = PaddlePiece.PieceCount,
                optional = true,
                completeOn = ObjectiveEvents.PaddlePieceFound,
                group = OptionalGroup,
            });
            ServerAddSteps(tracker, true);
        }

        /// <summary>Server: ticks off one of the steps (nothing happens if this map doesn't have the objective).</summary>
        public static void ServerCompleteStep(string id)
        {
            if (NetworkServer.active && ObjectiveTracker.Instance != null) ObjectiveTracker.Instance.ServerComplete(id);
        }

        /// <summary>Server: sets how many candles are lit (the step finishes itself at 4/4).</summary>
        public static void ServerSetCandlesLit(int lit)
        {
            if (NetworkServer.active && ObjectiveTracker.Instance != null) ObjectiveTracker.Instance.ServerSetProgress(CandlesStepId, lit);
        }

        /// <summary>
        /// When on, every forest map gets this objective even if it didn't roll (it was the only playable one at first).
        /// Off now that TP the Trees works too: each forest map rolls one of them. Turn it back on for testing with
        /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Always Include This Objective.
        /// </summary>
        public static bool AlwaysIncludeObjective = false; // off: TP the Trees is playable too, so each map rolls one of them

        /// <summary>The lighter that lights the altar's candles: it's left on the frat cooler at the team's spawn.</summary>
        public const string LighterItemId = "lighter";

        // distances, in metres (relaxed step by step if a map can't fit them)
        private const float MinFromSpawn = 50f;   // pieces stay 50-125 m from the players' spawn
        private const float MaxFromSpawn = 125f;
        private const float MinBetweenPieces = 22f;
        private const float MinFromExit = 15f;
        private const float DeathZoneMargin = 6f;
        private const float WaterMargin = 2.5f;
        private const float EdgeMargin = 4f;      // keep away from the very edge of the terrain
        private const float MaxSlope = 30f;       // degrees
        private const float MaxAboveTerrain = 1.2f; // a building floor is fine, a roof or a boulder top isn't
        private const int TriesPerPiece = 300;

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

        /// <summary>Every game: registers the network prefabs again; on a new map, forgets the last map's pieces and starts
        /// waiting to spawn.</summary>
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
            Register(manager, Resources.Load<GameObject>(StoneAltar.PrefabResource));
            Register(manager, Resources.Load<GameObject>(WereDonkey.PrefabResource));
            Register(manager, Resources.Load<GameObject>(DonkaPhiPisa.Props.FratCooler.PrefabResource));
            Register(manager, Resources.Load<GameObject>(DonkaPhiPisa.Props.PledgeVan.PrefabResource));
            Register(manager, Resources.Load<GameObject>(DonkaPhiPisa.Revive.PaddleTreeSpawner.PrefabResource));
            Register(manager, Resources.Load<GameObject>(DonkaPhiPisa.Flashlight.RechargeStationSpawner.PrefabResource));
            DonkaPhiPisa.NPC.FratBrotherSpawning brothers = DonkaPhiPisa.NPC.FratBrotherSpawner.Settings;
            if (brothers != null) Register(manager, brothers.prefab);
            Register(manager, DonkaPhiPisa.NPC.BlackoutSpawner.Prefab);
            Register(manager, DonkaPhiPisa.Monsters.RakeSpawner.Prefab);
            Register(manager, DonkaPhiPisa.Donkey.DonkeySpawner.Prefab);
            Register(manager, DonkaPhiPisa.Donkey.DonkeySpawner.SleeperPrefab);
            Register(manager, Resources.Load<GameObject>(DonkaPhiPisa.Objectives.TPTrees.TPTreeMark.PrefabResource));
            var ids = new List<string>(PaddlePiece.ItemIds) { LighterItemId, DonkaPhiPisa.Revive.RevivePaddleItem.BaseId };
            foreach (string id in ids)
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

        /// <summary>Adds one prefab to the NetworkManager's spawn list and, on a running client, registers it with Mirror (skips
        /// nulls and repeats).</summary>
        private static void Register(NetworkManager manager, GameObject prefab)
        {
            if (prefab == null) return;
            if (manager != null && !manager.spawnPrefabs.Contains(prefab)) manager.spawnPrefabs.Add(prefab);
            if (NetworkClient.active && prefab.TryGetComponent(out NetworkIdentity identity) &&
                !NetworkClient.prefabs.ContainsKey(identity.assetId))
                NetworkClient.RegisterPrefab(prefab);
        }

        /// <summary>Server: waits for the map's objectives to be rolled, then spawns the pieces if the paddle is one of them.</summary>
        private IEnumerator SpawnWhenReady(int sceneLoad)
        {
            // wait for hosting to start and the map's objectives to be rolled, however long that takes (you can press
            // Play and only click Host a while later); a new map load stops this and starts a fresh one
            while (!(NetworkServer.active && ObjectiveTracker.Instance != null && ObjectiveTracker.Instance.isServer &&
                     ObjectiveTracker.Instance.objectives.Count > 0))
                yield return null;
            yield return null; // let the rest of the scene's networked objects spawn first

            if (_spawnedForScene == sceneLoad) yield break;
            _spawnedForScene = sceneLoad;
            ObjectiveTracker tracker = ObjectiveTracker.Instance;

            // the forest maps (they roll random objectives) always get the altar, whatever objectives rolled
            bool forestMap = tracker.selection == ObjectiveSelection.RandomFromPool;
            if (forestMap && AlwaysIncludeObjective && tracker.IndexOf(ObjectiveId) < 0)
            {
                tracker.ServerAdd(new ObjectiveDefinition
                {
                    id = ObjectiveId,
                    title = ObjectiveTitle,
                    goal = PaddlePiece.PieceCount,
                    completeOn = ObjectiveEvents.PaddlePieceFound,
                    group = ObjectiveGroup,
                });
            }
            if (forestMap) ServerEnsureAltar();

            bool paddle = tracker.IndexOf(ObjectiveId) >= 0;
            if (paddle) { tracker.ServerSetGroup(ObjectiveId, ObjectiveGroup); ServerAddSteps(tracker, false); }
            // the broken paddle pieces are out there on every forest map: on the others, putting the paddle back together
            // (and calling up the Were-Donkey) is the players' choice. Its steps show up, optional, once someone finds a piece.
            // (A reward for doing it when it's not the objective comes later.)
            if (paddle || forestMap) ServerSpawnPieces();

            // the way out, always last
            if (forestMap || paddle) ServerAddExit(tracker);

            // TP the Trees (the other forest objective): its steps, and a stack of TP rolls on the cooler
            bool tpTrees = DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.ServerSetUp(tracker);
            if (forestMap || tpTrees)
            {
                // 5 random forest trees, 75-125 m out and spread apart, tagged by the brothers (spray paint, cans, a puddle) on
                // every forest map; only when TP the Trees is the objective do they also get the ribbon that says "TP this one"
                int marked = DonkaPhiPisa.Objectives.TPTrees.TPTreeSpawner.ServerSpawn(DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.TreeCount, tpTrees);
                if (tpTrees && marked > 0 && marked < DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.TreeCount)
                    tracker.ServerSetGoal(DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.TreesStepId, marked);
            }
            else DonkaPhiPisa.Objectives.TPTrees.TPTreeSpawner.ServerRemove();

            // the brothers' van: it drops the team off at the spawn (with its shop), then waits at one of the map's exit
            // points (picked after the altar is placed, so it can be a good run from it)
            DonkaPhiPisa.Props.PledgeVanSpawner.ServerSpawn();

            // the frat cooler at the team's spawn (beside the van), with the tools the objectives need on its lid
            var tools = new System.Collections.Generic.List<string>();
            if (paddle || forestMap) tools.Add(LighterItemId); // the pieces are out there on every forest map, so the lighter is too
            if (tpTrees) tools.AddRange(DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.CoolerTools()); // 10 piles of TP
            if (forestMap)
                DonkaPhiPisa.Props.FratCoolerSpawner.ServerSpawn(tools, tpTrees ? DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.CoolerAmounts() : null);

            // the Paddle Tree (where dead teammates are revived): somewhere new on every forest map, away from both
            if (forestMap) DonkaPhiPisa.Revive.PaddleTreeSpawner.ServerSpawn();

            // flashlight recharge stations out in the woods (lamp posts with a beam into the sky), after the van and the tree
            if (forestMap) DonkaPhiPisa.Flashlight.RechargeStationSpawner.ServerSpawn();

            // the donkeys: 2 per player, in herds of 2-3 out in the woods (plus one asleep), after everything they keep away from
            if (forestMap) DonkaPhiPisa.Donkey.DonkeySpawner.ServerSpawn();

            // the frat brothers: 1-2 per pledge, on every forest map (runs until the next map loads)
            if (forestMap) StartCoroutine(DonkaPhiPisa.NPC.FratBrotherSpawner.ServerRun());

            if (forestMap) StartCoroutine(DonkaPhiPisa.NPC.BlackoutSpawner.ServerRun());

            // the Rake (the Wendigo AI in the Rake's body): one per forest map, once the van has driven off
            if (forestMap) StartCoroutine(DonkaPhiPisa.Monsters.RakeSpawner.ServerRun());

            // party junk around the landmarks, and the brothers' wanted list for tonight (on the cooler)
            if (forestMap) DonkaPhiPisa.Junk.JunkSpawner.ServerSpawn();
        }

        // =====================================================================
        // Counting pieces
        // =====================================================================

        /// <summary>Server: called by WorldItem when a player picks up a paddle piece.</summary>
        public static void ServerPiecePickedUp(PaddlePiece piece)
        {
            if (piece == null || !NetworkServer.active) return;
            // dropping a piece and picking it up again doesn't count twice
            if (!FoundThisMap.Add(piece.part)) return;
            ServerAddOptionalSteps(); // not this map's objective: the first piece found puts its (optional) steps on the list
            ObjectiveTracker.ServerReport(ObjectiveEvents.PaddlePieceFound);
        }

        // =====================================================================
        // Spawning
        // =====================================================================

        /// <summary>
        /// Server: puts the Stone Altar in a random clearing (unless the map already has one placed by hand), then
        /// the 4 pieces at random valid spots, away from it.
        /// </summary>
        public static void ServerSpawnPieces()
        {
            if (!NetworkServer.active) return;
            ServerEnsureAltar();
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
                ItemPhysics.PlaceResting(go, spot.y); // lying right on the ground, asleep: it stays put
                NetworkServer.Spawn(go);
            }
            Debug.Log("[OldPaddle] Paddle pieces spawned at: " + string.Join(", ", LastSpawned));
        }

        /// <summary>Server: spawns the Stone Altar in a random open clearing, unless there's one already.</summary>
        private static void ServerEnsureAltar()
        {
            foreach (StoneAltar existing in FindObjectsByType<StoneAltar>(FindObjectsSortMode.None))
                if (existing.gameObject.activeInHierarchy) return; // placed by hand in this map, or already spawned

            GameObject prefab = Resources.Load<GameObject>(StoneAltar.PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[OldPaddle] No Stone Altar to spawn. Run Tools > Donka Phi Pisa > Objectives > " +
                                 "Broken Paddle Pieces > Build Stone Altar.");
                return;
            }
            if (!AltarPlacement.FindClearing(out Vector3 pos, new System.Random(Random.Range(0, int.MaxValue))))
            {
                Debug.LogWarning("[OldPaddle] Couldn't find an open clearing for the Stone Altar on this map.");
                return;
            }
            GameObject altar = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            AltarPlacement.AlignToGround(altar.transform, moveBase: true);
            NetworkServer.Spawn(altar);
            Debug.Log($"[OldPaddle] Stone Altar spawned in a clearing at {altar.transform.position}.");
        }

        /// <summary>What the spawner knows about the current map.</summary>
        /// <summary>The map's playable ground (also used by the party junk spawner).</summary>
        internal class MapInfo
        {
            public bool Valid;
            public Vector3 Spawn;
            private Bounds _area;
            private MapBoundary _boundary;
            private WaterAreas _water;
            private readonly List<Bounds> _deathZones = new List<Bounds>();
            private readonly List<Vector3> _exits = new List<Vector3>();
            private readonly List<Vector3> _spawns = new List<Vector3>();

            /// <summary>Surveys the current map: its playable area, spawn points, exits and altar, death zones and water. Valid
            /// stays false on a map with no terrain or walls.</summary>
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

                _boundary = MapBoundary.Find();
                foreach (Collider c in _boundary.WallColliders)
                {
                    if (!any) { _area = c.bounds; any = true; }
                    else if (Terrain.activeTerrains.Length == 0) _area.Encapsulate(c.bounds);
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
                // and the altar: pieces shouldn't spawn right next to where they're brought back to
                foreach (StoneAltar altar in FindObjectsByType<StoneAltar>(FindObjectsSortMode.None))
                    _exits.Add(altar.transform.position);

                // death zones (the ravine)
                foreach (KillZone k in FindObjectsByType<KillZone>(FindObjectsSortMode.None))
                    if (k.TryGetComponent(out Collider c)) _deathZones.Add(c.bounds);

                // water: the lake / river planes (only where the ground dips below them)
                _water = WaterAreas.Find();

                Valid = true;
            }

            /// <summary>A spot for one paddle piece in the ring around the spawn, far enough from spawns, exits and the other pieces;
            /// relaxes those distances step by step when the map is too tight. False if nothing works.</summary>
            public bool FindSpot(List<Vector3> placed, out Vector3 spot)
            {
                // try with the full distances, then relax them if the map is too tight (closer together, then a bit
                // further out from the spawn)
                (float k, float extra)[] relax = { (1f, 0f), (0.75f, 0f), (0.5f, 15f), (0.25f, 30f), (0f, 50f) };
                foreach ((float k, float extra) in relax)
                {
                    float min = MinFromSpawn * k, max = MaxFromSpawn + extra;
                    for (int i = 0; i < TriesPerPiece; i++)
                    {
                        // a random spot in the ring around the spawn (even spread over its area)
                        float ang = Random.Range(0f, Mathf.PI * 2f);
                        float dist = Mathf.Sqrt(Random.Range(min * min, max * max));
                        var p = new Vector3(Spawn.x + Mathf.Cos(ang) * dist, 0f, Spawn.z + Mathf.Sin(ang) * dist);
                        if (p.x < _area.min.x || p.x > _area.max.x || p.z < _area.min.z || p.z > _area.max.z) continue;
                        if (TryPoint(p, placed, k, out spot)) return true;
                    }
                }
                spot = default;
                return false;
            }

            /// <summary>
            /// A usable spot within <paramref name="radius"/> of <paramref name="centre"/> (flat, dry, inside the map, room to
            /// stand), at least <paramref name="minBetween"/> from the others. Ignores the distances from the spawn and exits.
            /// </summary>
            public bool FindSpotNear(Vector3 centre, float radius, List<Vector3> placed, float minBetween, out Vector3 spot)
            {
                for (int i = 0; i < 80; i++)
                {
                    Vector2 r = Random.insideUnitCircle * radius;
                    var p = new Vector3(centre.x + r.x, 0f, centre.z + r.y);
                    if (p.x < _area.min.x || p.x > _area.max.x || p.z < _area.min.z || p.z > _area.max.z) continue;
                    if (!Usable(p, out spot)) continue;
                    bool crowded = false;
                    foreach (Vector3 o in placed) if (FlatDistance(o, spot) < minBetween) { crowded = true; break; }
                    if (!crowded) return true;
                }
                spot = default;
                return false;
            }

            /// <summary>A usable spot anywhere on the map, at least <paramref name="minFromSpawn"/> from the spawn.</summary>
            public bool FindSpotAnywhere(List<Vector3> placed, float minFromSpawn, float minBetween, out Vector3 spot)
            {
                for (int i = 0; i < 200; i++)
                {
                    var p = new Vector3(Random.Range(_area.min.x, _area.max.x), 0f, Random.Range(_area.min.z, _area.max.z));
                    if (FlatDistance(p, Spawn) < minFromSpawn) continue;
                    if (FindSpotNear(p, 0.01f, placed, minBetween, out spot)) return true;
                }
                spot = default;
                return false;
            }

            /// <summary>Flat, dry, not on top of something, room to stand, away from death zones and inside the walls.</summary>
            private bool Usable(Vector3 p, out Vector3 spot)
            {
                spot = default;
                if (!Ground(p, out RaycastHit hit)) return false;
                Vector3 q = hit.point;
                if (Vector3.Angle(hit.normal, Vector3.up) > MaxSlope) return false;
                Terrain terrain = TerrainAt(q);
                if (terrain != null)
                {
                    float ground = terrain.SampleHeight(q) + terrain.transform.position.y;
                    if (q.y > ground + MaxAboveTerrain || q.y < ground - 0.5f) return false;
                }
                if (Physics.CheckCapsule(q + Vector3.up * 0.5f, q + Vector3.up * 1.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
                    return false;
                if (_water.IsWater(hit.collider)) return false;
                if (_water.InWater(q, WaterMargin, GroundHeight)) return false;
                foreach (Bounds d in _deathZones)
                {
                    Bounds b = d; b.Expand(new Vector3(DeathZoneMargin * 2f, 0f, DeathZoneMargin * 2f));
                    if (InsideXZ(b, q)) return false;
                }
                if (!_boundary.Inside(q, Spawn)) return false;
                spot = q;
                return true;
            }

            /// <summary>Checks one candidate piece spot: like <see cref="Usable"/>, plus the distances from spawns, exits and
            /// other pieces (scaled by k).</summary>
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
                if (_water.IsWater(hit.collider)) return false;
                if (_water.InWater(q, WaterMargin, GroundHeight)) return false;
                foreach (Bounds d in _deathZones)
                {
                    Bounds b = d; b.Expand(new Vector3(DeathZoneMargin * 2f, 0f, DeathZoneMargin * 2f));
                    if (InsideXZ(b, q)) return false;
                }

                // distances
                foreach (Vector3 s in _spawns) if (FlatDistance(s, q) < MinFromSpawn * k) return false;
                foreach (Vector3 e in _exits) if (FlatDistance(e, q) < MinFromExit * k) return false;
                foreach (Vector3 o in placed) if (FlatDistance(o, q) < MinBetweenPieces * k) return false;

                // inside the map's invisible walls (checked top-down, so low ground can't slip under them)
                if (!_boundary.Inside(q, Spawn)) return false;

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
                    if (_boundary.WallColliders.Contains(h.collider)) continue; // invisible walls aren't ground
                    if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) return Fail(out ground);
                    if (h.collider.GetComponentInParent<NetworkIdentity>() != null &&
                        h.collider.GetComponentInParent<PlayerHealth>() != null) return Fail(out ground);
                    ground = h;
                    return true;
                }
                return Fail(out ground);
            }

            private static bool Fail(out RaycastHit hit) { hit = default; return false; }

            private float GroundHeight(Vector3 p)
            {
                float h = WaterAreas.TerrainHeight(p);
                if (!float.IsNaN(h)) return h;
                return Ground(p, out RaycastHit hit) ? hit.point.y : float.MaxValue;
            }

            /// <summary>The terrain under p (top-down), or null if it's off every terrain.</summary>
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
                    group = ObjectiveGroup,
                });
            }
            ServerAddSteps(tracker, false);
            ServerAddExit(tracker);
            foreach (PaddlePiece existing in FindObjectsByType<PaddlePiece>(FindObjectsSortMode.None))
                if (existing.TryGetComponent(out NetworkIdentity id) && id.isServer) NetworkServer.Destroy(existing.gameObject);
            // and any lighter lying around (one a player is holding stays in their inventory); a fresh one goes on the cooler
            foreach (WorldItem w in FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                if (w.item != null && w.item.itemId == LighterItemId && w.isServer) NetworkServer.Destroy(w.gameObject);
            // a spawned altar moves too (one placed by hand in the scene stays)
            foreach (StoneAltar altar in FindObjectsByType<StoneAltar>(FindObjectsSortMode.None))
                if (altar.TryGetComponent(out NetworkIdentity altarId) && altarId.isServer && altarId.sceneId == 0)
                {
                    altar.gameObject.SetActive(false); // so the new one isn't blocked by it this frame
                    NetworkServer.Destroy(altar.gameObject);
                }
            FoundThisMap.Clear();
            ServerSpawnPieces();
            DonkaPhiPisa.Props.PledgeVanSpawner.ServerSpawn();
            DonkaPhiPisa.Props.FratCoolerSpawner.ServerSpawn(new[] { LighterItemId });
        }
    }

    internal static class VectorFlatExtensions
    {
        public static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
