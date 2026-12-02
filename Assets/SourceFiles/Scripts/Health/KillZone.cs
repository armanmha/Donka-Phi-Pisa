using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Instantly kills any player who enters this object's collider (e.g. the bottom of a ravine).
    /// Their revive paddle spawns at paddleSpawnPoint instead of where they died, so teammates can reach it.
    /// Works with any convex collider: Box, Sphere, Capsule. The collider can be a trigger.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class KillZone : MonoBehaviour
    {
        [Tooltip("Where the dead player's paddle appears. Put an empty GameObject at the foot of the ravine " +
                 "and drag it here. Its Y rotation sets which way the paddle faces. Leave empty to drop it where they died.")]
        public Transform paddleSpawnPoint;

        private Collider _zone;

        private void Awake()
        {
            _zone = GetComponent<Collider>();
        }

        private void Update()
        {
            if (!NetworkServer.active) return; // only the server kills players

            foreach (PlayerHealth player in PlayerHealth.ServerPlayers)
            {
                if (player == null || player.isDead) continue;
                Vector3 body = player.transform.position + Vector3.up * 0.9f; // roughly the waist
                if (IsInside(body)) player.Kill(paddleSpawnPoint, "ravine");
            }
        }

        private bool IsInside(Vector3 point)
        {
            // ClosestPoint returns the point itself when it's inside the collider
            return (_zone.ClosestPoint(point) - point).sqrMagnitude < 0.0001f;
        }

        private void OnDrawGizmos()
        {
            Collider c = GetComponent<Collider>();
            if (c == null) return;
            Gizmos.color = new Color(0.6f, 0f, 0f, 0.35f);
            Gizmos.DrawCube(c.bounds.center, c.bounds.size);

            if (paddleSpawnPoint != null)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(paddleSpawnPoint.position, 0.4f);
                Gizmos.DrawLine(c.bounds.center, paddleSpawnPoint.position);
            }
        }
    }
}
