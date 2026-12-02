using System.Collections.Generic;
using Epic.OnlineServices;
using Epic.OnlineServices.Lobby;
using EpicTransport;
using Mirror;
using UnityEngine;
using LobbyAttribute = Epic.OnlineServices.Lobby.Attribute;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// Online play from anywhere, through Epic Online Services (EOS). Lives next to the NetworkManager
    /// (BigNetworkManagerHUD adds it if it's missing).
    ///
    /// Signs in anonymously with this computer's device ID and your PlayerName (no Epic account needed), then:
    ///   Host  - makes a public EOS lobby called "&lt;name&gt;'s lobby" and starts hosting over Epic's relay.
    ///   List  - finds everyone's lobbies (name and player count), refreshed every few seconds while it's open.
    ///   Join  - joins the lobby, reads the host's EOS id from it and connects to them over the relay.
    /// Leaving the game leaves the lobby (the host leaving closes it).
    ///
    /// Mirror talks over EOS only for online games: the NetworkManager's transport is switched to EosTransport while
    /// one is running and back to the scene's transport (KCP, for Wi-Fi and IP games) otherwise. Voice chat and
    /// everything else go through Mirror, so they work the same online.
    ///
    /// Needs the game's keys from the Epic Developer Portal in Assets/SourceFiles/Resources/EOS/EosApiKey.asset.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Donka Phi Pisa/Online Lobbies (EOS)")]
    [RequireComponent(typeof(NetworkManager))]
    public class OnlineLobbies : MonoBehaviour
    {
        private const string KeysPath = "EOS/EosApiKey";
        private const string NameKey = "lobby_name";
        private const string VersionKey = "game_version";

        [Tooltip("Players per online lobby, host included.")]
        [Range(2, 16)] public int maxPlayers = 4;
        [Tooltip("Seconds between lobby list refreshes while the list is open.")]
        public float refreshEvery = 3f;
        [Tooltip("Seconds to wait for Epic sign-in before giving up.")]
        public float signInTimeout = 20f;

        public struct OnlineLobby
        {
            public LobbyDetails details;
            public string name;
            public int players, maxPlayers;
            public bool Full => players >= maxPlayers;
        }

        public enum State { Off, SigningIn, Ready, Busy, Failed }

        /// <summary>Where sign-in / hosting / joining is at.</summary>
        public State Status { get; private set; }
        /// <summary>A line to show the player (errors, "no lobbies", ...), or empty.</summary>
        public string Message { get; private set; } = "";
        /// <summary>Signed in and not in the middle of something: Host / Join will work.</summary>
        public bool Available => Status == State.Ready;
        /// <summary>Lobbies found by the last search, sorted by name.</summary>
        public IReadOnlyList<OnlineLobby> Lobbies => _lobbies;

        /// <summary>Set while the lobby list is on screen, so it keeps refreshing.</summary>
        public bool WantList { get; set; }

        private NetworkManager _manager;
        private Transport _lanTransport;
        private EosTransport _eosTransport;
        private EOSLobby _lobby;
        private readonly List<OnlineLobby> _lobbies = new List<OnlineLobby>();
        private float _signInStarted, _nextRefresh;
        private bool _searching, _inOnlineGame;
        private string _joining;

        /// <summary>The online lobby you're playing in ("Sam's lobby"), or null in a Wi-Fi / IP game. Shown in the pause menu (RejoinInfo).</summary>
        public static string CurrentLobbyName { get; private set; }

        private void Awake()
        {
            _manager = GetComponent<NetworkManager>();
            _lanTransport = _manager.transport;
        }

        private void Start() => SignIn();

        // =====================================================================
        // Sign-in
        // =====================================================================

        /// <summary>Signs in to EOS (once). Called on start, so online play is ready by the time you open the list.</summary>
        public void SignIn()
        {
            if (Status != State.Off) return;

            EosApiKey keys = Resources.Load<EosApiKey>(KeysPath);
            if (keys == null || string.IsNullOrEmpty(keys.epicProductId) || string.IsNullOrEmpty(keys.epicClientId))
            {
                Fail("Online play isn't set up yet (EOS keys missing).");
                return;
            }

            // one SDK for the whole session (it survives scene loads); the scene's NetworkManager gets its own transport
            if (FindAnyObjectByType<EOSSDKComponent>() == null)
            {
                var go = new GameObject("EOS");
                go.SetActive(false); // so its Awake runs only once it's configured
                EOSSDKComponent sdk = go.AddComponent<EOSSDKComponent>();
                sdk.ApiKeys = keys;
                sdk.CollectMetrics = false;
                sdk.authInterfaceLogin = false; // no Epic account: an anonymous login tied to this computer
                sdk.connectInterfaceCredentialType = ExternalCredentialType.DeviceidAccessToken;
                sdk.deviceModel = SystemInfo.deviceModel;
                sdk.epicLoggerLevel = Epic.OnlineServices.Logging.LogLevel.Warning;
                sdk.delayedInitialization = true;
                go.SetActive(true); // loads the EOS library in the editor (an error there is logged by Unity, then Initialize fails)
                try
                {
                    EOSSDKComponent.DisplayName = PlayerName.Value;
                    EOSSDKComponent.Initialize();
                }
                catch (System.Exception e)
                {
                    Destroy(go);
                    Fail("Couldn't start Epic Online Services (see the Console).");
                    Debug.LogException(e);
                    return;
                }
            }

            _eosTransport = GetComponent<EosTransport>();
            if (_eosTransport == null) _eosTransport = gameObject.AddComponent<EosTransport>();

            Status = State.SigningIn;
            Message = "Signing in to Epic...";
            _signInStarted = Time.unscaledTime;
        }

        /// <summary>
        /// Once Epic sign-in finishes: adds the EOS lobby helper, hooks up its success/failure events and marks us Ready.
        /// </summary>
        private void OnSignedIn()
        {
            _lobby = GetComponent<EOSLobby>();
            if (_lobby == null) _lobby = gameObject.AddComponent<EOSLobby>();
            _lobby.CreateLobbySucceeded += OnLobbyCreated;
            _lobby.CreateLobbyFailed += error => { Debug.LogWarning($"[OnlineLobbies] Creating the lobby failed: {error}"); Ready($"Couldn't create a lobby. ({error})"); };
            _lobby.FindLobbiesSucceeded += OnLobbiesFound;
            _lobby.FindLobbiesFailed += OnFindFailed;
            _lobby.JoinLobbySucceeded += OnLobbyJoined;
            _lobby.JoinLobbyFailed += error => Ready($"Couldn't join that lobby. ({error})");
            Ready("");
        }

        private void OnDestroy()
        {
            if (_lobby == null) return;
            _lobby.CreateLobbySucceeded -= OnLobbyCreated;
            _lobby.FindLobbiesSucceeded -= OnLobbiesFound;
            _lobby.FindLobbiesFailed -= OnFindFailed;
            _lobby.JoinLobbySucceeded -= OnLobbyJoined;
        }

        // =====================================================================
        // Host / list / join
        // =====================================================================

        /// <summary>Makes a public lobby named after you, then hosts the game over EOS.</summary>
        public void Host()
        {
            if (!Available) return;
            Status = State.Busy;
            Message = "Creating your lobby...";
            _lobby.CreateLobby((uint)maxPlayers, LobbyPermissionLevel.Publicadvertised, false, new[]
            {
                new AttributeData { Key = NameKey, Value = $"{PlayerName.Value}'s lobby" },
                new AttributeData { Key = VersionKey, Value = Application.version },
            });
        }

        private void OnLobbyCreated(List<LobbyAttribute> attributes)
        {
            Debug.Log($"[OnlineLobbies] Created \"{PlayerName.Value}'s lobby\" (game version {Application.version}); hosting it over Epic.");
            Ready("");
            UseTransport(_eosTransport);
            _inOnlineGame = true;
            CurrentLobbyName = $"{PlayerName.Value}'s lobby";
            ReadyLobby.PrepareHost(_manager); // wait in a lobby on the title screen first (#288)
            _manager.StartHost();
        }

        /// <summary>Searches for lobbies now (the list also refreshes by itself while WantList is set).</summary>
        public void Refresh()
        {
            // a search that never answered (lost callback, Epic hiccup) mustn't stop the list refreshing for good
            if (_searching && Time.unscaledTime - _searchStarted > SearchTimeout) _searching = false;
            if (!Available || _searching) return;
            _searching = true;
            _searchStarted = Time.unscaledTime;
            _nextRefresh = Time.unscaledTime + refreshEvery;
            try { _lobby.FindLobbies(50); }
            catch (System.Exception e)
            {
                _searching = false;
                Debug.LogException(e);
            }
        }

        private const float SearchTimeout = 10f;
        private float _searchStarted;

        /// <summary>
        /// How many lobbies the last search found that are hidden because they're from a different version of the game
        /// (Project Settings > Player > Version), and that version. Shown in the lobby list, so a mismatch isn't a mystery.
        /// </summary>
        public int HiddenOtherVersion { get; private set; }
        public string OtherVersion { get; private set; }

        private string _lastSearchReport;

        /// <summary>
        /// A search didn't work. Epic reports "no lobbies at all" as a failure (NotFound): that's just an empty list.
        /// Anything else is a real error: shown in the lobby list and logged.
        /// </summary>
        private void OnFindFailed(string error)
        {
            _searching = false;
            if (error != null && error.Contains("NotFound"))
            {
                OnLobbiesFound(new List<LobbyDetails>());
                return;
            }
            _lobbies.Clear();
            HiddenOtherVersion = 0;
            Message = $"Couldn't load online lobbies. ({error})";
            Report($"[OnlineLobbies] Lobby search failed: {error}", warning: true);
        }

        /// <summary>Logs a search result, but only when it changes (the list refreshes every few seconds).</summary>
        private void Report(string line, bool warning = false)
        {
            if (line == _lastSearchReport) return;
            _lastSearchReport = line;
            if (warning) Debug.LogWarning(line); else Debug.Log(line);
        }

        /// <summary>Rebuilds the lobby list from a search, skipping (and counting) lobbies from a different build of the game.</summary>
        private void OnLobbiesFound(List<LobbyDetails> found)
        {
            _searching = false;
            _lobbies.Clear();
            HiddenOtherVersion = 0;
            OtherVersion = null;
            foreach (LobbyDetails details in found)
            {
                if (details == null) continue;
                string version = ReadString(details, VersionKey);
                if (version == null) continue; // still being set up by its host (the next refresh will have it)
                if (version != Application.version)
                {
                    // a different build of the game: they couldn't play together, so it isn't listed (but it's counted)
                    HiddenOtherVersion++;
                    OtherVersion = version;
                    continue;
                }

                var getCount = new LobbyDetailsGetMemberCountOptions();
                var copyInfo = new LobbyDetailsCopyInfoOptions();
                details.CopyInfo(ref copyInfo, out LobbyDetailsInfo? info);
                _lobbies.Add(new OnlineLobby
                {
                    details = details,
                    name = ReadString(details, NameKey) ?? "Lobby",
                    players = (int)details.GetMemberCount(ref getCount),
                    maxPlayers = info.HasValue ? (int)info.Value.MaxMembers : maxPlayers,
                });
            }
            _lobbies.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (Status == State.Ready) Message = _lobbies.Count == 0 ? "No online lobbies right now." : "";
            Report($"[OnlineLobbies] Lobby search: {found.Count} found, {_lobbies.Count} listed" +
                   (HiddenOtherVersion > 0 ? $", {HiddenOtherVersion} hidden (game version {OtherVersion}; yours is {Application.version})." : "."));
        }

        /// <summary>Joins a lobby from Lobbies, then connects to its host.</summary>
        public void Join(OnlineLobby lobby)
        {
            if (!Available || lobby.details == null) return;
            if (lobby.Full) { Message = "That lobby is full."; return; }
            Status = State.Busy;
            Message = $"Joining {lobby.name}...";
            _joining = lobby.name;
            _lobby.JoinLobby(lobby.details);
        }

        /// <summary>
        /// Joined a lobby: reads the host's EOS id from it and connects to them over EOS (leaves again if there's no host).
        /// </summary>
        private void OnLobbyJoined(List<LobbyAttribute> attributes)
        {
            string host = null;
            foreach (LobbyAttribute a in attributes)
                if (a.Data.HasValue && a.Data.Value.Key == EOSLobby.hostAddressKey) host = a.Data.Value.Value.AsUtf8;

            if (string.IsNullOrEmpty(host))
            {
                _lobby.LeaveLobby();
                Ready("That lobby has no host to connect to.");
                return;
            }

            Ready("");
            UseTransport(_eosTransport);
            _inOnlineGame = true;
            CurrentLobbyName = _joining;
            _manager.networkAddress = host; // the host's EOS product user id
            _manager.StartClient();
        }

        // =====================================================================

        /// <summary>
        /// Waits out the sign-in (or times it out), leaves the lobby and switches back to the Wi-Fi/IP transport once an online
        /// game ends, and keeps the lobby list fresh while it's on screen.
        /// </summary>
        private void Update()
        {
            if (Status == State.SigningIn)
            {
                if (EOSSDKComponent.Initialized) OnSignedIn();
                else if (Time.unscaledTime - _signInStarted > signInTimeout) Fail("Couldn't sign in to Epic. Check your internet connection.");
            }

            // the online game ended (left, host quit, connection failed): leave the lobby and go back to Wi-Fi/IP play
            bool networking = NetworkClient.active || NetworkServer.active;
            if (_inOnlineGame && !networking)
            {
                _inOnlineGame = false;
                CurrentLobbyName = null;
                if (_lobby != null && _lobby.ConnectedToLobby) _lobby.LeaveLobby();
            }
            if (!_inOnlineGame && !networking && Status != State.Busy) UseTransport(_lanTransport);

            if (WantList && Available && !networking && Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void UseTransport(Transport transport)
        {
            if (transport == null || Transport.active == transport) return;
            _manager.transport = transport;
            Transport.active = transport;
        }

        private void Ready(string message)
        {
            Status = State.Ready;
            Message = message;
        }

        private void Fail(string message)
        {
            Status = State.Failed;
            Message = message;
            Debug.LogWarning($"[OnlineLobbies] {message}");
        }

        private static string ReadString(LobbyDetails details, string key)
        {
            var options = new LobbyDetailsCopyAttributeByKeyOptions { AttrKey = key };
            if (details.CopyAttributeByKey(ref options, out LobbyAttribute? attribute) != Result.Success || !attribute.HasValue) return null;
            AttributeData? data = attribute.Value.Data;
            return data.HasValue ? (string)data.Value.Value.AsUtf8 : null;
        }
    }
}
