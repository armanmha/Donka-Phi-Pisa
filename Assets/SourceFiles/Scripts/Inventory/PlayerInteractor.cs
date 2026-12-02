using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Local player only: looks where the camera points, shows "[E] ..." for interactables,
    /// sends E (interact) and G (drop) presses to the server, and handles hotbar selection (1-4 keys / scroll wheel).
    /// Lives on the "Robot" object next to FirstPersonController and PlayerInventory.
    /// </summary>
    [RequireComponent(typeof(PlayerInventory))]
    public class PlayerInteractor : NetworkBehaviour
    {
        [Tooltip("How far you can reach, in meters, measured from the camera.")]
        public float interactRange = 2.5f;

        [Tooltip("Layers the look ray can hit. Walls on these layers block interaction.")]
        public LayerMask interactMask = ~0;

        [Tooltip("Extra meters of slack the server allows (for lag) before rejecting a pickup.")]
        public float serverRangeTolerance = 1.5f;

        /// <summary>What you're currently looking at (null if nothing). Read by the HUD.</summary>
        public IInteractable CurrentTarget { get; private set; }
        public string CurrentPrompt { get; private set; }

        private NetworkIdentity _currentTargetIdentity;
        private PlayerInventory _inventory;
        private Transform _playerRoot;
        private Camera _camera;
        private StarterAssets.FirstPersonController _fpc;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _fpc = GetComponent<StarterAssets.FirstPersonController>();
            NetworkIdentity rootIdentity = GetComponentInParent<NetworkIdentity>();
            _playerRoot = rootIdentity != null ? rootIdentity.transform : transform.root;
        }

        public override void OnStartLocalPlayer()
        {
            // the arc + landing ring while aiming throwables that ask for it (TP roll)
            if (GetComponent<DonkaPhiPisa.Items.ThrowAimPreview>() == null) gameObject.AddComponent<DonkaPhiPisa.Items.ThrowAimPreview>();
            // left-click to tie a Pledge Rope you're holding, hold E to untie (see PledgeRope)
            if (GetComponent<DonkaPhiPisa.Items.PlayerRopeTool>() == null) gameObject.AddComponent<DonkaPhiPisa.Items.PlayerRopeTool>();
        }

        /// <summary>True while the local player is holding the throw key (charging a throw).</summary>
        public bool IsCharging => _chargeStart >= 0f;

        /// <summary>The camera throws are aimed with (local player).</summary>
        public Camera AimCamera => GetCamera();

        /// <summary>
        /// Local player: finds what you're looking at and handles E, drop/throw and hotbar keys.
        /// Nothing is interactable while input is locked, the game is paused or you're riding a donkey.
        /// </summary>
        private void Update()
        {
            if (!isLocalPlayer) return;
            // while riding a donkey, E is "get off" (RidableDonkey handles it), so nothing else is interactable
            bool riding = DonkaPhiPisa.Donkey.RidableDonkey.LocalRide != null;
            if ((_fpc != null && _fpc.InputLocked) || PauseMenu.IsOpen || riding) { CurrentTarget = null; CurrentPrompt = null; _currentTargetIdentity = null; return; }

            FindTarget();
            HandleInteractKey();
            HandleDropKey();
            HandleHotbarKeys();
        }

        // ---------------- looking ----------------

        /// <summary>
        /// Rays out from the camera and sets the current target and prompt to the closest thing hit (not your own body),
        /// but only if it's interactable right now and networked. Anything closer blocks it.
        /// </summary>
        private void FindTarget()
        {
            CurrentTarget = null;
            CurrentPrompt = null;
            _currentTargetIdentity = null;

            Camera cam = GetCamera();
            if (cam == null) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            int count = Physics.RaycastNonAlloc(ray, _hits, interactRange, interactMask, QueryTriggerInteraction.Collide);

            // closest hit that isn't part of our own body
            RaycastHit? closest = null;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].transform.IsChildOf(_playerRoot)) continue;
                if (closest == null || _hits[i].distance < closest.Value.distance) closest = _hits[i];
            }
            if (closest == null) return;

            // whatever we hit first blocks the view; it's only a target if it's interactable
            IInteractable interactable = closest.Value.collider.GetComponentInParent<IInteractable>();
            if (interactable == null || !interactable.CanInteract(this)) return;

            NetworkIdentity identity = ((Component)interactable).GetComponentInParent<NetworkIdentity>();
            if (identity == null) return;

            CurrentTarget = interactable;
            _currentTargetIdentity = identity;
            CurrentPrompt = interactable.GetPrompt(this);
        }

        /// <summary>This player's own active camera (cached), falling back to Camera.main.</summary>
        private Camera GetCamera()
        {
            // our own camera (remote players' cameras are switched off by FirstPersonController)
            if (_camera == null || !_camera.isActiveAndEnabled)
                _camera = _playerRoot.GetComponentInChildren<Camera>();
            if (_camera == null || !_camera.isActiveAndEnabled)
                _camera = Camera.main;
            return _camera;
        }

        // ---------------- input ----------------

        private void HandleInteractKey()
        {
            if (_currentTargetIdentity == null) return;
            if (DonkaPhiPisa.Junk.WantedNoteReader.Reading || !InteractPressed()) return; // E puts the note down instead
            if (CurrentTarget is ILocalInteractable local) local.LocalInteract(this); // e.g. reading a note: just you
            else CmdInteract(_currentTargetIdentity);
        }

        /// <summary>
        /// Drop and throw input: throwables charge while the throw key is held and are thrown where you look on release;
        /// anything else drops on G. Does nothing while you're carrying a teammate's paddle (that drops first).
        /// </summary>
        private void HandleDropKey()
        {
            // G drops a carried teammate's paddle first (RevivePaddle handles that itself)
            if (DonkaPhiPisa.Revive.RevivePaddle.CarriedByLocalPlayer != null) return;

            InventorySlot held = _inventory.SelectedSlotData;
            if (held.IsEmpty) { _chargeStart = -1f; return; }

            // throwable items (basketball, TP roll, Pledge Rope, beer can): hold F to charge, let go to throw where you're
            // looking. F is free while you're holding an item (the flashlight needs an empty hand). G just drops it.
            ItemData item = held.Item;
            if (item != null && item.throwable)
            {
                if (ThrowPressed(item) && !DonkaPhiPisa.Props.PledgeVan.ItemsBlocked(this, tried: true)) { _chargeStart = Time.time; _chargingItemId = held.itemId; }
                if (_chargeStart >= 0f && DonkaPhiPisa.Props.PledgeVan.ItemsBlocked(this)) _chargeStart = -1f; // walked into the van mid-charge
                if (_chargeStart >= 0f && held.itemId != _chargingItemId) _chargeStart = -1f; // switched item mid-charge
                if (_chargeStart >= 0f && ThrowReleased(item))
                {
                    Camera cam = GetCamera();
                    if (cam != null) _inventory.CmdThrowSelected(cam.transform.position, cam.transform.forward, ThrowPower(item));
                    else _inventory.CmdDropSelected();
                    _chargeStart = -1f;
                    return;
                }
                if (_chargeStart >= 0f) return; // mid-throw: G doesn't drop it out from under you
                if (ThrowKey(item) != GameAction.Drop && DropPressed()) _inventory.CmdDropSelected();
                return;
            }

            _chargeStart = -1f;
            // only bother the server if we're actually holding something
            if (DropPressed()) _inventory.CmdDropSelected();
        }

        // ---------------- throwing ----------------

        private float _chargeStart = -1f;
        private string _chargingItemId;
        private InventoryHUD _hud;

        /// <summary>0..1 how charged the current throw is (local player).</summary>
        public float ThrowPower(ItemData item) =>
            _chargeStart < 0f || item == null ? 0f : Mathf.Clamp01((Time.time - _chargeStart) / Mathf.Max(0.05f, item.chargeTime));

        /// <summary>
        /// The key that throws this item: F (the flashlight / drink key, free while your hands are full). Something
        /// that's a drink too keeps throwing on G, since F drinks it.
        /// </summary>
        public static GameAction ThrowKey(ItemData item) =>
            item != null && item.consumable ? GameAction.Drop : GameAction.Flashlight;

        /// <summary>The item's throw key (see <see cref="ThrowKey"/>) went down this frame.</summary>
        private static bool ThrowPressed(ItemData item)
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(ThrowKey(item));
#else
            return Input.GetKeyDown(ThrowKey(item) == GameAction.Drop ? KeyCode.G : KeyCode.F);
#endif
        }

        /// <summary>The item's throw key was let go this frame.</summary>
        private static bool ThrowReleased(ItemData item)
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Released(ThrowKey(item));
#else
            return Input.GetKeyUp(ThrowKey(item) == GameAction.Drop ? KeyCode.G : KeyCode.F);
#endif
        }

        /// <summary>Local player holding a throwable: the charge bar while charging, else the "Hold [key] Throw" prompt.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer || (_fpc != null && _fpc.InputLocked)) return;
            ItemData item = _inventory.SelectedItem;
            if (item == null || !item.throwable) return;

            // same spot as the consumable hint: just above the held item's name
            if (_hud == null) _hud = GetComponent<InventoryHUD>();
            if (_hud != null && _hud.Hidden) return; // dead
            float s = DonkaPhiPisa.UI.HudTheme.Scale;
            float y = _hud != null ? _hud.AboveHeldName - 30f * s : Screen.height - 160f * s;

            if (_chargeStart >= 0f)
            {
                float w = 220f * s, h = 12f * s, power = ThrowPower(item);
                Color c = power >= 1f ? DonkaPhiPisa.UI.HudTheme.Red : DonkaPhiPisa.UI.HudTheme.Orange;
                DonkaPhiPisa.UI.HudTheme.Bar(new Rect((Screen.width - w) / 2f, y + 8f * s, w, h), power, c);
            }
            else
            {
                string verb = string.IsNullOrEmpty(item.throwVerb) ? "Shoot" : item.throwVerb;
                GameAction key = ThrowKey(item);
                if (key == GameAction.Drop)
                    DonkaPhiPisa.UI.HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, "Hold " + Keybinds.KeyName(key), verb);
                else
                    DonkaPhiPisa.UI.HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter,
                        "Hold " + Keybinds.KeyName(key), verb, Keybinds.KeyName(GameAction.Drop), "Drop");
            }
        }

        /// <summary>Number keys pick a slot (the same one again empties your hands); the scroll wheel steps through them.</summary>
        private void HandleHotbarKeys()
        {
            int slotCount = _inventory.slots.Count;
            if (slotCount == 0) return;

            for (int i = 0; i < Mathf.Min(slotCount, 9); i++)
            {
                if (NumberKeyPressed(i))
                {
                    // pressing the slot you're already holding puts it away (empty hands); it stays in the slot
                    _inventory.CmdSelectSlot(_inventory.selectedSlot == i ? -1 : i);
                    return;
                }
            }

            float scroll = ScrollDelta();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                int dir = scroll > 0 ? -1 : 1; // scroll up = previous slot
                int next = _inventory.selectedSlot < 0
                    ? (dir > 0 ? 0 : slotCount - 1) // from empty hands: the first or last slot
                    : (_inventory.selectedSlot + dir + slotCount) % slotCount;
                _inventory.CmdSelectSlot(next);
            }
        }

        private static bool InteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(GameAction.Interact);
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        private static bool DropPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(GameAction.Drop);
#else
            return Input.GetKeyDown(KeyCode.G);
#endif
        }

        private static bool NumberKeyPressed(int index)
        {
#if ENABLE_INPUT_SYSTEM
            return !Keybinds.Blocked && Keyboard.current != null && Keyboard.current[Key.Digit1 + index].wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Alpha1 + index);
#endif
        }

        private static float ScrollDelta()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
            return Input.mouseScrollDelta.y;
#endif
        }

        // ---------------- server ----------------

        /// <summary>Tie the Pledge Rope you're holding to a teammate / object (target), or to a fixed point (target null).</summary>
        [Command]
        public void CmdRopeTie(NetworkIdentity target, Vector3 point) => DonkaPhiPisa.Items.PledgeRope.ServerTie(_inventory, target, point);

        /// <summary>Untie the rope you're on that's closest to you; it goes back in your inventory.</summary>
        /// <summary>Haul a rope you're tied to in (1), let it out (-1), or stop (0).</summary>
        [Command]
        public void CmdRopeReel(NetworkIdentity rope, sbyte direction)
        {
            if (rope != null && rope.TryGetComponent(out DonkaPhiPisa.Items.PledgeRope r))
                r.ServerReel(GetComponentInParent<NetworkIdentity>(), direction);
        }

        /// <summary>Grab (on) or let go of a hanging rope to climb it. One climber per rope; the server decides.</summary>
        [Command]
        public void CmdRopeClimb(NetworkIdentity rope, bool on)
        {
            if (rope != null && rope.TryGetComponent(out DonkaPhiPisa.Items.PledgeRope r))
                r.ServerSetClimber(GetComponentInParent<NetworkIdentity>(), on);
        }

        [Command]
        public void CmdRopeUntie() => DonkaPhiPisa.Items.PledgeRope.ServerUntieNearest(GetComponentInParent<NetworkIdentity>());

        /// <summary>Server: uses the target (E) if it still exists and the player is really within reach.</summary>
        [Command]
        private void CmdInteract(NetworkIdentity target)
        {
            if (target == null) return; // already picked up by someone else

            // don't trust the client: check it's actually within reach
            float maxDistance = interactRange + serverRangeTolerance + 1f; // +1: camera is above the feet
            if (Vector3.Distance(transform.position, target.transform.position) > maxDistance) return;

            IInteractable interactable = target.GetComponentInChildren<IInteractable>();
            interactable?.ServerInteract(this);
        }
    }
}
