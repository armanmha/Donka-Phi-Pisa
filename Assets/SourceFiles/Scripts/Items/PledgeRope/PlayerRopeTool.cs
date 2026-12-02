using DonkaPhiPisa.Characters;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// The local player's side of the Pledge Rope (added at runtime by PlayerInteractor, local player only).
    ///   - Holding a Pledge Rope: left-click a teammate, an object or any solid surface within reach to tie it.
    ///   - On a rope: hold E (while not looking at something to pick up) to untie it; it goes back in your inventory.
    ///   - Every frame: if a rope you're on is stretched past its length, it pulls you toward the other end.
    ///     A teammate takes half the stretch and you take half (so you drag each other: walk away and you're
    ///     slowed, they're pulled along; pull opposite ways and it's a tug-of-war). Tied to a tree or post,
    ///     you take all of it (a tether you can hang from). Dead or knocked down, the rope drags your ragdoll.
    ///   - A hanging rope (thrown up with G and caught): press E on it to climb (PlayerRopeTool.Climb.cs).
    ///     Hold E next to its top or bottom (not looking at it) to take it down.
    /// Nothing here is networked except the tie/untie commands: each player moves only their own body.
    /// </summary>
    [AddComponentMenu("")] // added by PlayerInteractor
    public partial class PlayerRopeTool : MonoBehaviour
    {
        public float reach = 3f;
        [Tooltip("Seconds to hold E to untie.")]
        public float untieHold = 0.6f;
        [Tooltip("How quickly a teammate's pull catches up (higher = stiffer rope, but more jitter online).")]
        public float pullRate = 22f;
        [Tooltip("Walking away from a teammate you're tied to (pulling them): how fast you still walk, compared with normal (1 = full speed).")]
        [Range(0.1f, 1f)] public float pullingSpeed = 0.55f;
        [Tooltip("Pulling: how much the rope holds you back once it's stretched past its give (0 = not at all, 1 = can't move).")]
        [Range(0f, 1f)] public float pullingHoldBack = 0.3f;
        [Tooltip("Between two players the rope gives this much (m) before it holds the puller back. Online, your teammate always shows up " +
                 "a moment behind where they really are, so without this the rope looks stretched and stops you even while they follow.")]
        public float ropeGive = 0.6f;
        [Tooltip("Not resisting (standing still, or walking toward them) while a teammate pulls: how much you get dragged (1 = right along with them).")]
        [Range(0f, 1f)] public float draggedAlong = 1f;
        [Tooltip("Falling off something while tied to a teammate: the rope stretches this much (m) before it starts holding you up. " +
                 "Your weight drags them toward the edge (and over it, unless they walk away from it and hold on).")]
        public float fallGive = 1.5f;
        [Tooltip("Falling: once past that give, how much the rope holds you up (0 = not at all, 1 = you just hang).")]
        [Range(0f, 1f)] public float fallHoldBack = 0.35f;
        [Tooltip("Being dragged: you're also hauled in toward the puller this fast (m/s), on top of keeping up with them, so you get dragged quicker.")]
        public float dragCatchUp = 0f;
        [Tooltip("Being dragged: you're hauled in until you're this close behind the puller (m, measured along the rope).")]
        public float dragHaulTo = 2.5f;
        [Tooltip("Being dragged: when the rope snaps tight you get yanked this much further (m), on top of being pulled along.")]
        public float dragYank = 0.25f;
        [Tooltip("Being dragged: how hard your view jerks when the rope snaps tight (degrees).")]
        public float dragYankKick = 7f;
        [Tooltip("Being dragged: you stumble (a small lurch of the view) about this often (seconds)...")]
        public float stumbleEvery = 0.5f;
        [Tooltip("...this hard (degrees).")]
        public float stumbleKick = 3f;
        [Tooltip("How hard the rope drags your ragdoll (per metre of stretch).")]
        public float ragdollPull = 30f;

        private PlayerInteractor _interactor;
        private PlayerInventory _inventory;
        private FirstPersonController _fpc;
        private CharacterController _cc;
        private PlayerRagdoll _ragdoll;
        private NetworkIdentity _me;
        private Transform _root;

        private NetworkIdentity _tieTarget;
        private Vector3 _tiePoint;
        private string _tiePrompt;
        private float _untieHeld = -1f;
        private bool _untieUsed;
        private bool _wasOnRope;
        private float _lastDraggedAt = -100f;
        private bool _ropeFalling; // fell off something while tied to a teammate (until we land)
        private float _hauledUntil = -100f; // being hauled in by a teammate who's walking off with us
        private readonly System.Collections.Generic.Dictionary<PledgeRope, Vector3> _otherWas = new System.Collections.Generic.Dictionary<PledgeRope, Vector3>();
        private float _nextStumble;
        private float _stumbleSide = 1f;
        private float _tiedAt = -100f;

        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private void Awake()
        {
            _interactor = GetComponent<PlayerInteractor>();
            _inventory = GetComponent<PlayerInventory>();
            _fpc = GetComponent<FirstPersonController>();
            _cc = GetComponent<CharacterController>();
            _me = GetComponentInParent<NetworkIdentity>();
            _root = _me != null ? _me.transform : transform.root;
            _ragdoll = _root.GetComponentInChildren<PlayerRagdoll>(true);
            _stamina = GetComponent<DonkaPhiPisa.Health.PlayerStamina>();
        }

        private bool OnARope
        {
            get
            {
                foreach (PledgeRope r in PledgeRope.All) if (r.Involves(_me)) return true;
                return false;
            }
        }

        private bool HoldingRope => _inventory != null && _inventory.SelectedItem != null && _inventory.SelectedItem.itemId == PledgeRope.ItemId;

        private bool InputAllowed => !Keybinds.Blocked && !PauseMenu.IsOpen && (_fpc == null || !_fpc.InputLocked);

        // =====================================================================
        // Input
        // =====================================================================

        /// <summary>Local player's rope input each frame: climbing, hauling in, tying with left-click, climbing with E, and hold E to untie.</summary>
        private void Update()
        {
            if (_interactor == null || !_interactor.isLocalPlayer) return;
            if (_climbing != null) { UpdateClimb(); return; }

            // remember when we got tied, to show the "Hold E  Untie" hint for a few seconds
            bool onRope = OnARope;
            if (onRope && !_wasOnRope) _tiedAt = Time.time;
            _wasOnRope = onRope;

            FindTieTarget();
            UpdateReel(); // hold left-click on your own rope to haul it in (wins over tying a new one)
            if (_tiePrompt != null && InputAllowed && LeftClick() && !DonkaPhiPisa.Props.PledgeVan.ItemsBlocked(this, tried: true))
                _interactor.CmdRopeTie(_tieTarget, _tiePoint);

            // E on a hanging rope: climb it
            FindClimbTarget();
            if (_climbTarget != null && InputAllowed && Keybinds.Pressed(GameAction.Interact)) { StartClimb(); return; }

            // hold E to untie (only when E isn't picking something up or grabbing a rope): a rope you're tied to,
            // or a hanging rope whose top or bottom you're standing next to
            bool canUntie = (onRope || NearHangingEnd()) && _interactor.CurrentTarget == null && _climbTarget == null && InputAllowed;
            if (canUntie && Keybinds.Held(GameAction.Interact))
            {
                if (_untieHeld < 0f) _untieHeld = 0f;
                _untieHeld += Time.deltaTime;
                if (_untieHeld >= untieHold && !_untieUsed)
                {
                    _untieUsed = true;
                    _interactor.CmdRopeUntie();
                }
            }
            else
            {
                _untieHeld = -1f;
                if (!Keybinds.Held(GameAction.Interact)) _untieUsed = false;
            }
        }

        /// <summary>
        /// While holding a rope: works out what left-click would tie it to (a teammate, a networked object, or a spot on any
        /// surface) and sets the matching prompt. Clears both when there's nothing in reach.
        /// </summary>
        private void FindTieTarget()
        {
            _tieTarget = null;
            _tiePrompt = null;
            if (!HoldingRope || !InputAllowed) return;

            Camera cam = _interactor.AimCamera;
            if (cam == null) return;
            int n = Physics.RaycastNonAlloc(new Ray(cam.transform.position, cam.transform.forward), _hits, reach, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit? closest = null;
            for (int i = 0; i < n; i++)
            {
                if (_hits[i].transform.IsChildOf(_root)) continue;
                if (closest == null || _hits[i].distance < closest.Value.distance) closest = _hits[i];
            }
            if (closest == null) return;

            RaycastHit hit = closest.Value;
            NetworkIdentity id = hit.collider.GetComponentInParent<NetworkIdentity>();
            if (id != null && PledgeRope.IsPlayer(id))
            {
                _tieTarget = id;
                _tiePrompt = "Tie rope to teammate";
            }
            else if (id != null)
            {
                _tieTarget = id;
                _tiePoint = hit.point;
                string name = id.TryGetComponent(out WorldItem item) && item.item != null ? item.item.displayName : "this";
                _tiePrompt = $"Tie rope to {name}";
            }
            else
            {
                _tiePoint = hit.point + hit.normal * 0.06f; // just off the surface, so the rope doesn't count it as in the way
                _tiePrompt = "Tie rope here";
            }
        }

        private static bool LeftClick()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        // =====================================================================
        // The pull
        // =====================================================================

        /// <summary>
        /// The rope's pull on the local player's body (not while climbing or ragdolled): for each rope we're on, moves us
        /// toward the other end by how stretched it is, handling pulling, being dragged, falling and hauling in differently.
        /// </summary>
        private void LateUpdate()
        {
            if (_interactor == null || !_interactor.isLocalPlayer || _me == null) return;
            if (_climbing != null) return; // climbing moves the body itself
            if (_ragdoll != null && _ragdoll.IsRagdolled) return; // FixedUpdate drags the body instead
            if (_cc == null || !_cc.enabled || (_fpc != null && _fpc.IsRiding)) return;

            // falling (off a ledge, off the map): our weight drags whoever we're tied to, until we land
            if (_fpc != null)
            {
                if (_fpc.Grounded) _ropeFalling = false;
                else if (_fpc.VerticalVelocity < -3f) _ropeFalling = true;
            }

            foreach (PledgeRope rope in PledgeRope.All)
            {
                if (!rope.Involves(_me)) continue;
                bool taut = Stretch(rope, out Vector3 dir, out float stretch);

                // how fast the other end is moving away from us (their position, frame to frame)
                NetworkIdentity otherEnd = rope.Other(_me);
                float leaving = 0f;
                if (otherEnd != null && PledgeRope.IsPlayer(otherEnd))
                {
                    Vector3 now = rope.PositionOf(otherEnd);
                    if (_otherWas.TryGetValue(rope, out Vector3 was) && Time.deltaTime > 0f)
                        leaving = Mathf.Max(0f, Vector3.Dot((now - was) / Time.deltaTime, dir));
                    _otherWas[rope] = now;
                }

                if (!taut)
                {
                    // slack, but a teammate is dragging us off: keep hauling us in, faster than they walk, until we're
                    // close behind them. It lasts while they keep walking away (and stops if we walk off ourselves)
                    if (leaving > 0.5f && Time.time < _hauledUntil) _hauledUntil = Time.time + 0.3f;
                    if (dir != Vector3.zero && Time.time < _hauledUntil && PullingSpeed(dir) <= 0f)
                    {
                        // still far behind: reeled in fast; close behind them: just kept up with
                        float speed = rope.length + stretch > dragHaulTo ? leaving + dragCatchUp : leaving;
                        _cc.Move(dir * (speed * Time.deltaTime));
                        _lastDraggedAt = Time.time; // still being dragged: no fresh yank when it goes taut again
                    }
                    continue;
                }

                float share = rope.ShareFor(_me);
                // tied to a teammate: whoever is walking away from the rope is the one pulling. The rope only holds them
                // back a little (they keep walking, slower), and someone who isn't resisting gets dragged right along.
                // Both pulling away from each other: both are held back the same, a tug-of-war that crawls
                NetworkIdentity other = rope.Other(_me);
                float amount;
                bool holdsUs = true; // false while we fall freely (the rope doesn't stop the fall)
                if (rope == _reeling && _reelDirection > 0 && !_ropeFalling && rope.ShareFor(_me) < 0.99f)
                {
                    // hauling in a teammate or an object: we brace, so the shortening rope brings them to us, not us to
                    // them (hauling in a rope tied to a tree or a post does pull us to it: that's the normal pull below)
                    amount = Mathf.Max(0f, stretch - ropeGive) * pullingHoldBack * (1f - Mathf.Exp(-pullRate * Time.deltaTime));
                }
                else if (other != null && PledgeRope.IsPlayer(other) && _ropeFalling)
                {
                    // falling: gravity wins. We keep falling and they get dragged after us (their side does that);
                    // only once it's stretched well past its give does it start holding us up (they're holding on)
                    holdsUs = stretch > fallGive;
                    amount = holdsUs ? (stretch - fallGive) * fallHoldBack * (1f - Mathf.Exp(-pullRate * Time.deltaTime)) : 0f;
                }
                else if (other != null && PledgeRope.IsPlayer(other))
                {
                    float away = PullingSpeed(dir);
                    if (away > 0f)
                    {
                        // pulling: you walk slower (dragging their weight), and past the rope's give it holds you back a bit
                        amount = away * (1f - pullingSpeed) * Time.deltaTime +
                                 Mathf.Max(0f, stretch - ropeGive) * pullingHoldBack * (1f - Mathf.Exp(-pullRate * Time.deltaTime));
                    }
                    else
                    {
                        // not resisting: dragged right along, and reeled in faster than they walk until we're close behind
                        amount = stretch * draggedAlong;
                        if (amount > 0.005f)
                        {
                            float reel = rope.length + stretch > dragHaulTo ? leaving + dragCatchUp : leaving;
                            amount = Mathf.Max(amount, reel * Time.deltaTime) + BeingDragged(dir);
                        }
                    }
                }
                // a fixed point holds you right where the rope ends; anything else eases in
                else amount = share >= 0.99f ? stretch : stretch * share * (1f - Mathf.Exp(-pullRate * Time.deltaTime));
                Vector3 move = dir * amount;
                _cc.Move(move);

                // hanging from the rope: stop the fall from building up speed (not while it's letting us fall)
                if (holdsUs && move.y > 0.0005f && _fpc != null && _fpc.VerticalVelocity < -1f) _fpc.VerticalVelocity = -1f;
            }
        }

        /// <summary>While our ragdoll is out (dead or knocked down), a stretched rope drags it by the hips.</summary>
        private void FixedUpdate()
        {
            if (_interactor == null || !_interactor.isLocalPlayer || _me == null) return;
            Rigidbody hips = _ragdoll != null ? _ragdoll.HipsBody : null;
            if (hips == null) return;

            // limp (dead, knocked down): the rope drags the body by the hips; the limbs flop along behind
            foreach (PledgeRope rope in PledgeRope.All)
            {
                if (!rope.Involves(_me) || !Stretch(rope, out Vector3 dir, out float stretch)) continue;
                float along = Vector3.Dot(hips.linearVelocity, dir);
                hips.AddForce(dir * (ragdollPull * stretch - 4f * Mathf.Min(0f, along)), ForceMode.Acceleration);
            }
        }

        /// <summary>
        /// Being dragged by a teammate this frame: a yank when the rope snaps tight (and an extra tug toward them), then
        /// a stumble every so often while it keeps dragging you. Returns the extra distance to be pulled (m).
        /// </summary>
        private float BeingDragged(Vector3 dir)
        {
            float extra = 0f;
            float side = Vector3.Dot(dir, transform.right) >= 0f ? 1f : -1f; // the pull comes from the right (+) or left (-)
            // their position arrives in steps, so it isn't taut every single frame: only a real pause counts as slack
            if (Time.time - _lastDraggedAt > 0.6f)
            {
                extra = dragYank;
                DonkaPhiPisa.CameraEffects.CameraKick.Kick(new Vector3(dragYankKick, side * dragYankKick, -side * dragYankKick * 0.7f));
                _nextStumble = Time.time + stumbleEvery;
            }
            else if (Time.time >= _nextStumble)
            {
                _stumbleSide = -_stumbleSide;
                DonkaPhiPisa.CameraEffects.CameraKick.Kick(new Vector3(stumbleKick * 0.6f, side * stumbleKick * 0.5f, _stumbleSide * stumbleKick));
                _nextStumble = Time.time + stumbleEvery * Random.Range(0.8f, 1.25f);
            }
            _lastDraggedAt = Time.time;
            _hauledUntil = Time.time + 0.3f; // and keeps hauling us in while they walk off (see LateUpdate)
            return extra;
        }

        /// <summary>
        /// How fast the local player is walking away from the way the rope pulls (<paramref name="ropeDir"/>), i.e. pulling
        /// on it (m/s). 0 if they aren't (standing still, walking toward the other end, or mostly sideways).
        /// From the keys they hold and their walking speed (the controller's own velocity only shows the last nudge).
        /// </summary>
        private float PullingSpeed(Vector3 ropeDir)
        {
            if (!InputAllowed || _fpc == null) return 0f;
            float forward = (Keybinds.Held(GameAction.MoveForward) ? 1f : 0f) - (Keybinds.Held(GameAction.MoveBack) ? 1f : 0f);
            float sideways = (Keybinds.Held(GameAction.MoveRight) ? 1f : 0f) - (Keybinds.Held(GameAction.MoveLeft) ? 1f : 0f);
            Vector3 wish = transform.forward * forward + transform.right * sideways;
            wish.y = 0f;
            Vector3 toward = new Vector3(ropeDir.x, 0f, ropeDir.z);
            if (wish.sqrMagnitude < 0.01f || toward.sqrMagnitude < 0.0001f) return 0f;
            float along = -Vector3.Dot(wish.normalized, toward.normalized);
            if (along < 0.3f) return 0f;
            float speed = (_fpc.IsSprinting ? _fpc.SprintSpeed : _fpc.IsCrouching ? _fpc.CrouchSpeed : _fpc.MoveSpeed) * _fpc.SpeedMultiplier;
            return speed * along;
        }

        /// <summary>Is <paramref name="rope"/> pulling us? The direction toward the next point along it and how far past its length it is.</summary>
        private bool Stretch(PledgeRope rope, out Vector3 dir, out float stretch)
        {
            // the rope's length is measured along its bends, and it pulls us toward the nearest one
            Vector3 mine = PledgeRope.PlayerAttach(_me);
            Vector3 delta = rope.NeighborOf(_me) - mine;
            float d = delta.magnitude;
            stretch = rope.Stretch;
            dir = d > 0.0001f ? delta / d : Vector3.zero; // given even when it's slack (for the haul-in)
            return stretch > 0f && d > 0.0001f;
        }

        // =====================================================================
        // Prompts
        // =====================================================================

        /// <summary>Draws one set of rope hints: climbing, then hauling, then tying, then the untie hint (first one that applies wins).</summary>
        private void OnGUI()
        {
            if (_interactor == null || !_interactor.isLocalPlayer || PauseMenu.IsOpen) return;
            float s = HudTheme.Scale;
            if (DrawClimbPrompts(s)) return;
            if (DrawReelPrompts(s)) return;
            // under the E prompt if there is one (e.g. looking at an item while holding the rope)
            float y = Screen.height / 2f + (string.IsNullOrEmpty(_interactor.CurrentPrompt) ? 26f : 64f) * s;

            if (_tiePrompt != null)
            {
                HudTheme.Prompts(Screen.width / 2f, y, 30f, TextAnchor.MiddleCenter, "LMB", _tiePrompt);
                return;
            }
            // the untie hint: for a few seconds after getting tied, and while holding E
            bool hint = Time.time - _tiedAt < 5f || _untieHeld > 0f;
            if (hint && _wasOnRope && _interactor.CurrentTarget == null && InputAllowed)
            {
                string label = _untieHeld > 0f ? $"Untying{new string('.', 1 + (int)(_untieHeld / untieHold * 3f) % 4)}" : "Untie rope";
                HudTheme.Prompts(Screen.width / 2f, y, 30f, TextAnchor.MiddleCenter, "Hold " + Keybinds.KeyName(GameAction.Interact), label);
            }
        }
    }
}
