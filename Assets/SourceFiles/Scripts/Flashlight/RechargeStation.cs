using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// A charging station for flashlights (issue #33). Look at it and press E to plug your flashlight in:
    /// it charges while you stay nearby (the light is off while plugged in), pops off when it's full,
    /// and E again takes it back early. Walking more than `radius` away takes it with you.
    ///
    /// The SERVER decides who is plugged in and adds the charge. Needs a NetworkIdentity (so E can target it)
    /// and a collider somewhere on it (so the look-ray can hit it); the setup menu adds both.
    /// Add with Tools > Donka Phi Pisa > Flashlight > 2. Add Recharge Station To Open Scene.
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public class RechargeStation : NetworkBehaviour, IInteractable
    {
        [Tooltip("How far (metres) you can walk from the station before your flashlight comes with you.")]
        public float radius = 2.5f;

        [Tooltip("Seconds to charge from empty to full.")]
        [Min(0.1f)] public float secondsToFull = 6f;

        // ---------------- IInteractable (E) ----------------

        public string GetPrompt(PlayerInteractor player)
        {
            PlayerFlashlight flashlight = player.GetComponent<PlayerFlashlight>();
            if (flashlight != null && flashlight.chargingAt == netIdentity) return "Take flashlight";
            return "Charge flashlight";
        }

        public bool CanInteract(PlayerInteractor player)
        {
            PlayerFlashlight flashlight = player.GetComponent<PlayerFlashlight>();
            return flashlight != null && flashlight.HasFlashlight && !flashlight.IsDead;
        }

        /// <summary>Server: plugs the player's flashlight in here, or takes it back if it's already plugged in here. Refuses a full one.</summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            PlayerFlashlight flashlight = player.GetComponent<PlayerFlashlight>();
            if (flashlight == null || !flashlight.HasFlashlight || flashlight.IsDead) return;

            if (flashlight.chargingAt == netIdentity)
            {
                flashlight.chargingAt = null;
                flashlight.ServerMessage($"Took your flashlight back ({Mathf.RoundToInt(flashlight.charge * 100f)}%)");
                return;
            }

            if (flashlight.charge >= 0.99f)
            {
                flashlight.ServerMessage("Flashlight is already full");
                return;
            }

            flashlight.chargingAt = netIdentity; // also turns the light off (PlayerFlashlight's server update)
            flashlight.ServerMessage("Charging... stay close");
        }

        // ---------------- charging (server) ----------------

        /// <summary>Server: charges every flashlight plugged in here, unplugging it when it's full or its owner walks out of range.</summary>
        private void Update()
        {
            if (!isServer) return;

            float amount = Time.deltaTime / secondsToFull;
            foreach (PlayerFlashlight flashlight in PlayerFlashlight.ServerFlashlights)
            {
                if (flashlight == null || flashlight.chargingAt != netIdentity) continue;

                if (!IsInRange(flashlight.transform.position))
                {
                    flashlight.chargingAt = null;
                    flashlight.ServerMessage("Took your flashlight off the charger");
                    continue;
                }

                flashlight.ServerRecharge(amount);
                if (flashlight.charge >= 1f)
                {
                    flashlight.chargingAt = null;
                    flashlight.ServerMessage("Flashlight fully charged");
                }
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
