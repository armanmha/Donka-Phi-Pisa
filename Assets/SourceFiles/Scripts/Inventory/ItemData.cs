using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Defines one kind of item (Flashlight, Battery, Flare...).
    /// Create via Assets > Create > Donka Phi Pisa > Item.
    /// IMPORTANT: keep these assets inside a "Resources/Items" folder
    /// (e.g. Assets/SourceFiles/Resources/Items) so every client can look them up by id.
    /// </summary>
    [CreateAssetMenu(menuName = "Donka Phi Pisa/Item", fileName = "NewItem")]
    public class ItemData : ScriptableObject
    {
        [Tooltip("Unique id sent over the network. Lowercase, no spaces (e.g. 'battery'). Don't change it after items are placed.")]
        public string itemId;

        [Tooltip("Name shown in the HUD and the pickup prompt.")]
        public string displayName;

        [Tooltip("Optional icon for the hotbar. If empty, the name is shown instead.")]
        public Sprite icon;

        [Tooltip("How many fit in one inventory slot. 1 = not stackable.")]
        [Min(1)] public int maxStack = 1;

        [TextArea] public string description;

        [Tooltip("What gets spawned when a player drops this item (needs WorldItem + NetworkIdentity, " +
                 "and must be in the NetworkManager's 'Registered Spawnable Prefabs' list). Empty = can't be dropped.")]
        public GameObject worldPrefab;

        [Header("Physics")]
        [Tooltip("How heavy it is, in kg. Heavier items fall faster and harder when dropped (see ItemPhysics); " +
                 "0.5 kg falls at normal gravity.")]
        [Min(0.01f)] public float weight = 0.5f;

        [Header("Throwing (hold F to charge, release to throw; G drops it)")]
        [Tooltip("G shoots it where you're looking instead of setting it down. The world prefab needs a Rigidbody + NetworkRigidbodyReliable.")]
        public bool throwable;
        [Tooltip("Speed of a quick tap (m/s).")]
        public float minThrowSpeed = 4f;
        [Tooltip("Speed of a fully charged shot (m/s).")]
        public float maxThrowSpeed = 13f;
        [Tooltip("Seconds of holding G to reach full power.")]
        [Min(0.05f)] public float chargeTime = 0.9f;
        [Tooltip("Extra upward aim so it flies in an arc, like a shot (0 = straight where you look).")]
        [Range(0f, 1f)] public float throwArc = 0.15f;
        [Tooltip("Backspin on release (radians/s).")]
        public float throwSpin = 8f;
        [Tooltip("Word in the HUD prompt: 'Hold F  Shoot' / 'Hold F  Throw'.")]
        public string throwVerb = "Shoot";
        [Tooltip("While charging, draw the arc and a ring where it will land (green over a TP target). See ThrowAimPreview.")]
        public bool showLandingMarker;

        [Header("Consuming (hold F)")]
        [Tooltip("Can the player eat/drink this from the hotbar?")]
        public bool consumable;

        [Tooltip("Word shown in the HUD: 'Drink', 'Eat', 'Chug'...")]
        public string consumeVerb = "Drink";

        [Tooltip("Seconds you have to hold F to finish it.")]
        [Min(0.05f)] public float consumeTime = 1.2f;

        [Tooltip("How drunk this makes you (0-1). Stacks with more drinks, capped at 1.")]
        [Range(0f, 1f)] public float intoxication = 0.4f;

        [Tooltip("Seconds the buzz lasts at full strength before you start sobering up.")]
        [Min(0f)] public float effectDuration = 40f;

        [Tooltip("Short message shown after consuming. Empty = none.")]
        public string consumeMessage = "";

        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(itemId)) itemId = name.ToLowerInvariant().Replace(" ", "_");
            if (string.IsNullOrWhiteSpace(displayName)) displayName = name;
        }
    }
}
