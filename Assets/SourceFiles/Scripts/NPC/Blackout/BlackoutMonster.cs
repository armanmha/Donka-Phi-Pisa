using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Health;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary> The Blackout: a monster only drunk players can see. It exists on the server for everyone
    /// but each computer decides whether to draw it from its own player's drunk level. </summary>

    [AddComponentMenu("Donka Phi Pisa/The Blackout")]
    public class BlackoutMonster : NetworkBehaviour
    {
        [Header("Drunk stages")]
        [Tooltip("You start seeing it from your drunk level (0 = sober, 1 = wasted)")]
         [Range(0f, 1f)] public float buzzedLevel = 0.15f;

         private Renderer[] _renderers;
         private bool _visible = true;

         private NetworkIdentity _localPlayer;
         private DrunkEffects _localDrunk;
         private PlayerHealth _localHealth;

        private void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            SetVisible(false);
        }

        private void Update()
        {
            SetVisible(LocalDrunkLevel() >= buzzedLevel);
        }

        private float LocalDrunkLevel()
        {
            NetworkIdentity local = NetworkClient.localPlayer;
            if (local == null)
            {
                return 0f;
            }

            if (local != _localPlayer)
            {
                _localPlayer = local;
                _localDrunk = local.GetComponentInChildren<DrunkEffects>(true); 
                _localHealth = local.GetComponentInChildren<PlayerHealth>(true); 
            }

            if (_localDrunk == null)
            {
                return 0f;
            }
            if (_localHealth != null && _localHealth.isDead)
            {
                return 0f;
            }
            return _localDrunk.Level;
        }

        private void SetVisible (bool visible)
        {
            if (visible == _visible) return;
            _visible = visible;

            foreach (Renderer r in _renderers) {
                if (r != null) r.enabled = visible;

            }
        }
    }
}