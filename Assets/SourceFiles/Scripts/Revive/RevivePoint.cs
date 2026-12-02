using System.Collections.Generic;
using DonkaPhiPisa.Health;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// A respawn spot (like the extraction point in R.E.P.O.). When a dead player's paddle is
    /// carried within `radius` of it (or dropped there), that player comes back to life here.
    /// Uses a distance check rather than a collider, so it never blocks the E look-ray.
    /// Add one with Tools > Donka Phi Pisa > Revive > 2. Add Revive Point To Open Scene.
    /// </summary>
    public class RevivePoint : MonoBehaviour
    {
        [Tooltip("How close (metres) a paddle has to come to the centre to revive its owner.")]
        public float radius = 2f;

        [Tooltip("Health the revived player comes back with, as a fraction of max (0.5 = half).")]
        [Range(0.05f, 1f)] public float reviveHealth = 0.5f;

        [Tooltip("Revived players appear spread around the centre by up to this many metres, so they don't stack.")]
        public float spawnSpread = 1f;

        /// <summary>Every revive point in the open scene. Used to restart everyone when the whole team is dead.</summary>
        public static readonly List<RevivePoint> All = new List<RevivePoint>();

        private readonly List<RevivePaddle> _toRevive = new List<RevivePaddle>();

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);

        private void Update()
        {
            if (!NetworkServer.active) return; // only the server revives

            // collect first: reviving destroys the paddle, which changes ServerPaddles
            _toRevive.Clear();
            foreach (RevivePaddle paddle in RevivePaddle.ServerPaddles)
                if (paddle != null && IsInside(paddle.transform.position)) _toRevive.Add(paddle);

            foreach (RevivePaddle paddle in _toRevive) Revive(paddle);
        }

        /// <summary>Server: brings the paddle's owner back here if they're dead, then removes the paddle either way.</summary>
        private void Revive(RevivePaddle paddle)
        {
            PlayerHealth owner = paddle.owner != null ? paddle.owner.GetComponentInChildren<PlayerHealth>() : null;
            if (owner != null && owner.isDead)
            {
                SpawnPose(out Vector3 position, out Quaternion rotation);
                owner.ServerRevive(position, rotation, reviveHealth);
            }

            // owner revived, already alive, or left the game: the paddle's job is done
            NetworkServer.Destroy(paddle.gameObject);
        }

        /// <summary>A spot on the floor near the centre, facing away from it.</summary>
        public void SpawnPose(out Vector3 position, out Quaternion rotation)
        {
            Vector2 offset = Random.insideUnitCircle * spawnSpread;
            Vector3 point = transform.position + new Vector3(offset.x, 0f, offset.y);

            position = point;
            if (Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                position = hit.point + Vector3.up * 0.05f;

            Vector3 away = new Vector3(offset.x, 0f, offset.y);
            rotation = away.sqrMagnitude > 0.01f ? Quaternion.LookRotation(away) : transform.rotation;
        }

        private bool IsInside(Vector3 point)
        {
            // a sphere around chest height, so a paddle carried at the side or lying on the floor both count
            Vector3 centre = transform.position + Vector3.up;
            return (point - centre).sqrMagnitude <= radius * radius;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.6f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up, radius);
        }
    }
}
