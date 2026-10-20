using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// A charging station for flashlights (issue #33). Any living player carrying a flashlight
    /// who stands within `radius` gets their battery topped up, whether the light is on or off.
    /// Uses a distance check rather than a collider, so it never blocks the E look-ray.
    /// Add one with Tools > Donka Phi Pisa > Flashlight > 2. Add Recharge Station To Open Scene.
    /// </summary>
    public class RechargeStation : MonoBehaviour
    {
        [Tooltip("How close (metres) a player has to stand to charge.")]
        public float radius = 2f;

        [Tooltip("Seconds to charge from empty to full.")]
        [Min(0.1f)] public float secondsToFull = 6f;

        private void Update()
        {
            if (!NetworkServer.active) return; // only the server changes charge

            float amount = Time.deltaTime / secondsToFull;
            foreach (PlayerFlashlight flashlight in PlayerFlashlight.ServerFlashlights)
            {
                if (flashlight == null || flashlight.IsDead || !flashlight.HasFlashlight) continue;
                if (flashlight.charge >= 1f) continue;
                if (!IsInRange(flashlight.transform.position)) continue;
                flashlight.ServerRecharge(amount);
            }
        }

        private bool IsInRange(Vector3 feet)
        {
            Vector3 offset = feet - transform.position;
            offset.y = 0f; // only distance across the ground matters
            return offset.sqrMagnitude <= radius * radius && Mathf.Abs(feet.y - transform.position.y) < 2.5f;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
