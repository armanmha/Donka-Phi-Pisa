using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Server: finds a place to hide. Samples random walkable points (plus any HidingSpot markers) in a ring
    /// around a centre, throws away any that a player can see or the NPC can't walk to, and prefers spots
    /// right next to something solid (behind a box, tree, wall). Falls back to open ground if nothing better.
    /// </summary>
    public static class HidingSpotFinder
    {
        private static readonly Vector3[] Around =
        {
            new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
            new Vector3(0.707f, 0, 0.707f), new Vector3(-0.707f, 0, 0.707f), new Vector3(0.707f, 0, -0.707f), new Vector3(-0.707f, 0, -0.707f),
        };

        private static readonly NavMeshPath Path = new NavMeshPath();

        /// <param name="npcPosition">Where the NPC is now (spot must be reachable from here).</param>
        /// <param name="center">Search around this point.</param>
        /// <param name="minDistance">Closest a spot can be to center.</param>
        /// <param name="maxDistance">Furthest a spot can be from center.</param>
        /// <param name="avoid">If set, spots closer than avoidDistance to this are skipped (fleeing).</param>
        /// <param name="onlyOutOfView">False = no player has line of sight at all (true hiding).
        /// True = just not in front of any player (creeping up behind you, "anywhere it can").</param>
        public static bool TryFind(Vector3 npcPosition, Vector3 center, float minDistance, float maxDistance,
            Vector3? avoid, float avoidDistance, out Vector3 best, int samples = 28, bool onlyOutOfView = false)
        {
            Vector3 bestSpot = default; // (out params can't be used inside the local function below)
            float bestScore = float.MinValue;

            // designer-placed spots first
            foreach (HidingSpot marker in HidingSpot.All)
            {
                if (marker == null) continue;
                float d = Vector3.Distance(marker.transform.position, center);
                if (d < minDistance || d > maxDistance) continue;
                if (!NavMesh.SamplePosition(marker.transform.position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) continue;
                Consider(hit.position, 2f);
            }

            // then random points in the ring
            for (int i = 0; i < samples; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float dist = Random.Range(minDistance, maxDistance);
                Vector3 p = center + new Vector3(dir.x, 0f, dir.y) * dist;
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
                Consider(hit.position, 0f);
            }

            best = bestSpot;
            return bestScore > float.MinValue;

            void Consider(Vector3 spot, float bonus)
            {
                if (avoid.HasValue && Vector3.Distance(spot, avoid.Value) < avoidDistance) return;
                if (IsSeenByAnyPlayer(spot, 35f, onlyOutOfView)) return;

                if (!NavMesh.CalculatePath(npcPosition, spot, NavMesh.AllAreas, Path) || Path.status != NavMeshPathStatus.PathComplete) return;
                float pathLength = 0f;
                for (int c = 1; c < Path.corners.Length; c++) pathLength += Vector3.Distance(Path.corners[c - 1], Path.corners[c]);

                // how hemmed-in is it? more solid stuff around = better cover
                int cover = 0;
                Vector3 chest = spot + Vector3.up * 1f;
                foreach (Vector3 dir in Around)
                    if (Physics.Raycast(chest, dir, 1.6f, ~0, QueryTriggerInteraction.Ignore)) cover++;

                float score = bonus + cover - pathLength * 0.04f + Random.value * 0.5f;
                if (cover == 0) score -= 3f; // open ground: only if there's nothing else
                if (score > bestScore) { bestScore = score; bestSpot = spot; }
            }
        }

        /// <summary>Could any living player see someone standing here (head or chest)?</summary>
        public static bool IsSeenByAnyPlayer(Vector3 spot, float maxRange = 35f, bool onlyInFront = false, float viewAngle = 75f)
        {
            Vector3 head = spot + Vector3.up * 1.6f;
            Vector3 chest = spot + Vector3.up * 1.0f;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                Vector3 eye = p.EyePosition;
                if (Vector3.Distance(eye, chest) > maxRange) continue;
                if (onlyInFront && NPCVision.FlatAngle(p.transform.forward, chest - eye) > viewAngle) continue; // behind them
                if (NPCVision.Clear(eye, head) || NPCVision.Clear(eye, chest)) return true;
            }
            return false;
        }
    }
}
