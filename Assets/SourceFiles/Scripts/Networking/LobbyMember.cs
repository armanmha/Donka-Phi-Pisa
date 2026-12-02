using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// A player's stand-in while the game waits in the ready-up lobby (ReadyLobby): an invisible networked player
    /// carrying just PlayerVoice, so everyone in the lobby can talk before the game starts. No body, no controls.
    /// It sits on whoever is listening on this computer (each computer moves its own copies), so every voice plays at
    /// full volume, like a party chat. Removed when the host presses Start Game; the real character is made on the map.
    /// </summary>
    public class LobbyMember : MonoBehaviour
    {
        private AudioListener _ears;

        /// <summary>True if the local player is only a lobby stand-in (not a character in a game).</summary>
        public static bool LocalIsMember =>
            Mirror.NetworkClient.localPlayer != null && Mirror.NetworkClient.localPlayer.GetComponent<LobbyMember>() != null;

        /// <summary>Whether this player object is a real character in a game (not a lobby stand-in).</summary>
        public static bool HasGameBody =>
            Mirror.NetworkClient.localPlayer != null && Mirror.NetworkClient.localPlayer.GetComponent<LobbyMember>() == null;

        /// <summary>Follows this computer's ears (voices play from 1.6 m above us, so put us 1.6 m below them).</summary>
        private void LateUpdate()
        {
            if (_ears == null || !_ears.isActiveAndEnabled) _ears = FindAnyObjectByType<AudioListener>();
            if (_ears != null) transform.position = _ears.transform.position - Vector3.up * 1.6f;
        }
    }
}
