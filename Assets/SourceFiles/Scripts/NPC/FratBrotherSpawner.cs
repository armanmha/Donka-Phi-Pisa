using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Server: frat brothers on the forest maps (every map). Started by PaddlePieceSpawner once the map is set up.
    ///   - How many: always 4 (Frat Brother Spawning > Count), however many pledges are playing, each a different
    ///     frat bro model (never more than the prefab has models, so no two look alike).
    ///   - Spread out: each one comes out near whichever pledge has the fewest brothers around them.
    ///   - When: none for the first 25-40 s, then one at a time, 12-25 s apart.
    ///   - Where: 30-45 m from a player (players off on their own more often), never within 25 m of anyone, out of
    ///     every player's sight, by trees where possible; inside the walls, not in water, away from the spawn, the van
    ///     and the cooler, on walkable ground.
    ///   - Too many (the count dropped): one leaves, where nobody can see.
    ///   - A brother who drifts 80 m+ from everyone for 20 s is moved closer, out of sight.
    /// Each one then hides, stalks, jump scares and hazes on his own (FratBrotherNPC), monster chase or not.
    /// </summary>
    public static class FratBrotherSpawner
    {
        private static readonly List<FratBrotherNPC> Spawned = new List<FratBrotherNPC>();

        /// <summary>How many brothers this spawner has out right now (server).</summary>
        public static int Count => Spawned.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Spawned.Clear();

        public static FratBrotherSpawning Settings => Resources.Load<FratBrotherSpawning>(FratBrotherSpawning.ResourcePath);

        /// <summary>Server: runs for the whole map (the coroutine stops when the next map loads).</summary>
        public static IEnumerator ServerRun()
        {
            FratBrotherSpawning settings = Settings;
            if (settings == null || settings.prefab == null)
            {
                Debug.LogWarning("[FratBrothers] No frat brothers on this map: run Tools > Donka Phi Pisa > Frat Brother NPC > Apply Frat Bro Models + Animations.");
                yield break;
            }
            Spawned.Clear();
            Scene scene = SceneManager.GetActiveScene();
            yield return RuntimeNavMesh.BuildAsync(); // their walkable ground, built for this map

            MapBoundary boundary = MapBoundary.Find();
            WaterAreas water = WaterAreas.Find();
            List<Vector3> trees = TreePositions();
            var farSince = new Dictionary<FratBrotherNPC, float>();

            float nextSpawn = Time.time + Range(settings.firstDelay);
            int target = Mathf.Max(1, settings.count);
            int models = LookCount(settings.prefab);
            if (models > 0 && target > models)
            {
                Debug.LogWarning($"[FratBrothers] Only {models} frat bro models on the prefab, so only {models} brothers (wanted {target}). " +
                                 "Run Tools > Donka Phi Pisa > Frat Brother NPC > Add Missing Frat Bro Looks.");
                target = models;
            }
            Debug.Log($"[FratBrothers] {target} frat brothers on this map, one of each model.");

            while (NetworkServer.active && SceneManager.GetActiveScene() == scene)
            {
                Spawned.RemoveAll(b => b == null);
                List<PlayerHazing> players = AlivePlayers();

                if (players.Count > 0 && Spawned.Count < target && Time.time >= nextSpawn)
                {
                    // all the missing brothers come out together (not one every Spawn Gap seconds)
                    int missing = target - Spawned.Count;
                    for (int n = 0; n < missing; n++)
                    {
                        if (!TryFindSpot(settings, players, boundary, water, trees, LeastCovered(players), out Vector3 spot)) break;
                        GameObject go = Object.Instantiate(settings.prefab, spot, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                        if (go.TryGetComponent(out FratBrotherNPC tuned)) settings.ApplyTo(tuned); // forest numbers: bigger map, sharper senses
                        if (go.TryGetComponent(out FratBrotherLook look)) look.look = FreeLook(look); // a model none of the others has
                        NetworkServer.Spawn(go);
                        if (go.TryGetComponent(out FratBrotherNPC npc)) Spawned.Add(npc);
                        Debug.Log($"[FratBrothers] A frat brother came out at {spot} ({Spawned.Count}/{target}).");
                    }
                    // any that found nowhere hidden right now try again soon
                    if (Spawned.Count < target) nextSpawn = Time.time + 5f;
                }
                else if (Spawned.Count > target)
                {
                    // one too many: the first one nobody can see leaves
                    foreach (FratBrotherNPC b in Spawned)
                    {
                        if (b == null || b.ServerBusy || Seen(b.transform.position, players)) continue;
                        Spawned.Remove(b);
                        farSince.Remove(b);
                        NetworkServer.Destroy(b.gameObject);
                        break;
                    }
                }

                // one who drifted far from everyone comes closer, where nobody sees
                foreach (FratBrotherNPC b in Spawned)
                {
                    if (b == null || players.Count == 0) continue;
                    if (Nearest(b.transform.position, players) < settings.relocateDistance) { farSince.Remove(b); continue; }
                    if (!farSince.TryGetValue(b, out float since)) { farSince[b] = Time.time; continue; }
                    if (Time.time - since < settings.relocateAfter || b.ServerBusy || Seen(b.transform.position, players)) continue;
                    if (TryFindSpot(settings, players, boundary, water, trees, LeastCovered(players), out Vector3 closer))
                    {
                        b.ServerTeleport(closer);
                        farSince.Remove(b);
                    }
                }

                yield return new WaitForSeconds(2f);
            }
        }

        // =====================================================================
        // Where
        // =====================================================================

        /// <summary>
        /// Looks for a hidden spot 30-45 m from a player that passes every rule (inside the walls, dry, walkable, unseen) and
        /// keeps the one closest to a tree. Tries near <paramref name="prefer"/> first (the pledge with the fewest brothers
        /// around), then near anyone. Returns false when none of the tries worked out.
        /// </summary>
        private static bool TryFindSpot(FratBrotherSpawning s, List<PlayerHazing> players, MapBoundary boundary, WaterAreas water,
            List<Vector3> trees, PlayerHazing prefer, out Vector3 best)
        {
            best = default;
            if (players.Count == 0) return false;
            var avoid = SpawnLandmarks();
            Vector3 inside = avoid.Count > 0 ? avoid[0] : players[0].transform.position; // a point known to be in the map
            float Ground(Vector3 q) { float h = WaterAreas.TerrainHeight(q); return float.IsNaN(h) ? q.y : h; }

            float bestCover = float.MaxValue;
            int found = 0;
            for (int attempt = 0; attempt < 80 && found < 6; attempt++)
            {
                PlayerHazing toward = prefer != null && attempt < 50 ? prefer : PickPlayer(players);
                Vector2 dir = Random.insideUnitCircle.normalized;
                Vector3 p = toward.transform.position + new Vector3(dir.x, 0f, dir.y) * Range(s.spawnDistance);
                float h = WaterAreas.TerrainHeight(p);
                if (float.IsNaN(h)) continue;
                p.y = h;

                if (Nearest(p, players) < s.minFromPlayers) continue;
                bool tooClose = false;
                foreach (Vector3 a in avoid) if (Flat(a, p) < s.minFromSpawn) { tooClose = true; break; }
                if (tooClose) continue;
                if (boundary.HasWalls && (!boundary.Inside(p, inside) || boundary.DistanceToWalls(p) < s.minFromWalls)) continue;
                if (water.InWater(p, 2f, Ground)) continue;
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
                p = hit.position;
                if (Seen(p, players)) continue;

                // by a tree if possible: that's where a stalker waits
                float cover = 30f;
                foreach (Vector3 t in trees) cover = Mathf.Min(cover, Flat(t, p));
                found++;
                if (cover < bestCover) { bestCover = cover; best = p; }
            }
            return found > 0;
        }

        /// <summary>
        /// The pledge with the fewest brothers nearest to them (random among ties), so the brothers spread out over the
        /// team instead of piling onto one pledge.
        /// </summary>
        private static PlayerHazing LeastCovered(List<PlayerHazing> players)
        {
            if (players.Count == 0) return null;
            var near = new int[players.Count];
            foreach (FratBrotherNPC b in Spawned)
            {
                if (b == null) continue;
                int closest = 0;
                float best = float.MaxValue;
                for (int i = 0; i < players.Count; i++)
                {
                    float d = Flat(players[i].transform.position, b.transform.position);
                    if (d < best) { best = d; closest = i; }
                }
                near[closest]++;
            }
            int fewest = int.MaxValue;
            foreach (int n in near) fewest = Mathf.Min(fewest, n);
            var options = new List<PlayerHazing>();
            for (int i = 0; i < players.Count; i++) if (near[i] == fewest) options.Add(players[i]);
            return options[Random.Range(0, options.Count)];
        }

        /// <summary>How many models the brother prefab can wear (0 if it has no FratBrotherLook).</summary>
        private static int LookCount(GameObject prefab)
        {
            FratBrotherLook look = prefab != null ? prefab.GetComponent<FratBrotherLook>() : null;
            if (look == null || look.looks == null) return 0;
            int n = 0;
            foreach (GameObject g in look.looks) if (g != null) n++;
            return n;
        }

        /// <summary>A random model no brother out on the map is wearing (any, if they're all taken).</summary>
        private static int FreeLook(FratBrotherLook fresh)
        {
            if (fresh.looks == null || fresh.looks.Length == 0) return -1;
            var used = new HashSet<int>();
            foreach (FratBrotherNPC b in Spawned)
                if (b != null && b.TryGetComponent(out FratBrotherLook l) && l.look >= 0) used.Add(l.look);
            var free = new List<int>();
            for (int i = 0; i < fresh.looks.Length; i++) if (fresh.looks[i] != null && !used.Contains(i)) free.Add(i);
            if (free.Count == 0) for (int i = 0; i < fresh.looks.Length; i++) if (fresh.looks[i] != null) free.Add(i);
            return free.Count > 0 ? free[Random.Range(0, free.Count)] : -1;
        }

        /// <summary>Players off on their own get picked more.</summary>
        private static PlayerHazing PickPlayer(List<PlayerHazing> players)
        {
            if (players.Count == 1) return players[0];
            var weights = new float[players.Count];
            float total = 0f;
            for (int i = 0; i < players.Count; i++)
            {
                float alone = 60f;
                for (int j = 0; j < players.Count; j++)
                    if (j != i) alone = Mathf.Min(alone, Vector3.Distance(players[i].transform.position, players[j].transform.position));
                weights[i] = 1f + alone / 10f;
                total += weights[i];
            }
            float roll = Random.value * total;
            for (int i = 0; i < players.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0f) return players[i];
            }
            return players[players.Count - 1];
        }

        /// <summary>Can any player see this spot? (a clear line from their eyes, and it's in front of them)</summary>
        private static bool Seen(Vector3 spot, List<PlayerHazing> players)
        {
            Vector3 body = spot + Vector3.up * 1.4f;
            foreach (PlayerHazing p in players)
            {
                Vector3 eye = p.transform.position + Vector3.up * 1.6f;
                if (Physics.Linecast(eye, body, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<PlayerHazing>() == null &&
                    hit.collider.GetComponentInParent<FratBrotherNPC>() == null)
                    continue; // something in the way
                Vector3 to = body - eye; to.y = 0f;
                Vector3 facing = p.transform.forward; facing.y = 0f;
                if (Vector3.Angle(facing, to) < 100f) return true; // in front of them, nothing in the way
            }
            return false;
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static List<PlayerHazing> AlivePlayers()
        {
            var list = new List<PlayerHazing>();
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
                if (p != null && p.IsAlive) list.Add(p);
            return list;
        }

        /// <summary>The team's spawn area, the van and the cooler: no brothers right on top of those.</summary>
        private static List<Vector3> SpawnLandmarks()
        {
            var list = new List<Vector3>();
            if (DonkaPhiPisa.Levels.SpawnAreaPicker.Current != null) list.Add(DonkaPhiPisa.Levels.SpawnAreaPicker.Current.transform.position);
            foreach (DonkaPhiPisa.Props.PledgeVan v in Object.FindObjectsByType<DonkaPhiPisa.Props.PledgeVan>(FindObjectsSortMode.None))
                list.Add(v.transform.position);
            foreach (DonkaPhiPisa.Props.FratCooler c in Object.FindObjectsByType<DonkaPhiPisa.Props.FratCooler>(FindObjectsSortMode.None))
                list.Add(c.transform.position);
            return list;
        }

        /// <summary>World positions of every terrain tree on the map (used to hide brothers by trees).</summary>
        private static List<Vector3> TreePositions()
        {
            var list = new List<Vector3>();
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                    list.Add(Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position);
            }
            return list;
        }

        private static float Nearest(Vector3 p, List<PlayerHazing> players)
        {
            float d = float.MaxValue;
            foreach (PlayerHazing pl in players) d = Mathf.Min(d, Flat(pl.transform.position, p));
            return d;
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static float Range(Vector2 r) => Random.Range(Mathf.Min(r.x, r.y), Mathf.Max(r.x, r.y));
    }
}
