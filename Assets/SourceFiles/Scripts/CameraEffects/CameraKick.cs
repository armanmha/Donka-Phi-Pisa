using Mirror;
using Unity.Cinemachine;
using UnityEngine;

namespace DonkaPhiPisa.CameraEffects
{
    /// <summary>
    /// One-off camera jolts for the local player (a slap, a hit, an explosion...). Lives on "PlayerFollowCamera".
    /// Call <see cref="Kick"/> with how far to snap the view; it springs back on its own with a little wobble.
    /// Stacks with HeadBob / DrunkCameraSway / PantsWaddleCamera. Purely visual, local only.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Camera Kick")]
    public class CameraKick : CinemachineExtension
    {
        [Tooltip("How hard it springs back. Higher = snappier.")]
        public float stiffness = 140f;
        [Tooltip("How quickly the wobble dies out. Lower = more wobble.")]
        public float damping = 14f;

        private static Vector3 _offset, _velocity; // pitch, yaw, roll in degrees
        private bool _isLocal;

        /// <summary>Snap the local player's view by these angles (x = pitch down, y = yaw right, z = roll left).</summary>
        public static void Kick(Vector3 degrees) => _offset += degrees;

        private void Start()
        {
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _isLocal = root == null || root.isLocalPlayer;
        }

        private void Update()
        {
            if (!_isLocal) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _velocity += (-stiffness * _offset - damping * _velocity) * dt;
            _offset += _velocity * dt;
            if (_offset.sqrMagnitude < 0.0001f && _velocity.sqrMagnitude < 0.0001f) _offset = _velocity = Vector3.zero;
        }

        protected override void PostPipelineStageCallback(
            CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (!_isLocal || stage != CinemachineCore.Stage.Noise || _offset == Vector3.zero) return;
            state.OrientationCorrection = state.OrientationCorrection * Quaternion.Euler(_offset);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _offset = _velocity = Vector3.zero;
    }
}
