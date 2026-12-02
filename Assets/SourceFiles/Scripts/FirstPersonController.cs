using UnityEngine;
using UnityEngine.Rendering;
using Mirror;
using Unity.Cinemachine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/*
 * First-person version of ThirdPersonController.
 * - Mouse X turns the whole body, mouse Y tilts only the camera (PlayerCameraRoot).
 * - WASD moves relative to where you're facing (A/D strafe).
 * - The local player's own body is hidden from their camera but still casts shadows;
 *   other players still see the full body.
 * Jump, gravity, grounding, animation, footsteps and Mirror networking are unchanged
 * from Aaron's ThirdPersonController.
 */

namespace StarterAssets
{
    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class FirstPersonController : NetworkBehaviour
    {
        [Header("Player")]
        [Tooltip("Move speed of the character in m/s")]
        public float MoveSpeed = 2.0f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 6.5f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 10.0f;

        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;
        [Range(0, 1)] public float FootstepAudioVolume = 0.5f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.2f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -15.0f;

        [Space(10)]
        [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
        public float JumpTimeout = 0.50f;

        [Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
        public float FallTimeout = 0.15f;

        [Header("Player Grounded")]
        [Tooltip("If the character is grounded or not. Not part of the CharacterController built in grounded check")]
        public bool Grounded = true;

        [Tooltip("Useful for rough ground")]
        public float GroundedOffset = -0.14f;

        [Tooltip("The radius of the grounded check. Should match the radius of the CharacterController")]
        public float GroundedRadius = 0.28f;

        [Tooltip("What layers the character uses as ground")]
        public LayerMask GroundLayers;

        [Header("First Person Camera")]
        [Tooltip("The camera pivot at head height (PlayerCameraRoot). Tilts up/down; the body turns left/right.")]
        public GameObject CinemachineCameraTarget;

        [Tooltip("How far in degrees you can look up")]
        public float TopClamp = 85.0f;

        [Tooltip("How far in degrees you can look down")]
        public float BottomClamp = -85.0f;

        [Tooltip("Mouse sensitivity (x = left/right, y = up/down)")]
        public Vector2 LookSensitivity = new Vector2(7.5f, 5.0f);

        [Tooltip("Hide your own body from your own camera (it still casts a shadow). Other players always see it.")]
        public bool HideOwnBody = true;

        /// <summary>Scales mouse look (aiming down a sight slows it). Set by FireworkLauncher; 1 = normal.</summary>
        public static float AimSensitivityScale = 1f;

        [Tooltip("Root of the visible body meshes (the 'Geometry' object). Leave empty to hide every renderer on the player except the camera.")]
        public Transform BodyRoot;

        [Header("Crouching")]

        //sets crouching speed to 1 m/s
        public float CrouchSpeed = 1.0f;

        //sets desired crouching height
        public float CrouchHeight = 1.0f; 
        public bool IsCrouching = false;

        // camera
        private float _cameraPitch;

        private float _standingHeight;
        private Vector3 _standingCenter;
        private Vector3 _standingCameraPosition;


        public bool IsRespawning { get; set; } = false;

        /// <summary>Extra sideways push other scripts can add (m/s), e.g. drunk stumbling. Applied in the same Move() as walking.</summary>
        [HideInInspector] public Vector3 ExtraVelocity;
        /// <summary>Debug ("Fly" in the debug menu): no gravity; move where you look, Jump to go up, Crouch to go down,
        /// Sprint to go fast. You still bump into things.</summary>
        [HideInInspector] public bool DebugFly;
        public float DebugFlySpeed = 10f, DebugFlySprintSpeed = 30f;
        private Vector3 _appliedExtraVelocity;

        /// <summary>Scales walk/sprint/crouch speed (1 = normal). E.g. PlayerPants slows you while your pants are down.</summary>
        [HideInInspector] public float SpeedMultiplier = 1f;

        /// <summary>When true you can't sprint (e.g. PlayerPants while your pants are down).</summary>
        [HideInInspector] public bool SprintBlocked;

        /// <summary>When true you can't jump (e.g. PlayerPants while your pants are down).</summary>
        [HideInInspector] public bool JumpBlocked;

        /// <summary>When true, the player can't move, look, jump or sprint (jump scares, hazing minigames...). Gravity still works.</summary>
        [HideInInspector] public bool InputLocked;

        /// <summary>When true the player is riding something (a donkey): no walking, jumping, crouching or gravity,
        /// but looking around still works. The ride moves the body itself.</summary>
        [HideInInspector] public bool IsRiding;

        /// <summary>True while actually sprinting (Shift held, moving, and stamina allows it). Read by PlayerStamina.</summary>
        [HideInInspector] public bool IsSprinting;

        private DonkaPhiPisa.Health.PlayerStamina _stamina;

        private Vector2 MoveInput => InputLocked ? Vector2.zero : _input.move;

        // player
        private float _speed;
        private float _animationBlend;
        private float _verticalVelocity;

        /// <summary>Up/down speed (m/s, negative = falling). E.g. the Pledge Rope stops a fall from building up while you hang from it.</summary>
        public float VerticalVelocity { get => _verticalVelocity; set => _verticalVelocity = value; }
        private float _terminalVelocity = 53.0f;

        // timeout deltatime
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        // animation IDs
        private int _animIDSpeed;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;

#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
#endif
        private Animator _animator;
        private CharacterController _controller;
        private StarterAssetsInputs _input;

        private const float _threshold = 0.01f;

        private bool _hasAnimator;

        private bool IsCurrentDeviceMouse
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return _playerInput.currentControlScheme == "KeyboardMouse";
#else
                return false;
#endif
            }
        }

        // Every game, for other players' copies only: switches off their cameras, audio listener and input
        public override void OnStartClient()
        {
            if (isLocalPlayer) return;

            // remote players: turn off their cameras, audio listener and input so only our own player drives the view
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            foreach (CinemachineCamera cinemachineCamera in root.GetComponentsInChildren<CinemachineCamera>(true))
                cinemachineCamera.gameObject.SetActive(false);
            foreach (Camera camera in root.GetComponentsInChildren<Camera>(true))
                camera.gameObject.SetActive(false);
            foreach (AudioListener listener in root.GetComponentsInChildren<AudioListener>(true))
                listener.enabled = false;
#if ENABLE_INPUT_SYSTEM
            GetComponent<PlayerInput>().enabled = false;
#endif
        }

        public override void OnStartLocalPlayer()
        {
            if (HideOwnBody) HideBodyFromOwnCamera();
        }

        private void Start()
        {
            _hasAnimator = TryGetComponent(out _animator);
            _controller = GetComponent<CharacterController>();
            _standingHeight = _controller.height;
            _standingCenter = _controller.center;
            _standingCameraPosition = CinemachineCameraTarget.transform.localPosition;
            if (_cameraHeightOverride.HasValue) _standingCameraPosition.y = _cameraHeightOverride.Value;

            _input = GetComponent<StarterAssetsInputs>();
#if ENABLE_INPUT_SYSTEM
            _playerInput = GetComponent<PlayerInput>();
#else
            Debug.LogError("Starter Assets package is missing dependencies. Please use Tools/Starter Assets/Reinstall Dependencies to fix it");
#endif

            AssignAnimationIDs();

            _cameraPitch = 0f;

            // reset our timeouts on start
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;
        }

        // Local player only: while riding, just stands still in the saddle; in debug fly, flies; otherwise the usual
        // crouch, jump/gravity, ground check and walking
        private void Update()
        {
            if (!isLocalPlayer) return;

            _hasAnimator = TryGetComponent(out _animator);

            // SPACE is used by minigames while locked; don't let it queue up a jump for afterwards
            if (InputLocked || JumpBlocked) _input.jump = false;

            if (IsRiding)
            {
                // the donkey carries us: stand still in the saddle (look-around still runs in LateUpdate)
                IsSprinting = false;
                _input.jump = false;
                _verticalVelocity = 0f;
                if (_hasAnimator)
                {
                    _animator.SetFloat(_animIDSpeed, 0f);
                    _animator.SetBool(_animIDGrounded, true);
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }
                return;
            }

            if (DebugFly)
            {
                DebugFlyMove();
                return;
            }

            Crouch();
            JumpAndGravity();
            GroundedCheck();
            Move();
        }

        // Debug fly: no gravity, moves where the camera looks, Jump / Crouch go up and down, Sprint goes fast
        private void DebugFlyMove()
        {
            IsSprinting = false;
            IsCrouching = false;
            _input.jump = false;
            _verticalVelocity = 0f;

            Vector2 move = MoveInput;
            Transform view = Camera.main != null ? Camera.main.transform : transform;
            Vector3 dir = view.forward * move.y + view.right * move.x;
            if (!InputLocked)
            {
                if (DonkaPhiPisa.UI.Keybinds.Held(DonkaPhiPisa.UI.GameAction.Jump)) dir += Vector3.up;
                if (DonkaPhiPisa.UI.Keybinds.Held(DonkaPhiPisa.UI.GameAction.Crouch)) dir -= Vector3.up;
            }
            float speed = _input.sprint ? DebugFlySprintSpeed : DebugFlySpeed;
            if (dir.sqrMagnitude > 0.0001f) _controller.Move(dir.normalized * (speed * Time.deltaTime));

            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, 0f);
                _animator.SetBool(_animIDGrounded, true);
                _animator.SetBool(_animIDJump, false);
                _animator.SetBool(_animIDFreeFall, false);
            }
        }

        private void LateUpdate()
        {
            if (!isLocalPlayer) return;

            CameraRotation();
        }

        // Local player: makes your own body shadow-only, so your camera doesn't see it but its shadow still shows
        private void HideBodyFromOwnCamera()
        {
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            Transform searchRoot = BodyRoot != null ? BodyRoot : root.transform;

            foreach (Renderer r in searchRoot.GetComponentsInChildren<Renderer>(true))
            {
                // keep the shadow so you can still see your silhouette on the ground
                r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeed = Animator.StringToHash("Speed");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
        }

        // A small sphere check at the feet against GroundLayers; sets Grounded and tells the Animator
        private void GroundedCheck()
        {
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset,
                transform.position.z);
            Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers,
                QueryTriggerInteraction.Ignore);

            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        // Mouse look: up/down tilts the camera pivot, left/right turns the whole body. Right after a respawn it just
        // levels the camera instead
        private void CameraRotation()
        {
            if (IsRespawning)
            {
                _cameraPitch = 0f;
                CinemachineCameraTarget.transform.localRotation = Quaternion.identity;
                IsRespawning = false;
                return;
            }

            if (!InputLocked && _input.look.sqrMagnitude >= _threshold)
            {
                float deltaTimeMultiplier = IsCurrentDeviceMouse ? 1.0f : Time.deltaTime;

                // up/down: tilt only the camera pivot
                // the player's Mouse Sensitivity / Invert Y settings scale this
                float sensitivity = DonkaPhiPisa.UI.GameSettings.MouseSensitivity * AimSensitivityScale;
                float invert = DonkaPhiPisa.UI.GameSettings.InvertY ? -1f : 1f;
                _cameraPitch += _input.look.y * deltaTimeMultiplier * LookSensitivity.y * sensitivity * invert;
                _cameraPitch = ClampAngle(_cameraPitch, BottomClamp, TopClamp);

                // left/right: turn the whole body (Mirror syncs this to other players)
                float yawDelta = _input.look.x * deltaTimeMultiplier * LookSensitivity.x * sensitivity;
                transform.Rotate(Vector3.up * yawDelta);
            }

            CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cameraPitch, 0.0f, 0.0f);
        }
        
        // Crouching function that calculates the players new height and height difference and changes the controller
        private void Crouch() {
            #if ENABLE_INPUT_SYSTEM

            IsCrouching = !InputLocked && !DonkaPhiPisa.UI.PauseMenu.IsOpen && DonkaPhiPisa.UI.Keybinds.Held(DonkaPhiPisa.UI.GameAction.Crouch);

            #endif

            float targetHeight = IsCrouching ? Mathf.Max(CrouchHeight, _controller.radius * 2f) : _standingHeight;

            float heightDifference = _standingHeight - targetHeight;

            _controller.height = targetHeight;

            _controller.center = _standingCenter - new Vector3(0f, heightDifference / 2f, 0f);

            // lowers the camera when crouching
            CinemachineCameraTarget.transform.localPosition = _standingCameraPosition - new Vector3(0f, heightDifference, 0f);
        }

        // Walking: picks crouch / walk / sprint speed (sprint needs stamina), eases toward it, and moves relative to
        // where you face, with gravity and ExtraVelocity (drunk stumbling) in the same Move()
        private void Move()
        {
            float targetSpeed;

            // sprinting needs stamina (PlayerStamina); without that component it's unlimited, as before
            if (_stamina == null) _stamina = GetComponent<DonkaPhiPisa.Health.PlayerStamina>();
            bool canSprint = _stamina == null || _stamina.CanSprint;
            IsSprinting = !IsCrouching && !SprintBlocked && _input.sprint && !InputLocked && canSprint && MoveInput != Vector2.zero;

            if (IsCrouching) {
                targetSpeed = CrouchSpeed;
            } else {
                targetSpeed = IsSprinting ? SprintSpeed : MoveSpeed;
            }

            targetSpeed *= SpeedMultiplier;
            if (MoveInput == Vector2.zero) targetSpeed = 0.0f;

            // leave out last frame's ExtraVelocity (drunk sway), otherwise it counts as "already going fast" and snowballs your speed
            Vector3 ownVelocity = _controller.velocity - _appliedExtraVelocity;
            float currentHorizontalSpeed = new Vector3(ownVelocity.x, 0.0f, ownVelocity.z).magnitude;

            float speedOffset = 0.1f;
            float inputMagnitude = _input.analogMovement ? MoveInput.magnitude : 1f;

            if (currentHorizontalSpeed < targetSpeed - speedOffset ||
                currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude,
                    Time.deltaTime * SpeedChangeRate);
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, Time.deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f) _animationBlend = 0f;

            // move relative to where the body is facing: W/S forward/back, A/D strafe
            Vector3 inputDirection = new Vector3(MoveInput.x, 0.0f, MoveInput.y).normalized;
            Vector3 moveDirection = Vector3.zero;
            if (MoveInput != Vector2.zero)
            {
                moveDirection = transform.right * inputDirection.x + transform.forward * inputDirection.z;
            }

            _controller.Move(moveDirection.normalized * (_speed * Time.deltaTime) +
                             new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime +
                             ExtraVelocity * Time.deltaTime);
            _appliedExtraVelocity = ExtraVelocity;

            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, _animationBlend);
                _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
            }
        }

        // Jumps when grounded (unless locked or blocked), applies gravity, and runs the jump / fall timeouts and their
        // animation flags
        private void JumpAndGravity()
        {
            if (Grounded)
            {
                _fallTimeoutDelta = FallTimeout;

                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                if (_verticalVelocity < 0.0f)
                {
                    _verticalVelocity = -2f;
                }

                if (_input.jump && !InputLocked && !JumpBlocked && _jumpTimeoutDelta <= 0.0f)
                {
                    _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);

                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDJump, true);
                    }
                }

                if (_jumpTimeoutDelta >= 0.0f)
                {
                    _jumpTimeoutDelta -= Time.deltaTime;
                }
            }
            else
            {
                _jumpTimeoutDelta = JumpTimeout;

                if (_fallTimeoutDelta >= 0.0f)
                {
                    _fallTimeoutDelta -= Time.deltaTime;
                }
                else
                {
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDFreeFall, true);
                    }
                }

                _input.jump = false;
            }

            if (_verticalVelocity < _terminalVelocity)
            {
                _verticalVelocity += Gravity * Time.deltaTime;
            }
        }

        private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
        {
            if (lfAngle < -360f) lfAngle += 360f;
            if (lfAngle > 360f) lfAngle -= 360f;
            return Mathf.Clamp(lfAngle, lfMin, lfMax);
        }

        private void OnDrawGizmosSelected()
        {
            Color transparentGreen = new Color(0.0f, 1.0f, 0.0f, 0.35f);
            Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

            Gizmos.color = Grounded ? transparentGreen : transparentRed;

            Gizmos.DrawSphere(
                new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z),
                GroundedRadius);
        }

        // Animation event from the walk/run clips: plays a step for the surface underfoot, or the default footsteps
        private void OnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                // what's underfoot (dirt, grass, water, wood: DonkaPhiPisa.Sound.Footsteps), else the usual steps
                var surface = DonkaPhiPisa.Sound.Footsteps.Under(transform.position);
                AudioClip clip = DonkaPhiPisa.Sound.Footsteps.Clip(surface);
                if (clip != null)
                    DonkaPhiPisa.Sound.Footsteps.PlayAt(clip, transform.position, FootstepAudioVolume * DonkaPhiPisa.Sound.Footsteps.Loudness(surface));
                else if (FootstepAudioClips.Length > 0)
                {
                    var index = Random.Range(0, FootstepAudioClips.Length);
                    AudioSource.PlayClipAtPoint(FootstepAudioClips[index], transform.TransformPoint(_controller.center), FootstepAudioVolume);
                }
            }
        }

        // Animation event on landing: a heavier step for the surface, plus the landing thud (not in water)
        private void OnLand(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                // land with a heavier step on whatever you came down on (a splash in the water)
                var surface = DonkaPhiPisa.Sound.Footsteps.Under(transform.position);
                AudioClip clip = DonkaPhiPisa.Sound.Footsteps.Clip(surface);
                if (clip != null)
                    DonkaPhiPisa.Sound.Footsteps.PlayAt(clip, transform.position, FootstepAudioVolume * 1.4f, pitch: 0.85f, pitchSpread: 0.03f);
                if (clip == null || surface != DonkaPhiPisa.Sound.Footsteps.Surface.Water)
                    AudioSource.PlayClipAtPoint(LandingAudioClip, transform.TransformPoint(_controller.center), FootstepAudioVolume * (clip != null ? 0.5f : 1f));
            }
        }

        private float? _cameraHeightOverride;

        /// <summary>Eye height (local to this object) when standing. Set by PlayerModelSelector to match the body you're wearing.</summary>
        public void SetStandingCameraHeight(float height)
        {
            _cameraHeightOverride = height;
            _standingCameraPosition.y = height;
            if (CinemachineCameraTarget != null && !IsCrouching)
            {
                Vector3 p = CinemachineCameraTarget.transform.localPosition;
                p.y = height;
                CinemachineCameraTarget.transform.localPosition = p;
            }
        }

        // Used by RespawnPlayer
        public void ResetCameraRotation(float targetYaw)
        {
            transform.rotation = Quaternion.Euler(0f, targetYaw, 0f);
            _cameraPitch = 0f;
            CinemachineCameraTarget.transform.localRotation = Quaternion.identity;
        }

        // Used by RespawnPlayer
        public void ResetVerticalVelocity()
        {
            _verticalVelocity = 0f;
        }
    }
}
