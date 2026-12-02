using System.Collections;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives.OldPaddle;
using DonkaPhiPisa.Props;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// Server: the Rake (Anita's Wendigo AI wearing Arman's Rake model) on the forest maps. Started by
    /// PaddlePieceSpawner once the map is set up, like the frat brothers and the Blackout.
    ///   - When: not while the Pledge Van is dropping the team off. Once it has driven off, a grace period, then it
    ///     comes out. One per map.
    ///   - Where: 45-65 m from a random living player, never within 40 m of anyone, out of every player's sight,
    ///     inside the map's walls, not in water, away from the spawn, on walkable ground. It rises out of the ground there.
    ///   - Drifting: if it's been 110 m+ from every player for a while (and isn't hunting anyone), it's moved closer,
    ///     out of sight, so a big map never goes quiet.
    /// The Camp and the frat house never get one (they don't run the forest spawners).
    /// The prefab (Resources/Monsters/Rake) is built by Tools > Donka Phi Pisa > Monsters > Build Rake Monster.
    /// </summary>
    public static class RakeSpawner
    {
        public const string PrefabResource = "Monsters/Rake";

        /// <summary>Seconds after the van drives off before the Rake comes out.</summary>
        public static float GraceAfterVan = 30f;
        /// <summary>It never comes out sooner than this after the map loads (s), van or not.</summary>
        public static float MinMapTime = 45f;

        private const float MinDistance = 45f, MaxDistance = 65f;
        private const float MinFromPlayers = 40f;
        private const float MinFromSpawn = 40f;
        private const float DriftDistance = 110f, DriftSeconds = 25f;

        private static Wendigo _rake;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _rake = null;

        public static GameObject Prefab => Resources.Load<GameObject>(PrefabResource);

        /// <summary>Server: runs for the whole map (the coroutine stops when the next map loads).</summary>
        public static IEnumerator ServerRun()
        {
            GameObject prefab = Prefab;
            if (prefab == null || prefab.GetComponent<Wendigo>() == null)
            {
                Debug.LogWarning("[Rake] No Rake prefab in Resources/Monsters (run Tools > Donka Phi Pisa > Monsters > " +
                                 "Build Rake Monster), so no Rake on this map.");
                yield break;
            }

            _rake = null;
            Scene scene = SceneManager.GetActiveScene();
            float mapStart = Time.time;
            yield return RuntimeNavMesh.BuildAsync();

            // wait for the van to drop the team off and drive away (no van on this map: just the minimum wait)
            float vanGoneAt = -1f;
            while (NetworkServer.active && SceneManager.GetActiveScene() == scene)
            {
                PledgeVan van = Object.FindAnyObjectByType<PledgeVan>();
                bool vanBusy = van != null && (van.phase == PledgeVan.Phase.DropOff || van.phase == PledgeVan.Phase.Shop);
                if (vanBusy) vanGoneAt = -1f;
                else if (vanGoneAt < 0f) vanGoneAt = Time.time;

                float graceLeft = van != null ? GraceAfterVan - (Time.time - vanGoneAt) : 0f;
                if (!vanBusy && graceLeft <= 0f && Time.time - mapStart >= MinMapTime) break;
                yield return new WaitForSeconds(1f);
            }

            MapBoundary boundary = MapBoundary.Find();
            WaterAreas water = WaterAreas.Find();
            float farSince = -1f;

            while (NetworkServer.active && SceneManager.GetActiveScene() == scene)
            {
                if (_rake == null)
                {
                    PlayerHazing near = RandomLivingPlayer();
                    if (near != null && TryFindSpot(near, boundary, water, out Vector3 spot))
                    {
                        GameObject go = Object.Instantiate(prefab, spot, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                        NetworkServer.Spawn(go);
                        _rake = go.GetComponent<Wendigo>();
                        farSince = -1f;
                        Debug.Log($"[Rake] It came out at {spot}, near {near.name}.");
                    }
                }
                else
                {
                    // drifted far from everyone while not after anyone: bring it back into play, out of sight
                    bool idle = _rake.state == Wendigo.State.Roaming || _rake.state == Wendigo.State.Cooldown;
                    if (idle && NearestPlayer(_rake.transform.position) >= DriftDistance)
                    {
                        if (farSince < 0f) farSince = Time.time;
                        else if (Time.time - farSince >= DriftSeconds && !SeenByAnyone(_rake.transform.position))
                        {
                            PlayerHazing near = RandomLivingPlayer();
                            if (near != null && TryFindSpot(near, boundary, water, out Vector3 spot))
                            {
                                _rake.ServerWarpTo(spot);
                                farSince = -1f;
                                Debug.Log($"[Rake] It wandered too far off; moved it to {spot}, near {near.name}.");
                            }
                        }
                    }
                    else farSince = -1f;
                }
                yield return new WaitForSeconds(1f);
            }
        }

        /// <summary>TESTING (server): brings the Rake out right now, near the host, skipping the wait.</summary>
        public static void ServerSpawnNow()
        {
            if (!NetworkServer.active) return;
            GameObject prefab = Prefab;
            if (prefab == null) { Debug.LogWarning("[Rake] No Rake prefab. Run Build Rake Monster first."); return; }
            if (!RuntimeNavMesh.Ensure()) { Debug.LogWarning("[Rake] Couldn't build a NavMesh here."); return; }
            if (_rake != null) NetworkServer.Destroy(_rake.gameObject);

            PlayerHazing near = null;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
                if (p != null && p.IsAlive && p.isLocalPlayer) near = p;
            if (near == null) near = RandomLivingPlayer();
            if (near == null) return;

            // 20-30 m away, wherever there's ground (seen or not: it's a test)
            Vector3 spot = near.transform.position + near.transform.forward * 25f;
            for (int i = 0; i < 30; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                Vector3 guess = near.transform.position + new Vector3(dir.x, 0f, dir.y) * Random.Range(20f, 30f);
                if (NavMesh.SamplePosition(guess, out NavMeshHit hit, 4f, NavMesh.AllAreas)) { spot = hit.position; break; }
            }
            GameObject go = Object.Instantiate(prefab, spot, Quaternion.LookRotation(Flat(near.transform.position - spot)));
            NetworkServer.Spawn(go);
            _rake = go.GetComponent<Wendigo>();
            Debug.Log($"[Rake] Test: it came out at {spot}.");
        }

        private static bool TryFindSpot(PlayerHazing target, MapBoundary boundary, WaterAreas water, out Vector3 spot)
        {
            Vector3 around = target.transform.position;
            Vector3 start = Levels.SpawnAreaPicker.Current != null ? Levels.SpawnAreaPicker.Current.transform.position : around;

            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                Vector3 p = around + new Vector3(dir.x, 0f, dir.y) * Random.Range(MinDistance, MaxDistance);
                p.y = Ground(p);

                if (NearestPlayer(p) < MinFromPlayers) continue;
                if (FlatDistance(p, start) < MinFromSpawn) continue;
                if (boundary.HasWalls && !boundary.Inside(p, start)) continue;
                if (water.InWater(p, 2f, Ground)) continue;
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
                if (SeenByAnyone(hit.position)) continue;

                spot = hit.position;
                return true;
            }
            spot = default;
            return false; // tries again next second
        }

        /// <summary>Is this spot in front of a living player with nothing (level or tree trunks) in the way?</summary>
        private static bool SeenByAnyone(Vector3 spot)
        {
            Vector3 body = spot + Vector3.up * 1.3f;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                Vector3 eye = p.EyePosition;
                if (NPCVision.FlatAngle(p.transform.forward, body - eye) > 100f) continue;
                if (NPCVision.Clear(eye, body) && !TreeOcclusion.Blocks(eye, body)) return true;
            }
            return false;
        }

        private static PlayerHazing RandomLivingPlayer()
        {
            int count = 0;
            PlayerHazing pick = null;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                count++;
                if (Random.Range(0, count) == 0) pick = p; // each living player equally likely
            }
            return pick;
        }

        private static float NearestPlayer(Vector3 point)
        {
            float d = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
                if (p != null && p.IsAlive) d = Mathf.Min(d, FlatDistance(p.transform.position, point));
            return d;
        }

        private static float Ground(Vector3 p)
        {
            float h = WaterAreas.TerrainHeight(p);
            return float.IsNaN(h) ? p.y : h;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.001f ? v : Vector3.forward;
        }

        private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
