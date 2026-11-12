using DonkaPhiPisa.UI;
using DonkaPhiPisa.Voice;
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

        /// <summary>The in-game Settings board's chime: left speaker, then right.</summary>
        public void TestSpeakers() => SettingsMenu.PlaySpeakerTest();

        // each settings screen's Reset to Defaults only resets what's on that screen

        public void ResetAudio()
        {
            GameSettings.MasterVolume = GameSettings.DefaultMasterVolume;
            GameSettings.AmbienceVolume = GameSettings.DefaultAmbienceVolume;
            ApplyAndSave();
        }

        public void ResetVoice()
        {
            GameSettings.VoiceVolume = GameSettings.DefaultVoiceVolume;
            GameSettings.MicVolume = GameSettings.DefaultMicVolume;
            GameSettings.MicSensitivity = GameSettings.DefaultMicSensitivity;
            PlayerVoice.PushToTalk = false;
            if (PlayerVoice.Local != null) PlayerVoice.Local.UseMicrophone("");
            else PlayerVoice.ChosenMicrophone = ""; // Automatic
            ApplyAndSave();
        }

        public void ResetControls()
        {
            GameSettings.MouseSensitivity = GameSettings.DefaultMouseSensitivity;
            GameSettings.InvertY = GameSettings.DefaultInvertY;
            ApplyAndSave();
        }

        public void ResetVideo()
        {
            GameSettings.FieldOfView = GameSettings.DefaultFieldOfView;
            GameSettings.Brightness = GameSettings.DefaultBrightness;
            GameSettings.HeadBobStrength = GameSettings.DefaultHeadBob;
            GameSettings.Fullscreen = true;
            ApplyAndSave();
        }

        private static void ApplyAndSave()
        {
            GameSettings.Apply();
            GameSettings.Save();
        }

        public void ResetKeys()
        {
            Keybinds.ResetToDefaults();
            GameSettings.ApplyKeybinds();
            TitleKeybindRow.RefreshAll();
        }

        private static void NotHookedUp(string what) =>
            Debug.Log($"[Title Menu] {what}: not hooked up to the networking yet.");
    }
}
