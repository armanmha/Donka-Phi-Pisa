using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Junk
{
    // Server -> everyone: the van pulled away; the night's rep ticks up line by line
    public struct RideStartMessage : NetworkMessage
    {
        public HaulLine[] lines;
        public int repBefore;
        public double endsAt; // NetworkTime when the next map loads
    }

    /// <summary>
    /// The ride between maps: a few seconds in the dark van with the engine rumbling while the night's rep ticks up
    /// line by line (junk handed in at the back doors, the night's work, everyone who made it), then the next map.
    /// The shop itself is behind the van's back doors (VanShop), before you get in.
    /// PledgeVan calls <see cref="ServerBegin"/> once the screen is black. Creates itself; no scene setup.
    /// </summary>
    public class VanRide : MonoBehaviour
    {
        public const float LineSeconds = 0.5f;  // one line of the tally at a time
        public const float HoldSeconds = 2.5f;  // the total stays up this long before the next map

        private static VanRide _instance;

        // server
        private static bool _serverRiding;
        private static string _nextScene;
        private static double _endsAt;

        // client
        public static bool IsOpen => _instance != null && _instance._open;
        private bool _open, _clientHooked;
        private HaulLine[] _lines = new HaulLine[0];
        private int _repBefore;
        private float _openedAt, _totalAt;
        private bool _totalShown;
        private const float TotalDelay = 0.4f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Van Ride");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VanRide>();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) _open = false;
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>Server: the screen is black and the van is moving. Shows tonight's rep, then loads the next map.</summary>
        [Server]
        public static bool ServerBegin(string nextScene)
        {
            if (_instance == null || !NetworkServer.active || string.IsNullOrEmpty(nextScene)) return false;
            var lines = new List<HaulLine>(TeamRep.ServerTonight);
            int earned = 0;
            foreach (HaulLine l in lines) earned += l.rep;
            _serverRiding = true;
            _nextScene = nextScene;
            _endsAt = NetworkTime.time + lines.Count * LineSeconds + 0.8 + HoldSeconds;
            var msg = new RideStartMessage { lines = lines.ToArray(), repBefore = TeamRep.ServerRep - earned, endsAt = _endsAt };
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(msg);
            Debug.Log($"[Van] The ride: +{earned} rep tonight ({TeamRep.ServerRep} in all). Next stop: {nextScene}.");
            return true;
        }

        private void Update()
        {
            if (!NetworkServer.active) _serverRiding = false;
            else if (_serverRiding && NetworkTime.time >= _endsAt) StartCoroutine(ServerEnd());
            UpdateClient();
        }

        /// <summary>
        /// Server, once the tally is done: ends the demo on its last map, otherwise packs up what carries over and loads the next map.
        /// </summary>
        private IEnumerator ServerEnd()
        {
            if (!_serverRiding) yield break;
            _serverRiding = false;
            // the second forest (or the demo's last map): the run's won, no next map
            if (DonkaPhiPisa.Levels.RunEnding.ServerLeftMap()) yield break;
            if (DonkaPhiPisa.Levels.DemoRun.EndsHere) { DonkaPhiPisa.Levels.DemoRun.ServerFinish(); yield break; }
            MapCarryOver.ServerLeavingMap(); // what everyone's holding, and their health, come along
            yield return null;
            if (NetworkServer.active) NetworkManager.singleton.ServerChangeScene(_nextScene);
        }

        // =====================================================================
        // Client
        // =====================================================================

        /// <summary>Client: listens for the ride starting, and keeps the local player still while it's on.</summary>
        private void UpdateClient()
        {
            if (!NetworkClient.active)
            {
                _clientHooked = false;
                _open = false;
                return;
            }
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<RideStartMessage>(OnRideStart);
                _clientHooked = true;
            }
            if (_open) HoldStill();
        }

        /// <summary>Client: the ride's begun. Keeps tonight's lines for the tally and holds the screen black until the next map.</summary>
        private void OnRideStart(RideStartMessage msg)
        {
            _lines = msg.lines ?? new HaulLine[0];
            _repBefore = msg.repBefore;
            _openedAt = Time.unscaledTime;
            _open = true;
            _totalShown = false;
            ScreenFader.FadeOut(0.01f, fadeInOnNextScene: true); // stay black until the next map
        }

        /// <summary>You don't walk around in the dark van.</summary>
        private static void HoldStill()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return;
            if (me.GetComponentInChildren<FirstPersonController>() is FirstPersonController fpc && fpc.enabled) fpc.enabled = false;
            if (me.GetComponentInChildren<StarterAssetsInputs>() is StarterAssetsInputs inputs)
            {
                inputs.look = Vector2.zero;
                inputs.move = Vector2.zero;
            }
        }

        /// <summary>The tally over the black screen: tonight's lines one at a time, then the new rep total with a ding.</summary>
        private void OnGUI()
        {
            if (!_open) return;
            GUI.depth = -10001; // over the black fade
            float s = HudTheme.Scale;
            float t = Time.unscaledTime - _openedAt;
            int shown = Mathf.Clamp(Mathf.FloorToInt(t / LineSeconds), 0, _lines.Length);

            float w = Mathf.Min(620f * s, Screen.width * 0.6f);
            float x = (Screen.width - w) * 0.5f, y = Screen.height * 0.22f;
            HudTheme.Text(new Rect(x, y, w, 44f * s), "TONIGHT", HudTheme.Heading(36f), HudTheme.White);
            y += 60f * s;
            if (_lines.Length == 0)
            {
                HudTheme.Text(new Rect(x, y, w, 30f * s), "Nothing worth counting.", HudTheme.Body(24f), HudTheme.WhiteDim);
                y += 34f * s;
            }
            int running = _repBefore;
            for (int i = 0; i < shown; i++)
            {
                HaulLine l = _lines[i];
                running += l.rep;
                HudTheme.Text(new Rect(x, y, w, 30f * s), l.label, HudTheme.Body(24f, TextAnchor.MiddleLeft), HudTheme.White);
                HudTheme.Text(new Rect(x, y, w, 30f * s), $"+{l.rep}", HudTheme.Body(24f, TextAnchor.MiddleRight), HudTheme.Green);
                y += 32f * s;
            }
            // the total comes up once every line is counted, with the till's ding
            if (t < _lines.Length * LineSeconds + TotalDelay) return;
            if (!_totalShown)
            {
                _totalShown = true;
                _totalAt = Time.unscaledTime;
                DonkaPhiPisa.Sound.SoundBank.Play2D("Shop/Transaction", 0.8f);
            }
            float pop = 1f + 0.15f * Mathf.Max(0f, 1f - (Time.unscaledTime - _totalAt) / 0.25f);
            y += 10f * s;
            HudTheme.Fill(new Rect(x, y, w, Mathf.Max(1f, s)), HudTheme.WhiteDim);
            y += 12f * s;
            HudTheme.Text(new Rect(x, y, w, 40f * s), "REP", HudTheme.Heading(30f, TextAnchor.MiddleLeft), HudTheme.White);
            HudTheme.Text(new Rect(x, y, w, 40f * s), running.ToString(), HudTheme.Heading(34f * pop, TextAnchor.MiddleRight), HudTheme.Yellow, 0.4f);
        }
    }
}
