using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// What the title menu's buttons do. Settings opens the team's existing Settings board and Quit quits; the
    /// hosting and joining buttons only log for now, until the title scene is hooked up to the networking
    /// (OnlineLobbies / LanLobbyFinder / NetworkManager), which lives in the game scene today.
    /// </summary>
    public class TitleMenuActions : MonoBehaviour
    {
        [Tooltip("The Join by IP screen's address field.")]
        public TMP_InputField ipField;

        public void HostOnline() => NotHookedUp("Host Online");
        public void HostWifi() => NotHookedUp("Host on Wi-Fi");
        public void BrowseLobbies() => NotHookedUp("Browse Lobbies");
        public void JoinByIP() => NotHookedUp($"Join {(ipField != null ? ipField.text : "")}");

        public void OpenSettings() => SettingsMenu.Open();
        public void Quit() => PauseMenu.QuitGame();

        private static void NotHookedUp(string what) =>
            Debug.Log($"[Title Menu] {what}: not hooked up to the networking yet.");
    }
}
