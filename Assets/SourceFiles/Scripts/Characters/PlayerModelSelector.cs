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
    /// The server hands out models so players look different: each new player gets whichever model the fewest
    /// players are wearing (pledge 1 = the suit guy, pledge 2 = the gym bro, then they alternate).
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

        private static readonly List<PlayerModelSelector> ServerPlayers = new List<PlayerModelSelector>();

        public GameObject CurrentModel => models != null && modelIndex >= 0 && modelIndex < models.Length ? models[modelIndex] : null;

        /// <summary>Server: gives this new player whichever model the fewest players are wearing.</summary>
        public override void OnStartServer()
        {
            // the least-worn model, so friends can tell each other apart
            int count = models != null ? models.Length : 0;
            if (count > 0)
            {
                var used = new int[count];
                foreach (PlayerModelSelector p in ServerPlayers)
                    if (p != null && p.modelIndex >= 0 && p.modelIndex < count) used[p.modelIndex]++;
                int best = 0;
                for (int i = 1; i < count; i++) if (used[i] < used[best]) best = i;
                modelIndex = best;
            }
            ServerPlayers.Add(this);
            Apply(modelIndex);
        }

        public override void OnStopServer() => ServerPlayers.Remove(this);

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
        private static void ResetStatics() => ServerPlayers.Clear();
    }
}
