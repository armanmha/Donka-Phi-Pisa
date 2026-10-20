using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Player health. Lives on the "Robot" object next to FirstPersonController.
    /// The SERVER owns the number: only server code calls TakeDamage / Heal
    /// (enemies, traps, DamageZone...). Every client just reads the synced value.
    /// At 0 the player dies, loses control, and respawns after respawnDelay seconds.
    /// </summary>
    public class PlayerHealth : NetworkBehaviour
    {
        [Min(1)] public int maxHealth = 100;

        [Tooltip("Seconds between dying and respawning.")]
        public float respawnDelay = 5f;

        [Tooltip("Scripts switched off while dead. Leave empty to use FirstPersonController " +
                 "(and PlayerInteractor, if the inventory system is in the project).")]
        public Behaviour[] disableWhenDead;

        [Header("Testing")]
        [Tooltip("K = hurt yourself 10, H = heal 10. Only works in the Editor and development builds.")]
        public bool debugKeys = true;

        [SyncVar(hook = nameof(OnHealthChanged))] public int health = 100;
        [SyncVar(hook = nameof(OnDeadChanged))] public bool isDead;

        /// <summary>Every player's health on the server (used by DamageZone and future enemies).</summary>
        public static readonly HashSet<PlayerHealth> ServerPlayers = new HashSet<PlayerHealth>();

        /// <summary>Fires on every client (and host) when health changes: (oldValue, newValue).</summary>
        public event Action<int, int> HealthChanged;

        public float Fraction => maxHealth > 0 ? (float)health / maxHealth : 0f;

        /// <summary>Time.time of the last hit, for the HUD's red flash.</summary>
        public float LastHitTime { get; private set; } = -100f;

        /// <summary>Time.time when this player should respawn, for the HUD countdown.</summary>
        public float RespawnAt { get; private set; }

        private RespawnPlayer _respawn;

        private void Awake()
        {
            _respawn = GetComponent<RespawnPlayer>();

            if (disableWhenDead == null || disableWhenDead.Length == 0)
            {
                // found by name so health doesn't depend on the inventory scripts existing
                var found = new List<Behaviour>();
                FirstPersonController controller = GetComponent<FirstPersonController>();
                if (controller != null) found.Add(controller);
                if (GetComponent("PlayerInteractor") is Behaviour interactor) found.Add(interactor);
                disableWhenDead = found.ToArray();
            }
        }

        public override void OnStartServer()
        {
            health = maxHealth;
            isDead = false;
            ServerPlayers.Add(this);
        }

        public override void OnStopServer()
        {
            ServerPlayers.Remove(this);
        }

        // ---------------- server API ----------------

        [Server]
        public void TakeDamage(int amount)
        {
            if (isDead || amount <= 0) return;
            health = Mathf.Max(0, health - amount);
            if (health == 0) Die();
        }

        [Server]
        public void Heal(int amount)
        {
            if (isDead || amount <= 0) return;
            health = Mathf.Min(maxHealth, health + amount);
        }

        [Server]
        private void Die()
        {
            isDead = true;
            StartCoroutine(RespawnAfterDelay());
        }

        [Server]
        private IEnumerator RespawnAfterDelay()
        {
            yield return new WaitForSeconds(respawnDelay);
            health = maxHealth;
            isDead = false;
            TargetRespawn();
        }

        /// <summary>The owning client moves itself back to spawn (its NetworkTransform syncs the position).</summary>
        [TargetRpc]
        private void TargetRespawn()
        {
            if (_respawn != null) _respawn.Respawn();
            else Debug.LogWarning("[PlayerHealth] No RespawnPlayer on this object, so the player respawns where they died.");
        }

        // ---------------- hooks (run on every client, and on the host) ----------------

        private void OnHealthChanged(int oldValue, int newValue)
        {
            if (newValue < oldValue) LastHitTime = Time.time;
            HealthChanged?.Invoke(oldValue, newValue);
        }

        private void OnDeadChanged(bool wasDead, bool nowDead)
        {
            if (nowDead) RespawnAt = Time.time + respawnDelay;
            if (isLocalPlayer) SetControlsEnabled(!nowDead);
        }

        private void SetControlsEnabled(bool on)
        {
            // dead players can't walk, look around, pick up or drop
            foreach (Behaviour b in disableWhenDead)
                if (b != null) b.enabled = on;
        }

        // ---------------- testing ----------------

        private void Update()
        {
            if (!isLocalPlayer || !debugKeys || !DebugAllowed) return;
            if (KeyPressed(KeyCodeHurt)) CmdDebugDamage(10);
            if (KeyPressed(KeyCodeHeal)) CmdDebugHeal(10);
        }

        private static bool DebugAllowed => Application.isEditor || Debug.isDebugBuild;

        [Command]
        private void CmdDebugDamage(int amount)
        {
            if (DebugAllowed) TakeDamage(amount);
        }

        [Command]
        private void CmdDebugHeal(int amount)
        {
            if (DebugAllowed) Heal(amount);
        }

#if ENABLE_INPUT_SYSTEM
        private const Key KeyCodeHurt = Key.K;
        private const Key KeyCodeHeal = Key.H;
        private static bool KeyPressed(Key key) => Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
#else
        private const KeyCode KeyCodeHurt = KeyCode.K;
        private const KeyCode KeyCodeHeal = KeyCode.H;
        private static bool KeyPressed(KeyCode key) => Input.GetKeyDown(key);
#endif
    }
}
