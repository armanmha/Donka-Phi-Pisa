using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Networking;
using DonkaPhiPisa.Objectives;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Junk
{
    /// <summary>What's in the van when it leaves, counted into rep (server).</summary>
    public struct Haul
    {
        public HaulLine[] lines;
        public int total;
    }

    // Server -> everyone: the van pulled away; the haul is counted, then the shop opens
    public struct RideStartMessage : NetworkMessage
    {
        public HaulLine[] lines;
        public int repBefore;
        public double endsAt; // NetworkTime when the van stops, ready or not
    }

    // Server -> everyone: the wallet, who's ready, and the latest purchase ("Paolo bought a battery")
    public struct RideStateMessage : NetworkMessage
    {
        public int rep, ready, needed;
        public double endsAt;
        public string news;
    }

    public struct RideEndMessage : NetworkMessage { }

    // Client -> server
    public struct RideBuyMessage : NetworkMessage
    {
        public string itemId;
        public bool swats; // pay with paddle swats instead of rep
    }

    public struct RideReadyMessage : NetworkMessage
    {
        public bool ready;
    }

    // Server -> the buyer
    public struct RideResultMessage : NetworkMessage
    {
        public string text;
        public int swats; // > 0: they just took this many swats (crack, flash)
    }

    /// <summary>
    /// The ride between maps is the brothers' shop. Instead of fading straight into the next forest, the team sits in
    /// the dark van with the engine rumbling:
    ///  1. the door slams and the van pulls away; a hooded brother counts the haul, and the rep ticks up line by line;
    ///  2. he passes back a crumpled menu, the Pledge Commissary: anyone can buy, the wallet is shared;
    ///     broke? take paddle swats instead (about 20% of your max health each, never below 1 health);
    ///  3. bought items land in the buyer's inventory on the next map (or by the frat cooler if it's full);
    ///  4. when everyone presses Ready, or after 60 s, the van stops and the next map fades in.
    /// The brothers never speak: it's just the menu and a hand.
    ///
    /// PledgeVan calls <see cref="ServerCountHaul"/> as the door shuts and <see cref="ServerBegin"/> once it's black.
    /// Creates itself; no scene setup.
    /// </summary>
    public class VanRide : MonoBehaviour
    {
        public const float ShopSeconds = 60f;
        public const float LineSeconds = 0.6f; // the haul ticks up one line at a time

        private static VanRide _instance;

        // ---------------- server ----------------

        private static bool _serverRiding;
        private static string _nextScene;
        private static double _endsAt;
        private static readonly HashSet<int> Ready = new HashSet<int>();
        private static string _news = "";
        private bool _serverHooked;
        private string _lastState;

        // ---------------- client ----------------

        public static bool IsOpen => _instance != null && _instance._open;
        private bool _open, _clientHooked, _ready;
        private HaulLine[] _lines = new HaulLine[0];
        private int _repBefore, _rep, _readyCount, _needed;
        private double _clientEndsAt;
        private float _openedAt;
        private string _clientNews = "", _result = "";
        private float _resultAt = -100f, _flashAt = -100f;
        private bool _resultBad;
        private Vector2 _scroll;
        private AudioClip _crack;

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
            if (mode == LoadSceneMode.Single && _open) Close();
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>Server: counts what's in the van (living players' pockets, and junk set down inside) into rep lines.</summary>
        [Server]
        public static Haul ServerCountHaul(PledgeVan van)
        {
            Dictionary<string, int> junk = TeamRep.ServerCountTeamJunk(van, onlyPlayersInVan: true);
            int alive = 0;
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                if (p != null && !p.isDead && van != null && van.InZone(p.transform.position + Vector3.up * 0.9f)) alive++;
            bool objectiveDone = ObjectiveTracker.Instance != null && ObjectiveTracker.Instance.ReadyToLeave;
            List<HaulLine> lines = JunkCatalog.CountHaul(junk, TeamRep.ServerWanted, objectiveDone, alive, out int total);
            return new Haul { lines = lines.ToArray(), total = total };
        }

        /// <summary>
        /// Server: the screen is black and the van is moving. Adds the haul to the wallet and opens the shop; the scene
        /// changes when everyone's ready. False if the ride can't run (then just change the scene).
        /// </summary>
        [Server]
        public static bool ServerBegin(Haul haul, string nextScene)
        {
            if (_instance == null || !NetworkServer.active || string.IsNullOrEmpty(nextScene)) return false;
            int before = TeamRep.ServerRep;
            TeamRep.ServerAddRep(haul.total);
            _serverRiding = true;
            _nextScene = nextScene;
            Ready.Clear();
            _news = "";
            int lineCount = haul.lines != null ? haul.lines.Length : 0;
            _endsAt = NetworkTime.time + lineCount * LineSeconds + 1.5 + ShopSeconds;
            var msg = new RideStartMessage { lines = haul.lines ?? new HaulLine[0], repBefore = before, endsAt = _endsAt };
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(msg);
            _instance._lastState = null;
            Debug.Log($"[Van] The ride: +{haul.total} rep ({before} -> {TeamRep.ServerRep}). Next stop: {nextScene}.");
            return true;
        }

        private void Update()
        {
            UpdateServer();
            UpdateClient();
        }

        private void UpdateServer()
        {
            if (!NetworkServer.active)
            {
                _serverHooked = false;
                _serverRiding = false;
                return;
            }
            if (!_serverHooked)
            {
                NetworkServer.ReplaceHandler<RideBuyMessage>(OnBuy);
                NetworkServer.ReplaceHandler<RideReadyMessage>(OnReady);
                _serverHooked = true;
            }
            if (!_serverRiding) return;

            int needed = 0, ready = 0;
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
            {
                if (conn == null || !conn.isAuthenticated) continue;
                needed++;
                if (Ready.Contains(conn.connectionId)) ready++;
            }

            string state = $"{TeamRep.ServerRep}|{ready}|{needed}|{_news}";
            if (state != _lastState)
            {
                _lastState = state;
                var msg = new RideStateMessage { rep = TeamRep.ServerRep, ready = ready, needed = needed, endsAt = _endsAt, news = _news };
                foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                    if (conn != null && conn.isAuthenticated) conn.Send(msg);
            }

            if ((needed > 0 && ready >= needed) || NetworkTime.time >= _endsAt) StartCoroutine(ServerEnd());
        }

        private IEnumerator ServerEnd()
        {
            if (!_serverRiding) yield break;
            _serverRiding = false;
            MapCarryOver.ServerLeavingMap();
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(new RideEndMessage());
            yield return new WaitForSecondsRealtime(0.6f); // the van rolls to a stop
            if (NetworkServer.active) NetworkManager.singleton.ServerChangeScene(_nextScene);
        }

        private static void OnReady(NetworkConnectionToClient conn, RideReadyMessage msg)
        {
            if (!_serverRiding) return;
            if (msg.ready) Ready.Add(conn.connectionId);
            else Ready.Remove(conn.connectionId);
        }

        private static void OnBuy(NetworkConnectionToClient conn, RideBuyMessage msg)
        {
            if (!_serverRiding) return;
            if (!JunkCatalog.TryGetShop(msg.itemId, out ShopEntry entry)) return;
            string who = PlayerRoster.ServerNameOf(conn);

            if (!msg.swats)
            {
                if (!TeamRep.ServerTrySpend(entry.price))
                {
                    conn.Send(new RideResultMessage { text = $"Not enough rep for the {entry.name.ToLowerInvariant()}." });
                    return;
                }
                Deliver(conn, entry);
                _news = $"{who} bought {Article(entry.name)} ({entry.price} rep)";
                conn.Send(new RideResultMessage { text = $"{entry.name}: it'll be waiting for you." });
                return;
            }

            // paying with swats: from the buyer's own paddle, never below 1 health
            PlayerHealth health = conn.identity != null ? conn.identity.GetComponentInChildren<PlayerHealth>() : null;
            if (health == null || health.isDead)
            {
                conn.Send(new RideResultMessage { text = "You're dead: the brothers only take rep from you." });
                return;
            }
            int swats = entry.Swats;
            if (!JunkCatalog.CanTakeSwats(health.health, swats, health.maxHealth))
            {
                conn.Send(new RideResultMessage { text = $"Your paddle can't take {Swats(swats)}." });
                return;
            }
            health.health -= JunkCatalog.SwatDamage(swats, health.maxHealth);
            Deliver(conn, entry);
            _news = $"{who} took {Swats(swats)} for {Article(entry.name)}";
            conn.Send(new RideResultMessage { text = $"{entry.name}: paid in swats.", swats = swats });
        }

        private static void Deliver(NetworkConnectionToClient conn, ShopEntry entry)
        {
            if (entry.itemId == JunkCatalog.SparePaddleId) MapCarryOver.ServerAddSpareHook();
            else MapCarryOver.ServerQueueItem(conn.connectionId, entry.itemId);
        }

        private static string Swats(int n) => n == 1 ? "1 swat" : $"{n} swats";

        private static string Article(string name)
        {
            string lower = name.ToLowerInvariant();
            return ("aeiou".IndexOf(lower[0]) >= 0 ? "an " : "a ") + lower;
        }

        // =====================================================================
        // Client
        // =====================================================================

        private void UpdateClient()
        {
            if (!NetworkClient.active)
            {
                _clientHooked = false;
                if (_open) Close();
                return;
            }
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<RideStartMessage>(OnRideStart);
                NetworkClient.ReplaceHandler<RideStateMessage>(OnRideState);
                NetworkClient.ReplaceHandler<RideEndMessage>(_ => OnRideEnd());
                NetworkClient.ReplaceHandler<RideResultMessage>(OnResult);
                _clientHooked = true;
            }
            if (_open) HoldStill();
        }

        private void OnRideStart(RideStartMessage msg)
        {
            _lines = msg.lines ?? new HaulLine[0];
            _repBefore = msg.repBefore;
            _rep = msg.repBefore;
            foreach (HaulLine l in _lines) _rep += l.rep;
            _clientEndsAt = msg.endsAt;
            _ready = false;
            _readyCount = 0;
            _clientNews = "";
            _result = "";
            _openedAt = Time.unscaledTime;
            _open = true;
            _scroll = Vector2.zero;
            ScreenFader.FadeOut(0.01f, fadeInOnNextScene: true); // stay black under the menu until the next map
        }

        private void OnRideState(RideStateMessage msg)
        {
            _rep = msg.rep;
            _readyCount = msg.ready;
            _needed = msg.needed;
            _clientEndsAt = msg.endsAt;
            _clientNews = msg.news ?? "";
        }

        private void OnRideEnd()
        {
            ScreenFader.FadeOut(0.01f, fadeInOnNextScene: true);
            _ready = true; // nothing more to press
        }

        private void OnResult(RideResultMessage msg)
        {
            _result = msg.text ?? "";
            _resultAt = Time.unscaledTime;
            _resultBad = msg.text != null && (msg.text.StartsWith("Not") || msg.text.StartsWith("Your paddle") || msg.text.StartsWith("You're"));
            if (msg.swats > 0)
            {
                _flashAt = Time.unscaledTime;
                _crack ??= MakeCrack();
                AudioSource.PlayClipAtPoint(_crack, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 1f);
            }
        }

        /// <summary>While the menu is up: mouse free for clicking, and you don't walk around in the dark van.</summary>
        private static void HoldStill()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return;
            if (me.GetComponentInChildren<FirstPersonController>() is FirstPersonController fpc && fpc.enabled) fpc.enabled = false;
            if (me.GetComponentInChildren<StarterAssetsInputs>() is StarterAssetsInputs inputs)
            {
                inputs.cursorLocked = false;
                inputs.cursorInputForLook = false;
                inputs.look = Vector2.zero;
                inputs.move = Vector2.zero;
            }
            if (!PauseMenu.IsOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void Close()
        {
            _open = false;
            // the next map's player starts with its own (locked) mouse; put the cursor back for it
            if (!PauseMenu.IsOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        // =====================================================================
        // The menu (drawn over the black screen)
        // =====================================================================

        private static readonly Color Paper = new Color(0.86f, 0.82f, 0.7f, 1f);
        private static readonly Color Ink = new Color(0.16f, 0.12f, 0.09f, 1f);
        private static readonly Color InkDim = new Color(0.16f, 0.12f, 0.09f, 0.6f);

        private void OnGUI()
        {
            if (!_open) return;
            GUI.depth = -10001; // over the black fade
            float s = HudTheme.Scale;
            float t = Time.unscaledTime - _openedAt;
            int shown = Mathf.Clamp(Mathf.FloorToInt(t / LineSeconds), 0, _lines.Length);
            bool tallied = shown >= _lines.Length;

            DrawTally(s, shown, tallied);
            if (tallied && t > _lines.Length * LineSeconds + 0.6f) DrawMenu(s);
            DrawFooter(s, tallied);

            // a swat: the screen flashes red-white and fades
            float f = 1f - (Time.unscaledTime - _flashAt) / 0.45f;
            if (f > 0f && !GameSettings.ReduceFlashing)
                HudTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(1f, 0.85f, 0.8f, 0.55f * f));
        }

        /// <summary>Left: the brother counting the haul, a line at a time, and the wallet.</summary>
        private void DrawTally(float s, int shown, bool tallied)
        {
            float x = Screen.width * 0.08f, y = Screen.height * 0.14f, w = Mathf.Min(560f * s, Screen.width * 0.36f);
            HudTheme.Text(new Rect(x, y, w, 40f * s), "THE HAUL", HudTheme.Heading(34f, TextAnchor.MiddleLeft), HudTheme.White);
            y += 52f * s;
            if (_lines.Length == 0)
            {
                HudTheme.Text(new Rect(x, y, w, 30f * s), "Nothing worth counting.", HudTheme.Body(24f, TextAnchor.MiddleLeft), HudTheme.WhiteDim);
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
            y += 10f * s;
            HudTheme.Fill(new Rect(x, y, w, Mathf.Max(1f, s)), HudTheme.WhiteDim);
            y += 12f * s;
            int rep = tallied ? _rep : running;
            HudTheme.Text(new Rect(x, y, w, 40f * s), "REP", HudTheme.Heading(30f, TextAnchor.MiddleLeft), HudTheme.White);
            HudTheme.Text(new Rect(x, y, w, 40f * s), rep.ToString(), HudTheme.Heading(34f, TextAnchor.MiddleRight), HudTheme.Yellow);
            y += 60f * s;

            // your paddle, which is what swats are paid with
            PlayerHealth mine = LocalHealth();
            if (mine != null && !mine.isDead)
            {
                HudTheme.Text(new Rect(x, y, w, 28f * s), "Your paddle", HudTheme.Body(22f, TextAnchor.MiddleLeft), HudTheme.WhiteDim);
                HudTheme.Text(new Rect(x, y, w, 28f * s), $"{mine.health}/{mine.maxHealth}", HudTheme.Body(22f, TextAnchor.MiddleRight), HudTheme.WhiteDim);
                y += 30f * s;
                float frac = mine.Fraction;
                HudTheme.Bar(new Rect(x, y, w, 12f * s), frac, frac > 0.5f ? HudTheme.Green : frac > 0.25f ? HudTheme.Yellow : HudTheme.Red);
            }
        }

        /// <summary>Right: the crumpled Pledge Commissary menu, passed back from the front seat.</summary>
        private void DrawMenu(float s)
        {
            float w = Mathf.Min(640f * s, Screen.width * 0.44f);
            float rowH = 66f * s;
            float h = 120f * s + JunkCatalog.Shop.Length * rowH + 20f * s;
            var r = new Rect(Screen.width * 0.92f - w, Screen.height * 0.1f, w, Mathf.Min(h, Screen.height * 0.74f));

            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(-1.2f, r.center); // a little crooked, like it's been crumpled
            HudTheme.Fill(r, Paper);
            HudTheme.Border(HudTheme.Inset(r, 8f * s), InkDim, Mathf.Max(1f, s));

            float x = r.x + 26f * s, cw = r.width - 52f * s, y = r.y + 22f * s;
            HudTheme.Text(new Rect(x, y, cw, 44f * s), "PLEDGE COMMISSARY", HudTheme.Heading(34f), Ink);
            y += 46f * s;
            HudTheme.Text(new Rect(x, y, cw, 24f * s), "rep only. no refunds. no questions.", HudTheme.Body(19f), InkDim);
            y += 40f * s;

            var view = new Rect(r.x, y, r.width, r.yMax - y - 12f * s);
            var content = new Rect(0, 0, r.width - 18f * s, JunkCatalog.Shop.Length * rowH);
            _scroll = GUI.BeginScrollView(view, _scroll, content, false, false, GUIStyle.none, GUIStyle.none);
            float ry = 0f;
            PlayerHealth mine = LocalHealth();
            foreach (ShopEntry e in JunkCatalog.Shop)
            {
                float rx = 26f * s, rw = content.width - 26f * s;
                HudTheme.Text(new Rect(rx, ry + 4f * s, rw, 28f * s), e.name, HudTheme.Body(25f, TextAnchor.MiddleLeft), Ink);
                HudTheme.Text(new Rect(rx, ry + 32f * s, rw * 0.62f, 24f * s), e.why, HudTheme.Body(18f, TextAnchor.MiddleLeft), InkDim);

                float bw = 150f * s, bh = 44f * s;
                var buy = new Rect(content.width - bw - 4f * s, ry + (rowH - bh) * 0.5f - 4f * s, bw, bh);
                bool afford = _rep >= e.price;
                bool canSwat = mine != null && !mine.isDead && JunkCatalog.CanTakeSwats(mine.health, e.Swats, mine.maxHealth);
                if (afford)
                {
                    if (Button(buy, $"{e.price} rep", HudTheme.Green, s)) Buy(e, false);
                }
                else
                {
                    HudTheme.Text(new Rect(buy.x - 110f * s, buy.y, 100f * s, bh), $"{e.price} rep", HudTheme.Body(20f, TextAnchor.MiddleRight), InkDim);
                    string label = e.Swats == 1 ? "1 swat" : $"{e.Swats} swats";
                    if (canSwat) { if (Button(buy, label, HudTheme.Red, s)) Buy(e, true); }
                    else HudTheme.Text(buy, "can't", HudTheme.Body(20f), InkDim);
                }
                ry += rowH;
                HudTheme.Fill(new Rect(rx, ry - 4f * s, rw - 4f * s, Mathf.Max(1f, s)), new Color(Ink.r, Ink.g, Ink.b, 0.15f));
            }
            GUI.EndScrollView();
            GUI.matrix = old;
        }

        /// <summary>Bottom: news, your last result, the timer and Ready.</summary>
        private void DrawFooter(float s, bool tallied)
        {
            float y = Screen.height * 0.86f;
            float x = Screen.width * 0.08f, w = Screen.width * 0.84f;
            if (!string.IsNullOrEmpty(_clientNews))
                HudTheme.Text(new Rect(x, y - 76f * s, w, 28f * s), _clientNews, HudTheme.Body(22f, TextAnchor.MiddleLeft), HudTheme.WhiteDim);
            if (Time.unscaledTime - _resultAt < 4f && !string.IsNullOrEmpty(_result))
                HudTheme.Text(new Rect(x, y - 44f * s, w, 28f * s), _result, HudTheme.Body(22f, TextAnchor.MiddleLeft), _resultBad ? HudTheme.Red : HudTheme.White);

            int left = Mathf.Max(0, Mathf.CeilToInt((float)(_clientEndsAt - NetworkTime.time)));
            HudTheme.Text(new Rect(x, y, w * 0.5f, 40f * s), $"The van stops in {left} s", HudTheme.Body(24f, TextAnchor.MiddleLeft), HudTheme.WhiteDim);
            if (!tallied) return;

            var ready = new Rect(x + w - 260f * s, y - 4f * s, 260f * s, 52f * s);
            string label = _ready ? $"Waiting ({_readyCount}/{Mathf.Max(1, _needed)})" : $"Ready ({_readyCount}/{Mathf.Max(1, _needed)})";
            if (Button(ready, label, _ready ? HudTheme.WhiteDim : HudTheme.Yellow, s, dark: true))
            {
                _ready = !_ready;
                NetworkClient.Send(new RideReadyMessage { ready = _ready });
            }
        }

        private static bool Button(Rect r, string text, Color accent, float s, bool dark = false)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            HudTheme.Fill(r, dark ? new Color(0f, 0f, 0f, hover ? 0.75f : 0.55f) : new Color(Ink.r, Ink.g, Ink.b, hover ? 0.95f : 0.82f));
            HudTheme.Border(r, accent, Mathf.Max(1.5f, 2f * s));
            HudTheme.Text(r, text, HudTheme.Body(22f), hover ? Color.white : accent);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void Buy(ShopEntry e, bool swats) => NetworkClient.Send(new RideBuyMessage { itemId = e.itemId, swats = swats });

        private static PlayerHealth LocalHealth()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            return me != null ? me.GetComponentInChildren<PlayerHealth>() : null;
        }

        /// <summary>A paddle swat: a sharp wooden crack with a thump under it.</summary>
        private static AudioClip MakeCrack()
        {
            const int rate = 44100;
            const float length = 0.5f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(13);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float snap = white * Mathf.Exp(-t * 55f);
                float wood = Mathf.Sin(t * Mathf.PI * 2f * 420f) * Mathf.Exp(-t * 30f) * 0.6f;
                float thump = Mathf.Sin(t * Mathf.PI * 2f * 90f) * Mathf.Exp(-t * 14f) * 0.7f;
                data[i] = Mathf.Clamp((snap + wood + thump) * 0.9f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PaddleSwat", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
