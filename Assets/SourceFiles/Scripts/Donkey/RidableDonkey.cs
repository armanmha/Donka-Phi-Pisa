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
    /// Its life when nobody's riding it (lying down, braying, shying away from sprinting players, the Rake) is in
    /// RidableDonkey.Herd.cs; on the forest maps DonkeySpawner puts them out in herds.
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity), typeof(CharacterController))]
    // Before the camera (CinemachineBrain, order 0) in LateUpdate: the rider is put in the saddle and their camera placed
    // before the camera reads where it should be. Otherwise, when the camera happened to go first, it showed last frame's
    // seat while the donkey was drawn where it is now, and the view shook as the frame time varied.
    [DefaultExecutionOrder(-50)]
    public partial class RidableDonkey : NetworkBehaviour, IInteractable
    {
        [Header("Riding")]
        public float walkSpeed = 4.5f;
        public float gallopSpeed = 6.75f;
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

        [Header("Rider pose (sitting astride; change these in Play mode to see them live)")]
        [Tooltip("Where along the back the rider sits: 0 = over the hips, 1 = at the base of the neck. Found from the donkey's own spine bones every frame, so it's always on the back and moves with it.")]
        [Range(0f, 1f)] public float seatAlongBack = 0.35f;
        [Tooltip("The donkey's back thickness: how far the top of its back is above its spine bones, metres. 0 = measured from the model when someone first gets on (the measurement is printed to the Console).")]
        public float backThickness = 0f;
        [Tooltip("Gap between the rider and the donkey's back, metres. The rider's own thigh thickness is measured, so bigger players sit higher by themselves; raise this if anyone still sinks in.")]
        public float seatGap = 0.015f;
        [Tooltip("The rider's own first-person eye height above the donkey's spine, metres. Only moves the rider's camera, not their body or how others see them. Lower shows more of the donkey's head.")]
        public float eyesAboveSpine = 0.7f;
        [Tooltip("How much of the donkey's up-and-down gait the rider's camera feels (0 = perfectly steady, 1 = all of it). The camera is carried by the donkey itself, smoothed over bumps in the ground; this adds a little of the bounce back in so riding still feels like riding.")]
        [Range(0f, 1f)] public float cameraGaitBob = 0.2f;
        [Tooltip("How far forward the rider's feet hang, metres.")]
        public float footForward = 0.1f;
        [Tooltip("How far below the top of the back the rider's feet hang, metres.")]
        public float footBelowBack = 0.6f;
        [Tooltip("Gap kept between the rider's legs and the donkey's sides, metres (both the donkey's shape and the rider's leg thickness are measured).")]
        public float legClearance = 0.01f;
        [Tooltip("How steeply the rider's thighs hang, degrees below level (0 = worked out automatically to fit the donkey). Change it while riding to see it live: higher hangs the legs down closer to the donkey.")]
        [Range(0f, 85f)] public float thighAngle = 0f;
        [Tooltip("How far the rider's head and chest turn to follow where they're looking, degrees (the body stays facing forward on the donkey).")]
        [Range(0f, 110f)] public float maxHeadTurn = 80f;
        [Tooltip("Rest the rider's hands on the donkey's withers (a hand holding a flashlight is left alone).")]
        public bool handsOnDonkey = true;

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
        [Range(1f, 5f)] public float maxClipRate = 1.6f;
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
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Pelvis") _backBone = t;
                else if (t.name == "NeckBase" || (t.name == "Neck" && _neckBone == null)) _neckBone = t;
            }
            _lastPosition = transform.position;
            _nextIdleVariation = Time.time + Random.Range(6f, 15f);

            // Donkeys bump into each other without hopping. Their movement capsules are rounded, so one donkey walking
            // into another rode up over it and dropped back down (a stiff-legged hop): those capsules ignore each
            // other, and instead each donkey has a box-shaped body. Its sides are straight up and down, so a donkey
            // (or a player) walking into it just stops against it rather than climbing it, and its top is far too
            // high to step onto. (Every computer moves some donkey, so all of them do this.)
            MakeBodyBlocker();
            foreach (RidableDonkey other in AllDonkeys)
                if (other != null && other._controller != null) Physics.IgnoreCollision(_controller, other._controller);
            AllDonkeys.Add(this);
        }

        /// <summary>
        /// Adds a straight-sided box collider ("Body Blocker") from just above step height to just under the top of the back,
        /// so donkeys and players stop against it instead of riding up over the rounded capsule. Needs the Interact Volume.
        /// </summary>
        private void MakeBodyBlocker()
        {
            Transform volume = transform.Find("Interact Volume");
            BoxCollider around = volume != null ? volume.GetComponent<BoxCollider>() : null;
            if (around == null || _controller == null) return;

            BoxCollider body = new GameObject("Body Blocker").AddComponent<BoxCollider>();
            body.transform.SetParent(transform, false);
            body.gameObject.layer = gameObject.layer;
            float bottom = _controller.stepOffset + 0.1f; // above step height, so nothing steps up onto it
            // up to just under the top of its back (so it never pokes up around a rider), measured standing
            float top = around.center.y + around.size.y * 0.3f;
            if (_backBone != null && _neckBone != null)
            {
                float spine = 0f;
                InRestPose(() => spine = SpinePoint().y - transform.position.y);
                top = spine + BackThickness - 0.08f;
            }
            top = Mathf.Max(bottom + 0.2f, top);
            body.center = new Vector3(0f, (bottom + top) * 0.5f, around.center.z);
            body.size = new Vector3(_controller.radius * 2f, top - bottom, around.size.z * 0.75f);
            Physics.IgnoreCollision(_controller, body); // not with its own movement capsule
        }

        public override void OnStartServer()
        {
            ServerDonkeys.Add(this);
            _home = transform.position;
            _pauseUntil = Time.time + Random.Range(0f, roamPause.y); // don't all set off at once
            ServerHerdStart();
        }

        public override void OnStopServer() => ServerDonkeys.Remove(this);

        private void OnDestroy()
        {
            _riderPose.Clear();
            AllDonkeys.Remove(this);
            if (LocalRide == this) EndLocalRide();
        }

        // ---------------- E to get on ----------------

        public string GetPrompt(PlayerInteractor player) => "Ride donkey";

        public bool CanInteract(PlayerInteractor player) => rider == null && LocalRide == null && Standing; // not while lying down / getting up

        /// <summary>
        /// Server: puts the player on, if the donkey is free and standing and they're alive, not being hazed and not already
        /// riding. Hands their game authority over the donkey so they steer it.
        /// </summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            if (rider != null) return; // someone got on first
            if (!Standing) return;     // lying down or still getting up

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

        /// <summary>
        /// Server: takes the rider off and takes back authority. The spot it was left becomes its new home, and it rests
        /// a bit before wandering or lying down again.
        /// </summary>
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
            _lieChangeAt = Time.time + Random.Range(standFor.x, standFor.y); // stays up a while before lying down again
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

        /// <summary>
        /// Server runs the rider checks, herd life and wandering; the rider's own game notices getting on/off,
        /// listens for E to get off and steers.
        /// </summary>
        private void Update()
        {
            _riderPose.BeforeAnimation(); // the rider's Animator should see their body unturned (LateUpdate turns it back)

            if (isServer)
            {
                ServerChecks();
                ServerHerdUpdate(); // lying down / getting up, shying away, braying, the Rake
                if (rider == null && wander && !HoldingStill) Wander();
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

        /// <summary>Server: knocks the rider off if they disconnected, died or got grabbed for hazing.</summary>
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
            _roamFallSpeed = _controller.isGrounded ? -StickDown(_roamSpeedNow) : _roamFallSpeed + gravity * dt;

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
                if (toTarget.magnitude < (_fleeing ? 1.5f : 0.8f))
                {
                    // arrived: stand around for a while (after running off, this is its new home)
                    _roaming = false;
                    _pauseUntil = Time.time + Random.Range(roamPause.x, roamPause.y);
                    if (_fleeing) EndFlee();
                }
                else
                {
                    float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, Quaternion.LookRotation(toTarget).eulerAngles.y, turnSpeed * (_fleeing ? 1f : 0.5f) * dt);
                    transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    targetSpeed = _fleeing ? fleeSpeed : roamSpeed;
                }

                // walked into a tree or a wall and not getting anywhere: give up and rest
                if (Time.time >= _stuckCheckTime)
                {
                    if ((transform.position - _stuckCheckPosition).sqrMagnitude < 0.25f)
                    {
                        _roaming = false;
                        _pauseUntil = Time.time + Random.Range(1f, 3f);
                        if (_fleeing) EndFlee();
                    }
                    _stuckCheckPosition = transform.position;
                    _stuckCheckTime = Time.time + 3f;
                }
            }

            _roamSpeedNow = Mathf.MoveTowards(_roamSpeedNow, targetSpeed, acceleration * (_fleeing ? 1f : 0.4f) * dt);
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
            _verticalSpeed = _controller.isGrounded ? -StickDown(_speed) : _verticalSpeed + gravity * dt;

            Vector3 velocity = transform.forward * _speed + Vector3.up * _verticalSpeed;
            _controller.Move(velocity * dt);
        }

        /// <summary>
        /// How hard a grounded donkey is pressed down (m/s), so it follows the ground downhill instead of running off it.
        /// A fixed 2 m/s wasn't enough at riding speed: going downhill it left the ground, dropped, landed and left it
        /// again many times a second, which bounced the rider's view. Enough here to hug slopes up to about 50 degrees.
        /// </summary>
        private static float StickDown(float speed) => Mathf.Max(2f, Mathf.Abs(speed) * 1.2f);

        private readonly RiderPose _riderPose = new RiderPose();
        private Transform _backBone, _neckBone;

        /// <summary>
        /// The top of the donkey's back where the rider sits, this frame: on its spine (between the hips and the base
        /// of the neck), so it's right whatever the model's size and rises and falls with its gait. Falls back to the
        /// Seat object if the skeleton has no such bones.
        /// </summary>
        public Vector3 SpinePoint()
        {
            if (_backBone == null || _neckBone == null)
                return seat != null ? seat.position - Vector3.up * 0.25f : transform.position + Vector3.up;
            return Vector3.Lerp(_backBone.position, _neckBone.position, seatAlongBack);
        }

        /// <summary>The base of the neck (the withers), for where the rider's hands rest.</summary>
        public Vector3 WithersPoint() => _neckBone != null ? _neckBone.position : SpinePoint();

        private Vector3 _restSpine;        // the spine under the seat in the standing pose, in the donkey's own space
        private bool _hasRestSpine, _eyesReady;
        private float _groundHeight, _groundVelocity, _bob;

        /// <summary>
        /// Where the rider's eyes go this frame (their own first-person camera). Not the spine bone, which the gait
        /// throws up and down (and forward and back) several times a second: the seat as it is in the standing pose,
        /// carried along by the donkey itself, with bumps in the ground smoothed out and only a little of the gait's
        /// bounce (Camera Gait Bob) added back.
        /// </summary>
        public Vector3 RiderEyePoint()
        {
            if (!_hasRestSpine)
            {
                InRestPose(() => _restSpine = transform.InverseTransformPoint(SpinePoint()));
                _hasRestSpine = true;
            }
            float dt = Time.deltaTime;
            float ground = transform.position.y;
            Vector3 rest = transform.TransformPoint(_restSpine);
            float bounce = SpinePoint().y - rest.y; // how far the gait has the back up or down right now
            if (!_eyesReady)
            {
                _eyesReady = true;
                _groundHeight = ground;
                _groundVelocity = 0f;
                _bob = 0f;
            }
            // the ground: follow slopes, iron out the little steps and drops (never more than 15 cm behind)
            _groundHeight = Mathf.SmoothDamp(_groundHeight, ground, ref _groundVelocity, 0.08f, Mathf.Infinity, dt);
            _groundHeight = Mathf.Clamp(_groundHeight, ground - 0.15f, ground + 0.15f);
            // the gait: a softened share of the bounce
            _bob = Mathf.Lerp(_bob, bounce * cameraGaitBob, 1f - Mathf.Exp(-6f * dt));

            rest.y += _groundHeight - ground + _bob + eyesAboveSpine;
            return rest;
        }

        private float _measuredThickness = -1f, _measuredHalfWidth = -1f;

        /// <summary>How far the top of the back is above <see cref="SpinePoint"/>, metres.</summary>
        public float BackThickness
        {
            get
            {
                if (backThickness > 0f) return backThickness;
                MeasureBody();
                return _measuredThickness;
            }
        }

        /// <summary>Half the donkey's width around the seat, metres (its widest, around the upper ribs).</summary>
        public float HalfWidth
        {
            get
            {
                MeasureBody();
                return _measuredHalfWidth;
            }
        }

        // the donkey's cross-section right where a rider's legs go: half-width at each height relative to the spine
        private const float ProfileBottom = -0.8f, ProfileStep = 0.02f;
        private float[] _profile;

        /// <summary>Half the donkey's width at a height (metres above <see cref="SpinePoint"/>) where a rider's legs go. 0 above its back.</summary>
        public float HalfWidthAt(float aboveSpine)
        {
            MeasureBody();
            if (_profile == null) return aboveSpine < BackThickness ? _measuredHalfWidth : 0f;
            int i = Mathf.FloorToInt((aboveSpine - ProfileBottom) / ProfileStep);
            float w = 0f;
            for (int j = i - 1; j <= i + 1; j++) // neighbours too, to be safe between samples
                if (j >= 0 && j < _profile.Length) w = Mathf.Max(w, _profile[j]);
            return w;
        }

        /// <summary>
        /// Once: reads the donkey's body mesh in its current pose around the seat to find how thick the back is above
        /// the spine and how wide the body is, so a rider sits on top of it and keeps their legs outside it whatever
        /// the model or its size.
        /// </summary>
        private void MeasureBody()
        {
            if (_measuredThickness >= 0f) return;
            InRestPose(MeasureBodyNow);
        }

        /// <summary>
        /// Runs something with the donkey standing in its idle pose, then puts it back exactly as it was. Anything
        /// measured for a rider uses this, so it comes out the same whether the donkey was grazing (head and neck
        /// down), walking or standing when they got on.
        /// </summary>
        public void InRestPose(System.Action action)
        {
            string idle = Resolve(idleAnimation);
            AnimationClip clip = idle != null ? _animation[idle].clip : null;
            if (clip == null)
            {
                action();
                return;
            }

            Transform[] bones = _animation.GetComponentsInChildren<Transform>(true);
            var positions = new Vector3[bones.Length];
            var rotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                positions[i] = bones[i].localPosition;
                rotations[i] = bones[i].localRotation;
            }
            clip.SampleAnimation(_animation.gameObject, 0f);
            try
            {
                action();
            }
            finally
            {
                for (int i = 0; i < bones.Length; i++)
                    bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
            }
        }

        private class BodyMeasurement
        {
            public float thickness, halfWidth;
            public float[] profile;
        }

        private static readonly Dictionary<Mesh, BodyMeasurement> Measured = new Dictionary<Mesh, BodyMeasurement>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetMeasurements() => Measured.Clear(); // fresh each Play, in case the model changed

        /// <summary>
        /// The actual measuring behind <see cref="MeasureBody"/>: bakes the body mesh and reads its back height, width and
        /// side profile around the seat. Shared by every donkey with the same mesh; keeps rough fallbacks if it can't measure.
        /// </summary>
        private void MeasureBodyNow()
        {
            _measuredThickness = 0.25f; // fallbacks
            _measuredHalfWidth = 0.22f;

            SkinnedMeshRenderer body = null; // the biggest mesh is the body (not the mane)
            foreach (SkinnedMeshRenderer s in GetComponentsInChildren<SkinnedMeshRenderer>())
                if (s.sharedMesh != null && (body == null || s.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = s;
            if (body == null || _backBone == null || _neckBone == null) return;

            // every donkey is the same model at the same size: measure once and share it, so all of them (and every
            // time someone gets on) seat a rider exactly the same way
            if (Measured.TryGetValue(body.sharedMesh, out BodyMeasurement known))
            {
                _measuredThickness = known.thickness;
                _measuredHalfWidth = known.halfWidth;
                _profile = known.profile;
                return;
            }

            var mesh = new Mesh();
            body.BakeMesh(mesh, true);
            Vector3 spine = SpinePoint();
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Transform t = body.transform;
            float top = float.MinValue, wide = 0f;
            _profile = new float[Mathf.CeilToInt(1.3f / ProfileStep)];
            foreach (Vector3 v in mesh.vertices)
            {
                Vector3 d = t.position + t.rotation * v - spine;
                float along = Vector3.Dot(d, forward);
                float side = Mathf.Abs(Vector3.Dot(d, right));

                // only the stretch of body the legs actually hang beside (not out to the shoulders, which are wider)
                if (along > -0.08f && along < 0.2f)
                {
                    int i = Mathf.FloorToInt((d.y - ProfileBottom) / ProfileStep);
                    if (i >= 0 && i < _profile.Length) _profile[i] = Mathf.Max(_profile[i], side);
                }

                if (Mathf.Abs(along) > 0.12f) continue; // only the slice of body right at the seat
                if (side < 0.08f) top = Mathf.Max(top, d.y);
                if (d.y > -0.3f) wide = Mathf.Max(wide, side);
            }
            Destroy(mesh);

            if (top > 0.02f && top < 1f) _measuredThickness = top;
            if (wide > 0.05f && wide < 1f) _measuredHalfWidth = wide;
            Measured[body.sharedMesh] = new BodyMeasurement
            {
                thickness = _measuredThickness, halfWidth = _measuredHalfWidth, profile = _profile
            };
            Debug.Log($"[Donkey] Measured {name}: top of the back is {_measuredThickness:0.00} m above its spine, " +
                      $"{spine.y + _measuredThickness - transform.position.y:0.00} m off the ground; body {_measuredHalfWidth * 2f:0.00} m wide at the seat.");
        }

        /// <summary>Every game: pins the rider into the saddle (after their own animation), then plays the donkey's animation.</summary>
        private void LateUpdate()
        {
            // keep the rider in the saddle on every screen (smoother than two separate network positions), sitting
            // astride; a rider without a humanoid model is just pinned upright at the seat
            if (rider != null && seat != null)
            {
                if (!_riderPose.Apply(this, rider))
                {
                    Transform body = BodyOf(rider);
                    if (body != null) body.position = seat.position - Vector3.up * riderDrop;
                }
            }
            else _riderPose.Clear();

            Animate();
            Hooves();
        }

        // ---------------- getting on and off (the rider's computer) ----------------

        /// <summary>Rider's game, on getting on: grabs their controller and input, marks them as riding and turns off their own body collider.</summary>
        private void BeginLocalRide()
        {
            _wasLocalRider = true;
            LocalRide = this;
            _speed = 0f;
            _eyesReady = false; // the camera starts where the donkey is now

            _riderController = rider.GetComponentInChildren<FirstPersonController>();
            _riderBody = rider.GetComponentInChildren<CharacterController>();
            _riderInput = rider.GetComponentInChildren<StarterAssetsInputs>();
            if (_riderController != null) _riderController.IsRiding = true;
            if (_riderBody != null) _riderBody.enabled = false; // the donkey moves us; don't bump into it
        }

        /// <summary>Rider's game, on getting off: puts them on the ground beside the donkey and gives them back their own movement.</summary>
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

        /// <summary>
        /// Every game: picks the clip from how fast the donkey is really moving (the slowest gait that keeps up, sped up to
        /// match), with the odd graze when idle. Lying down, getting up and braying win first.
        /// </summary>
        private void Animate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            _lastPosition = transform.position;
            _observedSpeed = Mathf.Lerp(_observedSpeed, delta.magnitude / dt, 1f - Mathf.Exp(-8f * dt));

            if (_animation == null) return;
            if (AnimateHerd()) return; // lying down, getting up, braying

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

        /// <summary>Cross-fades to a clip (looping, or once), or just updates its speed if it's already playing.</summary>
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
