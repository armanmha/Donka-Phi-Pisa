using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Makes a world item fall according to its weight (ItemData.weight, in kg). Real gravity pulls everything at
    /// the same speed, so instead each item gets its own gravity: light things (a battery, a flare) drift down more
    /// gently, heavy things drop hard. The Rigidbody's mass is the weight too, so heavy items also push light ones
    /// around when they collide. Runs wherever the Rigidbody isn't kinematic, i.e. on the host
    /// (NetworkRigidbodyReliable makes it kinematic on clients and syncs the result).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [AddComponentMenu("Donka Phi Pisa/Item Physics")]
    public class ItemPhysics : MonoBehaviour
    {
        /// <summary>
        /// Multiplies every item's gravity. Real-world gravity looks floaty in games; 1.6 makes drops snappier.
        /// Raise for faster falls, lower for floatier ones.
        /// </summary>
        public const float FallSpeed = 1.6f;

        /// <summary>An item this heavy (kg) falls with normal gravity (times FallSpeed).</summary>
        public const float NormalWeight = 0.5f;
        /// <summary>Gravity multiplier for a weightless item...</summary>
        public const float LightestGravity = 0.7f;
        /// <summary>...and for anything this heavy (kg) or heavier.</summary>
        public const float HeavyWeight = 3f;
        public const float HeaviestGravity = 1.6f;

        [Tooltip("Used only if this object has no WorldItem/ItemData to read the weight from.")]
        public float fallbackWeight = NormalWeight;

        /// <summary>How strongly gravity pulls an item of this weight (1 = normal).</summary>
        public static float GravityScale(float weight)
        {
            weight = Mathf.Max(0f, weight);
            if (weight <= NormalWeight) return Mathf.Lerp(LightestGravity, 1f, weight / NormalWeight);
            return Mathf.Lerp(1f, HeaviestGravity, Mathf.InverseLerp(NormalWeight, HeavyWeight, weight));
        }

        public float Weight { get; private set; }

        private Rigidbody _body;
        private float _gravityScale = 1f;

        // ---- settling: items come to rest instead of creeping or rolling forever ----
        /// <summary>How long an item must be almost still on the ground before it goes to sleep (seconds).</summary>
        public const float SettleTime = 0.4f;
        /// <summary>"Almost still": slower than this (m/s) and spinning slower than <see cref="StillSpin"/> (rad/s).</summary>
        public const float StillSpeed = 0.08f, StillSpin = 0.8f;
        /// <summary>
        /// Rolling resistance: while touching the ground an item's spin dies off this fast (Unity has no rolling friction,
        /// so a ball would otherwise roll down every slope forever). In the air it spins freely, so throws feel the same.
        /// </summary>
        public const float GroundSpinDamping = 4f, GroundDrag = 0.5f;

        private float _baseSpinDamping, _baseDrag, _still;
        private bool _grounded, _startAtRest, _started;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.useGravity = false; // we apply our own, scaled by weight
            _baseSpinDamping = _body.angularDamping;
            _baseDrag = _body.linearDamping;
        }

        private void Start()
        {
            WorldItem worldItem = GetComponent<WorldItem>();
            Weight = worldItem != null && worldItem.item != null ? worldItem.item.weight : fallbackWeight;
            _body.mass = Mathf.Max(0.01f, Weight);
            _gravityScale = GravityScale(Weight);
            _started = true;
            if (_startAtRest) Rest();
        }

        private void FixedUpdate()
        {
            if (_body.isKinematic) return;
            // asleep: leave it be (pushing it every tick is what kept items awake and creeping before);
            // a hit, a pickup or a throw wakes it and this carries on
            if (_body.IsSleeping()) { _grounded = false; _still = 0f; return; }

            _body.AddForce(Physics.gravity * (_gravityScale * FallSpeed), ForceMode.Acceleration);

            // on the ground: rolling resistance, so balls coast to a stop
            _body.angularDamping = _grounded ? Mathf.Max(_baseSpinDamping, GroundSpinDamping) : _baseSpinDamping;
            _body.linearDamping = _grounded ? Mathf.Max(_baseDrag, GroundDrag) : _baseDrag;

            // almost still on the ground for a moment: settle and sleep
            if (_grounded && _body.linearVelocity.magnitude < StillSpeed && _body.angularVelocity.magnitude < StillSpin)
            {
                _still += Time.fixedDeltaTime;
                if (_still >= SettleTime) Rest();
            }
            else _still = 0f;

            _grounded = false; // set again by this step's collisions
        }

        private void OnCollisionEnter(Collision c) => CheckGround(c);
        private void OnCollisionStay(Collision c) => CheckGround(c);

        private void CheckGround(Collision c)
        {
            for (int i = 0; i < c.contactCount; i++)
                if (c.GetContact(i).normal.y > 0.5f) { _grounded = true; return; }
        }

        /// <summary>Stops it dead and puts it to sleep until something disturbs it.</summary>
        private void Rest()
        {
            _still = 0f;
            if (_body.isKinematic) return;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.Sleep();
        }

        /// <summary>Server: start this item asleep, exactly where it was placed (for items the game sets out).</summary>
        public void RestHere()
        {
            _startAtRest = true;
            if (_started) Rest();
        }

        /// <summary>
        /// Server, before spawning: sets an item down so the bottom of its colliders just touches <paramref name="surfaceY"/>
        /// (instead of dropping it from above, which made items bounce and roll away), and starts it asleep.
        /// </summary>
        public static void PlaceResting(GameObject item, float surfaceY)
        {
            Physics.SyncTransforms();
            bool any = false;
            Bounds b = default;
            foreach (Collider c in item.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger) continue;
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            if (any) item.transform.position += Vector3.up * (surfaceY + 0.002f - b.min.y);
            if (item.TryGetComponent(out ItemPhysics physics)) physics.RestHere();
        }
    }
}
