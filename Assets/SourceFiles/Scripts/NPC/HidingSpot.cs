using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// OPTIONAL: drop this on an empty GameObject behind a tree, door, dumpster... to suggest a good hiding spot.
    /// The frat brother already finds cover on his own; these are just preferred when they're hidden from players.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Hiding Spot")]
    public class HidingSpot : MonoBehaviour
    {
        public static readonly List<HidingSpot> All = new List<HidingSpot>();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.8f, 0.2f, 0.9f, 0.8f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.4f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 1.8f);
        }
    }
}
