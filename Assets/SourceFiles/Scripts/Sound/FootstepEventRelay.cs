namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// Sits next to an NPC's Animator and receives its animations' footstep markers ("OnFootstep", and "OnLand" from the
    /// same starter animation set), passing the footsteps on to WalkerFootsteps. Without a receiver Unity logs an
    /// error every step ("AnimationEvent 'OnFootstep' has no receiver"). Added by WalkerFootsteps.
    /// </summary>
    public class FootstepEventRelay : UnityEngine.MonoBehaviour
    {
        public WalkerFootsteps steps;

        private void OnFootstep(UnityEngine.AnimationEvent e)
        {
            // walk and run blend together: only the clip that's mostly playing counts, so each step sounds once
            if (e.animatorClipInfo.weight > 0.5f && steps != null) steps.AnimationStep();
        }

        private void OnLand(UnityEngine.AnimationEvent e) { } // (landing from a jump: NPCs don't jump)
    }
}
