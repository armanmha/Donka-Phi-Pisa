using DonkaPhiPisa.Consumables;
using Mirror;
using Unity.Cinemachine;
using UnityEngine;

namespace DonkaPhiPisa.CameraEffects
{
    /// <summary>
    /// Drunk camera sway for the local player. Lives on "PlayerFollowCamera" next to HeadBob and stacks on top of it.
    /// Slowly rolls, tilts and drifts the view and makes the field of view breathe, scaled by DrunkEffects.LocalLevel.
    /// Purely visual, local only, nothing networked.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Drunk Camera Sway")]
    public class DrunkCameraSway : CinemachineExtension
    {
        [Tooltip("Max head tilt side to side (degrees) when fully drunk.")]
        public float maxRoll = 7f;

        [Tooltip("Max nodding up/down (degrees) when fully drunk.")]
        public float maxPitch = 2.5f;

        [Tooltip("Max looking left/right on its own (degrees) when fully drunk.")]
        public float maxYaw = 3f;

        [Tooltip("Max head drift (metres) when fully drunk.")]
        public float maxDrift = 0.05f;

        [Tooltip("Max field-of-view change (degrees) when fully drunk.")]
        public float maxFovPulse = 5f;

        [Tooltip("Overall speed of the sway. Lower = slower, heavier.")]
        public float swaySpeed = 0.6f;

        private bool _isLocal;

        private void Start()
        {
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _isLocal = root == null || root.isLocalPlayer;
        }

        /// <summary>
        /// Local player only: after Cinemachine's noise stage, adds the slow Perlin roll/tilt/drift and the breathing FOV,
        /// all scaled by how drunk you are. Does nothing when sober.
        /// </summary>
        protected override void PostPipelineStageCallback(
            CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (!_isLocal || stage != CinemachineCore.Stage.Noise) return;

            float L = DrunkEffects.LocalLevel;
            if (L <= 0.0001f) return;

            float t = Time.time * swaySpeed;
            float roll  = (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f * maxRoll * L;
            float pitch = (Mathf.PerlinNoise(t * 0.8f, 5.3f) - 0.5f) * 2f * maxPitch * L;
            float yaw   = (Mathf.PerlinNoise(t * 0.7f, 9.7f) - 0.5f) * 2f * maxYaw * L;

            Vector3 drift = new Vector3(
                (Mathf.PerlinNoise(t * 0.9f, 13.1f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(t * 0.6f, 17.9f) - 0.5f) * 2f, 0f) * (maxDrift * L);

            state.PositionCorrection += state.GetCorrectedOrientation() * drift;
            state.OrientationCorrection = state.OrientationCorrection * Quaternion.Euler(pitch, yaw, roll);

            LensSettings lens = state.Lens;
            lens.FieldOfView += Mathf.Sin(Time.time * 1.1f) * maxFovPulse * L;
            state.Lens = lens;
        }
    }
}
