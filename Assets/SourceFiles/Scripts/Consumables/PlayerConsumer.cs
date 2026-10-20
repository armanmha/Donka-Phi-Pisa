using DonkaPhiPisa.Inventory;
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

        private GUIStyle _style;
        private Texture2D _white;

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _effects = GetComponent<DrunkEffects>();
            _inventoryHud = GetComponent<InventoryHUD>();
            _fpc = GetComponent<StarterAssets.FirstPersonController>();
        }

        private void Update()
        {
            if (!isLocalPlayer) return;

            bool held = ConsumeHeld() && !(_fpc != null && _fpc.InputLocked);
            if (!held) _waitForRelease = false;

            ItemData item = _inventory.SelectedItem;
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
            return Keyboard.current != null && Keyboard.current.fKey.isPressed;
#else
            return Input.GetKey(KeyCode.F);
#endif
        }

        // ---------------- server ----------------

        [Command]
        private void CmdConsume(int slotIndex)
        {
            // the server checks its own copy of the inventory, never trusts the client
            if (slotIndex < 0 || slotIndex >= _inventory.slots.Count) return;
            InventorySlot slot = _inventory.slots[slotIndex];
            if (slot.IsEmpty) return;

            ItemData item = ItemDatabase.Get(slot.itemId);
            if (item == null || !item.consumable) return;
            if (!_inventory.TryRemoveFromSlot(slotIndex, 1)) return;

            TargetConsumed(item.itemId);
            if (!string.IsNullOrEmpty(item.consumeMessage)) _inventory.TargetShowMessage(item.consumeMessage);
        }

        // ---------------- server -> drinker only ----------------

        [TargetRpc]
        public void TargetConsumed(string itemId)
        {
            ItemData item = ItemDatabase.Get(itemId);
            if (item == null) return;

            if (_effects == null) _effects = GetComponent<DrunkEffects>();
            if (_effects != null && item.intoxication > 0f)
                _effects.AddDose(item.intoxication, item.effectDuration);
        }

        // ---------------- HUD (placeholder, matches InventoryHUD) ----------------

        private void OnGUI()
        {
            if (!isLocalPlayer) return;
            ItemData item = _inventory.SelectedItem;
            if (item == null || !item.consumable) return;
            EnsureStyles();

            float slotSize = _inventoryHud != null ? _inventoryHud.slotSize : 64f;
            float hotbarTop = Screen.height - slotSize - 20f;
            float y = hotbarTop - 54f; // just above InventoryHUD's "Item   [G] Drop" line

            if (IsConsuming)
            {
                const float w = 160f, h = 8f;
                Rect bar = new Rect((Screen.width - w) / 2f, y + 8f, w, h);
                DrawRect(bar, new Color(0f, 0f, 0f, 0.6f));
                DrawRect(new Rect(bar.x, bar.y, bar.width * Progress01, bar.height), Color.white);
            }
            else
            {
                string verb = string.IsNullOrEmpty(item.consumeVerb) ? "Use" : item.consumeVerb;
                GUI.Label(new Rect(0, y, Screen.width, 24f), $"[Hold F]  {verb}", _style);
            }
        }

        private void EnsureStyles()
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            if (_style != null) return;
            _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14 };
            _style.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        }

        private void DrawRect(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        private void OnDestroy()
        {
            if (_white != null) Destroy(_white);
        }
    }
}
