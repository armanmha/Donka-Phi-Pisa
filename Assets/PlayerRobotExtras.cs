using Mirror;
using UnityEngine;

public class PlayerRobotExtras : NetworkBehaviour
{
    // "A player joined" pop-ups are shown by DonkaPhiPisa.Networking.PlayerJoinNotifier, which the server drives,
    // so they don't repeat when everyone respawns in a new level.

    public override void OnStartClient()
    {
        base.OnStartClient();

        // Only the local player's AudioListener should be active
        if (!isLocalPlayer)
        {
            foreach (var listener in GetComponentsInChildren<AudioListener>(true))
                listener.enabled = false;
        }
    }
}
