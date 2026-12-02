using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Shows the item you've got selected on the hotbar in your hands, at its real size (a copy of its own model, the
    /// one it has lying on the ground). Every game builds its own copy, from the synced inventory, so nothing extra is
    /// networked.
    ///   - You see it in first person, low on the right of the screen, swaying a little behind your look.
    ///   - Everyone else sees it in your right hand.
    ///   - The firework launcher sits on your shoulder pointing where you look (it's what you aim with).
    /// Not for the flashlight (PlayerFlashlight shows that one) or while you're dead. Added by PlayerInventory.
    /// </summary>
    public class HeldItemView : MonoBehaviour
    {
        // where it's held in first person (right, up, forward from the eyes, metres)
        private static readonly Vector3 FirstPersonHold = new Vector3(0.24f, -0.24f, 0.45f);
        private static readonly Vector3 FirstPersonShoulder = new Vector3(0.2f, -0.14f, 0f); // the launcher's tube, on the shoulder
        // aimed: centred, and low enough that the sight's aperture sits right on your eye line (so on the reticle).
        // The sight is the launcher's tallest part; its aperture is this share of the whole model's height below its top.
        private const float SightApertureBelowTop = 0.11f;
        private const float FollowSpeed = 18f, MaxHeldSize = 1.4f;

        /// <summary>Items carried on the shoulder, pointing where you look, instead of in the hand.</summary>
        private static readonly HashSet<string> Shouldered = new HashSet<string> { "firework" };

        private PlayerInventory _inventory;
        private DonkaPhiPisa.Flashlight.PlayerFlashlight _flashlight;
        private DonkaPhiPisa.Health.PlayerHealth _health;
        private StarterAssets.FirstPersonController _controller;
        private Animator _animator;
        private Transform _eyes;

        private string _showing;
        private Transform _view;      // follows the hold point
        private Transform _model;     // the item's copy, centred on the grip
        private bool _shoulder, _firstPerson;
        private Vector3 _size;

        private void Start()
        {
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            Transform top = root != null ? root.transform : transform;
            _inventory = top.GetComponentInChildren<PlayerInventory>();
            _flashlight = top.GetComponentInChildren<DonkaPhiPisa.Flashlight.PlayerFlashlight>();
            _health = top.GetComponentInChildren<DonkaPhiPisa.Health.PlayerHealth>();
            _controller = top.GetComponentInChildren<StarterAssets.FirstPersonController>();
            _animator = top.GetComponentInChildren<Animator>();
            _eyes = _controller != null && _controller.CinemachineCameraTarget != null ? _controller.CinemachineCameraTarget.transform : null;
        }

        private void OnDestroy()
        {
            if (_view != null) Destroy(_view.gameObject);
        }

        private void OnDisable()
        {
            if (_view != null) _view.gameObject.SetActive(false);
        }

        /// <summary>
        /// Every game: rebuilds the held copy when the selected item changes, moves it to the hold point,
        /// and poses the arms for the launcher.
        /// </summary>
        private void LateUpdate()
        {
            if (_inventory == null) return;
            string id = WantShown();
            if (id != _showing) Build(id);
            if (_view == null) return;
            if (!_view.gameObject.activeSelf) _view.gameObject.SetActive(true);
            Place(snap: false);
            if (_shoulder && !_firstPerson) PoseArms();
        }

        // ---------------- both hands on the launcher (what everyone else sees) ----------------

        /// <summary>
        /// Like the flashlight's hold (FlashlightHandIK): the arms are bent with the same two-bone solve so the right
        /// hand grips the launcher under its back half and the left hand holds it up near the front, palms up, fingers
        /// curled round the tube, elbows tucked down. Runs after the animation each frame.
        /// </summary>
        private void PoseArms()
        {
            if (_animator == null || !_animator.isHuman) return;
            float radius = Mathf.Min(_size.x, _size.y) * 0.5f;
            Vector3 under = -_view.up * (radius + 0.025f);
            Quaternion body = YawOnly(transform.rotation);
            Arm(right: true, _view.position + under - _view.forward * (_size.z * 0.12f), body * new Vector3(0.35f, -1f, -0.1f));
            Arm(right: false, _view.position + under + _view.forward * (_size.z * 0.28f), body * new Vector3(-0.3f, -1f, 0.1f));
        }

        private static readonly HumanBodyBones[][] RightFingers =
        {
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };

        private static readonly HumanBodyBones[][] LeftFingers =
        {
            new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
        };

        /// <summary>Puts one hand's palm on <paramref name="grip"/>, under the tube, and curls its fingers round it.</summary>
        private void Arm(bool right, Vector3 grip, Vector3 elbowDirection)
        {
            Transform upper = _animator.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
            Transform lower = _animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            Transform hand = _animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            if (upper == null || lower == null || hand == null) return;
            Transform middle = _animator.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform index = _animator.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform little = _animator.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);

            // the hand's own directions (from where its knuckles are, so it suits any model): to the knuckles, out of the palm
            Quaternion toHand = Quaternion.Inverse(hand.rotation);
            Vector3 knuckles, palm;
            float palmLength = 0.09f;
            if (middle != null && index != null && little != null)
            {
                Vector3 toKnuckles = middle.position - hand.position;
                palmLength = toKnuckles.magnitude;
                knuckles = (toHand * toKnuckles).normalized;
                Vector3 across = toHand * (index.position - little.position);
                palm = (right ? Vector3.Cross(knuckles, across) : Vector3.Cross(across, knuckles)).normalized;
            }
            else
            {
                knuckles = (toHand * (hand.position - lower.position)).normalized;
                palm = Vector3.Cross(knuckles, toHand * transform.forward).normalized;
                if (palm.sqrMagnitude < 0.5f) return;
            }

            // palm up against the tube, fingers reaching across it toward the other side (the hands come from opposite sides)
            Vector3 acrossTube = right ? -_view.right : _view.right;
            Vector3 fingersWorld = Vector3.Normalize(acrossTube + _view.forward * 0.35f);
            Quaternion handRotation = Quaternion.LookRotation(fingersWorld, _view.up) *
                                      Quaternion.Inverse(Quaternion.LookRotation(knuckles, palm));
            Vector3 wrist = grip - handRotation * (knuckles * palmLength * 0.55f + palm * 0.015f);
            float reach = Vector3.Distance(upper.position, lower.position);
            FlashlightHandIKSolve(upper, lower, hand, wrist, upper.position + elbowDirection.normalized * reach);
            hand.rotation = handRotation;

            // fingers curled up round the tube
            Vector3 curlAxis = Vector3.Cross(hand.rotation * knuckles, hand.rotation * palm).normalized;
            foreach (HumanBodyBones[] chain in right ? RightFingers : LeftFingers)
                foreach (HumanBodyBones bone in chain)
                {
                    Transform joint = _animator.GetBoneTransform(bone);
                    if (joint != null) joint.rotation = Quaternion.AngleAxis(35f, curlAxis) * joint.rotation;
                }
        }

        private static void FlashlightHandIKSolve(Transform upper, Transform lower, Transform hand, Vector3 wrist, Vector3 hint) =>
            DonkaPhiPisa.Flashlight.FlashlightHandIK.SolveArm(upper, lower, hand, wrist, hint);

        private DonkaPhiPisa.NPC.PlayerHazing _hazing;

        /// <summary>In a frat brother's jump scare or minigame.</summary>
        private bool Hazed
        {
            get
            {
                if (_hazing == null && _inventory != null) _hazing = _inventory.GetComponentInParent<Mirror.NetworkIdentity>()?.GetComponentInChildren<DonkaPhiPisa.NPC.PlayerHazing>();
                return _hazing != null && _hazing.state != DonkaPhiPisa.NPC.HazeState.None;
            }
        }

        /// <summary>The id of what should be in their hands now, or null.</summary>
        private string WantShown()
        {
            if (_health != null && _health.isDead) return null;
            if (Hazed) return null; // a frat brother has them: hands down until he lets go
            ItemData item = _inventory.SelectedItem;
            if (item == null || item.worldPrefab == null) return null;
            if (_flashlight != null && item.itemId == _flashlight.flashlightItemId) return null; // its own rig shows it
            return _inventory.SelectedSlotData.itemId;
        }

        private bool Mine => _inventory.isLocalPlayer;

        /// <summary>
        /// Throws away the old held copy and builds one for the item (null = nothing): copies its meshes, turns shouldered items
        /// lengthwise, shrinks anything too big, and switches shadows off for your own first-person copy.
        /// </summary>
        private void Build(string id)
        {
            if (_view != null) Destroy(_view.gameObject);
            _view = null;
            _showing = id;
            if (id == null) return;
            ItemData item = _inventory.SelectedItem;
            if (item == null || item.worldPrefab == null) return;

            _shoulder = Shouldered.Contains(item.itemId);
            _firstPerson = Mine && (_controller == null || _controller.HideOwnBody) && _eyes != null;

            _view = new GameObject($"Held {item.displayName}").transform; // not under the body: nothing hides or poses it by accident
            _model = new GameObject("Model").transform;
            _model.SetParent(_view, false);
            Bounds b = CopyMeshes(item.worldPrefab, _model);
            if (b.size == Vector3.zero) { Destroy(_view.gameObject); _view = null; return; }

            // shouldered things turn so their long side points where you look
            Quaternion turn = Quaternion.identity;
            if (_shoulder)
            {
                if (b.size.x >= b.size.y && b.size.x >= b.size.z) turn = Quaternion.Euler(0f, -90f, 0f);
                else if (b.size.y >= b.size.z) turn = Quaternion.Euler(90f, 0f, 0f);
            }
            // never bigger than you can carry (a model with odd bounds shouldn't fill the screen)
            float biggest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            float scale = biggest > MaxHeldSize ? MaxHeldSize / biggest : 1f;
            _model.localRotation = turn;
            _model.localScale = Vector3.one * scale;
            _model.localPosition = -(turn * b.center) * scale; // gripped at its middle
            _size = (turn * b.size) * scale;
            _size = new Vector3(Mathf.Abs(_size.x), Mathf.Abs(_size.y), Mathf.Abs(_size.z));

            foreach (Renderer r in _view.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = _firstPerson ? ShadowCastingMode.Off : ShadowCastingMode.On; // your own: no floating shadow
                r.receiveShadows = !_firstPerson;
            }
            Place(snap: true);
        }

        /// <summary>
        /// Moves the held copy to where it's held: low-right of your view or on your shoulder (centred when aiming the launcher)
        /// in first person, in the right hand or on the shoulder for everyone else. Rotation lags behind unless snap.
        /// </summary>
        private void Place(bool snap)
        {
            Quaternion aim = Aim();
            Vector3 at;
            Quaternion rot;
            if (_firstPerson)
            {
                if (_shoulder)
                {
                    // the tube rests on your shoulder: its back end just behind your eye
                    // aiming down the sight (right-click) brings it in to the middle, just under your eye
                    float ads = Mathf.SmoothStep(0f, 1f, DonkaPhiPisa.Junk.FireworkLauncher.AimAmount);
                    var sight = new Vector3(0f, -_size.y * 0.5f + _size.y * SightApertureBelowTop, 0.05f);
                    Vector3 hold = Vector3.Lerp(FirstPersonShoulder, sight, ads);
                    at = _eyes.position + aim * (hold + Vector3.forward * (_size.z * 0.5f - 0.15f));
                    rot = aim;
                    snap = snap || ads > 0f; // no lag while aiming: the sight stays on the reticle
                }
                else
                {
                    // low on the right, a bigger thing a little further out so it doesn't fill the screen
                    float reach = Mathf.Max(_size.x, _size.y, _size.z);
                    at = _eyes.position + aim * (FirstPersonHold + new Vector3(reach * 0.25f, -reach * 0.2f, reach * 0.3f));
                    rot = YawOnly(aim) * Quaternion.Euler(Mathf.DeltaAngle(0f, aim.eulerAngles.x) * 0.5f, -12f, 0f); // tilts a bit with your look
                }
            }
            else
            {
                Transform hand = _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                Transform shoulder = _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.RightShoulder) : null;
                Quaternion body = YawOnly(transform.rotation);
                if (_shoulder && shoulder != null)
                {
                    at = shoulder.position + body * new Vector3(0.05f, 0.1f, 0f) + aim * Vector3.forward * (_size.z * 0.5f - 0.2f);
                    rot = aim;
                }
                else if (hand != null)
                {
                    // in the fist: a little in front of the hand's bone, held upright
                    at = hand.position + body * new Vector3(0f, -_size.y * 0.15f, 0.04f + _size.z * 0.3f);
                    rot = body;
                }
                else
                {
                    at = transform.position + body * new Vector3(0.3f, 1.1f, 0.35f);
                    rot = body;
                }
            }
            _view.position = at; // position sticks to the hand, the rotation lags a little (it has weight)
            _view.rotation = snap ? rot : Quaternion.Slerp(_view.rotation, rot, 1f - Mathf.Exp(-FollowSpeed * Time.deltaTime));
        }

        /// <summary>Where they're looking: the camera for you, the synced look pitch for everyone else.</summary>
        private Quaternion Aim()
        {
            if (_flashlight != null && _flashlight.Eyes != null) return _flashlight.Aim;
            if (Mine && _eyes != null) return _eyes.rotation;
            return transform.rotation;
        }

        private static Quaternion YawOnly(Quaternion q) => Quaternion.Euler(0f, q.eulerAngles.y, 0f);

        /// <summary>Copies just the item's meshes (nothing that acts like an item) under <paramref name="into"/>; their bounds.</summary>
        internal static Bounds CopyMeshes(GameObject prefab, Transform into)
        {
            Transform root = prefab.transform;
            Matrix4x4 toRoot = Matrix4x4.Scale(root.localScale) * root.worldToLocalMatrix; // the prefab's own scale counts
            Bounds b = default;
            bool any = false;
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || !mf.TryGetComponent(out MeshRenderer mr) || !mr.enabled) continue;
                Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
                var part = new GameObject(mf.name);
                part.transform.SetParent(into, false);
                part.transform.localPosition = m.GetColumn(3);
                part.transform.localRotation = m.rotation;
                part.transform.localScale = m.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
                Bounds pb = Transformed(m, mf.sharedMesh.bounds);
                if (!any) { b = pb; any = true; } else b.Encapsulate(pb);
            }
            return b;
        }

        /// <summary>The box that holds all 8 corners of a local bounds box after it's moved by m.</summary>
        private static Bounds Transformed(Matrix4x4 m, Bounds local)
        {
            var b = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                b.Encapsulate(m.MultiplyPoint3x4(c));
            }
            return b;
        }
    }
}
