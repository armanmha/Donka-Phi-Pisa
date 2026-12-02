using System;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Manages every PlayerConsequence on this player. Lives on "Robot" (added automatically if missing).
    ///   - Server: picks and applies consequences (weighted random, or a specific id), and clears them all when you die.
    ///   - Local player: combines their movement effects into FirstPersonController (the only thing that writes
    ///     SpeedMultiplier / SprintBlocked / JumpBlocked), and draws the banner when one hits you.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Donka Phi Pisa/Player Consequences")]
    public class PlayerConsequences : MonoBehaviour
    {
        /// <summary>Server: fired whenever a consequence is applied -> (player, consequence). Hook sounds, stats, HUD etc. here.</summary>
        public static event Action<PlayerConsequences, PlayerConsequence> ServerConsequenceApplied;

        [Tooltip("Seconds the banner stays on screen.")]
        public float bannerTime = 2.5f;

        private readonly List<PlayerConsequence> _all = new List<PlayerConsequence>();
        private NetworkIdentity _identity;
        private FirstPersonController _fpc;
        private Consumables.PlayerConsumer _consumer;
        private PlayerHealth _health;

        private string _bannerTitle, _bannerSubtitle;
        private float _bannerUntil;

        /// <summary>Every consequence on this player.</summary>
        public IReadOnlyList<PlayerConsequence> All => _all;

        public bool AnyActive
        {
            get
            {
                foreach (PlayerConsequence c in _all) if (c != null && c.IsActive) return true;
                return false;
            }
        }

        /// <summary>Should the frat brother stick around watching this player? (Any active consequence that holds him.)</summary>
        public bool HoldsHazer
        {
            get
            {
                foreach (PlayerConsequence c in _all) if (c != null && c.IsActive && c.HoldsHazer) return true;
                return false;
            }
        }

        private bool IsServer => _identity != null && _identity.isServer;
        private bool IsLocal => _identity != null && _identity.isLocalPlayer;

        private void Awake()
        {
            GetComponents(_all);
            _identity = GetComponentInParent<NetworkIdentity>();
            _fpc = GetComponent<FirstPersonController>();
            _consumer = GetComponent<Consumables.PlayerConsumer>();
            _health = (_identity != null ? _identity.transform : transform).GetComponentInChildren<PlayerHealth>(true);
        }

        // =====================================================================
        // Server
        // =====================================================================

        public PlayerConsequence Find(string id)
        {
            foreach (PlayerConsequence c in _all)
                if (c != null && string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        /// <summary>Server: apply the consequence with this id. Returns null if the player doesn't have it.</summary>
        public PlayerConsequence ServerApply(string id)
        {
            PlayerConsequence c = Find(id);
            return c != null ? ServerApply(c) : null;
        }

        public PlayerConsequence ServerApply(PlayerConsequence consequence)
        {
            if (!IsServer || consequence == null) return null;
            consequence.ServerApply();
            ServerConsequenceApplied?.Invoke(this, consequence);
            return consequence;
        }

        /// <summary>
        /// Server: weighted pick among the pickable consequences you don't already have.
        /// If you already have all of them, it re-applies one (resets it).
        /// </summary>
        public PlayerConsequence ServerApplyRandom()
        {
            PlayerConsequence pick = Pick(onlyInactive: true) ?? Pick(onlyInactive: false);
            return pick != null ? ServerApply(pick) : null;
        }

        /// <summary>A random pickable consequence, weighted by each one's weight (only ones you don't have, if asked). Null if none.</summary>
        private PlayerConsequence Pick(bool onlyInactive)
        {
            float total = 0f;
            foreach (PlayerConsequence c in _all)
                if (Pickable(c, onlyInactive)) total += c.weight;
            if (total <= 0f) return null;

            float roll = UnityEngine.Random.value * total;
            foreach (PlayerConsequence c in _all)
            {
                if (!Pickable(c, onlyInactive)) continue;
                roll -= c.weight;
                if (roll <= 0f) return c;
            }
            return null;
        }

        private static bool Pickable(PlayerConsequence c, bool onlyInactive) =>
            c != null && c.enabled && c.canBePicked && c.weight > 0f && (!onlyInactive || !c.IsActive);

        public void ServerClearAll()
        {
            if (!IsServer) return;
            foreach (PlayerConsequence c in _all)
                if (c != null && c.IsActive) c.ServerClear();
        }

        // =====================================================================
        // Both
        // =====================================================================

        private void Update()
        {
            if (IsServer && _health != null && _health.isDead && AnyActive) ServerClearAll(); // fresh start when you respawn
            if (IsLocal) ApplyMovement();
        }

        /// <summary>
        /// Local player, every frame: combines the active consequences into one speed multiplier and the sprint, jump
        /// and item blocks on your controller.
        /// </summary>
        private void ApplyMovement()
        {
            if (_fpc == null) return;
            float speed = 1f;
            bool noSprint = false, noJump = false, noItems = false;
            foreach (PlayerConsequence c in _all)
            {
                if (c == null || !c.IsActive) continue;
                speed *= c.SpeedMultiplier;
                noSprint |= c.BlocksSprint;
                noJump |= c.BlocksJump;
                noItems |= c.BlocksItems;
            }
            _fpc.SpeedMultiplier = speed;
            _fpc.SprintBlocked = noSprint;
            _fpc.JumpBlocked = noJump;
            if (_consumer != null) _consumer.Suppressed = noItems;
        }

        private void OnDisable()
        {
            if (_fpc != null) { _fpc.SpeedMultiplier = 1f; _fpc.SprintBlocked = false; _fpc.JumpBlocked = false; }
            if (_consumer != null) _consumer.Suppressed = false;
        }

        // =====================================================================
        // Banner (local player)
        // =====================================================================

        /// <summary>Local player: is a consequence banner on screen right now? (The strike card waits for it.)</summary>
        public bool BannerShowing => Time.time < _bannerUntil;

        public void ShowBanner(string title, string subtitle)
        {
            _bannerTitle = title;
            _bannerSubtitle = subtitle;
            _bannerUntil = Time.time + bannerTime;
        }

        /// <summary>Local player: the consequence banner, a big red title that slams in, then fades out.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!IsLocal) return;
            float left = _bannerUntil - Time.time;
            if (left <= 0f || string.IsNullOrEmpty(_bannerTitle)) return;

            float s = HudTheme.Scale;
            float a = Mathf.Clamp01(left / 0.6f);
            float pop = 1f + Mathf.Max(0f, left - (bannerTime - 0.3f)) * 1.5f; // slams in
            float y = Screen.height * 0.22f;
            HudTheme.Text(new Rect(0, y, Screen.width, 120f * s), _bannerTitle,
                HudTheme.Heading(96f * s * pop), new Color(HudTheme.Red.r, HudTheme.Red.g, HudTheme.Red.b, a));
            if (!string.IsNullOrEmpty(_bannerSubtitle))
                HudTheme.Text(new Rect(0, y + 110f * s, Screen.width, 40f * s), _bannerSubtitle,
                    HudTheme.Body(30f * s), new Color(HudTheme.White.r, HudTheme.White.g, HudTheme.White.b, a));
        }
    }
}
