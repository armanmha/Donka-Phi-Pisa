using System.Collections;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.Revive;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The Camp's Paddle Tree: a teammate who died in the forest can be brought back here, at the rest stop, by hanging
    /// the paddle someone carried out on its hooks. It stands a short walk off to the side of the campfire, where the
    /// team sees it as they climb out of the van, and away from the firefly trail so the van never drives through it.
    /// CampVan calls ServerSpawn after the van is parked.
    /// </summary>
    public static class CampPaddleTree
    {
        private const float MinFromFire = 8f, MaxFromFire = 12f, Room = 2.5f;

        /// <summary>Server: plants the Paddle Tree beside the campfire, on the side away from the van and the trail.</summary>
        public static IEnumerator ServerSpawn(Scene scene)
        {
            yield return null;
            if (!NetworkServer.active || SceneManager.GetActiveScene() != scene) yield break;
            if (Object.FindAnyObjectByType<PaddleTree>() != null) yield break; // one's already here (placed by hand)

            GameObject prefab = Resources.Load<GameObject>(PaddleTreeSpawner.PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[Camp] No Paddle Tree to plant. Run Tools > Donka Phi Pisa > Revive > Build Paddle Tree.");
                yield break;
            }

            PledgeVan van = Object.FindAnyObjectByType<PledgeVan>();
            GameObject fire = GameObject.Find("Campfire");
            Vector3 centre = fire != null ? fire.transform.position
                : van != null ? van.transform.position + van.transform.forward * 6f : Vector3.zero;
            Vector3 toVan = van != null ? Flat(van.transform.position - centre) : Vector3.back;
            Vector3 toExit = van != null && van.exitPosition != Vector3.zero ? Flat(van.exitPosition - centre) : -toVan;

            // try spots all round the fire: best is off to the side of the van (so it's in view climbing out),
            // and away from where the trail heads, so the van's drive never comes near it
            Vector3 best = Vector3.zero;
            float bestScore = float.MinValue;
            bool found = false;
            for (int ring = 0; ring < 3; ring++)
            {
                float radius = Mathf.Lerp(MinFromFire, MaxFromFire, ring / 2f);
                for (int i = 0; i < 24; i++)
                {
                    float a = i / 24f * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 spot = centre + dir * radius;
                    if (!Ground(ref spot) || !Clear(spot)) continue;
                    float score = -Mathf.Abs(Vector3.Dot(dir, toVan)) * 0.6f - Vector3.Dot(dir, toExit) - ring * 0.1f;
                    if (score > bestScore) { bestScore = score; best = spot; found = true; }
                }
            }
            if (!found)
            {
                // nowhere clear: just put it beside the fire, off the van's side
                best = centre + Vector3.Cross(Vector3.up, toVan) * MinFromFire;
                Ground(ref best);
            }

            // sink it to the lowest ground right round the trunk, so no roots hang in the air on a slope
            float lowest = best.y;
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                Vector3 p = best + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.6f;
                if (Ground(ref p)) lowest = Mathf.Min(lowest, p.y);
            }
            best.y = lowest - 0.05f;

            // facing the campfire, so the hooks and the plank are toward the team
            Vector3 face = Flat(centre - best);
            GameObject tree = Object.Instantiate(prefab, best, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward));
            NetworkServer.Spawn(tree);
            Debug.Log($"[Camp] The Paddle Tree is at {best} ({Vector3.Distance(Flat(best), Flat(centre)):F0} m from the campfire).");
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : v;
        }

        /// <summary>Drops a point onto the ground (terrain first, otherwise whatever's below). False if there's nothing under it.</summary>
        private static bool Ground(ref Vector3 p)
        {
            float h = PaddleTree.GroundHeight(p);
            if (!float.IsNaN(h)) { p.y = h; return true; }
            if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            {
                p.y = hit.point.y;
                return true;
            }
            return false;
        }

        /// <summary>True if nothing but the ground is in the way (tents, logs, trees, the van, the brother).</summary>
        private static bool Clear(Vector3 spot)
        {
            Collider[] hits = Physics.OverlapCapsule(spot + Vector3.up * (Room + 0.3f), spot + Vector3.up * 4f, Room, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider c in hits)
                if (!(c is TerrainCollider)) return false;
            return true;
        }
    }
}
