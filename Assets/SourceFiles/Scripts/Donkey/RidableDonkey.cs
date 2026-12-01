using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// A donkey you can ride (issue #47). Look at it and press E to climb on, then:
    ///   W = go where you're looking, S = back up, A / D = turn, Shift = gallop, E = get off.
    /// One rider at a time. Getting hit hard enough to die, or being grabbed for hazing, knocks you off.
    /// You can carry a teammate's paddle while riding.
    /// With nobody on it, it wanders slowly around its home spot (where it was placed, or where its last rider got off),
    /// pausing to graze; the server decides where, so everyone sees the same donkey in the same place.
    ///
    /// The rider's computer steers (the server hands it authority over the donkey while mounted), so riding
    /// feels instant; NetworkTransform syncs the donkey to everyone. Every screen pins the rider into the saddle,
    /// and plays Idle / Walk / Gallop from how fast the donkey is actually moving.
    /// Made by Tools > Donka Phi Pisa > Donkey (model: Models/Donkey/NewDonkey, Legacy animation).
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity), typeof(CharacterController))]
    public class RidableDonkey : NetworkBehaviour, IInteractable
    {
        [Header("Riding")]
        public float walkSpeed = 5.5f;
        public float gallopSpeed = 13.5f;
        public float backUpSpeed = 1.5f;
        [Tooltip("Degrees per second the donkey turns.")]
        public float turnSpeed = 150f;
        [Tooltip("How quickly it speeds up and slows down.")]
        public float acceleration = 9f;
        public float gravity = -20f;

        [Header("Wandering (no rider)")]
        [Tooltip("Wander around without a rider.")]
        public bool wander = true;
        [Tooltip("How far from home it wanders, in metres.")]
        public float roamRadius = 10f;
        [Tooltip("Ambling speed, in m/s (riding walk is walkSpeed).")]
        public float roamSpeed = 1.1f;
        [Tooltip("Seconds it stands around (grazing, looking about) between strolls: random between x and y.")]
        public Vector2 roamPause = new Vector2(4f, 12f);

        [Header("Seat")]
        [Tooltip("Where the rider sits (on its back).")]
        public Transform seat;
        [Tooltip("How far below the seat the rider's feet go, so they sit astride rather than stand on top.")]
        public float riderDrop = 0.9f;
        [Tooltip("Where you land when you get off, relative to the donkey: right (x), forward (z), in metres.")]
        public Vector2 dismountOffset = new Vector2(1.3f, -0.2f);

        [Header("Animations (names inside the model; an \"Armature|\" prefix and capitals don't matter)")]
        public string idleAnimation = "idle";
        public string walkAnimation = "walk";
        public string gallopAnimation = "run";
        [Tooltip("How fast the Walk and Gallop clips look right at normal playback (m/s). Faster plays them faster, so the hooves don't slide.")]
        public float walkClipSpeed = 3.5f, gallopClipSpeed = 9f;
        [Tooltip("In-between gait, used once the walk clip can't keep up (e.g. riding at walk speed). Leave empty if the model has none.")]
        public string trotAnimation = "trot";
        [Tooltip("How fast the Trot clip looks right at normal playback (m/s).")]
        public float trotClipSpeed = 4f;
        [Tooltip("Fastest a walk/trot/gallop clip may play to keep up with the donkey. Higher = less hoof sliding at top speed, but more frantic legs.")]
        [Range(1f, 5f)] public float maxClipRate = 2.5f;
        public string eatAnimation = "grazing";

        /// <summary>Who's riding (their player root), or null. Synced.</summary>
        [SyncVar] public NetworkIdentity rider;

        /// <summary>The donkey the local player is riding, or null. Read by PlayerInteractor (E means "get off").</summary>
        public static RidableDonkey LocalRide { get; private set; }

        private static readonly HashSet<RidableDonkey> ServerDonkeys = new HashSet<RidableDonkey>();

        /// <summary>Every donkey on this computer, so their bodies can ignore each other.</summary>
        private static readonly HashSet<RidableDonkey> AllDonkeys = new HashSet<RidableDonkey>();

        private CharacterController _controller;
        private Animation _animation;
        private float _speed;          // rider's computer: current forward speed (negative = backing up)
        private float _verticalSpeed;
        private bool _wasLocalRider;
        private bool _hadRider;        // server: notices a rider who disconnected

        // server: wandering
        private Vector3 _home;
        private Vector3 _roamTarget;
        private bool _roaming;
        private float _roamSpeedNow, _roamFallSpeed;
        private float _pauseUntil;
        private Vector3 _stuckCheckPosition;
        private float _stuckCheckTime;

        // every screen: how fast it's really moving, for the animation
        private Vector3 _lastPosition;
        private float _observedSpeed;
        private string _currentClip;
        private float _nextIdleVariation;

        private FirstPersonController _riderController;
        private CharacterController _riderBody;
        private StarterAssetsInputs _riderInput;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _animation = GetComponentInChildren<Animation>();
            _lastPosition = transform.position;
            _nextIdleVariation = Time.time + Random.Range(6f, 15f);

            // donkeys walk through each other: their rounded bodies otherwise ride up over one another and drop
            // back down, which looks like a stiff-legged hop. (Every computer moves some donkey, so all of them do this.)
            foreach (RidableDonkey other in AllDonkeys)
                if (other != null && other._controller != null) Physics.IgnoreCollision(_controller, other._controller);
            AllDonkeys.Add(this);
        }

        public override void OnStartServer()
        {
            ServerDonkeys.Add(this);
            _home = transform.position;
            _pauseUntil = Time.time + Random.Range(0f, roamPause.y); // don't all set off at once
        }

        public override void OnStopServer() => ServerDonkeys.Remove(this);

        private void OnDestroy()
        {
            AllDonkeys.Remove(this);
            if (LocalRide == this) EndLocalRide();
        }

        // ---------------- E to get on ----------------

        public string GetPrompt(PlayerInteractor player) => "Ride donkey";

        public bool CanInteract(PlayerInteractor player) => rider == null && LocalRide == null;

        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            if (rider != null) return; // someone got on first

            NetworkIdentity who = player.GetComponentInParent<NetworkIdentity>();
            if (who == null || who.connectionToClient == null || IsRidingAny(who)) return;
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health != null && health.isDead) return;
            PlayerHazing hazing = player.GetComponent<PlayerHazing>();
            if (hazing != null && hazing.state != HazeState.None) return;

            rider = who;
            _hadRider = true;
            netIdentity.AssignClientAuthority(who.connectionToClient); // the rider's computer steers
        }

        [Server]
        public void ServerDismount()
        {
            if (rider == null && !_hadRider) return;
            rider = null;
            // stay around where it was left, after a short rest
            _home = transform.position;
            _roaming = false;
            _roamSpeedNow = 0f;
            _pauseUntil = Time.time + Random.Range(roamPause.x, roamPause.y);
            _hadRider = false;
            if (netIdentity.connectionToClient != null) netIdentity.RemoveClientAuthority();
        }

        [Command(requiresAuthority = false)]
        private void CmdDismount(NetworkConnectionToClient sender = null)
        {
            if (rider != null && rider.connectionToClient == sender) ServerDismount();
        }

        private static bool IsRidingAny(NetworkIdentity player)
        {
            foreach (RidableDonkey donkey in ServerDonkeys)
                if (donkey != null && donkey.rider == player) return true;
            return false;
        }

        // ---------------- per frame ----------------

        private void Update()
        {
            if (isServer)
            {
                ServerChecks();
                if (rider == null && wander) Wander();
            }

            bool mine = rider != null && rider.isLocalPlayer;
            if (mine && !_wasLocalRider) BeginLocalRide();
            else if (!mine && _wasLocalRider) EndLocalRide();

            if (mine)
            {
                if (!PauseMenu.IsOpen && DismountPressed()) CmdDismount();
                if (isOwned) Steer();
            }
        }

        [Server]
        private void ServerChecks()
        {
            // rider disconnected (their NetworkIdentity is gone)
            if (_hadRider && rider == null) { ServerDismount(); return; }
            if (rider == null) return;

            // knocked off by dying or being grabbed for hazing
            PlayerHealth health = rider.GetComponentInChildren<PlayerHealth>();
            PlayerHazing hazing = rider.GetComponentInChildren<PlayerHazing>();
            if ((health != null && health.isDead) || (hazing != null && hazing.state != HazeState.None))
                ServerDismount();
        }

        /// <summary>Server, no rider: stroll to a random spot near home, stand around for a bit, repeat.</summary>
        [Server]
        private void Wander()
        {
            float dt = Time.deltaTime;
            _roamFallSpeed = _controller.isGrounded ? -2f : _roamFallSpeed + gravity * dt;

            if (!_roaming && Time.time >= _pauseUntil)
            {
                Vector2 offset = Random.insideUnitCircle * roamRadius;
                _roamTarget = _home + new Vector3(offset.x, 0f, offset.y);
                _roaming = true;
                _stuckCheckPosition = transform.position;
                _stuckCheckTime = Time.time + 3f;
            }

            float targetSpeed = 0f;
            if (_roaming)
            {
                Vector3 toTarget = _roamTarget - transform.position;
                toTarget.y = 0f;
                if (toTarget.magnitude < 0.8f)
                {
                    // arrived: stand around for a while
                    _roaming = false;
                    _pauseUntil = Time.time + Random.Range(roamPause.x, roamPause.y);
                }
                else
                {
                    float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, Quaternion.LookRotation(toTarget).eulerAngles.y, turnSpeed * 0.5f * dt);
                    transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    targetSpeed = roamSpeed;
                }

                // walked into a tree or a wall and not getting anywhere: give up and rest
                if (Time.time >= _stuckCheckTime)
                {
                    if ((transform.position - _stuckCheckPosition).sqrMagnitude < 0.25f)
                    {
                        _roaming = false;
                        _pauseUntil = Time.time + Random.Range(1f, 3f);
                    }
                    _stuckCheckPosition = transform.position;
                    _stuckCheckTime = Time.time + 3f;
                }
            }

            _roamSpeedNow = Mathf.MoveTowards(_roamSpeedNow, targetSpeed, acceleration * 0.4f * dt);
            _controller.Move((transform.forward * _roamSpeedNow + Vector3.up * _roamFallSpeed) * dt);
        }

        /// <summary>The rider's computer: WASD + Shift move the donkey.</summary>
        private void Steer()
        {
            float dt = Time.deltaTime;
            Vector2 move = _riderInput != null && !PauseMenu.IsOpen ? _riderInput.move : Vector2.zero;
            bool gallop = _riderInput != null && _riderInput.sprint;

            // W heads where the rider is looking; A / D turn on the spot
            float targetSpeed = 0f;
            if (move.y > 0.1f)
            {
                float lookYaw = _riderController != null ? _riderController.transform.eulerAngles.y : transform.eulerAngles.y;
                float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, lookYaw, turnSpeed * dt);
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                targetSpeed = (gallop ? gallopSpeed : walkSpeed) * move.y;
            }
            else if (move.y < -0.1f)
            {
                targetSpeed = -backUpSpeed;
            }
            if (Mathf.Abs(move.x) > 0.1f)
                transform.Rotate(0f, move.x * turnSpeed * 0.7f * dt, 0f);

            _speed = Mathf.MoveTowards(_speed, targetSpeed, acceleration * dt);
            _verticalSpeed = _controller.isGrounded ? -2f : _verticalSpeed + gravity * dt;

            Vector3 velocity = transform.forward * _speed + Vector3.up * _verticalSpeed;
            _controller.Move(velocity * dt);
        }

        private void LateUpdate()
        {
            // keep the rider in the saddle on every screen (smoother than two separate network positions)
            if (rider != null && seat != null)
            {
                Transform body = BodyOf(rider);
                if (body != null) body.position = seat.position - Vector3.up * riderDrop;
            }

            Animate();
        }

        // ---------------- getting on and off (the rider's computer) ----------------

        private void BeginLocalRide()
        {
            _wasLocalRider = true;
            LocalRide = this;
            _speed = 0f;

            _riderController = rider.GetComponentInChildren<FirstPersonController>();
            _riderBody = rider.GetComponentInChildren<CharacterController>();
            _riderInput = rider.GetComponentInChildren<StarterAssetsInputs>();
            if (_riderController != null) _riderController.IsRiding = true;
            if (_riderBody != null) _riderBody.enabled = false; // the donkey moves us; don't bump into it
        }

        private void EndLocalRide()
        {
            _wasLocalRider = false;
            if (LocalRide == this) LocalRide = null;

            // step off beside the donkey, onto the ground
            if (_riderBody != null)
            {
                Vector3 beside = transform.position + transform.right * dismountOffset.x + transform.forward * dismountOffset.y;
                if (Physics.Raycast(beside + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                    beside = hit.point + Vector3.up * 0.05f;
                _riderBody.transform.position = beside;
                _riderBody.enabled = true;
            }
            if (_riderController != null)
            {
                _riderController.IsRiding = false;
                _riderController.ResetVerticalVelocity();
            }

            _riderController = null;
            _riderBody = null;
            _riderInput = null;
        }

        /// <summary>The part of a player that moves (the "Robot" with the CharacterController).</summary>
        private static Transform BodyOf(NetworkIdentity player)
        {
            CharacterController body = player.GetComponentInChildren<CharacterController>(true);
            return body != null ? body.transform : player.transform;
        }

        // ---------------- animation (every screen) ----------------

        private void Animate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            _lastPosition = transform.position;
            _observedSpeed = Mathf.Lerp(_observedSpeed, delta.magnitude / dt, 1f - Mathf.Exp(-8f * dt));

            if (_animation == null) return;

            string clip;
            float rate = 1f;
            const float GaitUpTo = 1.8f; // a gait looks natural up to about this much faster than its clip; beyond, move up a gait
            if (_observedSpeed > 0.25f)
            {
                // the slowest gait that can keep up, so the legs match the ground instead of sliding
                if (_observedSpeed <= walkClipSpeed * GaitUpTo) { clip = walkAnimation; rate = _observedSpeed / walkClipSpeed; }
                else if (Has(trotAnimation) && _observedSpeed <= trotClipSpeed * GaitUpTo) { clip = trotAnimation; rate = _observedSpeed / trotClipSpeed; }
                else { clip = gallopAnimation; rate = _observedSpeed / gallopClipSpeed; }
                rate = Mathf.Clamp(rate, 0.3f, maxClipRate);
            }
            else
            {
                clip = idleAnimation;
                // now and then, a riderless donkey grazes
                if (rider == null && Time.time >= _nextIdleVariation)
                {
                    _nextIdleVariation = Time.time + Random.Range(10f, 25f);
                    if (Has(eatAnimation)) { Play(eatAnimation, 0.4f, 1f, once: true); return; }
                }
                if (_currentClip == eatAnimation && _animation.IsPlaying(Resolve(eatAnimation))) return; // let it finish
            }

            Play(clip, 0.25f, rate, once: false);
        }

        private void Play(string clip, float fade, float rate, bool once)
        {
            string name = Resolve(clip);
            if (name == null) return;
            AnimationState state = _animation[name];
            state.speed = rate;
            if (_currentClip == clip && _animation.IsPlaying(name)) return;

            state.wrapMode = once ? WrapMode.Once : WrapMode.Loop;
            _animation.CrossFade(name, fade);
            _currentClip = clip;
        }

        private bool Has(string clip) => Resolve(clip) != null;

        private readonly Dictionary<string, string> _clipNames = new Dictionary<string, string>();

        /// <summary>
        /// The model's clip for a name like "walk": exact, or with the armature prefix models add ("Armature|walk",
        /// "AnimalArmature|Walk"), ignoring case. Null if the model has no such clip.
        /// </summary>
        private string Resolve(string clip)
        {
            if (_animation == null || string.IsNullOrEmpty(clip)) return null;
            if (_clipNames.TryGetValue(clip, out string found)) return found;

            found = null;
            if (_animation[clip] != null) found = clip;
            else
            {
                foreach (AnimationState state in _animation)
                {
                    int bar = state.name.LastIndexOf('|');
                    string bare = bar >= 0 ? state.name.Substring(bar + 1) : state.name;
                    if (string.Equals(bare, clip, System.StringComparison.OrdinalIgnoreCase)) { found = state.name; break; }
                }
            }
            _clipNames[clip] = found;
            return found;
        }

        // ---------------- HUD ----------------

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (LocalRide != this || PauseMenu.IsOpen) return;
            float s = HudTheme.Scale;
            float y = Screen.height - (72f + 20f) * s - 92f * s; // above the hotbar and the held item's name
            HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, Keybinds.KeyName(GameAction.MoveForward), "Ride", Keybinds.KeyName(GameAction.Sprint), "Gallop",
                $"{Keybinds.KeyName(GameAction.MoveLeft)} / {Keybinds.KeyName(GameAction.MoveRight)}", "Turn", Keybinds.KeyName(GameAction.Interact), "Get off");
        }

        private static bool DismountPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(GameAction.Interact);
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }
    }
}
