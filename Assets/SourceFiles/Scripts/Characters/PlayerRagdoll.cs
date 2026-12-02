using System.Collections.Generic;
using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Characters
{
    /// <summary>
    /// Ragdoll physics for the player. Lives on "Robot" next to the Animator and PlayerModelSelector.
    ///
    /// The ragdoll is built in code from whichever pledge model you're wearing: Rigidbodies, colliders and joints
    /// on 11 humanoid bones (hips, chest, head, upper/lower arms and legs), with joint limits so knees and elbows
    /// only bend the right way. Normally it's switched off and the Animator drives the body.
    ///
    /// Multiplayer (option 2, cheap): the ragdolled player's own game simulates the whole body and sends only the
    /// HIPS (about 15 times a second). Everyone else moves the hips to match and lets their own physics flop the
    /// arms, legs and head, so the body is in the same place for everyone but limbs can land a little differently.
    ///
    /// USING IT FROM A FEATURE (built to be shared: death, slaps, passing out, falls, explosions...)
    ///   Ragdolls are REQUESTS with a source name. The body stays limp while ANY request is active, so features
    ///   never fight over it (a slap knockdown ending won't stand up a player who has since died).
    ///     var ragdoll = player.GetComponent&lt;PlayerRagdoll&gt;();
    ///     ragdoll.ServerRagdoll("slap", 1.5f, push);            // timed: ends by itself
    ///     ragdoll.ServerRagdoll("passed_out", 0f);              // 0 = until you call ServerRelease
    ///     ragdoll.ServerRelease("passed_out");
    ///     ragdoll.ServerPush(force);                            // shove a body that's already limp
    ///   standWhereLanded: true = getting up puts you where the body ended up; false = something else moves you
    ///   (dying uses false: the revive puts you at the revive point).
    ///   React to it anywhere: ServerRagdollStarted / ServerRagdollEnded (server, per source) and
    ///   AnyChanged / Changed (every client) events. Hips / HipsBody let a feature grab the body (dragging, carrying).
    ///   Example features: RagdollOnDeath (dying), and the J test key below.
    ///
    /// While ragdolled you can't move; the camera pulls out behind your body (and your own body shows, mirrors too).
    /// Testing: J (Editor / development builds) ragdolls you for 3 seconds.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Player Ragdoll")]
    public class PlayerRagdoll : NetworkBehaviour
    {
        [Header("Body")]
        [Tooltip("Total body mass (kg), spread over the bones.")]
        public float bodyMass = 66f;
        [Tooltip("How much the joints resist flopping (0 = noodle).")]
        [Range(0f, 1f)] public float stiffness = 0.25f;

        [Header("Camera while ragdolled")]
        public float cameraDistance = 2.6f;
        public float cameraHeight = 1.3f;

        [Header("Testing")]
        [Tooltip("J ragdolls you for 3 seconds (Editor and development builds only).")]
        public bool debugKey = true;

        /// <summary>Synced: when the ragdoll ends, stand up where the body is (false while any request says something
        /// else will move you, e.g. dying -> the revive point).</summary>
        [SyncVar] public bool standWhereLanded = true;

        /// <summary>Synced: is this player a ragdoll right now? (True while any request is active.)</summary>
        [SyncVar(hook = nameof(OnRagdollChanged))] public bool ragdolled;

        /// <summary>Is the body limp on this screen right now?</summary>
        public bool IsRagdolled => _active;
        /// <summary>The hips bone while ragdolled (null otherwise): grab or follow the body with it.</summary>
        public Transform Hips => _active && _rig != null ? _rig.hips.t : null;
        public Rigidbody HipsBody => _active && _rig != null ? _rig.hips.body : null;

        /// <summary>Server: a source started a ragdoll on a player -> (player, source).</summary>
        public static event System.Action<PlayerRagdoll, string> ServerRagdollStarted;
        /// <summary>Server: a source's ragdoll ended (timed out or released) -> (player, source).</summary>
        public static event System.Action<PlayerRagdoll, string> ServerRagdollEnded;
        /// <summary>Every client: any player went limp (true) or got up (false).</summary>
        public static event System.Action<PlayerRagdoll, bool> AnyChanged;
        /// <summary>Every client: this player went limp (true) or got up (false).</summary>
        public event System.Action<bool> Changed;

        private const float SendRate = 15f;

        private Animator _animator;
        private FirstPersonController _fpc;
        private CharacterController _cc;
        private PlayerModelSelector _models;
        private Health.PlayerSpectator _spectator;

        private class Bone
        {
            public Transform t;
            public Rigidbody body;
            public Collider collider;
        }

        private class Rig
        {
            public readonly List<Bone> bones = new List<Bone>();
            public Bone hips;
        }

        private readonly Dictionary<GameObject, Rig> _rigs = new Dictionary<GameObject, Rig>();
        private Rig _rig;
        private bool _active;

        // server: who wants this player limp, and until when (0 = until released)
        private class Request
        {
            public float until;
            public bool standWhereLanded;
        }
        private readonly Dictionary<string, Request> _requests = new Dictionary<string, Request>();
        private readonly List<string> _expired = new List<string>();

        // owner
        private float _nextSend;
        private Vector3 _pendingPush;
        private float _pendingPushUntil;
        private CinemachineCamera _cam;
        private Vector3 _camBack;

        // remote viewers
        private bool _hasTarget;
        private Vector3 _targetPos, _targetVel;
        private Quaternion _targetRot;
        private float _targetTime;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _fpc = GetComponent<FirstPersonController>();
            _cc = GetComponent<CharacterController>();
            _models = GetComponent<PlayerModelSelector>();
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            Transform top = root != null ? root.transform : transform;
            _spectator = top.GetComponentInChildren<Health.PlayerSpectator>(true);
        }

        // =====================================================================
        // Server API
        // =====================================================================

        /// <summary>
        /// Server: make this player go limp for <paramref name="source"/>.
        /// <paramref name="seconds"/> &gt; 0 = ends by itself; 0 = until <see cref="ServerRelease"/>.
        /// <paramref name="push"/> = a shove (world velocity, m/s). Asking again with the same source restarts its timer.
        /// </summary>
        [Server]
        public void ServerRagdoll(string source, float seconds, Vector3 push = default, bool standWhereLanded = true)
        {
            if (string.IsNullOrEmpty(source)) source = RagdollSources.Default;
            bool isNew = !_requests.ContainsKey(source);
            _requests[source] = new Request { until = seconds > 0f ? Time.time + seconds : 0f, standWhereLanded = standWhereLanded };
            ServerRefresh();
            if (isNew) ServerRagdollStarted?.Invoke(this, source);
            if (push != Vector3.zero) TargetPush(push);
        }

        /// <summary>Server: shorthand for a timed knockdown.</summary>
        [Server]
        public void ServerRagdoll(float seconds, Vector3 push = default) => ServerRagdoll(RagdollSources.Default, Mathf.Max(0.5f, seconds), push);

        /// <summary>Server: this source no longer wants the player limp (they get up once nothing else does).</summary>
        [Server]
        public void ServerRelease(string source)
        {
            if (string.IsNullOrEmpty(source) || !_requests.Remove(source)) return;
            ServerRefresh();
            ServerRagdollEnded?.Invoke(this, source);
        }

        /// <summary>Server: drop every request and stand up.</summary>
        [Server]
        public void ServerReleaseAll()
        {
            var sources = new List<string>(_requests.Keys);
            _requests.Clear();
            ServerRefresh();
            foreach (string s in sources) ServerRagdollEnded?.Invoke(this, s);
        }

        /// <summary>Server: is <paramref name="source"/> currently holding this player down?</summary>
        public bool ServerIsRagdolledBy(string source) => source != null && _requests.ContainsKey(source);

        /// <summary>Server: shove a body that's already limp (a kick, an explosion, getting dragged).</summary>
        [Server]
        public void ServerPush(Vector3 push)
        {
            if (ragdolled && push != Vector3.zero) TargetPush(push);
        }

        /// <summary>Kept for older callers: same as releasing everything.</summary>
        [Server]
        public void ServerStandUp() => ServerReleaseAll();

        /// <summary>
        /// Server: syncs <see cref="ragdolled"/> from the open requests (limp while any is active). Stand-where-landed is
        /// only true if every request agrees, and it's set first so the hook sees it.
        /// </summary>
        [Server]
        private void ServerRefresh()
        {
            bool stand = true;
            foreach (Request r in _requests.Values) stand &= r.standWhereLanded;
            if (_requests.Count > 0) standWhereLanded = stand; // set before ragdolled, so the hook sees it
            ragdolled = _requests.Count > 0;
        }

        /// <summary>Ragdolled player's own game: applies a shove (their game runs the physics). Held for half a second if it beats the ragdoll on.</summary>
        [TargetRpc]
        private void TargetPush(Vector3 push)
        {
            // the push can arrive just before the "ragdolled" flag does
            if (_active) ApplyPush(push);
            else { _pendingPush = push; _pendingPushUntil = Time.time + 0.5f; }
        }

        [Command]
        private void CmdDebugRagdoll()
        {
            if (!debugKey || !(Application.isEditor || Debug.isDebugBuild)) return;
            ServerRagdoll(RagdollSources.Debug, 3f, transform.forward * 2.5f + Vector3.up * 1.5f);
        }

        // =====================================================================
        // Turning it on and off (every client)
        // =====================================================================

        private void OnRagdollChanged(bool was, bool now) => SetActive(now);

        public override void OnStartClient()
        {
            if (ragdolled) SetActive(true); // joined while someone was lying on the floor
        }

        /// <summary>
        /// Every client: goes limp or gets up on this screen, then fires <see cref="Changed"/> and <see cref="AnyChanged"/>.
        /// Fires nothing if the ragdoll couldn't be built (not a humanoid).
        /// </summary>
        private void SetActive(bool on)
        {
            if (on == _active) return;
            if (on) Begin(); else End();
            if (_active != on) return; // couldn't build a ragdoll (not a humanoid)
            Changed?.Invoke(on);
            AnyChanged?.Invoke(this, on);
        }

        /// <summary>
        /// Switches the Animator off and the bone physics on, keeping your momentum. Other players' copies pin the hips so
        /// they can follow what the owner sends; on your own player it also locks input, shows your body and pulls the camera out.
        /// </summary>
        private void Begin()
        {
            _rig = GetRig();
            if (_rig == null) return;
            _active = true;
            _hasTarget = false;

            Vector3 carry = _cc != null ? _cc.velocity : Vector3.zero; // keep your momentum as you go down
            if (_animator != null) _animator.enabled = false;

            foreach (Bone b in _rig.bones)
            {
                b.collider.enabled = true;
                // never bump into our own character controller (set after enabling: a disabled collider loses it)
                if (_cc != null) Physics.IgnoreCollision(b.collider, _cc, true);
                b.body.isKinematic = false;
                b.body.linearVelocity = carry;
                b.body.angularVelocity = Vector3.zero;
            }
            // other players: the hips follow what the ragdolled player sends; the rest flops on its own
            if (!isLocalPlayer) _rig.hips.body.isKinematic = true;

            if (isLocalPlayer)
            {
                if (_fpc != null) _fpc.InputLocked = true;
                ShowOwnBody(true);
                StartCamera();
                if (Time.time < _pendingPushUntil) ApplyPush(_pendingPush);
                _pendingPushUntil = 0f;
            }
        }

        /// <summary>
        /// Switches the bone physics off and the Animator back on. On your own player it first moves you to the floor under
        /// the hips (when <see cref="standWhereLanded"/>), then restores the camera, hides your body and unlocks input.
        /// </summary>
        private void End()
        {
            if (_rig == null) { _active = false; return; }

            if (isLocalPlayer && standWhereLanded)
            {
                // get up where the body ended up (unless something else moves you, e.g. a revive)
                Vector3 hips = _rig.hips.t.position;
                foreach (Bone b in _rig.bones) b.collider.enabled = false;
                Vector3 stand = hips;
                if (Physics.Raycast(hips + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                    stand = hit.point;
                bool ccOn = _cc != null && _cc.enabled;
                if (_cc != null) _cc.enabled = false;
                transform.position = stand;
                if (_cc != null) _cc.enabled = ccOn;
            }

            foreach (Bone b in _rig.bones)
            {
                b.collider.enabled = false;
                b.body.isKinematic = true;
            }
            if (_animator != null)
            {
                _animator.enabled = true;
                _animator.Rebind();
            }
            _active = false;

            if (isLocalPlayer)
            {
                ShowOwnBody(false);
                StopCamera();
                if (_fpc != null) _fpc.InputLocked = false;
            }
        }

        private void ApplyPush(Vector3 push)
        {
            if (_rig == null) return;
            foreach (Bone b in _rig.bones) b.body.AddForce(push, ForceMode.VelocityChange);
        }

        // =====================================================================
        // Update: server timer, owner sends the hips, others follow them
        // =====================================================================

        private void Update()
        {
            if (isServer) ServerTick();

            if (isLocalPlayer && debugKey && (Application.isEditor || Debug.isDebugBuild) && !ragdolled && DebugKeyPressed())
                CmdDebugRagdoll();

            if (!_active || _rig == null) return;
            if (isLocalPlayer && Time.time >= _nextSend)
            {
                Rigidbody h = _rig.hips.body;
                // a body that has settled (lying dead) only needs the odd update
                _nextSend = Time.time + (h.IsSleeping() ? 1f : 1f / SendRate);
                CmdHips(h.position, h.rotation, h.linearVelocity);
            }
        }

        /// <summary>Server: releases any timed requests whose time is up.</summary>
        private void ServerTick()
        {
            if (_requests.Count == 0) return;
            _expired.Clear();
            foreach (KeyValuePair<string, Request> kv in _requests)
                if (kv.Value.until > 0f && Time.time >= kv.Value.until) _expired.Add(kv.Key);
            foreach (string source in _expired) ServerRelease(source);
        }

        [Command(channel = Channels.Unreliable)]
        private void CmdHips(Vector3 pos, Quaternion rot, Vector3 vel) => RpcHips(pos, rot, vel);

        /// <summary>Everyone but the owner: stores the latest hips position for <see cref="FixedUpdate"/> to ease toward.</summary>
        [ClientRpc(includeOwner = false, channel = Channels.Unreliable)]
        private void RpcHips(Vector3 pos, Quaternion rot, Vector3 vel)
        {
            _targetPos = pos;
            _targetRot = rot;
            _targetVel = vel;
            _targetTime = Time.time;
            _hasTarget = true;
        }

        /// <summary>Other players' copies only: moves the pinned hips toward the owner's last sent position; the limbs flop along.</summary>
        private void FixedUpdate()
        {
            if (!_active || isLocalPlayer || !_hasTarget || _rig == null) return;
            // a little prediction from the velocity, then ease toward it so it doesn't stutter
            float ahead = Mathf.Min(Time.time - _targetTime, 0.25f);
            Vector3 want = _targetPos + _targetVel * ahead;
            Rigidbody h = _rig.hips.body;
            h.MovePosition(Vector3.Lerp(h.position, want, 0.35f));
            h.MoveRotation(Quaternion.Slerp(h.rotation, _targetRot, 0.35f));
        }

        /// <summary>
        /// Your own ragdoll: keeps the pulled-out camera behind and above your body, stopping short of walls.
        /// Hands the camera back once you're dead and spectating.
        /// </summary>
        private void LateUpdate()
        {
            if (_cam == null || _rig == null) return;
            if (_spectator != null && _spectator.IsSpectating) { StopCamera(); return; } // dead: now watching a teammate
            Vector3 hips = _rig.hips.t.position;
            Vector3 want = hips + _camBack * cameraDistance + Vector3.up * cameraHeight;
            // don't put the camera inside a wall
            Vector3 dir = want - hips;
            if (Physics.SphereCast(hips, 0.2f, dir.normalized, out RaycastHit hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && !IsOwnCollider(hit.collider))
                want = hips + dir.normalized * Mathf.Max(0.4f, hit.distance - 0.1f);
            Vector3 pos = Vector3.Lerp(_cam.transform.position, want, 1f - Mathf.Exp(-8f * Time.deltaTime));
            _cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(hips + Vector3.up * 0.2f - pos));
        }

        // =====================================================================
        // Building the ragdoll from the model's skeleton
        // =====================================================================

        /// <summary>The ragdoll for the model you're wearing now, built the first time it's needed and reused after. Null if it can't be built.</summary>
        private Rig GetRig()
        {
            GameObject model = _models != null ? _models.CurrentModel : gameObject;
            if (model == null) model = gameObject;
            if (_rigs.TryGetValue(model, out Rig rig) && rig != null) return rig;
            rig = Build();
            if (rig != null) _rigs[model] = rig;
            return rig;
        }

        /// <summary>
        /// Adds bodies, colliders and limited joints to the 11 humanoid bones of the current skeleton, all switched off.
        /// Returns null (with a warning) if the Animator isn't humanoid or the spine bones are missing.
        /// </summary>
        private Rig Build()
        {
            if (_animator == null || !_animator.isHuman) { Debug.LogWarning("[Ragdoll] Needs a humanoid Animator."); return null; }
            Transform B(HumanBodyBones b) => _animator.GetBoneTransform(b);

            Transform hips = B(HumanBodyBones.Hips), chest = B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine), head = B(HumanBodyBones.Head);
            if (hips == null || chest == null || head == null) { Debug.LogWarning("[Ragdoll] Missing spine bones."); return null; }

            Vector3 right = transform.right, fwd = transform.forward, up = transform.up;
            var rig = new Rig();
            float m = bodyMass / 66f;

            rig.hips = AddBone(rig, hips, null, Sphere(hips, 0.15f), 12f * m);
            Bone chestB = AddBone(rig, chest, rig.hips, Sphere(chest, 0.17f), 15f * m);
            Joint(chestB, rig.hips, right, fwd, -20f, 30f, 15f);
            Bone headB = AddBone(rig, head, chestB, Sphere(head, 0.11f, up * 0.08f), 5f * m);
            Joint(headB, chestB, right, fwd, -40f, 40f, 30f);

            // legs: hip swings forward (negative) more than back; knees only bend backwards
            foreach ((HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end) in new[]
                     {
                         (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                         (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot),
                     })
            {
                Transform u = B(upper), l = B(lower), e = B(end);
                if (u == null || l == null || e == null) continue;
                Bone ub = AddBone(rig, u, rig.hips, Capsule(u, l.position, 0.2f), 8f * m);
                Joint(ub, rig.hips, right, fwd, -90f, 30f, 30f);
                Bone lb = AddBone(rig, l, ub, Capsule(l, e.position, 0.17f), 4f * m);
                Joint(lb, ub, right, fwd, -5f, 80f, 0f);
            }

            // arms: elbows only bend forwards (the sign flips between the left and right arm)
            foreach ((HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end, bool left) in new[]
                     {
                         (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, true),
                         (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, false),
                     })
            {
                Transform u = B(upper), l = B(lower), e = B(end);
                if (u == null || l == null || e == null) continue;
                Bone ub = AddBone(rig, u, chestB, Capsule(u, l.position, 0.18f), 3f * m);
                Joint(ub, chestB, up, fwd, -60f, 60f, 60f);
                Bone lb = AddBone(rig, l, ub, Capsule(l, e.position, 0.15f), 2f * m);
                if (left) Joint(lb, ub, up, fwd, -5f, 90f, 0f);
                else Joint(lb, ub, up, fwd, -90f, 5f, 0f);
            }

            // off until needed
            foreach (Bone b in rig.bones)
            {
                b.body.isKinematic = true;
                b.collider.enabled = false;
            }
            return rig;
        }

        /// <summary>Gives a bone a Rigidbody (reusing one if it's there) with the given mass and damping from <see cref="stiffness"/>, and adds it to the rig.</summary>
        private Bone AddBone(Rig rig, Transform t, Bone parent, Collider collider, float mass)
        {
            Rigidbody body = t.GetComponent<Rigidbody>();
            if (body == null) body = t.gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.linearDamping = 0.05f;
            body.angularDamping = Mathf.Lerp(0.05f, 2f, stiffness);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var bone = new Bone { t = t, body = body, collider = collider };
            rig.bones.Add(bone);
            return bone;
        }

        /// <summary>
        /// Connects a bone to its parent with a CharacterJoint: twist limits around <paramref name="worldAxis"/> (so knees
        /// and elbows bend one way) and an equal swing limit both ways. Axes are given in world space.
        /// </summary>
        private static void Joint(Bone bone, Bone parent, Vector3 worldAxis, Vector3 worldSwingAxis, float lowTwist, float highTwist, float swing)
        {
            CharacterJoint j = bone.t.GetComponent<CharacterJoint>();
            if (j == null) j = bone.t.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parent.body;
            j.axis = bone.t.InverseTransformDirection(worldAxis).normalized;
            j.swingAxis = bone.t.InverseTransformDirection(worldSwingAxis).normalized;
            j.lowTwistLimit = new SoftJointLimit { limit = lowTwist };
            j.highTwistLimit = new SoftJointLimit { limit = highTwist };
            j.swing1Limit = new SoftJointLimit { limit = swing };
            j.swing2Limit = new SoftJointLimit { limit = swing };
            j.enableProjection = true; // stops limbs stretching apart on big hits
            j.enablePreprocessing = false;
        }

        /// <summary>A sphere of <paramref name="worldRadius"/> metres on a bone (colliders work in the bone's own scale).</summary>
        private static Collider Sphere(Transform t, float worldRadius, Vector3 worldOffset = default)
        {
            SphereCollider c = t.gameObject.AddComponent<SphereCollider>();
            float scale = Mathf.Max(1e-4f, t.lossyScale.x);
            c.radius = worldRadius / scale;
            c.center = t.InverseTransformVector(worldOffset);
            return c;
        }

        /// <summary>A capsule from a bone to the next joint, as thick as <paramref name="thickness"/> × its length.</summary>
        private static Collider Capsule(Transform t, Vector3 endWorld, float thickness)
        {
            CapsuleCollider c = t.gameObject.AddComponent<CapsuleCollider>();
            Vector3 local = t.InverseTransformPoint(endWorld);
            Vector3 a = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            c.direction = a.x > a.y && a.x > a.z ? 0 : a.y > a.z ? 1 : 2;
            float length = local.magnitude;
            c.center = local * 0.5f;
            c.radius = length * thickness;
            c.height = length + c.radius; // a little overlap at the joints
            return c;
        }

        private bool IsOwnCollider(Collider c)
        {
            if (_rig == null || c == null) return false;
            foreach (Bone b in _rig.bones) if (b.collider == c) return true;
            return c == _cc;
        }

        // =====================================================================
        // Local player: camera and showing your own body
        // =====================================================================

        /// <summary>
        /// Your own player: makes a high-priority Cinemachine camera at your eyes, facing where you were facing, that
        /// <see cref="LateUpdate"/> then pulls out behind the body.
        /// </summary>
        private void StartCamera()
        {
            var go = new GameObject("RagdollCam (local)");
            _cam = go.AddComponent<CinemachineCamera>();
            _cam.Lens = LensSettings.Default;
            _cam.Lens.FieldOfView = 60f;
            _cam.Lens.NearClipPlane = 0.05f;
            _cam.Priority = 1002;
            Vector3 back = -transform.forward;
            back.y = 0f;
            _camBack = back.sqrMagnitude > 0.01f ? back.normalized : Vector3.back;
            Vector3 head = _fpc != null && _fpc.CinemachineCameraTarget != null ? _fpc.CinemachineCameraTarget.transform.position : transform.position + Vector3.up * 1.6f;
            go.transform.SetPositionAndRotation(head, transform.rotation); // starts at your eyes and pulls out
        }

        private void StopCamera()
        {
            if (_cam == null) return;
            _cam.Priority = -1000;
            Destroy(_cam.gameObject, 0.6f);
            _cam = null;
        }

        /// <summary>Your own player: shows your body to your camera while ragdolled, back to shadow-only after.</summary>
        private void ShowOwnBody(bool show)
        {
            if (_fpc == null || !_fpc.HideOwnBody) return;
            Transform body = _fpc.BodyRoot != null ? _fpc.BodyRoot : transform;
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = show ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        }

        private static bool DebugKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return !DonkaPhiPisa.UI.Keybinds.Blocked && Keyboard.current != null && Keyboard.current.jKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.J);
#endif
        }

        private void OnDestroy()
        {
            if (_cam != null) Destroy(_cam.gameObject);
        }
    }
}
