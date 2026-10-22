using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>What happens to you when you fail one of the frat brother's minigames.</summary>
    public enum HazingConsequence : byte
    {
        /// <summary>Nothing (you still get a strike on your pledge card).</summary>
        None,
        /// <summary>He pants you: you waddle slowly until you hold a key to pull them back up. See PlayerPants.</summary>
        Pantsed,
    }

    /// <summary>Applies consequences on the server. Add new ones to the enum and the switch below.</summary>
    public static class HazingConsequences
    {
        /// <summary>Used when nothing else is set (and by the frat brother unless you change it on him).</summary>
        public const HazingConsequence Default = HazingConsequence.Pantsed;

        public static void ServerApply(PlayerHazing player, HazingConsequence consequence)
        {
            if (player == null) return;
            switch (consequence)
            {
                case HazingConsequence.Pantsed:
                    PlayerPants pants = player.GetComponent<PlayerPants>();
                    if (pants != null) pants.ServerPants();
                    else Debug.LogWarning("[Hazing] Player has no PlayerPants. Run Tools > Donka Phi Pisa > Frat Brother NPC > 5. Add Pants Consequence To PlayerRobot Prefab.");
                    break;
            }
        }
    }
}
