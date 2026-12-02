using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Characters
{
    /// <summary>
    /// Feature: dead players collapse as a ragdoll and stay on the floor until revived (instead of vanishing).
    /// Lives on "Robot" next to PlayerRagdoll and PlayerHealth. Also a small example of using PlayerRagdoll
    /// from another feature: it just asks for a ragdoll while dead and releases it when revived.
    /// Remove (or disable) this component and dead bodies vanish like before.
    /// </summary>
    [RequireComponent(typeof(PlayerRagdoll))]
    [AddComponentMenu("Donka Phi Pisa/Ragdoll On Death")]
    public class RagdollOnDeath : MonoBehaviour
    {
        private PlayerRagdoll _ragdoll;
        private Health.PlayerHealth _health;

        private void Awake()
        {
            _ragdoll = GetComponent<PlayerRagdoll>();
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _health = (root != null ? root.transform : transform).GetComponentInChildren<Health.PlayerHealth>(true);
        }

        private void Update()
        {
            if (!NetworkServer.active || _ragdoll == null || _health == null || !_ragdoll.isServer) return;
            bool down = _ragdoll.ServerIsRagdolledBy(RagdollSources.Death);
            // until released (0), and don't stand up where we fell: the revive puts us at the revive point
            // no ragdoll for someone who arrived dead (died on an earlier map): there's no body, just their empty seat
            if (_health.isDead && !down && !_health.noBody) _ragdoll.ServerRagdoll(RagdollSources.Death, 0f, default, standWhereLanded: false);
            else if ((!_health.isDead || _health.noBody) && down) _ragdoll.ServerRelease(RagdollSources.Death);
        }
    }
}
