using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Base class for anything the frat brother does to you when you fail a minigame (pantsed, slapped, forced drink, ...).
    /// Each consequence is its own component on the "Robot" object of the PlayerRobot prefab.
    ///
    /// ADDING A NEW CONSEQUENCE
    ///   1. Make a class that extends PlayerConsequence (copy PlayerPants as a template).
    ///   2. Give it an <see cref="Id"/>, a <see cref="DisplayName"/> (the banner) and a [SyncVar] that says whether it's on.
    ///   3. Implement <see cref="ServerApply"/> / <see cref="ServerClear"/> to flip that SyncVar, and call
    ///      <see cref="ShowBanner"/> from its hook when it turns on.
    ///      Instant consequences (e.g. PlayerSlap) just return false from IsActive and do their thing in ServerApply,
    ///      showing the banner from a ClientRpc instead.
    ///   4. Want it to slow you down or stop sprinting? Override <see cref="SpeedMultiplier"/> / <see cref="BlocksSprint"/> / <see cref="BlocksJump"/>.
    ///      Don't write to FirstPersonController yourself; PlayerConsequences combines every consequence's values.
    ///   5. Add the component to Robot in the PlayerRobot prefab. That's it: the frat brother picks among
    ///      every consequence on the player (by <see cref="weight"/>), and they all clear when you die.
    /// Nothing else (the NPC, PlayerHazing, the minigames) needs to change.
    /// </summary>
    public abstract class PlayerConsequence : NetworkBehaviour
    {
        [Header("Picking")]
        [Tooltip("Can the frat brother pick this consequence?")]
        public bool canBePicked = true;
        [Tooltip("How likely it is to be picked compared to the other consequences.")]
        [Min(0f)] public float weight = 1f;

        /// <summary>Stable id used to force a specific consequence (e.g. on the frat brother). Lowercase, no spaces.</summary>
        public abstract string Id { get; }
        /// <summary>Big banner text when it happens, e.g. "PANTSED!".</summary>
        public abstract string DisplayName { get; }
        /// <summary>Smaller line under the banner.</summary>
        public virtual string Description => "";

        /// <summary>Is it currently happening to this player? (Should be backed by a SyncVar so every client agrees.)</summary>
        public abstract bool IsActive { get; }

        /// <summary>Multiplies your movement speed while active (1 = no effect, 0 = can't move).</summary>
        public virtual float SpeedMultiplier => 1f;
        /// <summary>Stops sprinting while active.</summary>
        public virtual bool BlocksSprint => false;
        /// <summary>Stops jumping while active.</summary>
        public virtual bool BlocksJump => false;
        /// <summary>Stops you using your own items (drinking from your inventory) while active.</summary>
        public virtual bool BlocksItems => false;
        /// <summary>The frat brother stays and watches you until this ends, instead of running off.</summary>
        public virtual bool HoldsHazer => false;

        /// <summary>Server: start the consequence.</summary>
        public abstract void ServerApply();
        /// <summary>Server: end it (you recovered, died, or a test reset).</summary>
        public abstract void ServerClear();

        protected PlayerConsequences Manager { get; private set; }

        protected virtual void Awake()
        {
            Manager = GetComponent<PlayerConsequences>();
            if (Manager == null) Manager = gameObject.AddComponent<PlayerConsequences>();
        }

        /// <summary>Local player: show this consequence's banner. Call it from your SyncVar hook when it turns on.</summary>
        protected void ShowBanner()
        {
            if (isLocalPlayer && Manager != null) Manager.ShowBanner(DisplayName, Description);
        }

        [ContextMenu("Test: apply (play mode, host)")]
        private void TestApply() { if (isServer) Manager.ServerApply(this); }

        [ContextMenu("Test: clear (play mode, host)")]
        private void TestClear() { if (isServer) ServerClear(); }
    }
}
