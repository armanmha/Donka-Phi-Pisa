using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Entry point the hazing code uses when you fail a minigame. It doesn't know about any specific consequence:
    /// it hands off to the player's PlayerConsequences, which picks one of the PlayerConsequence components on the player.
    /// </summary>
    public static class HazingConsequences
    {
        /// <summary>
        /// Server: punish <paramref name="player"/> for failing. <paramref name="forcedId"/> picks a specific consequence
        /// (e.g. "pantsed"); leave it empty to let the player's consequences pick by weight.
        /// </summary>
        public static PlayerConsequence ServerApplyFailure(PlayerHazing player, string forcedId = null)
        {
            if (player == null) return null;
            PlayerConsequences consequences = player.GetComponent<PlayerConsequences>();
            if (consequences == null)
            {
                Debug.LogWarning("[Hazing] Player has no consequences. Run Tools > Donka Phi Pisa > Frat Brother NPC > 5. Add Consequences To PlayerRobot Prefab.");
                return null;
            }

            if (!string.IsNullOrWhiteSpace(forcedId))
            {
                PlayerConsequence forced = consequences.ServerApply(forcedId);
                if (forced != null) return forced;
                Debug.LogWarning($"[Hazing] No consequence with id \"{forcedId}\" on the player; picking one instead.");
            }
            return consequences.ServerApplyRandom();
        }
    }
}
