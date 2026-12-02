using DonkaPhiPisa.NPC;
using Mirror;
using Unity.Cinemachine;
using UnityEngine;

namespace DonkaPhiPisa.CameraEffects
{
    /// <summary>
    /// Penguin waddle for the local player while their pants are down (PlayerPants). Lives on "PlayerFollowCamera"
    /// next to HeadBob and DrunkCameraSway and stacks on top of them. Rocks the view left and right in step with
    /// your walking, gently. Purely visual, local only.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Pants Waddle Camera")]
    public class PantsWaddleCamera : CinemachineExtension
    {
        [Tooltip("Head tilt side to side at each step (degrees).")]
        public float roll = 1.2f;
        [Tooltip("Head shift side to side at each step (meters).")]
        public float sideShift = 0.035f;
        [Tooltip("Little up/down bob per step (meters).")]
        public float bob = 0.015f;
        [Tooltip("The view turns slightly toward each step (degrees).")]
        public float yaw = 0.3f;

        private bool _isLocal;

        private void Start()
        {
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _isLocal = root == null || root.isLocalPlayer;
        }

        /// <summary>
        /// Local player only: after Cinemachine's noise stage, rocks the view side to side in time with the waddle steps.
        /// Does nothing while your pants are up (<see cref="PlayerPants.LocalWaddle"/> is 0).
        /// </summary>
        protected override void PostPipelineStageCallback(
            CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (!_isLocal || stage != CinemachineCore.Stage.Noise) return;

            float w = PlayerPants.LocalWaddle;
            if (w <= 0.0001f) return;

            // one cycle = rock onto the left foot, then the right
            float s = Mathf.Sin(PlayerPants.LocalWaddlePhase * Mathf.PI * 2f);
            Vector3 shift = new Vector3(s * sideShift, (Mathf.Abs(s) - 0.5f) * -bob, 0f) * w;

            state.PositionCorrection += state.GetCorrectedOrientation() * shift;
            state.OrientationCorrection = state.OrientationCorrection * Quaternion.Euler(0f, s * yaw * w, -s * roll * w);
        }
    }
}
