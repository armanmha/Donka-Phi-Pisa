using System.Collections;
using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.NPC


{
    /// <summary> The blackout monster spawns on the forest map. Someone has to be buzzed
    /// for it to appear, it comes out 30-45m from the drunkest player. The monster leaves
    /// if everyone is sober for a full minute </summary>
    public static class BlackoutSpawner
    {  
        public const string PrefabResource = "NPC/TheBlackout";

        private const float AppearDelay = 8f;
        private const float LeaveAfter = 60f;
        private const float MinDistance = 30f;
        private const float MaxDistance = 45f;
        private const float MinFromPlayers = 25f;
        private const float MinFromSpawn = 30f;
        private static BlackoutMonster _monster;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _monster = null;

        public static GameObject Prefab => Resources.Load<GameObject>(PrefabResource);

        /// <summary> Server runs for the whole map </summary>
        public static IEnumerator ServerRun()
        {
            GameObject prefab = Prefab;
            BlackoutMonster settings = prefab != null ? prefab.GetComponent<BlackoutMonster>() : null;
            if (settings == null)
            {
                Debug.LogWarning("No blackout prefab in Resources/NPC, so no blackout on this map");
                yield break;
            }

            _monster = null;
            Scene scene = SceneManager.GetActiveScene();
            yield return RuntimeNavMesh.BuildAsync();

            MapBoundary boundary = MapBoundary.Find();
            WaterAreas water = WaterAreas.Find();
            float buzzedSince = -1f;
            float soberSince = -1f;

            while (NetworkServer.active && SceneManager.GetActiveScene() == scene)
            {
                PlayerHazing drunkest = Drunkest(settings.buzzedLevel);
                bool anyoneBuzzed = drunkest != null;

                if (_monster == null)
                {
                    if (!anyoneBuzzed)
                    {
                        buzzedSince = -1f;
                    }
                    else if (buzzedSince < 0f)
                    {
                        buzzedSince = Time.time;
                    }
                    else if (Time.time - buzzedSince >= AppearDelay && TryFindSpot(drunkest, settings.buzzedLevel, boundary, water, out Vector3 spot))
                    {
                        GameObject go = Object.Instantiate(prefab, spot, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                        NetworkServer.Spawn(go);
                        _monster = go.GetComponent<BlackoutMonster>();
                        soberSince = -1f;
                        Debug.Log($"[Blackout] It came out at {spot}, near {drunkest.name}");
                    }
                }
                else
                {
                    if (anyoneBuzzed)
                    {
                        soberSince = -1f;
                    }
                    else if (soberSince <0f)
                    {
                        soberSince = Time.time;
                    }
                    else if (Time.time - soberSince >= LeaveAfter)
                    {
                        NetworkServer.Destroy(_monster.gameObject);
                        _monster = null;
                        buzzedSince = -1f;
                        Debug.Log("[Blackout] Everyone sobered up, so monster left");
                    }
                }
                yield return new WaitForSeconds(1f);
            }
        }

        /// <summary> A hidden walkable spot 30-45 from the target. Tries 40 random spots </summary>
        private static bool TryFindSpot(PlayerHazing target, float buzzedLevel, MapBoundary boundary, WaterAreas water, out Vector3 spot)
        {
            Vector3 around = target.transform.position;
            Vector3 start = DonkaPhiPisa.Levels.SpawnAreaPicker.Current != null ? DonkaPhiPisa.Levels.SpawnAreaPicker.Current.transform.position : around;

            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                Vector3 p = around + new Vector3(dir.x, 0f, dir.y) * Random.Range(MinDistance, MaxDistance);
                p.y = Ground(p);

                if (NearestPlayer(p) < MinFromPlayers) continue;
                if (Flat(p, start) < MinFromSpawn) continue;
                if (boundary.HasWalls && !boundary.Inside(p, start)) continue;
                if (water.InWater(p, 2f, Ground)) continue;
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
                if (SeenbyDrunk(hit.position, buzzedLevel)) continue;

                spot = hit.position;
                return true;
            }
            spot = default;
            return false; // Server will try again in the next second
        }
        /// <summary>Would a player drunk enough to see the Blackout have this spot in front of them with nothing in the way?</summary>
        private static bool SeenbyDrunk(Vector3 spot, float buzzedLevel)
        {
            Vector3 body = spot + Vector3.up * 1.3f;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive || DrunkLevel(p) < buzzedLevel)
                {
                    continue;
                }

                Vector3 eye = p.EyePosition;
                Vector3 to = body - eye;
                to.y = 0f;
                Vector3 facing = p.transform.forward;
                facing.y = 0f;

                // monster is in front of player with nothing in the way
                if (Vector3.Angle(facing, to) < 100f && NPCVision.Clear(eye, body))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The drunkest living player who's at least buzzed (null if everyone is sober).</summary>
        private static PlayerHazing Drunkest(float buzzedLevel)
        {
            PlayerHazing best = null;
            float bestLevel = buzzedLevel;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive)
                {
                    continue;
                }

                float level = DrunkLevel(p);
                if (level >= bestLevel)
                {
                    bestLevel = level;
                    best = p;
                }
            }
            return best;
        }

        private static float DrunkLevel(PlayerHazing p)
        {
            PlayerConsumer consumer = p.GetComponent<PlayerConsumer>();
            return consumer != null ? consumer.drunkLevel : 0f;
        }

        /// <summary>Flat distance from <paramref name="point"/> to the nearest living player (float.MaxValue if nobody's alive).</summary>
        private static float NearestPlayer(Vector3 point)
        {
            float d = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p != null && p.IsAlive)
                {
                    d = Mathf.Min(d, Flat(p.transform.position, point));
                }
            }

            return d;
        }

        private static float Ground(Vector3 p)
        {
            float h = WaterAreas.TerrainHeight(p);
            return float.IsNaN(h) ? p.y : h;
        }
        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}