using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;

namespace DonkaPhiPisa.CameraEffects
{
    /// <summary>
    /// First-person head bob for the local player (issues #19 and #20).
    /// Lives on the "PlayerFollowCamera" object (the CinemachineCamera) inside PlayerRobot.
    /// It stacks on top of the existing handheld noise, so it doesn't fight the first-person look or crouch code.
    ///
    /// The bob follows how fast you're actually moving: slow and gentle when crouching,
    /// steady when walking, heavier and faster when sprinting, and it settles when you stop or jump.
    /// Landing from a jump or fall dips the camera.
    ///
    /// Purely visual and only runs for the local player, so nothing here is networked.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Head Bob")]
    public class HeadBob : CinemachineExtension
    {
        /// <summary>Multiplies the whole effect. Hook this up to a "head bob" setting later (0 = off).</summary>
        public static float GlobalScale = 1f;

        [Header("Bob")]
        [Tooltip("Footsteps per metre travelled. Higher = quicker steps.")]
        public float stepsPerMetre = 0.9f;

        [Tooltip("How far the head moves up and down (metres) at walking speed.")]
        public float verticalAmount = 0.035f;

        [Tooltip("How far the head sways side to side (metres) at walking speed.")]
        public float sideAmount = 0.025f;

        [Tooltip("How much the head tilts side to side (degrees) at walking speed.")]
        public float rollAmount = 0.6f;

        [Tooltip("How much the head nods (degrees) at walking speed.")]
        public float pitchAmount = 0.4f;

        [Tooltip("Bob size when sprinting compared to walking. 1.15 = 15% bigger.")]
        public float sprintMultiplier = 1.15f;

        [Tooltip("Slows the step rhythm when sprinting so it isn't frantic. 1 = steps match your speed exactly.")]
        [Range(0.3f, 1f)] public float sprintStepRate = 0.7f;

        [Tooltip("Bob size when crouching compared to walking.")]
        public float crouchMultiplier = 0.6f;

        [Tooltip("How quickly the bob fades in when you start moving and settles when you stop.")]
        public float blendSpeed = 6f;

        [Header("Landing")]
        [Tooltip("How far the camera dips (metres) when landing from a jump or fall.")]
        public float landingDip = 0.08f;

        [Tooltip("How quickly the camera recovers from a landing dip.")]
        public float landingRecovery = 8f;

        private FirstPersonController _controller;
        private CharacterController _characterController;
        private bool _isLocal;

        private float _phase;          // where we are in the step cycle, in steps
        private float _strength;       // 0 when standing still / airborne, ~1 when walking
        private float _landingOffset;  // current downward dip from landing
        private float _landingVelocity;
        private float _lastFallSpeed;  // vertical speed last frame, so harder landings dip further
        private bool _wasGrounded = true;

        // computed in Update, applied in the Cinemachine pipeline
        private Vector3 _positionOffset;
        private Quaternion _rotationOffset = Quaternion.identity;

        private void Start()
        {
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _isLocal = root == null || root.isLocalPlayer;   // no NetworkIdentity = offline testing
            if (!_isLocal) return;

            Transform searchRoot = root != null ? root.transform : transform.root;
            _controller = searchRoot.GetComponentInChildren<FirstPersonController>();
            if (_controller != null) _characterController = _controller.GetComponent<CharacterController>();
            else Debug.LogWarning("[HeadBob] No FirstPersonController found on this player, so the head won't bob.");
        }

        /// <summary>
        /// Local player only: works out this frame's bob and landing dip from how fast you're moving.
        /// The offsets are stored here and applied to the camera in <see cref="PostPipelineStageCallback"/>.
        /// </summary>
        private void Update()
        {
            if (!_isLocal || _characterController == null) return;

            float dt = Time.deltaTime;
            Vector3 velocity = _characterController.velocity;
            float speed = new Vector3(velocity.x, 0f, velocity.z).magnitude;
            bool grounded = _controller.Grounded;

            // walking speed = 1, sprinting ≈ sprintMultiplier, crouching = crouchMultiplier
            float target = 0f;
            float sprintT = Mathf.InverseLerp(_controller.MoveSpeed, _controller.SprintSpeed, speed);
            if (grounded && speed > 0.1f && _controller.enabled)
            {
                target = Mathf.Lerp(1f, sprintMultiplier, sprintT);
                if (_controller.IsCrouching) target *= crouchMultiplier;
            }
            _strength = Mathf.Lerp(_strength, target, 1f - Mathf.Exp(-blendSpeed * dt));

            // the step cycle advances with distance walked, so steps speed up naturally when sprinting
            if (grounded) _phase += speed * stepsPerMetre * Mathf.Lerp(1f, sprintStepRate, sprintT) * dt;

            // one up-down per step; one side-to-side sway per two steps (left foot, right foot)
            float stepAngle = _phase * Mathf.PI * 2f;
            float up = -Mathf.Abs(Mathf.Sin(stepAngle * 0.5f)) * 2f + 1f;   // dips on each footfall
            float side = Mathf.Sin(stepAngle * 0.5f);

            // landing: a quick spring that dips the camera and pulls it back (peak dip ≈ landingDip on a hard landing)
            if (grounded && !_wasGrounded)
                _landingVelocity -= landingDip * landingRecovery * 2.718f * Mathf.Clamp01(-_lastFallSpeed / 8f + 0.25f);
            _wasGrounded = grounded;
            _lastFallSpeed = grounded ? 0f : velocity.y;
            _landingVelocity += (-_landingOffset * landingRecovery * landingRecovery - 2f * landingRecovery * _landingVelocity) * dt;
            _landingOffset += _landingVelocity * dt;

            float s = _strength * GlobalScale;
            _positionOffset = new Vector3(side * sideAmount * s, up * verticalAmount * s + _landingOffset * GlobalScale, 0f);
            _rotationOffset = Quaternion.Euler(-up * pitchAmount * s, 0f, -side * rollAmount * s);
        }

        /// <summary>Local player only: adds the bob worked out in Update to the camera after Cinemachine's noise stage.</summary>
        protected override void PostPipelineStageCallback(
            CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (!_isLocal || stage != CinemachineCore.Stage.Noise) return;

            // offsets are in the camera's own space so "side" is always left/right of where you look
            state.PositionCorrection += state.GetCorrectedOrientation() * _positionOffset;
            state.OrientationCorrection = state.OrientationCorrection * _rotationOffset;
        }
    }
}
