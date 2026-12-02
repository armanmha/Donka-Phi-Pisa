using StarterAssets;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// What everyone else sees when a player raises their flashlight: the right arm comes up into an
    /// overhand hold beside the head, and a flashlight sits gripped in the fist, pointing where they look.
    ///
    /// The flashlight is locked to the hand; the arm does the moving. (Your own first-person flashlight
    /// from PlayerFlashlight is untouched: you still see that one, and nobody else does.)
    ///
    /// The arm is posed with a small two-bone solve on the humanoid bones, so it works on every player
    /// model, then the fingers and thumb close around the handle.
    /// Lives on "Robot" next to the Animator and PlayerFlashlight. Tweak the numbers in Play mode.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after the Animator and PlayerFlashlight have posed things this frame
    [RequireComponent(typeof(Animator), typeof(PlayerFlashlight))]
    [AddComponentMenu("Donka Phi Pisa/Flashlight Hand IK")]
    public class FlashlightHandIK : MonoBehaviour
    {
        [Header("Pose")]
        [Tooltip("Where the flashlight's handle is held, relative to the eyes: right, up, forward (metres, for a normal-sized player). " +
                 "Around jaw height lets the elbow tuck in; higher forces the elbow out to the side.")]
        public Vector3 holdOffset = new Vector3(0.15f, -0.07f, 0.17f);

        [Tooltip("How much the hand rises and falls as you look up and down. The wrist tilts the rest of the way. " +
                 "1 = the whole arm swings with your look; 0 = the hand stays put and only the wrist aims.")]
        [Range(0f, 1f)] public float pitchFollow = 0.5f;

        [Tooltip("Which way the elbow points from the shoulder: right, up, forward. " +
                 "Down and a little forward keeps it tucked in; more 'right' pushes it out into a chicken wing.")]
        public Vector3 elbowDirection = new Vector3(0.12f, -1f, 0.2f);

        [Tooltip("Draw the targets in the Scene view while playing (select Robot): " +
                 "yellow = flashlight hold point, cyan = wrist target, magenta = where the elbow is pushed, green = elbow.")]
        public bool showDebug = true;

        [Tooltip("Rolls the hand around the flashlight (degrees). 0 = knuckles on top, forearm coming up from underneath.")]
        [Range(-180f, 180f)] public float handRoll = 0f;

        [Tooltip("How quickly the arm follows where you look. Lower = smoother and lazier.")]
        [Min(1f)] public float followSpeed = 16f;

        [Header("Grip")]
        [Tooltip("Where across the palm the handle sits: 0 = at the wrist, 1 = at the knuckles. " +
                 "Around 0.9 puts it under the base of the fingers, where they can wrap it.")]
        [Range(0f, 1.5f)] public float gripAlongPalm = 0.9f;

        [Tooltip("How far in front of the palm the handle's centre sits (metres): its radius plus the palm's thickness.")]
        public float gripDepth = 0.035f;

        [Tooltip("Slides the flashlight through the fist (metres). Positive = more of it sticks out the front.")]
        public float gripSlide = 0f;

        [Tooltip("On: overhand 'ice-pick' hold, lens out of the little-finger side, palm facing the head. " +
                 "Off: lens out of the thumb side, palm facing away from the head.")]
        public bool reverseGrip = true;

        [Header("Fingers")]
        [Tooltip("Radius of the flashlight's handle (metres). Each finger joint bends around the flashlight until it touches this.")]
        [Min(0.005f)] public float handleRadius = 0.017f; // measured from Flashlight.glb at the prefab's 0.1 scale

        [Tooltip("How far the finger bones stay off the handle's surface (metres): about half a finger's thickness. " +
                 "Bigger = a looser grip, smaller = fingers sink into the handle.")]
        [Min(0f)] public float fingerThickness = 0.009f;

        [Tooltip("The most any one finger joint will bend (degrees), in case it never reaches the handle.")]
        [Range(0f, 120f)] public float maxFingerBend = 100f;

        [Tooltip("The most any one thumb joint will bend (degrees).")]
        [Range(0f, 120f)] public float maxThumbBend = 80f;

        private static readonly HumanBodyBones[][] FingerChains =
        {
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };

        private static readonly HumanBodyBones[] ThumbChain =
        {
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
        };

        // a typical arm (shoulder to wrist) on a 1.8 m player; offsets scale with the actual arm
        private const float ReferenceArmLength = 0.53f;

        private Animator _animator;
        private PlayerFlashlight _flashlight;
        private FirstPersonController _controller;
        private Transform _held;        // the flashlight in the hand
        private Transform _beam;        // the light, moved to the hand's flashlight on other players' copies
        private Quaternion _aim;
        private bool _aimStarted;
        private bool _warnedNoFingers;
        private readonly Transform[] _chain = new Transform[4]; // a finger's joints, then its tip end bone
        private readonly Transform[] _gripJoints = new Transform[15];    // 4 fingers + thumb, 3 joints each
        private readonly Quaternion[] _gripLocal = new Quaternion[15];  // the solved grip, held every frame
        private readonly Quaternion[] _animatedLocal = new Quaternion[15];
        private bool _gripSolved;
        private int _gripKey;
        private Avatar _gripAvatar; // the model the grip was solved for
        private Vector3 _debugHold, _debugWrist, _debugHint, _debugElbow, _debugShoulder;
        private bool _debugValid;

        private void OnDrawGizmosSelected()
        {
            if (!showDebug || !_debugValid || !Application.isPlaying) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(_debugHold, 0.025f);
            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(_debugWrist, 0.02f);
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(_debugHint, 0.02f);
            Gizmos.DrawLine(_debugShoulder, _debugHint);
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(_debugElbow, 0.02f);
            Gizmos.DrawLine(_debugShoulder, _debugElbow);
            Gizmos.DrawLine(_debugElbow, _debugWrist);
        }

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _flashlight = GetComponent<PlayerFlashlight>();
            _controller = GetComponent<FirstPersonController>();
        }

        /// <summary>
        /// Every game, after the Animator: as the flashlight comes up, eases the right arm into the hold beside the head,
        /// puts the flashlight in the fist, closes the fingers round it and (on other players) moves the beam there.
        /// </summary>
        private void LateUpdate()
        {
            Transform rig = _flashlight.HeldRig;
            if (rig == null || _flashlight.Eyes == null) return;
            if (_held == null) CreateHeldFlashlight(rig);

            float weight = rig.gameObject.activeInHierarchy ? Mathf.SmoothStep(0f, 1f, _flashlight.RaiseAmount) : 0f;
            Transform upper = Bone(HumanBodyBones.RightUpperArm);
            Transform lower = Bone(HumanBodyBones.RightLowerArm);
            Transform hand = Bone(HumanBodyBones.RightHand);

            bool show = weight > 0f && _animator.isHuman && upper != null && lower != null && hand != null;
            if (_held.gameObject.activeSelf != show) _held.gameObject.SetActive(show);
            if (!show)
            {
                _aimStarted = false;
                return;
            }

            float scale = (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position)) / ReferenceArmLength;

            // the arm follows where you look, smoothed so it moves like an arm rather than snapping
            Quaternion aim = _flashlight.Aim;
            _aim = _aimStarted ? Quaternion.Slerp(_aim, aim, 1f - Mathf.Exp(-followSpeed * Time.deltaTime)) : aim;
            _aimStarted = true;

            // how the flashlight sits in the fist, in the hand bone's own frame (the same for every frame)
            HandFrame(hand, lower, out Vector3 knuckles, out Vector3 palm, out Vector3 thumbSide, out float palmLength);
            Quaternion flashlightInHand = Quaternion.LookRotation(reverseGrip ? -thumbSide : thumbSide, knuckles);
            Vector3 gripInHand = knuckles * (palmLength * gripAlongPalm) + palm * (gripDepth * scale) + thumbSide * (reverseGrip ? -gripSlide : gripSlide) * scale;

            // where the flashlight should be, and so where the hand has to be
            Quaternion flashlightRotation = _aim * Quaternion.AngleAxis(handRoll, Vector3.forward);
            Quaternion handRotation = flashlightRotation * Quaternion.Inverse(flashlightInHand);

            // the hand only partly rises/falls with the look; the wrist aims the rest
            Quaternion lookFromBody = Quaternion.Inverse(transform.rotation) * _aim;
            float pitch = Mathf.DeltaAngle(0f, lookFromBody.eulerAngles.x);
            Quaternion holdFrame = transform.rotation * Quaternion.Euler(pitch * pitchFollow, 0f, 0f);

            Vector3 holdPoint = _flashlight.Eyes.position + holdFrame * (holdOffset * scale);
            Vector3 wrist = holdPoint - handRotation * gripInHand;
            Vector3 elbowHint = upper.position + transform.rotation * (elbowDirection.normalized * 0.3f * scale);
            _debugHold = holdPoint;
            _debugWrist = wrist;
            _debugHint = elbowHint;

            Quaternion upperAnimated = upper.rotation, lowerAnimated = lower.rotation, handAnimated = hand.rotation;

            SolveArm(upper, lower, hand, wrist, elbowHint);

            // share the wrist's twist with the forearm, so the wrist doesn't wring like a towel
            Vector3 forearm = (hand.position - lower.position).normalized;
            Quaternion twist = TwistAround(handRotation * Quaternion.Inverse(hand.rotation), forearm);
            lower.rotation = Quaternion.Slerp(Quaternion.identity, twist, 0.5f) * lower.rotation;
            hand.rotation = handRotation;

            // ease from the animation into the hold as the flashlight comes up
            if (weight < 1f)
            {
                Quaternion upperSolved = upper.rotation, lowerSolved = lower.rotation, handSolved = hand.rotation;
                upper.rotation = Quaternion.Slerp(upperAnimated, upperSolved, weight);
                lower.rotation = Quaternion.Slerp(lowerAnimated, lowerSolved, weight);
                hand.rotation = Quaternion.Slerp(handAnimated, handSolved, weight);
            }

            _debugElbow = lower.position;
            _debugShoulder = upper.position;
            _debugValid = true;

            // the flashlight rides in the hand, and the fingers wrap around it
            _held.SetPositionAndRotation(hand.position + hand.rotation * gripInHand, hand.rotation * flashlightInHand);
            ApplyGrip(_held.position, _held.forward, hand.rotation * palm, hand.rotation * knuckles, weight);

            // on other players' copies the beam comes out of the flashlight in the hand
            if (_beam != null)
                _beam.SetPositionAndRotation(_held.position + _held.forward * _flashlight.beamStart, _held.rotation);
        }

        private Transform Bone(HumanBodyBones bone) => _animator.isHuman ? _animator.GetBoneTransform(bone) : null;

        /// <summary>
        /// Copies PlayerFlashlight's model into a hand-held one (no colliders, shadow-only on your own player). On other
        /// players it also hides the first-person one at the eyes and takes over its beam.
        /// </summary>
        private void CreateHeldFlashlight(Transform rig)
        {
            // copy the model PlayerFlashlight built (its first child that isn't the beam)
            Transform source = null;
            foreach (Transform child in rig)
                if (child.GetComponent<Light>() == null) { source = child; break; }

            _held = source != null ? Instantiate(source.gameObject, transform).transform : new GameObject().transform;
            _held.SetParent(transform, false);
            _held.name = "Flashlight In Hand";
            foreach (Collider c in _held.GetComponentsInChildren<Collider>(true)) Destroy(c);

            bool mine = _flashlight.isLocalPlayer;
            bool hideFromMe = mine && _controller != null && _controller.HideOwnBody;
            foreach (Renderer r in _held.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = hideFromMe ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On; // like the rest of your body

            if (!mine)
            {
                // other players see the one in the hand, not the first-person one floating at the eyes
                foreach (Renderer r in rig.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                Light light = rig.GetComponentInChildren<Light>(true);
                if (light != null) _beam = light.transform;
            }
            _held.gameObject.SetActive(false);
        }

        /// <summary>
        /// The hand's directions in the hand bone's own frame: wrist-to-knuckles, out of the palm,
        /// and towards the thumb side. Worked out from where the knuckles are, so it suits any rig.
        /// </summary>
        private void HandFrame(Transform hand, Transform lower, out Vector3 knuckles, out Vector3 palm, out Vector3 thumbSide, out float palmLength)
        {
            Quaternion toHand = Quaternion.Inverse(hand.rotation);
            Transform middle = Bone(HumanBodyBones.RightMiddleProximal);
            Transform index = Bone(HumanBodyBones.RightIndexProximal);
            Transform little = Bone(HumanBodyBones.RightLittleProximal);

            if (middle != null && index != null && little != null)
            {
                Vector3 toKnuckles = middle.position - hand.position;
                palmLength = toKnuckles.magnitude;
                knuckles = (toHand * toKnuckles).normalized;
                Vector3 across = toHand * (index.position - little.position);
                palm = Vector3.Cross(knuckles, across).normalized; // right hand: wrist-to-knuckles x little-to-index = out of the palm
                thumbSide = Vector3.Cross(palm, knuckles);
                return;
            }

            // a model without finger bones: carry on along the forearm and guess the rest
            if (!_warnedNoFingers)
            {
                Debug.LogWarning($"FlashlightHandIK: {_animator.avatar?.name} has no right-hand finger bones mapped, so the grip is a guess " +
                                 "and the fingers can't close. Check the FBX's Rig > Configure > Right Hand.", this);
                _warnedNoFingers = true;
            }
            palmLength = 0.09f;
            knuckles = (toHand * (hand.position - lower.position)).normalized;
            palm = Vector3.Cross(knuckles, toHand * transform.forward).normalized;
            if (palm.sqrMagnitude < 0.5f) palm = Vector3.Cross(knuckles, Vector3.up).normalized;
            thumbSide = Vector3.Cross(palm, knuckles);
        }

        /// <summary>Bends shoulder and elbow so the wrist reaches the target, with the elbow towards the hint.</summary>
        internal static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 hint)
        {
            Vector3 shoulder = upper.position;
            float upperLength = Vector3.Distance(shoulder, lower.position);
            float lowerLength = Vector3.Distance(lower.position, hand.position);

            Vector3 toTarget = target - shoulder;
            Vector3 direction = toTarget.sqrMagnitude > 1e-8f ? toTarget.normalized : upper.forward;
            float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(upperLength - lowerLength) + 1e-4f, upperLength + lowerLength - 1e-4f);
            target = shoulder + direction * distance; // out of reach: stretch towards it instead

            // the elbow sits on a circle around the shoulder-to-wrist line; pick the point nearest the hint
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float outward = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 side = Vector3.ProjectOnPlane(hint - shoulder, direction);
            if (side.sqrMagnitude < 1e-8f) side = Vector3.ProjectOnPlane(lower.position - shoulder, direction);
            Vector3 elbow = shoulder + direction * along + side.normalized * outward;

            // upper arm points at the elbow
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;

            // turn the upper arm about itself so the elbow bends like a hinge towards the target
            Vector3 axis = (elbow - shoulder).normalized;
            Vector3 current = Vector3.ProjectOnPlane(hand.position - lower.position, axis);
            Vector3 wanted = Vector3.ProjectOnPlane(target - elbow, axis);
            if (current.sqrMagnitude > 1e-8f && wanted.sqrMagnitude > 1e-8f)
                upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(current, wanted, axis), axis) * upper.rotation;

            // forearm points at the wrist target
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
        }

        /// <summary>The part of rotation q that spins around the axis.</summary>
        private static Quaternion TwistAround(Quaternion q, Vector3 axis)
        {
            Vector3 spin = Vector3.Project(new Vector3(q.x, q.y, q.z), axis);
            float length = Mathf.Sqrt(spin.sqrMagnitude + q.w * q.w);
            return length < 1e-6f ? Quaternion.identity : new Quaternion(spin.x / length, spin.y / length, spin.z / length, q.w / length);
        }

        /// <summary>
        /// The flashlight never moves inside the hand, so the grip is worked out once (when the flashlight is fully
        /// up) and then held exactly, every frame. Re-solving every frame made the fingers twitch: tiny wobbles in
        /// the arm flipped joints near the handle's surface between touching and not.
        /// It's worked out again only if a grip setting or the player model changes.
        /// </summary>
        private void ApplyGrip(Vector3 handleCentre, Vector3 handleAxis, Vector3 palmWorld, Vector3 knucklesWorld, float weight)
        {
            // this frame's finger pose from the animation, to ease in from while the flashlight comes up
            int count = CollectFingerJoints();
            for (int i = 0; i < count; i++) _animatedLocal[i] = _gripJoints[i].localRotation;

            int key = GripKey();
            if (!_gripSolved || key != _gripKey || _gripAvatar != _animator.avatar)
            {
                if (weight < 1f) return; // wait until it's fully raised, then solve once
                SolveGrip(handleCentre, handleAxis, palmWorld, knucklesWorld);
                for (int i = 0; i < count; i++) _gripLocal[i] = _gripJoints[i].localRotation;
                _gripSolved = true;
                _gripKey = key;
                _gripAvatar = _animator.avatar;
            }

            for (int i = 0; i < count; i++)
                _gripJoints[i].localRotation = Quaternion.Slerp(_animatedLocal[i], _gripLocal[i], weight);
        }

        /// <summary>Curls each finger round the handle towards the palm, and the thumb round the other way to hook over it.</summary>
        private void SolveGrip(Vector3 handleCentre, Vector3 handleAxis, Vector3 palmWorld, Vector3 knucklesWorld)
        {
            float touch = handleRadius + fingerThickness;

            // which way round the handle the fingers close (towards the palm)...
            float fingers = Vector3.Dot(Vector3.Cross(handleAxis, knucklesWorld), palmWorld) >= 0f ? 1f : -1f;
            foreach (HumanBodyBones[] chain in FingerChains)
                Wrap(chain, handleCentre, handleAxis, fingers, touch, maxFingerBend);

            // ...and the thumb goes round the other way, hooking over from the opposite side
            Wrap(ThumbChain, handleCentre, handleAxis, -fingers, touch, maxThumbBend);
        }

        // every finger and thumb joint, in a fixed order, so their solved poses can be kept and reapplied
        private int CollectFingerJoints()
        {
            int count = 0;
            foreach (HumanBodyBones[] chain in FingerChains) count = AddChain(chain, count);
            return AddChain(ThumbChain, count);
        }

        private int AddChain(HumanBodyBones[] chain, int count)
        {
            int joints = ResolveChain(chain);
            for (int i = 0; i < joints && count < _gripJoints.Length; i++) _gripJoints[count++] = _chain[i];
            return count;
        }

        // changes whenever something that shapes the grip changes, so it gets worked out again
        private int GripKey()
        {
            unchecked
            {
                int h = handleRadius.GetHashCode();
                h = h * 31 + fingerThickness.GetHashCode();
                h = h * 31 + maxFingerBend.GetHashCode();
                h = h * 31 + maxThumbBend.GetHashCode();
                h = h * 31 + gripAlongPalm.GetHashCode();
                h = h * 31 + gripDepth.GetHashCode();
                h = h * 31 + gripSlide.GetHashCode();
                h = h * 31 + reverseGrip.GetHashCode();
                return h;
            }
        }

        // Knuckle first, then middle joint, then tip: each bends around a line parallel to the flashlight
        // (so the finger curls around it rather than into a ball) until the next joint touches the handle.
        private void Wrap(HumanBodyBones[] chain, Vector3 handleCentre, Vector3 handleAxis, float sense, float touch, float maxBend)
        {
            int count = ResolveChain(chain);
            for (int i = 0; i < count; i++)
            {
                Transform joint = _chain[i];
                Vector3 next;
                if (i + 1 < count) next = _chain[i + 1].position;
                else if (_chain[count] != null) next = _chain[count].position;             // the fingertip's end bone
                else if (i > 0) next = joint.position + (joint.position - _chain[i - 1].position) * 0.9f; // guess the tip
                else break;

                float angle = BendToTouch(joint.position, next, handleCentre, handleAxis, sense, touch, maxBend);
                joint.rotation = Quaternion.AngleAxis(angle, handleAxis) * joint.rotation;
            }
        }

        /// <summary>
        /// Fills _chain with the finger's joints from the avatar, falling back to the bone hierarchy for any joint
        /// the avatar doesn't map, then the end bone past the last joint (or null). Returns how many joints.
        /// </summary>
        private int ResolveChain(HumanBodyBones[] chain)
        {
            int count = 0;
            Transform first = Bone(chain[0]);
            if (first == null) return 0;
            _chain[count++] = first;

            for (int i = 1; i < chain.Length; i++)
            {
                Transform joint = Bone(chain[i]);
                if (joint == null) joint = FirstChild(_chain[count - 1]);
                if (joint == null) break;
                _chain[count++] = joint;
            }
            _chain[count] = FirstChild(_chain[count - 1]);
            return count;
        }

        private static Transform FirstChild(Transform t) => t != null && t.childCount > 0 ? t.GetChild(0) : null;

        /// <summary>
        /// How far (degrees, around the flashlight's axis, in the closing direction 'sign') a joint must bend for the
        /// point after it to touch the handle. If it never does, the bend that gets closest.
        /// </summary>
        private static float BendToTouch(Vector3 joint, Vector3 next, Vector3 handleCentre, Vector3 handleAxis, float sign, float touch, float maxBend)
        {

            // already sunk into the handle (e.g. the thumb's base): open back out until it rests on the surface
            if (SegmentDistanceFromAxis(joint, next, handleCentre, handleAxis) < touch)
            {
                for (float a = 2f; a <= maxBend; a += 2f)
                {
                    Vector3 moved = joint + Quaternion.AngleAxis(-a * sign, handleAxis) * (next - joint);
                    if (SegmentDistanceFromAxis(joint, moved, handleCentre, handleAxis) >= touch) return -a * sign;
                }
                return -maxBend * sign;
            }

            float start = DistanceFromAxis(next, handleCentre, handleAxis);
            if (start <= touch) return 0f;

            float best = 0f, bestDistance = start;
            float lastAngle = 0f, lastDistance = start;
            for (float a = 2f; a <= maxBend; a += 2f)
            {
                Vector3 moved = joint + Quaternion.AngleAxis(a * sign, handleAxis) * (next - joint);
                float distance = DistanceFromAxis(moved, handleCentre, handleAxis);
                if (distance <= touch)
                {
                    // the exact angle between the last two steps, so it doesn't jump in 2-degree steps
                    float t = (lastDistance - touch) / Mathf.Max(lastDistance - distance, 1e-6f);
                    return Mathf.Lerp(lastAngle, a, t) * sign;
                }
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = a * sign;
                }
                lastAngle = a;
                lastDistance = distance;
            }
            return best;
        }

        private static float DistanceFromAxis(Vector3 point, Vector3 onAxis, Vector3 axis) => Vector3.Cross(point - onAxis, axis).magnitude;

        /// <summary>The closest any part of the bone from a to b comes to the flashlight's axis.</summary>
        private static float SegmentDistanceFromAxis(Vector3 a, Vector3 b, Vector3 onAxis, Vector3 axis)
        {
            // flatten onto the plane across the flashlight, then it's a point-to-segment distance
            Vector3 pa = Vector3.ProjectOnPlane(a - onAxis, axis);
            Vector3 pb = Vector3.ProjectOnPlane(b - onAxis, axis);
            Vector3 ab = pb - pa;
            float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(-Vector3.Dot(pa, ab) / ab.sqrMagnitude) : 0f;
            return (pa + ab * t).magnitude;
        }

        private void OnDestroy()
        {
            if (_held != null) Destroy(_held.gameObject);
        }
    }
}
