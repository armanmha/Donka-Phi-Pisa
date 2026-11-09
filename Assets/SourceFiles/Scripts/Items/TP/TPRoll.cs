using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// A thrown roll of toilet paper. On the server, the first thing it hits after being thrown is where it "lands":
    /// it makes a noise NPCs can hear (NoiseEvents), counts as a hit if it's near a TPTarget, leaves a trail of
    /// unrolled TP there (TPStreamer, stays for the rest of the game) and is used up.
    /// A roll that's only dropped or sitting in the scene is a normal pickup.
    /// Lives on the TP Roll's world prefab next to WorldItem (Tools > Donka Phi Pisa > Items > TP Roll).
    /// </summary>
    [RequireComponent(typeof(WorldItem))]
    public class TPRoll : NetworkBehaviour, IThrownItem
    {
        [Tooltip("The unrolled TP left where it lands (needs TPStreamer + NetworkIdentity, registered with the NetworkManager).")]
        public GameObject streamerPrefab;

        [Tooltip("How far away NPCs hear it land (m).")]
        public float noiseRange = 12f;

        [Tooltip("If it somehow never hits anything (thrown off the map), it lands anyway after this many seconds.")]
        public float maxFlightTime = 6f;

        private bool _armed, _landed;
        private GameObject _thrower;
        private Transform _throwerRoot;
        private float _thrownAt;
        private Vector3 _lastVelocity;
        private Rigidbody _body;

        private void Awake() => _body = GetComponent<Rigidbody>();

        [Server]
        public void ServerOnThrown(GameObject thrower)
        {
            _armed = true;
            _thrower = thrower;
            NetworkIdentity id = thrower != null ? thrower.GetComponentInParent<NetworkIdentity>() : null;
            _throwerRoot = id != null ? id.transform : thrower != null ? thrower.transform.root : null;
            _thrownAt = Time.time;
        }

        private void FixedUpdate()
        {
            if (!isServer || !_armed || _landed) return;
            if (_body != null && _body.linearVelocity.sqrMagnitude > 0.01f) _lastVelocity = _body.linearVelocity;
            if (Time.time - _thrownAt > maxFlightTime) Land(transform.position, Vector3.up);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isServer || !_armed || _landed) return;
            if (_throwerRoot != null && collision.transform.IsChildOf(_throwerRoot)) return; // left the hand, brushed our own body
            ContactPoint contact = collision.GetContact(0);
            Land(contact.point, contact.normal);
        }

        [Server]
        private void Land(Vector3 point, Vector3 normal)
        {
            _landed = true;

            NoiseEvents.ServerMake(point, noiseRange, _thrower);
            ObjectiveTracker.ServerReport(ObjectiveEvents.TPThrown);

            TPTarget target = TPTarget.FindHit(point);
            if (target != null)
            {
                string message = target.ServerOnHit();
                if (!string.IsNullOrEmpty(message) && _thrower != null && _thrower.TryGetComponent(out PlayerInventory inventory))
                    inventory.TargetShowMessage(message);
            }

            if (streamerPrefab != null) TPStreamer.ServerSpawn(streamerPrefab, point, normal, _lastVelocity, target != null);
            NetworkServer.Destroy(gameObject); // the roll is used up (grab another from the pack)
        }
    }
}
