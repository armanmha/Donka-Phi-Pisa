using System.Collections.Generic;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Characters
{
    /// <summary>
    /// Picks which fraternity pledge model this player wears. Lives on "Robot" (the object with the Animator),
    /// whose children hold every model (all but one switched off).
    ///
    /// The server hands out models so every pledge is unique: each player who joins gets a random model nobody else
    /// in the lobby is wearing (with 2 players, 2 different random pledges out of the 4). A player keeps their model
    /// for the whole run (the player object is respawned on every map, so the pick is remembered per connection),
    /// and it's freed for the next person when they leave. Only with more players than models do two match.
    /// Every client then turns that model on and points the Animator at its avatar, so the same walk/run/jump
    /// animations drive whichever body it is.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Player Model Selector")]
    public class PlayerModelSelector : NetworkBehaviour
    {
        [Tooltip("The model objects under this one, in order. One is switched on per player.")]
        public GameObject[] models = new GameObject[0];
        [Tooltip("Each model's humanoid avatar, same order as Models.")]
        public Avatar[] avatars = new Avatar[0];

        /// <summary>Which model this player wears (synced).</summary>
        [Header("Animations")]
        [Tooltip("Use Arman's Mixamo idle / walk / run for the pledges instead of the original Starter Assets ones. " +
                 "Toggle it in Play mode to compare.")]
        public bool usePledgeAnimations = true;
        [Tooltip("Arman's animations (made by Tools > Donka Phi Pisa > Player > Use Pledge Animations).")]
        public RuntimeAnimatorController pledgeAnimations;

        [Header("Camera")]
        [Tooltip("Put the first-person camera at the model's eyes (found from its head bone).")]
        public bool matchCameraToEyes = true;
        [Tooltip("Nudge the eye height up (+) or down (-), metres.")]
        public float eyeHeightOffset = 0f;

        [SyncVar(hook = nameof(OnModelChanged))] public int modelIndex;

        /// <summary>Server: which model each connected player was given. Kept across map changes (the player object is
        /// destroyed and respawned on every map, the connection isn't), so nobody changes body mid-run.</summary>
        private static readonly Dictionary<NetworkConnectionToClient, int> Taken = new Dictionary<NetworkConnectionToClient, int>();

        public GameObject CurrentModel => models != null && modelIndex >= 0 && modelIndex < models.Length ? models[modelIndex] : null;

        /// <summary>Server: this player's model: the one they already had this run, or a random one nobody is wearing.</summary>
        public override void OnStartServer()
        {
            int count = models != null ? models.Length : 0;
            if (count > 0) modelIndex = ServerPickModel(connectionToClient, count);
            Apply(modelIndex);
        }

        /// <summary>
        /// Server: forgets players who left (their model is free again), then returns this connection's model: the same
        /// one as before if it had one, else a random model no connected player has. More players than models: the
        /// least-worn one (random among ties).
        /// </summary>
        private static int ServerPickModel(NetworkConnectionToClient conn, int count)
        {
            // players who left (or a lobby from an earlier session) free their model
            var gone = new List<NetworkConnectionToClient>();
            foreach (NetworkConnectionToClient c in Taken.Keys)
                if (c == null || !NetworkServer.connections.TryGetValue(c.connectionId, out NetworkConnectionToClient live) || live != c)
                    gone.Add(c);
            foreach (NetworkConnectionToClient c in gone) Taken.Remove(c);

            if (conn != null && Taken.TryGetValue(conn, out int had) && had >= 0 && had < count) return had;

            var worn = new int[count];
            foreach (KeyValuePair<NetworkConnectionToClient, int> kv in Taken)
                if (kv.Key != conn && kv.Value >= 0 && kv.Value < count) worn[kv.Value]++;
            int fewest = int.MaxValue;
            for (int i = 0; i < count; i++) fewest = Mathf.Min(fewest, worn[i]);
            var options = new List<int>();
            for (int i = 0; i < count; i++) if (worn[i] == fewest) options.Add(i); // nobody's wearing these (normally)
            int pick = options[Random.Range(0, options.Count)];

            if (conn != null) Taken[conn] = pick;
            if (fewest > 0) Debug.LogWarning($"[Player] More players than pledge models ({count}): someone has to share one.");
            return pick;
        }

        public override void OnStartClient() => Apply(modelIndex);

        public override void OnStartLocalPlayer() => Apply(modelIndex); // again, so your own body is hidden from your camera

        private void OnModelChanged(int was, int now) => Apply(now);

        private Transform _unusedModels;

        /// <summary>
        /// Every game: shows model <paramref name="index"/> (parking the others outside the Animator), points the Animator at its
        /// avatar, moves the camera to its eyes, and on your own player hides the body from your camera (shadow only).
        /// </summary>
        private void Apply(int index)
        {
            if (models == null || models.Length == 0) return;
            index = Mathf.Clamp(index, 0, models.Length - 1);

            // Only the chosen model may sit under the Animator. The models' skeletons share bone names (they're all
            // Mixamo rigs), and the Animator finds bones by name, first match wins, even in switched-off models:
            // leave the others under it and it animates their hidden skeleton while the visible one stays in a
            // T-pose. So the unused ones wait in a holder beside this object instead.
            if (_unusedModels == null)
            {
                _unusedModels = new GameObject("Unused Models").transform;
                _unusedModels.SetParent(transform.parent, false); // beside this object, never under its Animator
                _unusedModels.gameObject.SetActive(false);
            }
            for (int i = 0; i < models.Length; i++)
            {
                if (models[i] == null) continue;
                models[i].transform.SetParent(i == index ? transform : _unusedModels, false);
                models[i].SetActive(i == index);
            }

            Animator animator = GetComponent<Animator>();
            ApplyAnimations(animator);
            if (animator != null)
            {
                if (avatars != null && index < avatars.Length && avatars[index] != null) animator.avatar = avatars[index];
                animator.Rebind(); // always: the skeleton under it just changed
            }

            FirstPersonController fpc = GetComponent<FirstPersonController>();
            if (fpc != null && matchCameraToEyes && animator != null && animator.isHuman)
            {
                float? eyes = EyeHeight(animator);
                if (eyes.HasValue) fpc.SetStandingCameraHeight(eyes.Value + eyeHeightOffset);
            }

            // your own body: hidden from your own camera (shadow only), like before
            if (fpc != null && models[index] != null)
            {
                fpc.BodyRoot = models[index].transform;
                if (isLocalPlayer && fpc.HideOwnBody)
                    foreach (Renderer r in models[index].GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        private RuntimeAnimatorController _originalAnimations;

        /// <summary>Uses Arman's animations or the original Starter Assets ones, depending on <see cref="usePledgeAnimations"/>.</summary>
        private void ApplyAnimations(Animator animator)
        {
            if (animator == null) return;
            if (_originalAnimations == null) _originalAnimations = animator.runtimeAnimatorController;
            RuntimeAnimatorController wanted = usePledgeAnimations && pledgeAnimations != null ? pledgeAnimations : _originalAnimations;
            if (wanted != null && animator.runtimeAnimatorController != wanted) animator.runtimeAnimatorController = wanted;
        }

        // flip "Use Pledge Animations" during Play mode to compare
        protected override void OnValidate()
        {
            base.OnValidate();
            if (Application.isPlaying && isActiveAndEnabled) ApplyAnimations(GetComponent<Animator>());
        }

        /// <summary>The model's eye height above this object's origin, from its eye bones (or a bit above the head bone).</summary>
        private float? EyeHeight(Animator animator)
        {
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightEye);
            Vector3 eyes;
            if (left != null && right != null) eyes = (left.position + right.position) * 0.5f;
            else
            {
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (head == null) return null;
                eyes = head.position + transform.up * 0.1f; // the head bone sits at the base of the skull
            }
            return transform.InverseTransformPoint(eyes).y;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Taken.Clear();
    }
}
