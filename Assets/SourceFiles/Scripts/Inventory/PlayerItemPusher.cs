using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Lets players push items around by walking into them or stepping on them. Runs on the HOST for every player
    /// (item physics only runs there, and teammates' bodies are just synced positions on the host, so normal
    /// physics wouldn't notice them bumping into things). Each physics step it looks for items touching the
    /// player's body and nudges them away, harder when you're moving fast; heavy items (ItemData.weight) budge less.
    /// Added to the player automatically by PlayerInventory.
    /// </summary>
    public class PlayerItemPusher : MonoBehaviour
    {
        [Tooltip("How hard you shove items (newtons, plus more the faster you move). Heavier items move less.")]
        public float pushForce = 1.5f;
        [Tooltip("How far past your body's edge you start nudging things (m).")]
        public float reach = 0.05f;
        [Tooltip("Extra lift when you step on an item, so it squirts out from under your feet.")]
        [Range(0f, 1f)] public float stepKick = 0.08f;
        [Tooltip("Pushing never makes an item slide faster than this (m/s), plus a little more when you sprint into it.")]
        public float maxPushSpeed = 0.6f;

        private CharacterController _body;
        private Vector3 _lastPosition, _velocity;
        private readonly Collider[] _hits = new Collider[24];
        private readonly HashSet<Rigidbody> _pushed = new HashSet<Rigidbody>();

        private void Awake()
        {
            _body = GetComponent<CharacterController>();
            _lastPosition = transform.position;
        }

        private void FixedUpdate()
        {
            if (!NetworkServer.active) return;

            // how fast this player is moving (works for teammates too: their position is synced to the host)
            Vector3 position = transform.position;
            Vector3 v = (position - _lastPosition) / Time.fixedDeltaTime;
            _lastPosition = position;
            if (v.sqrMagnitude > 400f) v = Vector3.zero; // a teleport (respawn), not movement
            _velocity = Vector3.Lerp(_velocity, v, 0.5f);

            float radius = (_body != null ? _body.radius : 0.3f) + reach;
            float height = _body != null ? _body.height : 1.8f;
            Vector3 centre = _body != null ? transform.TransformPoint(_body.center) : position + Vector3.up * 0.9f;
            Vector3 bottom = centre - Vector3.up * (height * 0.5f - radius + 0.1f); // a little below the feet
            Vector3 top = centre + Vector3.up * (height * 0.5f - radius);

            Vector3 moving = new Vector3(_velocity.x, 0f, _velocity.z);
            float speed = moving.magnitude;
            Vector3 movingDir = speed > 0.1f ? moving / speed : Vector3.zero;

            _pushed.Clear();
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, _hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody item = _hits[i].attachedRigidbody;
                if (item == null || item.isKinematic || !_pushed.Add(item)) continue;
                if (item.GetComponent<WorldItem>() == null) continue; // only items, not NPCs or other physics

                // away from the player, plus along the way they're walking
                Vector3 away = item.worldCenterOfMass - centre;
                away.y = 0f;
                away = away.sqrMagnitude > 0.0001f ? away.normalized : transform.forward;
                Vector3 dir = (away + movingDir).normalized;

                // already sliding fast enough: leave it (keeps it to a nudge, not a kick)
                Vector3 itemFlat = new Vector3(item.linearVelocity.x, 0f, item.linearVelocity.z);
                if (Vector3.Dot(itemFlat, dir) >= maxPushSpeed + speed * 0.15f) continue;

                float force = pushForce * (0.4f + speed * 0.5f);
                bool underfoot = item.worldCenterOfMass.y < position.y + 0.35f;
                Vector3 push = dir * force;
                if (underfoot) push += Vector3.up * force * stepKick;

                item.AddForce(push, ForceMode.Force); // F = ma: heavy items accelerate less
                if (underfoot) item.AddTorque(Random.insideUnitSphere * force * 0.005f, ForceMode.Force);
                item.WakeUp();
            }
        }
    }
}
