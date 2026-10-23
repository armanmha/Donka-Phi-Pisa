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

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.useGravity = false; // we apply our own, scaled by weight
        }

        private void Start()
        {
            WorldItem worldItem = GetComponent<WorldItem>();
            Weight = worldItem != null && worldItem.item != null ? worldItem.item.weight : fallbackWeight;
            _body.mass = Mathf.Max(0.01f, Weight);
            _gravityScale = GravityScale(Weight);
        }

        private void FixedUpdate()
        {
            if (_body.isKinematic) return;
            _body.AddForce(Physics.gravity * (_gravityScale * FallSpeed), ForceMode.Acceleration);
        }
    }
}
