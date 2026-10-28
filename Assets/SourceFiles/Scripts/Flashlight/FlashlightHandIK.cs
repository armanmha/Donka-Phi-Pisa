using UnityEngine;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// Puts the player's right hand on their flashlight, so other players (and your own shadow) see the arm
    /// actually holding it, instead of a flashlight floating in front of a body with its arms down.
    ///
    /// Uses Unity's humanoid IK: the shoulder, elbow and wrist bend themselves to reach wherever PlayerFlashlight
    /// puts the flashlight, so the arm follows looking up/down and the raise/lower motion, on every player model.
    /// IK only moves the arm, so the fingers are curled separately afterwards to close around the handle.
    /// Lives on "Robot" next to the Animator and PlayerFlashlight.
    /// Needs "IK Pass" ticked on the Animator controller's Base Layer, or Unity never calls OnAnimatorIK.
    /// </summary>
    [RequireComponent(typeof(Animator), typeof(PlayerFlashlight))]
    [AddComponentMenu("Donka Phi Pisa/Flashlight Hand IK")]
    public class FlashlightHandIK : MonoBehaviour
    {
        [Header("Hand")]
        [Tooltip("Where the wrist sits relative to the flashlight's handle: right, up, back/forward along the flashlight (metres). " +
                 "Tweak in Play mode until the handle sits in the palm.")]
        public Vector3 gripOffset = new Vector3(0.03f, -0.01f, -0.08f);

        [Tooltip("Turns the hand around the flashlight's own axes (degrees): x tips the fingers up/down, " +
                 "y swings them left/right, z rolls the hand around the flashlight. Tweak in Play mode until the palm wraps the handle.")]
        public Vector3 handRotationOffset = new Vector3(90f, 0f, 0f);

        [Tooltip("Where the elbow points, relative to the shoulder: right, up, forward (metres). Out and down looks natural.")]
        public Vector3 elbowHint = new Vector3(0.3f, -0.35f, -0.1f);

        [Tooltip("How much the wrist turns to match the flashlight. 0 = the arm only reaches for it.")]
        [Range(0f, 1f)] public float rotationWeight = 1f;

        [Header("Fingers")]
        [Tooltip("How far each finger joint bends to close around the handle (degrees). " +
                 "If the fingers bend backwards, make it negative.")]
        [Range(-90f, 90f)] public float fingerCurl = 45f;

        [Tooltip("How far the thumb joints bend (degrees). Negative bends the other way.")]
        [Range(-90f, 90f)] public float thumbCurl = 20f;

        // a right hand in Unity's humanoid rest pose points out sideways (+X) with the palm down;
        // this turns it to point along the flashlight
        private static readonly Quaternion HandToGrip = Quaternion.AngleAxis(-90f, Vector3.forward) * Quaternion.AngleAxis(-90f, Vector3.up);

        private static readonly HumanBodyBones[] Fingers =
        {
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
        };

        private static readonly HumanBodyBones[] Thumb =
        {
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
        };

        private Animator _animator;
        private PlayerFlashlight _flashlight;
        private float _weight; // how much the hand is on the flashlight this frame, 0..1
        private bool _warnedNoFingers;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _flashlight = GetComponent<PlayerFlashlight>();
        }

        private void OnAnimatorIK(int layerIndex)
        {
            Transform held = _flashlight.HeldRig;

            // the hand eases onto the flashlight as it comes up, and lets go as it's lowered
            _weight = held != null && held.gameObject.activeInHierarchy ? Mathf.SmoothStep(0f, 1f, _flashlight.RaiseAmount) : 0f;
            _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, _weight);
            _animator.SetIKRotationWeight(AvatarIKGoal.RightHand, _weight * rotationWeight);
            _animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, _weight);
            if (_weight <= 0f) return;

            _animator.SetIKPosition(AvatarIKGoal.RightHand, held.TransformPoint(gripOffset));
            _animator.SetIKRotation(AvatarIKGoal.RightHand, held.rotation * Quaternion.Euler(handRotationOffset) * HandToGrip);

            // looked up every frame because the bones change when PlayerModelSelector swaps the model
            Transform shoulder = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (shoulder != null)
                _animator.SetIKHintPosition(AvatarIKHint.RightElbow, shoulder.position + transform.TransformDirection(elbowHint));
        }

        // after the animation and IK have posed the hand, close the fingers around the handle
        private void LateUpdate()
        {
            if (_weight <= 0f || !_animator.isHuman) return;

            Transform index = _animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            Transform little = _animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            if (index == null || little == null)
            {
                // a model rigged without fingers, or its avatar doesn't map them
                if (!_warnedNoFingers) Debug.LogWarning($"FlashlightHandIK: {_animator.avatar?.name} has no right-hand finger bones mapped, so the fingers can't curl. " +
                                                         "Check the FBX's Rig > Configure > Right Hand.", this);
                _warnedNoFingers = true;
                return;
            }

            // every knuckle bends around the line across the hand (little finger -> index finger),
            // and rotating around that same line keeps it valid for the joints further down each finger
            Vector3 across = (index.position - little.position).normalized;
            Curl(Fingers, across, fingerCurl * _weight);
            Curl(Thumb, across, thumbCurl * _weight);
        }

        private void Curl(HumanBodyBones[] bones, Vector3 axis, float degrees)
        {
            Quaternion bend = Quaternion.AngleAxis(degrees, axis);
            foreach (HumanBodyBones bone in bones)
            {
                Transform t = _animator.GetBoneTransform(bone);
                if (t != null) t.rotation = bend * t.rotation;
            }
        }
    }
}
