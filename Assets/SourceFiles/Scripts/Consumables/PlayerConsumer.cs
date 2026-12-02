using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Consumables
{
    /// <summary>
    /// Eat/drink the item you're holding: pick it up with E, select it in the hotbar, HOLD F to consume.
    /// Letting go of F or switching slots cancels it.
    /// Lives on the "Robot" object next to PlayerInventory and DrunkEffects.
    ///
    /// The server removes the item (so nobody can drink the same cup twice), then tells
    /// only the drinker's client to start the effect.
    /// </summary>
    [RequireComponent(typeof(PlayerInventory))]
    [AddComponentMenu("Donka Phi Pisa/Player Consumer")]
    public class PlayerConsumer : NetworkBehaviour
    {
        [Header("Alcohol poisoning")]
        [Tooltip("Drinks in one buzz (Fermented Donkey Juice + chug minigames) that kill you. Resets once you've fully sobered up, or when you die. 0 = off.")]
        [Min(0)] public int lethalDrinks = 5;

        /// <summary>Drinks since you were last sober (fractional: half a chug = 0.5). Synced so the HUD/others could show it later.</summary>
        [SyncVar] public float drinkCount;

        /// <summary>Items you've ever consumed this match (never resets, not counting hazing chugs). Used by tutorial gates.</summary>
        [SyncVar] public int itemsConsumed;

        /// <summary> How drunk the player is (0 = sober, 1 = wasted). this tells the server how drunk the player is. </summary>
        [SyncVar] public float drunkLevel;
        private float _sentDrunkLevel;
        private float _nextDrunkSend;

        /// <summary>Local: when true you can't drink from your inventory (e.g. a consequence hands you a drink instead).</summary>
        [HideInInspector] public bool Suppressed;

        private PlayerHealth _health;
        private bool _wasDead;

        /// <summary>True while F is held on a consumable (local player only). Read by the HUD.</summary>
        public bool IsConsuming => _consumingSlot >= 0;

        /// <summary>0-1 progress of the current drink (local player only).</summary>
        public float Progress01 { get; private set; }

        private PlayerInventory _inventory;
        private DrunkEffects _effects;
        private InventoryHUD _inventoryHud;
        private StarterAssets.FirstPersonController _fpc;

        private int _consumingSlot = -1;
        private string _consumingItemId;
        private float _elapsed;
        private bool _waitForRelease; // after finishing one, you have to let go of F to start the next


        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _effects = GetComponent<DrunkEffects>();
            _inventoryHud = GetComponent<InventoryHUD>();
            _fpc = GetComponent<StarterAssets.FirstPersonController>();
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _health = (root != null ? root.transform : transform).GetComponentInChildren<PlayerHealth>(true);
        }

        public override void OnStartLocalPlayer()
        {
            if (_effects == null) _effects = GetComponent<DrunkEffects>();
            if (_effects != null) _effects.SoberedUp += OnSoberedUp;
        }

        private void OnSoberedUp() => CmdSoberedUp();

        [Command]
        private void CmdSoberedUp() => drinkCount = 0f; // the drink wore off: start counting from zero again

        private void OnDisable()
        {
            if (_effects != null) _effects.SoberedUp -= OnSoberedUp;
        }

        /// <summary>
        /// Every game watches for your death; your own game also sends your drunk level and runs the hold-F timer,
        /// asking the server to consume the item once it fills. You have to let go of F before the next one.
        /// </summary>
        private void Update()
        {
            TrackDeath();
            if (!isLocalPlayer) return;
            ReportDrunkLevel();

            if (Suppressed)
            {
                // F is busy with something else (a handed drink): make them let go of F before drinking their own
                _waitForRelease = true;
                Cancel();
                return;
            }

            bool held = ConsumeHeld() && !(_fpc != null && _fpc.InputLocked) && !PauseMenu.IsOpen;
            if (!held) _waitForRelease = false;

            ItemData item = _inventory.SelectedItem;
            if (held && !_waitForRelease && item != null && item.consumable
                && DonkaPhiPisa.Props.PledgeVan.ItemsBlocked(this, tried: !IsConsuming))
            {
                _waitForRelease = true; // let go of F first; no drinking in the van
                Cancel();
                return;
            }
            if (!held || _waitForRelease || item == null || !item.consumable)
            {
                Cancel();
                return;
            }

            if (!IsConsuming)
            {
                _consumingSlot = _inventory.selectedSlot;
                _consumingItemId = item.itemId;
                _elapsed = 0f;
            }
            else if (_inventory.selectedSlot != _consumingSlot || item.itemId != _consumingItemId)
            {
                Cancel(); // switched to something else mid-sip
                return;
            }

            _elapsed += Time.deltaTime;
            Progress01 = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, item.consumeTime));

            if (Progress01 >= 1f)
            {
                CmdConsume(_consumingSlot);
                Cancel();
                _waitForRelease = true;
            }
        }

        /// <summary>Local player: tells the server your drunk level when it changes noticeably, at most 5 times a second.</summary>
        private void ReportDrunkLevel()
        {
            if (_effects == null) {
                return;
            }

            float level = Mathf.Clamp01(_effects.Level);
            bool changed = Mathf.Abs(level - _sentDrunkLevel) >= 0.02f || (level <= 0f && _sentDrunkLevel > 0f);
            if (!changed || Time.unscaledTime < _nextDrunkSend)
            {
                return;
            }

            _sentDrunkLevel = level;
            _nextDrunkSend = Time.unscaledTime + 0.2f;
            CmdSetDrunkLevel(level);

        }

        [Command]
        private void CmdSetDrunkLevel (float level) => drunkLevel = Mathf.Clamp01(level);

        private void Cancel()
        {
            _consumingSlot = -1;
            _consumingItemId = null;
            _elapsed = 0f;
            Progress01 = 0f;
        }

        private static bool ConsumeHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Held(GameAction.Flashlight);
#else
            return Input.GetKey(KeyCode.F);
#endif
        }

        // ---------------- server ----------------

        /// <summary>
        /// Server: checks the slot really holds a consumable that can be used right now, removes one, then starts the effect on
        /// the drinker's screen, reports it to objectives and counts it toward alcohol poisoning if it's a drink.
        /// </summary>
        [Command]
        private void CmdConsume(int slotIndex)
        {
            // the server checks its own copy of the inventory, never trusts the client
            if (slotIndex < 0 || slotIndex >= _inventory.slots.Count) return;
            InventorySlot slot = _inventory.slots[slotIndex];
            if (slot.IsEmpty) return;

            ItemData item = ItemDatabase.Get(slot.itemId);
            if (item == null || !item.consumable) return;
            // some things only work at the right moment (the Founder's Paddle: someone to revive, nothing on you)
            if (!DonkaPhiPisa.Junk.JunkUses.ServerCanConsume(gameObject, item.itemId, out string why))
            {
                _inventory.TargetShowMessage(why);
                return;
            }
            if (!_inventory.TryRemoveFromSlot(slotIndex, 1)) return;

            TargetConsumed(item.itemId);
            if (!string.IsNullOrEmpty(item.consumeMessage)) _inventory.TargetShowMessage(item.consumeMessage);
            itemsConsumed++;
            Objectives.ObjectiveTracker.ServerReport(Objectives.ObjectiveEvents.Consume(item.itemId)); // e.g. the tutorial's "drink it" order
            if (item.intoxication > 0f) ServerRegisterDrink();
            DonkaPhiPisa.Junk.JunkUses.ServerConsumed(gameObject, item.itemId); // party junk: a Gatorade heals
        }

        /// <summary>
        /// Counts drinks toward alcohol poisoning: 1 = a whole drink, 0.25 = a quarter of one (a partial chug).
        /// Reach lethalDrinks in one buzz and you die.
        /// </summary>
        [Server]
        public void ServerRegisterDrink(float amount = 1f)
        {
            if (_health != null && _health.isDead || amount <= 0f) return;
            float before = drinkCount;
            drinkCount += amount;
            if (lethalDrinks <= 0) return;

            const float epsilon = 0.001f;
            if (drinkCount >= lethalDrinks - epsilon)
            {
                _inventory.TargetShowMessage("You drank yourself to death.");
                if (_health != null) _health.TakeDamage(_health.health, "drink");
                else Debug.LogWarning("[PlayerConsumer] No PlayerHealth on this player, so drinking can't kill them.");
            }
            else if (before < lethalDrinks - 1 - epsilon && drinkCount >= lethalDrinks - 1 - epsilon)
                _inventory.TargetShowMessage("You feel really sick... one more might kill you.");
        }

        /// <summary>The chug minigame tells the server how much of the cup you got down (0-1).</summary>
        [Command]
        public void CmdChugged(float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            if (fraction > 0.01f) ServerRegisterDrink(fraction);
        }

        /// <summary>When you die: the server resets your drink count, and your screen sobers up.</summary>
        private void TrackDeath()
        {
            bool dead = _health != null && _health.isDead;
            if (dead && !_wasDead)
            {
                if (isServer) { drinkCount = 0f; drunkLevel = 0f; }
                if (isLocalPlayer)
                {
                    if (_effects == null) _effects = GetComponent<DrunkEffects>();
                    if (_effects != null) _effects.SoberUp();
                }
            }
            _wasDead = dead;
        }

        // ---------------- server -> drinker only ----------------

        /// <summary>Drinker's game only: starts the drunk effect for a drink, plus any party-junk effect on your side.</summary>
        [TargetRpc]
        public void TargetConsumed(string itemId)
        {
            ItemData item = ItemDatabase.Get(itemId);
            if (item == null) return;

            if (_effects == null) _effects = GetComponent<DrunkEffects>();
            if (_effects != null && item.intoxication > 0f)
                _effects.AddDose(item.intoxication, item.effectDuration);
            DonkaPhiPisa.Junk.JunkUses.ClientConsumed(gameObject, itemId); // party junk: an energy drink's sprint boost
        }

        // ---------------- HUD (styled by HudTheme) ----------------

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer || Suppressed) return;
            ItemData item = _inventory.SelectedItem;
            if (item == null || !item.consumable) return;
            if (_inventoryHud != null && _inventoryHud.Hidden) return; // dead

            // just above InventoryHUD's "Item   [G] Drop" line
            float s = HudTheme.Scale;
            float y = _inventoryHud != null ? _inventoryHud.AboveHeldName - 30f * s : Screen.height - 160f * s;

            if (IsConsuming)
            {
                float w = 200f * s, h = 12f * s;
                HudTheme.Bar(new Rect((Screen.width - w) / 2f, y + 8f * s, w, h), Progress01, HudTheme.Green);
            }
            else
            {
                string verb = string.IsNullOrEmpty(item.consumeVerb) ? "Use" : item.consumeVerb;
                HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, "Hold " + Keybinds.KeyName(GameAction.Flashlight), verb);
            }
        }
    }
}
