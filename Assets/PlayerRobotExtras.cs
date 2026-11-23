using Mirror;
using UnityEngine;
using DonkaPhiPisa.UI;

public class PlayerRobotExtras : NetworkBehaviour
{
    // Players that appear in the first couple of seconds are ones who were
    // already in the lobby, so we don't announce them as "joined".
    private const float IgnoreWindowSeconds = 2f;
    private static float firstSpawnTime = -1f;

    public override void OnStartClient()
    {
        base.OnStartClient();

        if (firstSpawnTime < 0f)
            firstSpawnTime = Time.time;

        // Only the local player's AudioListener should be active
        if (!isLocalPlayer)
        {
            foreach (var listener in GetComponentsInChildren<AudioListener>(true))
                listener.enabled = false;

            if (Time.time - firstSpawnTime > IgnoreWindowSeconds)
            {
                Debug.Log("[PlayerRobotExtras] Another player joined.");
                var hud = FindFirstObjectByType<LobbyNotificationHUD>();
                if (hud != null)
                    hud.ShowNotification("A player joined!");
                else
                    Debug.LogWarning("[PlayerRobotExtras] No LobbyNotificationHUD found in scene.");
            }
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        if (isLocalPlayer)
            firstSpawnTime = -1f; // reset when we disconnect
    }
}
