using DonkaPhiPisa.Networking;
using DonkaPhiPisa.Levels;
using DonkaPhiPisa.UI;
using DonkaPhiPisa.Voice;
using Mirror;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// What the title menu's buttons do: hosting and joining through the NetworkManager the title screen carries
    /// (set up by Tools > Donka Phi Pisa > Title Screen > Set Up Networking), Settings resets, Quit.
    /// Once connected, the NetworkManager loads everyone into the game scene; leaving a game comes back here.
    /// Shows what's happening ("Connecting...", "Couldn't connect.") on the status line next to Back.
    /// </summary>
    public class TitleMenuActions : MonoBehaviour
    {
        [Tooltip("The Join by IP screen's address field.")]
        public TMP_InputField ipField;

        [Tooltip("The status line next to Back.")]
        public TMP_Text statusText;

        /// <summary>True while a client is trying to connect (Esc cancels it instead of going Back).</summary>
        public static bool Connecting => NetworkClient.active && !NetworkClient.isConnected;

        /// <summary>The frame Esc cancelled a connection on (so the same Esc doesn't also go Back).</summary>
        public static int CancelledFrame { get; private set; } = -1;

        private string _message = "";
        private bool _hostOnlineWhenReady;
        private bool _wasConnecting;
        private string _target = "";

        private static NetworkManager Manager => NetworkManager.singleton;

        private static T Part<T>() where T : Component
        {
            if (Manager == null) return null;
            T part = Manager.GetComponent<T>();
            return part != null ? part : Manager.gameObject.AddComponent<T>();
        }

        public static OnlineLobbies Online => Part<OnlineLobbies>();
        public static LanLobbyFinder Lan => Part<LanLobbyFinder>();

        private bool Busy => Manager == null || NetworkClient.active || NetworkServer.active
                             || (Online != null && Online.Status == OnlineLobbies.State.Busy);

        // ---------------- hosting ----------------

        public void HostWifi()
        {
            if (Busy) return;
            _hostOnlineWhenReady = false;
            _message = "Starting game...";
            DonkaPhiPisa.Networking.ReadyLobby.PrepareHost(Manager); // wait in a lobby on the title screen first (#288)
            Manager.StartHost();
        }

        /// <summary>The demo button: hosts a demo game (Forest1 then Forest2, fixed objectives, then "Demo complete"). See DemoRun.</summary>
        public void HostDemo()
        {
            if (Busy) return;
            _hostOnlineWhenReady = false;
            _message = "Starting demo...";
            DonkaPhiPisa.Levels.DemoRun.HostDemo();
        }

        /// <summary>Hosts an online lobby, or waits and hosts once sign-in finishes. Shows why if online play isn't available.</summary>
        public void HostOnline()
        {
            if (Busy) return;
            OnlineLobbies online = Online;
            if (online == null || online.Status == OnlineLobbies.State.Failed)
            {
                _message = online != null && !string.IsNullOrEmpty(online.Message) ? online.Message : "Online play isn't available.";
                return;
            }
            if (online.Available) online.Host();
            else _hostOnlineWhenReady = true; // still signing in: host as soon as it's done
        }

        // ---------------- joining ----------------

        //game mode
        //which host button opened the game mode screen
        private bool _hostOnline;
        
        //host online was pressed
        public void ChooseOnline() => _hostOnline = true;

        //host on wifi was pressed
        public void ChooseWifi() => _hostOnline = false;

        /// <summary>
        /// Set by TitleLobbyScreen: shows the Your Name screen, then runs the action once you've confirmed it. Returns false
        /// if it can't ask (no such screen), and the action just goes ahead.
        /// </summary>
        public static System.Func<System.Action, bool> AskName;
        private bool _nameGiven;

        /// <summary>
        /// Hosting and joining ask for your name first: true means the name screen is up and will run
        /// <paramref name="then"/> (which comes back through here and goes ahead) once you've confirmed it.
        /// </summary>
        private bool AskedNameFirst(System.Action then)
        {
            if (_nameGiven) { _nameGiven = false; return false; }
            return AskName != null && AskName(() => { _nameGiven = true; then(); });
        }

        public void PlayTutorial() => StartGame(GameMode.Mode.Tutorial);
        public void PlayForest() => StartGame(GameMode.Mode.Forest);

        /// <summary> Forest1, Forest2, then Demo Complete, and back to the menu </summary>
        public void PlayDemo()
        {
            if (Busy) return;
            if (AskedNameFirst(PlayDemo)) return;
            GameMode.Current = GameMode.Mode.Demo;
            // online or Wi-Fi, whichever Play button led here (it used to always host on Wi-Fi)
            DonkaPhiPisa.Levels.DemoRun.Prepare();
            if (_hostOnline) HostOnline(); else HostWifi();
            if (!Busy && !_hostOnlineWhenReady) DonkaPhiPisa.Levels.DemoRun.Cancel(); // couldn't host: not a demo after all
        }

        /// <summary>A Game Mode button: sets the mode and its first map, then hosts online or on Wi-Fi, whichever Play button led here.</summary>
        private void StartGame(GameMode.Mode mode)
        {
            if (Busy)
            {
                return;
            }
            if (AskedNameFirst(() => StartGame(mode))) return;

            GameMode.Current = mode;
            Manager.onlineScene = GameMode.FirstScene(mode);
            if (_hostOnline)
            {
                HostOnline();
            }
            else
            {
                HostWifi();
            }
        }


        /// <summary>Join by IP's Join button: connects to the typed address (an ":port" on the end sets the port too).</summary>
        public void JoinByIP()
        {
            if (Busy) return;
            string address = ipField != null ? ipField.text.Trim() : "";
            if (address.Length == 0)
            {
                _message = "Type the host's IP address first.";
                return;
            }
            if (AskedNameFirst(JoinByIP)) return;

            // "192.168.1.5:7777" sets the port too
            int colon = address.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(address.Substring(colon + 1), out ushort port) && Transport.active is PortTransport portTransport)
            {
                portTransport.Port = port;
                address = address.Substring(0, colon);
            }

            Manager.networkAddress = address;
            _target = address;
            Manager.StartClient();
        }

        public void JoinOnline(OnlineLobbies.OnlineLobby lobby)
        {
            if (Busy || Online == null) return;
            if (lobby.Full) { _message = "That lobby is full."; return; }
            if (AskedNameFirst(() => JoinOnline(lobby))) return;
            _target = lobby.name;
            Online.Join(lobby);
        }

        public void JoinLan(LanLobbyFinder.LanGame game)
        {
            if (Busy || Lan == null) return;
            if (AskedNameFirst(() => JoinLan(game))) return;
            _target = game.Address;
            Lan.Join(game);
        }

        /// <summary>Esc while connecting: stops trying (and any wait to host online), without it counting as a failed connection.</summary>
        public void CancelConnecting()
        {
            _hostOnlineWhenReady = false;
            if (Connecting) Manager.StopClient();
            CancelledFrame = Time.frameCount;
            _wasConnecting = false; // not a failure
            _message = "Cancelled.";
        }

        // ---------------- settings ----------------

        public void OpenSettings() => SettingsMenu.Open();
        public void Quit() => PauseMenu.QuitGame();

        // pause menu (in a game)
        public void Resume() => PauseMenu.Resume();
        public void LeaveGame() => PauseMenu.Leave();

        /// <summary>The in-game Settings board's chime: left speaker, then right.</summary>
        public void TestSpeakers() => SettingsMenu.PlaySpeakerTest();

        // each settings screen's Reset to Defaults only resets what's on that screen

        public void ResetAudio()
        {
            GameSettings.MasterVolume = GameSettings.DefaultMasterVolume;
            GameSettings.AmbienceVolume = GameSettings.DefaultAmbienceVolume;
            GameSettings.VoiceLinesVolume = GameSettings.DefaultVoiceLinesVolume;
            ApplyAndSave();
        }

        /// <summary>Voice screen defaults: volumes and sensitivity, Push to Talk off, microphone back to Automatic.</summary>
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

        /// <summary>Video screen defaults: field of view, brightness, head bob, Fullscreen on, and Ping / FPS.</summary>
        public void ResetVideo()
        {
            GameSettings.FieldOfView = GameSettings.DefaultFieldOfView;
            GameSettings.Brightness = GameSettings.DefaultBrightness;
            GameSettings.HeadBobStrength = GameSettings.DefaultHeadBob;
            GameSettings.Fullscreen = true;
            GameSettings.ShowStats = GameSettings.DefaultShowStats;
            ApplyAndSave();
        }

        public void ResetAccessibility()
        {
            GameSettings.Colorblind = GameSettings.DefaultColorblind;
            GameSettings.ReduceFlashing = GameSettings.DefaultReduceFlashing;
            ApplyAndSave();
        }

        public void ResetKeys()
        {
            Keybinds.ResetToDefaults();
            GameSettings.ApplyKeybinds();
            TitleKeybindRow.RefreshAll();
        }

        private static void ApplyAndSave()
        {
            GameSettings.Apply();
            GameSettings.Save();
        }

        // ---------------- status ----------------

        /// <summary>
        /// Hosts online once sign-in is done (if asked to), lets Esc cancel a connection, notices a failed one,
        /// and keeps the status line up to date.
        /// </summary>
        private void Update()
        {
            OnlineLobbies online = Online;

            if (_hostOnlineWhenReady && online != null)
            {
                if (online.Available) { _hostOnlineWhenReady = false; online.Host(); }
                else if (online.Status == OnlineLobbies.State.Failed) { _hostOnlineWhenReady = false; _message = online.Message; }
            }

            if (Connecting && EscPressed()) CancelConnecting();

            // a connection attempt that ended without getting in
            if (_wasConnecting && !NetworkClient.active && !NetworkClient.isConnected)
                _message = string.IsNullOrEmpty(_target) ? "Couldn't connect." : $"Couldn't connect to {_target}.";
            _wasConnecting = Connecting;

            if (statusText == null) return;
            string shown;
            if (Connecting) shown = string.IsNullOrEmpty(_target) ? "Connecting...   [Esc] cancel" : $"Connecting to {_target}...   [Esc] cancel";
            else if (DonkaPhiPisa.Networking.ReadyLobby.InLobby) shown = DonkaPhiPisa.Networking.RejoinInfo.Line()?.Replace("rejoin", "join") ?? "";
            else if (NetworkServer.active) shown = "Starting game...";
            else if (_hostOnlineWhenReady) shown = "Signing in to play online...";
            else if (online != null && online.Status == OnlineLobbies.State.Busy) shown = online.Message;
            else shown = _message;
            statusText.text = shown;
        }

        private static bool EscPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }
}
