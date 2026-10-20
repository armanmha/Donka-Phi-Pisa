using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Hurts any player standing inside this object's collider, every tick, on the server.
    /// Use it for testing now, and later for hazards (fire, thorns, a pit...).
    /// Works with any convex collider: Box, Sphere, Capsule. The collider can be a trigger.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DamageZone : MonoBehaviour
    {
        [Tooltip("Damage per second while inside.")]
        public float damagePerSecond = 10f;

        [Tooltip("How often damage is applied, in seconds.")]
        public float tickInterval = 0.5f;

        private Collider _zone;
        private float _nextTick;

        private void Awake()
        {
            _zone = GetComponent<Collider>();
        }

        private void Update()
        {
            if (!NetworkServer.active) return; // only the server deals damage
            if (Time.time < _nextTick) return;
            _nextTick = Time.time + tickInterval;

            int damage = Mathf.Max(1, Mathf.RoundToInt(damagePerSecond * tickInterval));
            foreach (PlayerHealth player in PlayerHealth.ServerPlayers)
            {
                if (player == null || player.isDead) continue;
                Vector3 body = player.transform.position + Vector3.up * 0.9f; // roughly the waist
                if (IsInside(body)) player.TakeDamage(damage);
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
            Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.25f);
            Gizmos.DrawCube(c.bounds.center, c.bounds.size);
        }
    }
}
