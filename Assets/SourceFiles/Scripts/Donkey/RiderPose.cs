using System.Collections.Generic;
using DonkaPhiPisa.Characters;
using Mirror;
using StarterAssets;
using UnityEngine;

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// Sits a player on a donkey, on every screen. Both bodies are measured rather than guessed, so it fits any player
    /// model on any donkey: the rider's thigh thickness sets how high they sit, and the donkey's outline (how wide it
    /// is at each height) sets how far the legs splay so they stay outside it. Body faces the way the donkey faces;
    /// head and chest turn towards where the player is looking; hands rest on the withers (a hand holding the
    /// flashlight is left to the flashlight, which poses it afterwards); the rider's own camera sits at a riding
    /// height. Used by <see cref="RidableDonkey"/>; nothing here is synced, since every computer knows who's riding.
    ///
    /// The player's main Animator re-poses the body every frame, so this runs after it (in LateUpdate) and redoes its
    /// changes each frame; <see cref="BeforeAnimation"/> undoes the turn before the Animator runs.
    /// </summary>
    internal class RiderPose
    {
        /// <summary>Measured leg thickness (radius, metres) per player model, measured once each.</summary>
        private static readonly Dictionary<Transform, Vector2> LegRadii = new Dictionary<Transform, Vector2>();

        private NetworkIdentity _rider;
        private Transform _body;           // "Robot": the part of the player that moves, turned by mouse-look
        private Animator _animator;
        private Transform _model;          // the visible model under Robot
        private Quaternion _modelRestRotation;
        private FirstPersonController _controller;
        private Transform _flashlightInHand;
        private CharacterController _remoteCapsule;
        private bool _remoteCapsuleWasOn;
        private float _thighHeight;        // hip joints above the body's origin (its feet) when standing
        private Vector2 _legRadius;        // x = thigh, y = shin
        private float _spineHeight;
        private bool _hasSpineHeight, _logged;

        /// <summary>False if the rider has no humanoid model to pose (RidableDonkey then just pins the body).</summary>
        public bool Apply(RidableDonkey donkey, NetworkIdentity rider)
        {
            if (rider != _rider) Bind(rider);
            if (_animator == null || !_animator.isHuman || _model == null || _body == null) return false;

            Transform leftThigh = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform rightThigh = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (leftThigh == null || rightThigh == null) return false;
            if (_thighHeight <= 0f)
            {
                // first frame: measured from the rider standing, before anything here moves them
                _thighHeight = Mathf.Max(0.3f, (leftThigh.position.y + rightThigh.position.y) * 0.5f - _body.position.y);
                _legRadius = LegRadius();
            }

            Vector3 forward = Vector3.ProjectOnPlane(donkey.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            // the donkey's spine under the seat, this frame (its height smoothed a little, so the rider rides the gait
            // without the camera jittering), and the top of its back above that
            Vector3 spine = donkey.SpinePoint();
            _spineHeight = _hasSpineHeight ? Mathf.Lerp(_spineHeight, spine.y, 1f - Mathf.Exp(-15f * Time.deltaTime)) : spine.y;
            _hasSpineHeight = true;
            spine.y = _spineHeight;
            Vector3 back = spine + Vector3.up * donkey.BackThickness;

            // 1. seated: the crotch, between the thighs and about a thigh's thickness below the hip joints, on the back
            float hipJoints = back.y + _legRadius.x + donkey.seatGap;
            _body.position = new Vector3(back.x, hipJoints - _thighHeight, back.z);

            // 2. the visible body faces the way the donkey faces (the camera looks wherever the player looks)
            _model.rotation = Quaternion.LookRotation(forward, Vector3.up) * _modelRestRotation;

            // 3. legs astride, kept outside the donkey's outline
            Leg(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, -1f, donkey, spine, forward, right);
            Leg(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 1f, donkey, spine, forward, right);

            // 4. head and chest follow where the player looks, so others can tell (the body stays facing forward)
            float look = Mathf.Clamp(Mathf.DeltaAngle(Quaternion.LookRotation(forward).eulerAngles.y, _body.eulerAngles.y),
                                     -donkey.maxHeadTurn, donkey.maxHeadTurn);
            Turn(HumanBodyBones.Chest, look * 0.25f);
            Turn(HumanBodyBones.Neck, look * 0.3f);
            Turn(HumanBodyBones.Head, look * 0.45f);

            // 5. hands resting on the withers, unless holding something (the flashlight poses its own arm afterwards)
            if (donkey.handsOnDonkey)
            {
                Vector3 withers = donkey.WithersPoint();
                withers.y += _spineHeight - donkey.SpinePoint().y; // follow the smoothed height
                Vector3 rest = Vector3.Lerp(back, withers + Vector3.up * donkey.BackThickness, 0.55f) + Vector3.up * 0.07f;
                Arm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f, rest, forward, right);
                bool rightHandBusy = _flashlightInHand != null && _flashlightInHand.gameObject.activeInHierarchy;
                if (!rightHandBusy)
                    Arm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f, rest, forward, right);
            }

            // 6. the rider's own first-person camera: carried steadily by the donkey (see RidableDonkey.RiderEyePoint),
            // not by the body, which rides the gait's bounce (it's hidden from its own camera anyway, and looks right
            // to everyone else). The camera target goes back to its usual place once they walk again.
            float eyeHeight = spine.y + donkey.eyesAboveSpine; // (for the log below; others' riders have no camera here)
            if (_rider.isLocalPlayer && _controller != null && _controller.CinemachineCameraTarget != null)
            {
                Vector3 eyes = donkey.RiderEyePoint();
                _controller.CinemachineCameraTarget.transform.position = eyes;
                eyeHeight = eyes.y;
            }

            if (!_logged)
            {
                _logged = true;
                Debug.Log($"[Donkey] Rider on: top of the back {back.y - donkey.transform.position.y:0.00} m up, " +
                          $"rider's thighs {_legRadius.x * 2f:0.00} m thick (shins {_legRadius.y * 2f:0.00}), " +
                          $"hip joints {hipJoints - donkey.transform.position.y:0.00} m up, " +
                          $"camera {eyeHeight - donkey.transform.position.y:0.00} m up.");
            }
            return true;
        }

        /// <summary>Before the Animator runs: undo the turn, so it animates the body as it normally would.</summary>
        public void BeforeAnimation()
        {
            if (_model != null) _model.localRotation = _modelRestRotation;
        }

        /// <summary>Nobody riding: put the model back. (The camera height resets itself once the player walks again.)</summary>
        public void Clear()
        {
            BeforeAnimation();
            if (_remoteCapsule != null) _remoteCapsule.enabled = _remoteCapsuleWasOn;
            _remoteCapsule = null;
            _rider = null;
            _body = null;
            _animator = null;
            _model = null;
            _controller = null;
            _flashlightInHand = null;
        }

        /// <summary>
        /// A new rider: finds their body, Animator, model, controller and flashlight hand, and resets everything measured
        /// for the last rider. On other players' riders it also switches their movement capsule off until they get off.
        /// </summary>
        private void Bind(NetworkIdentity rider)
        {
            Clear();
            _rider = rider;
            if (rider == null) return;
            CharacterController body = rider.GetComponentInChildren<CharacterController>(true);
            _body = body != null ? body.transform : rider.transform;

            // Another player riding: switch off their movement capsule on this computer while they're up there (the
            // rider's own computer already does). Left on, it's a rounded bump sitting on the donkey that other
            // donkeys ride up over and hop off. Put back when they get off.
            if (!rider.isLocalPlayer && body != null)
            {
                _remoteCapsule = body;
                _remoteCapsuleWasOn = body.enabled;
                body.enabled = false;
            }
            PlayerModelSelector selector = rider.GetComponentInChildren<PlayerModelSelector>(true);
            _animator = selector != null ? selector.GetComponent<Animator>() : rider.GetComponentInChildren<Animator>();
            GameObject model = selector != null ? selector.CurrentModel : null;
            _model = model != null ? model.transform : null;
            _modelRestRotation = _model != null ? _model.localRotation : Quaternion.identity;
            _controller = rider.GetComponentInChildren<FirstPersonController>(true);
            _flashlightInHand = _animator != null ? _animator.transform.Find("Flashlight In Hand") : null;
            _hasSpineHeight = false;
            _logged = false;
            _legsSolved = false;
            _thighHeight = 0f; // measured on the first posed frame, from the standing animation
        }

        // ---------------- legs ----------------

        /// <summary>
        /// Bends one leg astride the donkey (<paramref name="side"/> -1 = left, 1 = right), using the leg shape from
        /// <see cref="SolveLegs"/> (re-solved if Thigh Angle changes), and keeps the foot above the ground.
        /// </summary>
        private void Leg(HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, float side,
                         RidableDonkey donkey, Vector3 spine, Vector3 forward, Vector3 right)
        {
            Transform upper = _animator.GetBoneTransform(upperBone);
            Transform lower = _animator.GetBoneTransform(lowerBone);
            Transform foot = _animator.GetBoneTransform(footBone);
            if (upper == null || lower == null || foot == null) return;

            if (!_legsSolved || !Mathf.Approximately(_solvedFor, donkey.thighAngle)) SolveLegs(donkey, spine, forward, right);

            // the leg shape worked out once when they got on (see SolveLegs), mirrored for the left leg so both
            // always match, and rebuilt each frame around the donkey's current facing
            Vector3 hip = upper.position;
            float thighLength = Vector3.Distance(hip, lower.position);
            float shinLength = Vector3.Distance(lower.position, foot.position);
            Vector3 outward = right * side;
            Vector3 knee = hip + ThighDirection(outward, forward, thighLength) * thighLength;
            Vector3 footTarget = knee + ShinDirection(forward) * shinLength + outward * _shinPush;
            footTarget.y = Mathf.Max(footTarget.y, donkey.transform.position.y + 0.06f); // never through the ground

            Quaternion footRotation = foot.rotation; // keep the foot's natural angle
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, knee - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(foot.position - lower.position, footTarget - lower.position) * lower.rotation;
            foot.rotation = footRotation;
        }

        private float _thighAngle = 45f; // degrees below horizontal, pointing out to the side
        private float _shinPush;          // how far the feet are pushed out so the shins clear the belly
        private bool _legsSolved;
        private float _solvedFor = -1f; // the Thigh Angle setting the legs were solved with (re-solved when it changes)

        private Vector3 ThighDirection(Vector3 outward, Vector3 forward, float thighLength)
        {
            float a = _thighAngle * Mathf.Deg2Rad;
            float lean = 0.12f / Mathf.Max(0.1f, thighLength); // knees a little forward
            return (outward * Mathf.Cos(a) - Vector3.up * Mathf.Sin(a) + forward * lean).normalized;
        }

        private static Vector3 ShinDirection(Vector3 forward) => (-Vector3.up + forward * 0.15f).normalized;

        /// <summary>
        /// Once, when they get on: the steepest the thighs can hang (most natural) while staying outside the
        /// donkey's body, then 5° less for a safety margin, and how far out the feet go so the shins clear its belly.
        /// Done once rather than every frame, so the legs don't flip between two answers as the donkey moves; worked
        /// out on one side and mirrored, so both legs match.
        /// </summary>
        private void SolveLegs(RidableDonkey donkey, Vector3 spine, Vector3 forward, Vector3 right)
        {
            _legsSolved = true;
            Transform hipL = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform upper = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform lower = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            Transform foot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (hipL == null || upper == null || lower == null || foot == null) return;

            // Everything here is worked out in the donkey's own measurements and the rider's own body sizes (hip
            // spacing, bone lengths, leg thickness), none of which depend on the pose either is in at this moment, so
            // getting on any number of times gives the same legs. Measurements are in a flat frame: x = out from
            // the donkey's middle, y = up from its spine, z = forward.
            float hipOut = Vector3.Distance(hipL.position, upper.position) * 0.5f;
            float hipUp = donkey.BackThickness + _legRadius.x + donkey.seatGap; // where Apply puts the hip joints
            float thighLength = Vector3.Distance(upper.position, lower.position);
            float shinLength = Vector3.Distance(lower.position, foot.position);
            var hip = new Vector3(hipOut, hipUp, 0f);

            if (donkey.thighAngle > 0f) _thighAngle = donkey.thighAngle; // set by hand in the Inspector
            else
            {
                float found = 0f;
                for (float angle = 85f; angle >= 0f; angle -= 1f)
                {
                    _thighAngle = angle;
                    if (OutsideDonkey(donkey, hip, ThighDirection(Vector3.right, Vector3.forward, thighLength), thighLength, _legRadius.x))
                    {
                        found = angle;
                        break;
                    }
                }
                _thighAngle = Mathf.Max(0f, found - 2f); // a small margin, so the legs hug the donkey without touching it
            }
            _solvedFor = donkey.thighAngle;

            Vector3 knee = hip + ThighDirection(Vector3.right, Vector3.forward, thighLength) * thighLength;
            _shinPush = 0f;
            for (int i = 1; i <= 8; i++)
            {
                Vector3 p = knee + ShinDirection(Vector3.forward) * (shinLength * i / 8f);
                float needed = donkey.HalfWidthAt(p.y) + _legRadius.y + donkey.legClearance;
                _shinPush = Mathf.Max(_shinPush, needed - p.x);
            }
            Debug.Log($"[Donkey] Rider's legs: thighs {_thighAngle:0} degrees below level, feet pushed out {_shinPush:0.00} m " +
                      $"(donkey {donkey.HalfWidth * 2f:0.00} m wide, back {donkey.BackThickness:0.00} m above its spine; " +
                      $"rider's hips {hipOut * 2f:0.00} m apart, thighs {thighLength:0.00} m long and {_legRadius.x * 2f:0.00} m thick).");
        }

        /// <summary>
        /// True if the lower half of the thigh and the knee stay outside the donkey's sides (flat frame, see SolveLegs).
        /// The top of the thigh is allowed to rest against the round of its back, as a real rider's does (and the
        /// thigh counts as a little soft there): requiring the whole thigh to clear only leaves a sideways "splits".
        /// </summary>
        private static bool OutsideDonkey(RidableDonkey donkey, Vector3 from, Vector3 dir, float length, float radius)
        {
            for (int i = 5; i <= 10; i++)
            {
                Vector3 p = from + dir * (length * i / 10f);
                if (p.x - radius * 0.7f - donkey.legClearance < donkey.HalfWidthAt(p.y)) return false;
            }
            return true;
        }

        /// <summary>
        /// The rider's thigh and shin thickness (radius), from their model's mesh standing: bigger players sit higher
        /// and keep their legs further out. Measured once per model.
        /// </summary>
        private Vector2 LegRadius()
        {
            if (LegRadii.TryGetValue(_model, out Vector2 known)) return known;
            Vector2 radius = new Vector2(0.09f, 0.06f); // fallbacks
            Transform hipL = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform kneeL = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform footL = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform hipR = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform kneeR = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            Transform handL = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform handR = _animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hipL != null && kneeL != null && footL != null && hipR != null && kneeR != null)
            {
                var thigh = new List<float>();
                var shin = new List<float>();
                var mesh = new Mesh();
                foreach (SkinnedMeshRenderer skin in _model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(mesh, true);
                    Transform t = skin.transform;
                    foreach (Vector3 v in mesh.vertices)
                    {
                        Vector3 w = t.position + t.rotation * v;
                        if (handL != null && (w - handL.position).sqrMagnitude < 0.15f * 0.15f) continue; // hands hang by the thighs
                        if (handR != null && (w - handR.position).sqrMagnitude < 0.15f * 0.15f) continue;
                        float other = DistanceToSegment(w, hipR.position, kneeR.position, out _);
                        float d = DistanceToSegment(w, hipL.position, kneeL.position, out float along);
                        if (d < 0.2f && d < other && along > 0.2f && along < 0.75f) thigh.Add(d);
                        d = DistanceToSegment(w, kneeL.position, footL.position, out along);
                        if (d < 0.15f && along > 0.2f && along < 0.8f) shin.Add(d);
                    }
                }
                Object.Destroy(mesh);
                if (thigh.Count > 20) radius.x = Mathf.Clamp(Percentile(thigh, 0.9f), 0.05f, 0.18f);
                if (shin.Count > 20) radius.y = Mathf.Clamp(Percentile(shin, 0.9f), 0.035f, 0.14f);
            }
            LegRadii[_model] = radius;
            return radius;
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b, out float along)
        {
            Vector3 ab = b - a;
            along = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector3.Distance(p, a + ab * along);
        }

        private static float Percentile(List<float> values, float p)
        {
            values.Sort();
            return values[Mathf.Clamp((int)(values.Count * p), 0, values.Count - 1)];
        }

        // ---------------- upper body ----------------

        private void Turn(HumanBodyBones bone, float degrees)
        {
            Transform t = _animator.GetBoneTransform(bone);
            if (t != null) t.rotation = Quaternion.AngleAxis(degrees, Vector3.up) * t.rotation;
        }

        /// <summary>Reaches one hand to the rest point on the withers (offset to its side), elbow out, down and back.</summary>
        private void Arm(HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone, float side,
                         Vector3 rest, Vector3 forward, Vector3 right)
        {
            Transform upper = _animator.GetBoneTransform(upperBone);
            Transform lower = _animator.GetBoneTransform(lowerBone);
            Transform hand = _animator.GetBoneTransform(handBone);
            if (upper == null || lower == null || hand == null) return;

            Vector3 target = rest + right * (side * 0.12f);
            Vector3 elbow = upper.position + right * (side * 0.25f) - Vector3.up * 0.3f - forward * 0.1f; // elbows out, down, back
            TwoBoneIK(upper, lower, hand, target, elbow);
        }

        /// <summary>Bends upper → lower → end so the end reaches the target (as near as the bones allow), bending towards the hint.</summary>
        private static void TwoBoneIK(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
        {
            Vector3 a = upper.position;
            float ab = Vector3.Distance(a, lower.position);
            float bc = Vector3.Distance(lower.position, end.position);
            if (ab < 0.001f || bc < 0.001f) return;

            Vector3 toTarget = target - a;
            float reach = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(ab - bc) + 0.001f, ab + bc - 0.001f);
            Vector3 dir = toTarget.normalized;
            Vector3 bendTowards = Vector3.ProjectOnPlane(hint - a, dir);
            if (bendTowards.sqrMagnitude < 0.0001f) bendTowards = Vector3.ProjectOnPlane(Vector3.forward, dir);
            bendTowards.Normalize();

            float along = (ab * ab - bc * bc + reach * reach) / (2f * reach);
            float outward = Mathf.Sqrt(Mathf.Max(0f, ab * ab - along * along));
            Vector3 middle = a + dir * along + bendTowards * outward;

            upper.rotation = Quaternion.FromToRotation(lower.position - a, middle - a) * upper.rotation;
            Vector3 endPoint = a + dir * reach;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, endPoint - lower.position) * lower.rotation;
        }
    }
}
