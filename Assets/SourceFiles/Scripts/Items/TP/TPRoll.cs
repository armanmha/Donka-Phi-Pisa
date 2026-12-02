using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// A thrown roll of toilet paper that unspools as it goes. From the moment it leaves your hand it pays out a
    /// paper trail (TPStreamer): a tail behind it in the air, then a strip along the floor as it lands and rolls.
    /// When it stops (or runs out of paper) the whole strip drops and settles over whatever it flew across, and
    /// hangs off any TP target it hit. The roll itself stays where it ended up. From the moment it's thrown it can't be
    /// picked up again (not in the air, not rolling, not stopped), but it can still be pushed and kicked around.
    ///
    /// Server side: the first thing it hits makes a noise NPCs can hear (NoiseEvents); passing close to a TPTarget
    /// counts as a hit. A roll that's only dropped or sitting in the scene is a normal pickup.
    /// Lives on the TP Roll's world prefab next to WorldItem (Tools > Donka Phi Pisa > Items > TP Roll).
    /// </summary>
    [RequireComponent(typeof(WorldItem))]
    public class TPRoll : NetworkBehaviour, IThrownItem
    {
        [Tooltip("The paper trail it leaves (needs TPStreamer + NetworkIdentity, registered with the NetworkManager).")]
        public GameObject streamerPrefab;

        [Tooltip("Metres of paper on a roll. Once it's all out the roll keeps going but leaves nothing.")]
        public float paperLength = 9f;

        [Tooltip("A trail point every this many metres. Smaller = smoother trail, more network traffic.")]
        public float pointSpacing = 0.15f;

        [Tooltip("How hard the unspooling paper slows the roll down while it's rolling on the ground (per second).")]
        public float unspoolDrag = 0.9f;

        [Tooltip("How far away NPCs hear it land (m).")]
        public float noiseRange = 12f;

        [Tooltip("It's done once it has been this slow (m/s) for a moment, or after Max Lifetime.")]
        public float restSpeed = 0.25f;
        public float maxLifetime = 10f;

        private bool _armed, _landed, _done;
        private GameObject _thrower;
        private Transform _throwerRoot;
        private float _thrownAt, _stillFor, _groundedUntil, _paperUsed;
        private Vector3 _lastPoint;
        private Rigidbody _body;
        private TPStreamer _streamer;
        private readonly HashSet<TPTarget> _hitTargets = new HashSet<TPTarget>();
        private readonly HashSet<TPTarget> _caughtOn = new HashSet<TPTarget>();

        private Collider[] _colliders;
        private bool _thrownOnce, _ignoringTerrain;
        private TerrainCollider _terrainIgnored;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>();
        }

        private Vector3 Center => _body != null ? _body.worldCenterOfMass : transform.position;

        /// <summary>
        /// Server: the roll just left the thrower's hand. Makes it unpickable for good, switches trees to their real shapes
        /// for it, and starts a new paper trail.
        /// </summary>
        [Server]
        public void ServerOnThrown(GameObject thrower)
        {
            _armed = true;
            _thrower = thrower;
            // once it's thrown it's never picked up again (in the air, rolling, or stopped): it can only be pushed around
            if (TryGetComponent(out WorldItem worldItem)) worldItem.pickable = false;
            // fast and small: check every step so it doesn't slip between thin branches
            if (_body != null) _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // trees: hit their real branches and leaves (TPTreeCollision), not their simple tall trunk capsules
            _thrownOnce = true;
            TPTreeCollision.IgnoreSimpleColliders(_colliders);
            NetworkIdentity id = thrower != null ? thrower.GetComponentInParent<NetworkIdentity>() : null;
            _throwerRoot = id != null ? id.transform : thrower != null ? thrower.transform.root : null;
            _thrownAt = Time.time;

            _lastPoint = Center;
            if (streamerPrefab != null) _streamer = TPStreamer.ServerBegin(streamerPrefab, _lastPoint, gameObject);
        }

        /// <summary>
        /// Server, while a thrown roll is moving: pays out trail points, checks for targets, slows it while it rolls on the
        /// floor, and finishes once it has been still for a moment (or after Max Lifetime).
        /// </summary>
        private void FixedUpdate()
        {
            if (isServer && _thrownOnce) IgnoreTerrainWhileHigh();
            if (!isServer || !_armed || _done) return;
            Vector3 pos = Center;

            // the trees around it (and where it's heading) get their real shape: branches and leaves, not just the trunk
            Vector3 ahead = _body != null ? _body.linearVelocity * 0.25f : Vector3.zero;
            TPTreeCollision.EnsureAround(pos + ahead, 7f);

            // pay out paper as it travels
            if (_paperUsed < paperLength)
            {
                float d = Vector3.Distance(pos, _lastPoint);
                if (d >= pointSpacing)
                {
                    if (_streamer != null) _streamer.ServerAddPoint(pos);
                    _paperUsed += d;
                    _lastPoint = pos;
                    CheckTargets(pos);
                }
            }

            // rolling on the floor: the paper unspooling holds it back, so it rolls to a stop instead of forever
            bool grounded = Time.time < _groundedUntil;
            if (grounded && _body != null && !_body.isKinematic)
            {
                float keep = Mathf.Clamp01(1f - unspoolDrag * Time.fixedDeltaTime);
                Vector3 v = _body.linearVelocity;
                _body.linearVelocity = new Vector3(v.x * keep, v.y, v.z * keep);
            }

            float speed = _body != null ? _body.linearVelocity.magnitude : 0f;
            _stillFor = _landed && speed < restSpeed ? _stillFor + Time.fixedDeltaTime : 0f;
            if (_stillFor > 0.4f || Time.time - _thrownAt > maxLifetime) Finish();
        }

        /// <summary>Server: catches paper over a TP target it hits; the first hit of the throw also makes a noise and checks for targets.</summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (!isServer || !_armed || _done || IsThrower(collision)) return;
            _groundedUntil = Time.time + 0.15f;
            TPTreeCollision.Keep(collision.collider); // hit a tree: it keeps its shape, so the roll and paper stay caught up there

            // hit a TP target (the donkey head, the fan): paper gets caught over it and hangs down
            TPTarget target = collision.collider.GetComponentInParent<TPTarget>();
            if (target != null && _streamer != null && _paperUsed < paperLength && _caughtOn.Add(target))
                _streamer.ServerCatchOn(collision.GetContact(0).point, collision.collider);
            if (_landed) return;

            _landed = true;
            ContactPoint contact = collision.GetContact(0);
            NoiseEvents.ServerMake(contact.point, noiseRange, _thrower);
            CheckTargets(contact.point);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (isServer && _armed && !IsThrower(collision)) _groundedUntil = Time.time + 0.15f;
        }

        private bool IsThrower(Collision c) => _throwerRoot != null && c.transform.IsChildOf(_throwerRoot);

        /// <summary>
        /// Up in the air (more than about a metre above the ground, and not about to come down to it), the roll ignores the
        /// terrain. The terrain's trees have tall invisible capsules round their trunks (they keep players out); with the
        /// terrain ignored up there, the roll only meets the trees' real shapes: their trunks, branches and leaves. Near the
        /// ground it collides with the terrain as normal, so it lands and rolls. Also keeps a roll caught in a tree up there.
        /// </summary>
        private void IgnoreTerrainWhileHigh()
        {
            Vector3 pos = Center;
            TerrainCollider tc = null;
            float ground = float.NegativeInfinity;
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (pos.x < o.x || pos.x > o.x + s.x || pos.z < o.z || pos.z > o.z + s.z) continue;
                ground = t.SampleHeight(pos) + o.y;
                tc = t.GetComponent<TerrainCollider>();
                break;
            }
            float fall = _body != null ? Mathf.Max(0f, -_body.linearVelocity.y) * Time.fixedDeltaTime * 3f : 0f;
            bool high = tc != null && pos.y - fall - ground > 1.0f;
            if (tc != _terrainIgnored && _terrainIgnored != null) SetIgnore(_terrainIgnored, false);
            if (tc != null && (high != _ignoringTerrain || tc != _terrainIgnored)) SetIgnore(tc, high);
            _terrainIgnored = tc;
            _ignoringTerrain = high;
        }

        private void SetIgnore(Collider other, bool ignore)
        {
            foreach (Collider c in _colliders)
                if (c != null && other != null) Physics.IgnoreCollision(c, other, ignore);
        }

        /// <summary>
        /// Server: counts a hit on a TP target near <paramref name="point"/> (once per target per throw) and shows the thrower its message.
        /// </summary>
        [Server]
        private void CheckTargets(Vector3 point)
        {
            TPTarget target = TPTarget.FindHit(point);
            if (target == null || !_hitTargets.Add(target)) return;
            string message = target.ServerOnHit();
            if (!string.IsNullOrEmpty(message) && _thrower != null && _thrower.TryGetComponent(out PlayerInventory inventory))
                inventory.TargetShowMessage(message);
        }

        /// <summary>
        /// Server: the throw is over. Lets the paper trail settle, reports the TP thrown objective, and leaves the roll where it stopped.
        /// </summary>
        [Server]
        private void Finish()
        {
            if (_done) return;
            _done = true;
            if (_streamer != null)
            {
                if (_paperUsed < paperLength) _streamer.ServerAddPoint(Center);
                _streamer.ServerSettle();
            }
            ObjectiveTracker.ServerReport(ObjectiveEvents.TPThrown);
            // the roll stays where it stopped, used (it stopped being pickable when it was thrown); still loose to push around
            _armed = false;
            _streamer = null; // that trail is finished; a new throw starts a new one
        }

        private void OnDestroy()
        {
            // picked up mid-roll, or the game ended: let the trail it already left settle
            if (_streamer != null && !_streamer.settled && NetworkServer.active) _streamer.ServerSettle();
        }
    }
}
