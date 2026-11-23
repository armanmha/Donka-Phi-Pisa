using System.Collections.Generic;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// Tutorial: the first time each player walks into this box, the frat brother jump scares them and hazes them
    /// (by default the chug minigame: a "welcome drink"). Server only; the box is checked by position, no physics needed.
    /// Put it on an empty GameObject; the box is drawn in the Scene view.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Frat Brother Intro Trigger")]
    public class FratBrotherIntroTrigger : MonoBehaviour
    {
        [Tooltip("Size of the trigger box, in metres (centred on this object).")]
        public Vector3 size = new Vector3(4f, 2.5f, 4f);
        [Tooltip("What he does after the scare: -1 = run off, 0 = push-ups, 1 = chug, 2 = rock paper scissors, -2 = random.")]
        public int outcome = 1;
        [Tooltip("Which frat brother. Empty = the first one in the scene.")]
        public FratBrotherNPC brother;
        [Tooltip("Only once per player (otherwise every time they walk back in, if he's free).")]
        public bool oncePerPlayer = true;
        [Tooltip("Players start this level without a flashlight and get it when this encounter happens to them " +
                 "(the frat house basement welcome).")]
        public bool unlocksFlashlight;

        private static int _flashlightUnlockers;
        /// <summary>Is there a trigger in the level that hands out the flashlight? (then players start without one)</summary>
        public static bool AnyUnlocksFlashlight => _flashlightUnlockers > 0;

        private void OnEnable() { if (unlocksFlashlight) _flashlightUnlockers++; }
        private void OnDisable() { if (unlocksFlashlight) _flashlightUnlockers--; }

        private readonly HashSet<PlayerHazing> _done = new HashSet<PlayerHazing>();
        private float _nextCheck;

        private void Update()
        {
            if (!NetworkServer.active || Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.2f;

            if (brother == null) brother = FindFirstObjectByType<FratBrotherNPC>();
            if (brother == null) return;

            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || (oncePerPlayer && _done.Contains(p))) continue;
                Vector3 local = transform.InverseTransformPoint(p.transform.position + Vector3.up * 0.5f);
                if (Mathf.Abs(local.x) > size.x * 0.5f || Mathf.Abs(local.y) > size.y * 0.5f || Mathf.Abs(local.z) > size.z * 0.5f) continue;

                if (brother.ServerForceEncounter(p, outcome))
                {
                    _done.Add(p);
                    if (unlocksFlashlight && p.TryGetComponent(out DonkaPhiPisa.Flashlight.PlayerFlashlight light)) light.ServerUnlock();
                }
                return; // one at a time
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, size);
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}
