using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Levels
{
    /// <summary>Server -> everyone: the run is over (won or lost), with its numbers.</summary>
    public struct RunEndMessage : NetworkMessage
    {
        public bool won;
        public int forests, forestsToWin, rep, objectives;
        public string lastMap;
        public string[] names, causes;
        public float[] distance;
        public int[] deaths, revived, scares, gamesWon, gamesLost;
        public bool[] alive;
    }

    /// <summary>
    /// The end of a run, and the credits. Everything is shot like the title screen: the same camcorder corners (REC,
    /// the 2004 timestamp, VT323) and the same title font, over this player's own snapshots of the night (RunFootage).
    ///   WIN (leaving the second forest): 6:14 AM, the van's out of the woods. YOU SURVIVED. Polaroids from the
    ///        night. The Certificate of Initiation (signed). The pledge book with everyone's numbers. Two eyes in the
    ///        dark before the tape cuts.
    ///   LOSE (everyone's dead): the tape cuts out. Typed text. A flashlight finds a VHS tape lying in the dark, it
    ///        goes in the VCR (PLAY on blue) and plays back this player's night up to the moment they died. MISSING
    ///        posters on a cork board. The missing persons report with everyone's numbers.
    ///   Then the credits (Resources/Ending/Credits.txt) over the title screen and its music.
    /// The server sends one RunEndMessage to everyone and ends the game a moment later; each player watches (or skips,
    /// Space) on their own. Opening the title menu's Credits page rolls the credits too. Creates itself.
    /// Testing: Tools > Donka Phi Pisa > Ending.
    /// </summary>
    public class RunEnding : MonoBehaviour
    {
        /// <summary>True while an ending (or the credits) is on screen. The title screen's scare loop waits.</summary>
        public static bool Showing => _instance != null && _instance._showing;

        private static RunEnding _instance;
        private static bool _serverEnding;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _serverEnding = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Run Ending");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<RunEnding>();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single && NetworkServer.active) RunStats.ServerMapLoaded();
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>
        /// Server: the team is leaving this map (after the van's rep count, or through an exit). True if that won the
        /// game (the second forest): the ending's started, so don't load the next map.
        /// </summary>
        public static bool ServerLeftMap()
        {
            if (!NetworkServer.active) return false;
            if (_serverEnding) return true;
            RunStats.ServerLeftMap();
            if (RunStats.ForestsCleared < RunStats.ForestsToWin) return false;
            ServerEnd(true);
            return true;
        }

        /// <summary>Server: the whole team is dead.</summary>
        public static void ServerLose() => ServerEnd(false);

        /// <summary>Server: end the run now (won or lost): everyone sees the ending, then the game closes.</summary>
        public static void ServerEnd(bool won)
        {
            if (!NetworkServer.active || _serverEnding) return;
            if (_instance == null) Create();
            _serverEnding = true;
            RunStats.SnapshotAlive();
            if (!won) foreach (RunStats.Player p in RunStats.ServerSnapshot()) p.alive = false;

            RunEndMessage msg = Build(won, RunStats.ServerSnapshot(), RunStats.ForestsCleared,
                DonkaPhiPisa.Junk.TeamRep.ServerRep, RunStats.ObjectivesDone, RunStats.LastMap);
            Debug.Log($"[Ending] The run's over: {(won ? "WON" : "lost")} ({msg.forests} of {msg.forestsToWin} forests, {msg.rep} rep).");
            NetworkServer.SendToAll(msg);
            _instance.StartCoroutine(_instance.ServerCloseSoon());
        }

        private IEnumerator ServerCloseSoon()
        {
            yield return new WaitForSecondsRealtime(1.2f); // long enough for the message to reach everyone
            _serverEnding = false;
            if (NetworkServer.active) PlayerHealth.ServerGoToMainMenu();
        }

        private static RunEndMessage Build(bool won, List<RunStats.Player> players, int forests, int rep, int objectives, string lastMap)
        {
            int n = players.Count;
            var m = new RunEndMessage
            {
                won = won, forests = forests, forestsToWin = RunStats.ForestsToWin, rep = rep, objectives = objectives,
                lastMap = lastMap ?? "",
                names = new string[n], causes = new string[n], distance = new float[n], deaths = new int[n],
                revived = new int[n], scares = new int[n], gamesWon = new int[n], gamesLost = new int[n], alive = new bool[n],
            };
            for (int i = 0; i < n; i++)
            {
                RunStats.Player p = players[i];
                m.names[i] = p.name;
                m.causes[i] = p.lastCause ?? "";
                m.distance[i] = p.distance;
                m.deaths[i] = p.deaths;
                m.revived[i] = p.revived;
                m.scares[i] = p.scares;
                m.gamesWon[i] = p.gamesWon;
                m.gamesLost[i] = p.gamesLost;
                m.alive[i] = p.alive;
            }
            return m;
        }

        /// <summary>TESTING: shows an ending here and now, on this game only (no one leaves). Made-up numbers if needed.</summary>
        public static void PreviewLocal(bool won)
        {
            if (_instance == null) Create();
            List<RunStats.Player> players = NetworkServer.active ? RunStats.ServerSnapshot() : new List<RunStats.Player>();
            if (players.Count == 0)
            {
                string[] sample = { "Aaron", "Anita", "Arman", "Paolo" };
                string[] causes = { "rake", "blackout", "ravine", "frat" };
                for (int i = 0; i < sample.Length; i++)
                    players.Add(new RunStats.Player
                    {
                        name = sample[i], distance = 900f + i * 431f, deaths = i % 3, revived = i % 2, scares = 1 + i,
                        gamesWon = 2 - i % 2, gamesLost = i % 3, lastCause = causes[i], alive = won && i != 3,
                    });
            }
            if (!won) foreach (RunStats.Player p in players) { p.alive = false; if (p.lastCause == null) p.lastCause = "woods"; }
            RunEndMessage msg = Build(won, players, won ? RunStats.ForestsToWin : Mathf.Max(1, RunStats.ForestsCleared),
                NetworkServer.active ? DonkaPhiPisa.Junk.TeamRep.ServerRep : 340, Mathf.Max(RunStats.ObjectivesDone, won ? 6 : 3),
                string.IsNullOrEmpty(RunStats.LastMap) ? "Forest2" : RunStats.LastMap);
            _instance.StartCoroutine(_instance.PreviewAfterSnapshot(msg));
        }

        private IEnumerator PreviewAfterSnapshot(RunEndMessage msg)
        {
            // nothing on the tape yet (just pressed Play): at least this moment
            if (RunFootage.Frames.Count == 0) yield return RunFootage.CaptureNow(msg.won ? "night" : "death");
            Begin(msg);
        }

        // =====================================================================
        // Every game
        // =====================================================================

        private enum Part { Story, Credits, Outro }

        private bool _showing, _clientHooked;
        private RunEndMessage _m;
        private Part _part;
        private float _start, _partStart;
        private EventSystem _blockedEvents;
        private AudioSource _audio;
        private bool _creditsOnly;
        private string _localName;
        private List<RunFootage.Frame> _tape = new List<RunFootage.Frame>();
        private readonly List<(string id, float length)> _seq = new List<(string, float)>();
        private string _phase;
        private GameObject _titleCreditsPage;
        private bool _titlePageWasOpen;

        private const float OutroSeconds = 1.5f;
        private const float FrameSeconds = 1.8f;

        private void Update()
        {
            if (NetworkServer.active)
            {
                RunStats.ServerHook();
                RunStats.ServerTick();
            }
            else _serverEnding = false;

            if (!NetworkClient.active) _clientHooked = false;
            else if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<RunEndMessage>(Begin);
                _clientHooked = true;
            }

            RunFootage.Tick(this);
            WatchTitleCreditsPage();
            if (_showing) Run();
        }

        /// <summary>
        /// The title menu's Credits page: opening it rolls the credits, every time, straight away. When they finish (or
        /// Space / Enter skips them) the menu goes back to Main, so the page itself is never left sitting there. Leaving
        /// the page (Escape) stops them.
        /// </summary>
        private void WatchTitleCreditsPage()
        {
            if (_titleCreditsPage == null)
            {
                // looked for once the title screen loads (before anyone can click Credits), then now and then
                if (NetworkClient.active || (Time.frameCount % 15 != 0 && SceneManager.GetActiveScene() == _titleSearchedIn)) return;
                _titleSearchedIn = SceneManager.GetActiveScene();
                FindTitleCreditsPage();
                if (_titleCreditsPage == null) return;
                _titlePageWasOpen = false;
            }
            bool open = _titleCreditsPage.activeInHierarchy;
            if (open && !_titlePageWasOpen && !_showing)
            {
                PlayCredits();
                _fromTitlePage = true;
            }
            else if (!open && _titlePageWasOpen && _showing && _fromTitlePage) Finish(); // they left the page
            _titlePageWasOpen = open;
        }

        /// <summary>
        /// Finds the title menu's "Screen - Credits" page (switched off or not) and hides the old placeholder text on it,
        /// if an older build of the menu still has some: the rolling credits replace it.
        /// </summary>
        private void FindTitleCreditsPage()
        {
            foreach (DonkaPhiPisa.TitleScreen.TitleMenu menu in
                     FindObjectsByType<DonkaPhiPisa.TitleScreen.TitleMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (Transform t in menu.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Screen - Credits")
                    {
                        _titleMenu = menu;
                        _titleCreditsPage = t.gameObject;
                        foreach (Transform text in t.GetComponentsInChildren<Transform>(true))
                            if (text.name == "Credits Text") text.gameObject.SetActive(false);
                        return;
                    }
        }

        private DonkaPhiPisa.TitleScreen.TitleMenu _titleMenu;
        private Scene _titleSearchedIn;
        private bool _fromTitlePage;

        /// <summary>Rolls the credits only, on this screen.</summary>
        public static void PlayCredits()
        {
            if (_instance == null) Create();
            RunEnding e = _instance;
            e._creditsOnly = true;
            e._m = default;
            e._showing = true;
            e._start = Time.unscaledTime;
            Credits.Load();
            e.StartPart(Part.Credits);
        }

        private void Begin(RunEndMessage msg)
        {
            _m = msg;
            _showing = true;
            _creditsOnly = false;
            _part = Part.Story;
            _start = _partStart = Time.unscaledTime;
            _phase = null;
            _localName = LocalName();
            RunPortraits.Refresh(); // whoever's still standing gets a fresh photo; the dead keep the one from earlier
            Credits.Load();

            // this player's night on tape
            _tape = RunFootage.Pick(msg.won ? 5 : 8);
            _seq.Clear();
            if (msg.won)
            {
                _seq.Add(("open", 6.5f));
                _seq.Add(("survived", 5f));
                if (Count > 0) _seq.Add(("photos", 2f + Count * 0.9f + 4.5f));
                _seq.Add(("cert", 10f));
                _seq.Add(("book", 10f));
                _seq.Add(("eyes", 4.6f));
            }
            else
            {
                _seq.Add(("cut", 2.6f));
                _seq.Add(("words", 8f));
                _seq.Add(("found", 8f));
                _seq.Add(("insert", 2.6f));
                if (_tape.Count > 0) _seq.Add(("play", _tape.Count * FrameSeconds + 2.4f));
                _seq.Add(("stop", 1.8f));
                _seq.Add(("posters", 9.5f));
                _seq.Add(("case", 11f));
            }

            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f;
                _audio.ignoreListenerPause = true;
            }
            _audio.Stop();
            AudioListener.pause = true; // the game (then the title screen) goes quiet under the story
            if (PauseMenu.IsOpen) PauseMenu.Resume();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            PlayerHealth.ClientGoToMenuOnDisconnect(); // started from a map in the Editor: no offline scene to fall back on
        }

        private static string LocalName()
        {
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers)
                if (p != null && p.isLocalPlayer) return DonkaPhiPisa.Networking.PlayerRoster.NameOf(p.netIdentity);
            return null;
        }

        private float StoryLength()
        {
            float total = 0f;
            foreach ((string _, float length) in _seq) total += length;
            return total;
        }

        /// <summary>Which part of the story we're in, and how far into it.</summary>
        private string PhaseAt(float t, out float into, out float length)
        {
            foreach ((string id, float len) in _seq)
            {
                if (t < len) { into = t; length = len; return id; }
                t -= len;
            }
            into = 0f;
            length = 0f;
            return null;
        }

        private void Run()
        {
            float now = Time.unscaledTime;
            float t = now - _partStart;

            // nothing underneath takes clicks / keys / the pause menu while this is up
            EventSystem es = EventSystem.current;
            if (es != null && es.enabled && _part != Part.Outro) { es.enabled = false; _blockedEvents = es; }
            if (PauseMenu.IsOpen) PauseMenu.Resume();
            if (!_creditsOnly) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

            bool skip = now - _start > 1f && SkipPressed();
            switch (_part)
            {
                case Part.Story:
                    string phase = PhaseAt(t, out _, out _);
                    if (phase != _phase) { _phase = phase; OnPhase(phase); }
                    if (skip || t >= StoryLength()) StartPart(Part.Credits);
                    break;
                case Part.Credits:
                    if (skip || t >= Credits.Length) StartPart(Part.Outro);
                    break;
                case Part.Outro:
                    if (t >= OutroSeconds) Finish();
                    break;
            }
        }

        /// <summary>Sound cues: the Rake's lurk, quietly, under the tape playing back and under the eyes.</summary>
        private void OnPhase(string phase)
        {
            AudioClip lurk = EndingAssets.Instance != null ? EndingAssets.Instance.lurkSound : null;
            if (lurk != null && (phase == "play" || phase == "eyes"))
            {
                _audio.clip = lurk;
                _audio.volume = phase == "play" ? 0.22f : 0.4f;
                _audio.time = phase == "play" ? 0f : Mathf.Min(2f, lurk.length * 0.3f);
                _audio.Play();
            }
            else if (phase == "stop" || phase == "posters") _audio.Stop();
        }

        private void StartPart(Part part)
        {
            _part = part;
            _partStart = Time.unscaledTime;
            if (part == Part.Credits)
            {
                if (_audio != null) _audio.Stop();
                AudioListener.pause = false; // the title screen's music under the credits
            }
            if (part == Part.Outro && _blockedEvents != null) { _blockedEvents.enabled = true; _blockedEvents = null; }
        }

        private void Finish()
        {
            _showing = false;
            AudioListener.pause = false;
            if (_blockedEvents != null) { _blockedEvents.enabled = true; _blockedEvents = null; }
            // rolled from the title menu's Credits page: back to Main (only if the page is still up)
            if (_fromTitlePage)
            {
                _fromTitlePage = false;
                if (_titleMenu != null && _titleCreditsPage != null && _titleCreditsPage.activeInHierarchy) _titleMenu.Back();
            }
        }

        private static bool SkipPressed()
        {
            // not Escape: that's the pause menu's key
#if ENABLE_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            return k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
#endif
        }

        // =====================================================================
        // Drawing
        // =====================================================================

        private void OnGUI()
        {
            if (!_showing) return;
            GUI.depth = -20000; // over everything: the HUD, the pause menu, the fade, the van's rep count, the menu
            float t = Time.unscaledTime - _partStart;
            float a = _part == Part.Outro ? 1f - Mathf.Clamp01(t / OutroSeconds) : 1f;

            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            // solid black (nothing of the game or its menus shows through); see-through only over the title menu
            float back = _creditsOnly && _part != Part.Story ? 0.9f : 1f;
            Ink.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, back));

            if (_part == Part.Story)
            {
                string phase = PhaseAt(t, out float into, out float length);
                if (_m.won) DrawWin(phase, into, length);
                else DrawLose(phase, into, length);
                Vhs.Scanlines(0.2f);
                Vhs.Grain(0.05f);
            }
            else
            {
                Credits.Draw(_part == Part.Credits ? t : Credits.Length + t);
                Vhs.Scanlines(0.12f);
            }

            if (_part != Part.Outro && Time.unscaledTime - _start > 1.5f)
            {
                float s = Ink.S;
                Ink.Text(new Rect(96f * s, Screen.height - 96f * s - 42f * s, 400f * s, 44f * s),
                    _part == Part.Story ? "SPACE  SKIP" : "SPACE  SKIP CREDITS", Ink.Vcr(26f, TextAnchor.MiddleLeft), new Color(1f, 1f, 1f, 0.45f));
            }
            GUI.color = old;
        }

        // ---------------- WIN ----------------

        private void DrawWin(string phase, float t, float length)
        {
            float s = Ink.S, w = Screen.width, h = Screen.height;
            float fade = Fade(t, 0f, length, 0.6f);
            DateTime morning = new DateTime(2004, 11, 9, 6, 14, 7);
            float since = Time.unscaledTime - _start;
            switch (phase)
            {
                case "open":
                {
                    GUIStyle st = Ink.Vcr(40f, TextAnchor.MiddleLeft);
                    float x = w * 0.12f, y = h * 0.62f;
                    Ink.Typed(new Rect(x, y, w, 50f * s), "NOV 9 2004.  6:14 AM.", st, Fa(Ink.Bone, fade), t - 0.8f, 16f);
                    Ink.Typed(new Rect(x, y + 56f * s, w, 50f * s), "The van made it out of the woods.", st, Fa(Ink.Bone, fade * 0.8f), t - 2.4f, 22f);
                    Cam.Corners(true, morning.AddSeconds(t), since);
                    break;
                }
                case "survived":
                {
                    float wob = Mathf.Sin(t * 1.3f) * 2f * s;
                    Ink.VText(new Rect(0, h * 0.34f + wob, w, 190f * s), "YOU SURVIVED", Ink.Title(150f), Fa(Ink.Bone, fade), 3f);
                    Ink.Typed(new Rect(0, h * 0.34f + 200f * s, w, 50f * s), "HELL NIGHT IS OVER", Ink.Vcr(38f, TextAnchor.MiddleLeft),
                        Fa(Ink.Bone, fade * 0.75f), t - 1.4f, 14f, centred: true);
                    Cam.Corners(true, morning.AddSeconds(6.5f + t), since);
                    break;
                }
                case "photos": DrawPolaroids(t, fade); break;
                case "cert": DrawCertificate(fade, t); break;
                case "book": DrawPledgeBook(fade, t); break;
                case "eyes": DrawEyes(t); break;
            }
        }

        private void DrawPolaroids(float t, float fade)
        {
            float s = Ink.S, w = Screen.width, h = Screen.height;
            Paper.Table(fade);
            Ink.Text(new Rect(96f * s, 70f * s, w, 50f * s), "PLEDGE CLASS OF FALL 2004", Ink.Vcr(34f, TextAnchor.MiddleLeft), Fa(Ink.Bone, fade * 0.8f));
            int n = Count;
            for (int i = 0; i < n; i++)
            {
                float appear = 1.2f + i * 0.9f;
                if (t < appear) break;
                float k = Mathf.Clamp01((t - appear) / 0.35f);
                var rng = new System.Random(i * 7919 + 3);
                float pw = Mathf.Min(380f * s, w * 0.8f / Mathf.Max(1, n)), ph = pw * 1.16f;
                float cx = w * (0.18f + 0.64f * (n == 1 ? 0.5f : i / (float)(n - 1))) + (float)(rng.NextDouble() - 0.5) * 60f * s;
                float cy = h * 0.53f + (float)(rng.NextDouble() - 0.5) * 160f * s;
                float drop = (1f - k) * -40f * s;
                var r = new Rect(cx - pw * 0.5f, cy - ph * 0.5f + drop, pw, ph);
                float angle = (float)(rng.NextDouble() - 0.5) * 16f;
                bool made = _m.alive[i];
                Paper.Polaroid(r, angle, RunPortraits.For(_m.names[i], i, dead: !made), _m.names[i] + (made ? "" : "  (didn't make it)"), fade * k, crossed: !made, seed: i);
            }
        }

        private void DrawCertificate(float a, float t)
        {
            float s = Ink.S;
            Paper.Table(a);
            float cw = 1000f * s, ch = 720f * s;
            var r = new Rect((Screen.width - cw) * 0.5f, (Screen.height - ch) * 0.5f, cw, ch);
            Matrix4x4 m0 = GUI.matrix;
            GUIUtility.RotateAroundPivot(-1.2f, r.center);
            Paper.Sheet(r, a);
            Ink.Border(Ink.Inset(r, 18f * s), Fa(Ink.Blood, 0.75f * a), 3f * s);
            Ink.Border(Ink.Inset(r, 27f * s), Fa(Ink.Brown, 0.45f * a), 1.5f * s);

            Color ink = Fa(Ink.Brown, a), blood = Fa(Ink.Blood, a);
            float y = r.y + 52f * s;
            Line(r, ref y, "DONKA PHI PISA", Ink.Title(70f), blood, 82f);
            Line(r, ref y, "CERTIFICATE OF INITIATION", Ink.Type(28f), ink, 58f);
            Line(r, ref y, "This certifies that", Ink.Type(22f), ink, 44f);

            var survivors = new List<string>();
            var lost = new List<string>();
            for (int i = 0; i < Count; i++) (_m.alive[i] ? survivors : lost).Add(_m.names[i]);
            Line(r, ref y, survivors.Count > 0 ? JoinNames(survivors) : "the pledge class", Ink.Type(survivors.Count > 3 ? 34f : 42f), ink, 62f);
            Line(r, ref y, "survived Hell Night and " + (survivors.Count == 1 ? "is" : "are") + " hereby", Ink.Type(22f), ink, 32f);
            Line(r, ref y, (survivors.Count == 1 ? "a brother" : "brothers") + " of Donka Phi Pisa.", Ink.Type(22f), ink, 42f);
            if (lost.Count > 0) Line(r, ref y, $"In memory of {JoinNames(lost)}, who didn't make it out.", Ink.Type(19f), Fa(Ink.Brown, 0.7f * a), 38f);
            else y += 18f * s;
            Line(r, ref y, $"Forests survived {_m.forests} of {_m.forestsToWin}   ·   Rep earned {_m.rep}   ·   Objectives {_m.objectives}", Ink.Type(19f), ink, 38f);

            // dated and sealed
            float by = r.yMax - 96f * s;
            Ink.Label(new Rect(r.x + 80f * s, by - 44f * s, 330f * s, 40f * s), "The Brothers of", Ink.Type(22f), ink);
            Ink.Fill(new Rect(r.x + 80f * s, by, 330f * s, 2f * s), ink);
            Ink.Label(new Rect(r.x + 80f * s, by + 6f * s, 330f * s, 30f * s), "Donka Phi Pisa", Ink.Type(18f), ink);
            Ink.Label(new Rect(r.xMax - 410f * s, by - 44f * s, 330f * s, 40f * s), "November 9, 2004", Ink.Type(22f), ink);
            Ink.Fill(new Rect(r.xMax - 410f * s, by, 330f * s, 2f * s), ink);
            Ink.Label(new Rect(r.xMax - 410f * s, by + 6f * s, 330f * s, 30f * s), "Date", Ink.Type(18f), ink);
            Paper.Seal(new Rect(r.center.x - 62f * s, by - 86f * s, 124f * s, 124f * s), a, "ΔΦΠ");
            GUI.matrix = m0;
        }

        private void DrawPledgeBook(float a, float t)
        {
            float s = Ink.S;
            Paper.Table(a);
            float pw = Mathf.Min(1560f * s, Screen.width - 160f * s), ph = 760f * s;
            var r = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            Matrix4x4 m0 = GUI.matrix;
            GUIUtility.RotateAroundPivot(0.8f, r.center);
            Paper.Ledger(r, a);
            Color ink = Fa(Ink.Brown, a);
            Ink.Label(new Rect(r.x + 130f * s, r.y + 30f * s, pw, 60f * s), "PLEDGE BOOK  ·  HELL NIGHT, FALL 2004", Ink.Type(30f, TextAnchor.MiddleLeft), ink);
            Table(new Rect(r.x + 130f * s, r.y + 120f * s, pw - 190f * s, ph - 200f * s), a, ink, won: true);
            Paper.Stamp(new Rect(r.xMax - 420f * s, r.yMax - 170f * s, 330f * s, 100f * s), "INITIATED", -9f, a * Mathf.Clamp01((t - 1.5f) / 0.15f));
            GUI.matrix = m0;
        }

        private void DrawEyes(float t)
        {
            // black... two eyes in the treeline, watching. then the tape cuts
            float a = Mathf.Clamp01((t - 0.8f) / 2.2f);
            if (t > 4.1f) return;
            float s = Ink.S;
            var c = new Vector2(Screen.width * 0.64f, Screen.height * 0.41f);
            float blink = t > 3.2f && t < 3.35f ? 0.15f : 1f;
            for (int side = -1; side <= 1; side += 2)
            {
                var eye = new Vector2(c.x + side * 30f * s, c.y + side * 2f * s);
                // just the eyeballs: pale, a dark pupil looking at you
                float ew = 13f * s, eh = 8f * s * blink;
                HudTheme.Disc(new Rect(eye.x - ew, eye.y - eh, ew * 2f, eh * 2f), new Color(0.92f, 0.9f, 0.82f, a));
                if (blink > 0.5f)
                {
                    float pr = 3.6f * s;
                    HudTheme.Disc(new Rect(eye.x - pr - side * 1.5f * s, eye.y - pr, pr * 2f, pr * 2f), new Color(0.05f, 0.03f, 0.03f, a));
                }
            }
            Cam.Corners(true, new DateTime(2004, 11, 9, 6, 15, 2).AddSeconds(t), Time.unscaledTime - _start);
        }

        // ---------------- LOSE ----------------

        private void DrawLose(string phase, float t, float length)
        {
            float s = Ink.S, w = Screen.width, h = Screen.height;
            float fade = Fade(t, 0f, length, 0.5f);
            float since = Time.unscaledTime - _start;
            switch (phase)
            {
                case "cut":
                {
                    // the camcorder's last moment: frozen, tearing, gone
                    RunFootage.Frame last = _tape.Count > 0 ? _tape[_tape.Count - 1] : null;
                    if (t < 1.7f)
                    {
                        if (last != null) Vhs.Footage(last.texture, 1f, since, tear: Mathf.Clamp01(t / 1.6f));
                        Cam.Corners(false, last != null ? RunFootage.ClockAt(last.time) : new DateTime(2004, 11, 9, 2, 47, 13), since, frozen: true);
                        Vhs.Band(t * 3f, 0.6f);
                    }
                    break;
                }
                case "words":
                {
                    int n = Mathf.Max(1, Count);
                    GUIStyle st = Ink.Vcr(40f, TextAnchor.MiddleLeft);
                    float x = w * 0.14f, y = h * 0.38f;
                    Ink.Typed(new Rect(x, y, w, 50f * s), "NOV 8 2004.", st, Fa(Ink.Bone, fade), t - 0.4f, 14f);
                    Ink.Typed(new Rect(x, y + 70f * s, w, 50f * s),
                        n == 1 ? "One pledge went into the woods for Hell Night." : $"{NumberWord(n)} pledges went into the woods for Hell Night.",
                        st, Fa(Ink.Bone, fade), t - 1.6f, 26f);
                    Ink.Typed(new Rect(x, y + 126f * s, w, 50f * s), n == 1 ? "They never came back." : "None of them came back.",
                        st, Fa(Ink.Bone, fade), t - 4.2f, 26f);
                    break;
                }
                case "found":
                {
                    var tape = new Rect(w * 0.5f - 330f * s, h * 0.5f - 90f * s, 660f * s, 410f * s);
                    Paper.Ground(fade);
                    Paper.Cassette(tape, 4f, fade);
                    // a flashlight sweeps in and settles on it
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.6f) / 3.2f));
                    Vector2 from = new Vector2(w * 0.15f, h * 0.85f), to = tape.center + new Vector2(12f * s, -6f * s);
                    Vector2 light = Vector2.Lerp(from, to, k) + new Vector2(Mathf.Sin(t * 2.1f), Mathf.Cos(t * 1.7f)) * 9f * s;
                    Vhs.Flashlight(light, 520f * s * (0.75f + 0.25f * k), t < 1.6f ? 0f : 1f);
                    Ink.Typed(new Rect(w * 0.14f, h * 0.14f, w, 50f * s), "Three weeks later, a hunter found this by the road.",
                        Ink.Vcr(36f, TextAnchor.MiddleLeft), Fa(Ink.Bone, fade), t - 0.3f, 24f);
                    break;
                }
                case "insert":
                {
                    // into the VCR... then PLAY
                    if (t < 1f)
                    {
                        float k = t / 1f;
                        Paper.Ground(1f);
                        var tape = new Rect(w * 0.5f - 330f * s, h * 0.5f - 90f * s - k * k * h, 660f * s, 410f * s);
                        Paper.Cassette(tape, 4f * (1f - k), 1f);
                        Vhs.Flashlight(new Vector2(w * 0.5f + 12f * s, h * 0.5f + 110f * s), 520f * s, 1f);
                    }
                    else if (t > 1.3f)
                    {
                        Ink.Fill(new Rect(0, 0, w, h), new Color(0.03f, 0.08f, 0.55f));
                        Ink.VText(new Rect(110f * s, 90f * s, 600f * s, 70f * s), "PLAY  >", Ink.Vcr(64f, TextAnchor.MiddleLeft), Color.white, 2f);
                        Vhs.Band(t * 2.4f, 0.8f);
                    }
                    break;
                }
                case "play":
                {
                    int i = Mathf.Min(_tape.Count - 1, (int)(t / FrameSeconds));
                    float into = t - i * FrameSeconds;
                    bool last = i == _tape.Count - 1;
                    RunFootage.Frame f = _tape[i];
                    float tear = last ? Mathf.Clamp01((into - FrameSeconds) / 2f) : (into < 0.22f ? 1f - into / 0.22f : 0f);
                    Vhs.Footage(f.texture, 1f, since, tear);
                    if (into < 0.25f && i > 0) Vhs.Band(into * 4f, 0.7f);
                    Cam.Corners(false, RunFootage.ClockAt(f.time).AddSeconds(last ? Mathf.Min(into, 1.5f) : into), since, frozen: last && into > 1.5f);
                    if (t < 2.5f) Ink.VText(new Rect(110f * s, 90f * s, 600f * s, 70f * s), "PLAY  >", Ink.Vcr(64f, TextAnchor.MiddleLeft), Color.white, 2f);
                    break;
                }
                case "stop":
                    if (t < 1.2f) Ink.VText(new Rect(110f * s, 90f * s, 600f * s, 70f * s), "STOP", Ink.Vcr(64f, TextAnchor.MiddleLeft), Color.white, 2f);
                    break;
                case "posters": DrawPosters(fade, t); break;
                case "case": DrawCaseFile(fade, t); break;
            }
        }

        private void DrawPosters(float a, float t)
        {
            float s = Ink.S;
            Paper.Cork(a);
            int n = Mathf.Max(1, Count);
            float pw = Mathf.Min(370f * s, (Screen.width - 160f * s) / n - 36f * s), ph = pw * 1.42f;
            float total = n * pw + (n - 1) * 40f * s;
            float x0 = (Screen.width - total) * 0.5f, y0 = (Screen.height - ph) * 0.5f;
            Matrix4x4 m0 = GUI.matrix;
            for (int i = 0; i < Count; i++)
            {
                float appear = i * 0.45f;
                if (t < appear) break;
                var rng = new System.Random(i * 104729 + 11);
                var r = new Rect(x0 + i * (pw + 40f * s), y0 + (float)(rng.NextDouble() - 0.5) * 50f * s, pw, ph);
                GUIUtility.RotateAroundPivot((float)(rng.NextDouble() - 0.5) * 7f, r.center);
                float k = pw / (370f * s);
                Color ink = Fa(Ink.Brown, a), blood = Fa(Ink.Blood, a);
                Paper.Sheet(r, a);
                float y = r.y + 22f * s;
                Line(r, ref y, "MISSING", Ink.Title(76f * k), blood, 80f * k);
                // their photo: the pledge they were, photographed when it ended
                float pwid = r.width - 68f * s * k;
                var photo = new Rect(r.x + 34f * s * k, y, pwid, pwid * 0.75f);
                Texture face = RunPortraits.For(_m.names[i], i, dead: true);
                if (face != null) { Paper.Photo(photo, face, a, mono: true); Paper.Blood(photo, i, a); }
                else Paper.NoPhoto(photo, a);
                y += photo.height + 14f * s;
                Line(r, ref y, _m.names[i].ToUpperInvariant(), Ink.Type(36f * k), ink, 48f * k);
                Line(r, ref y, $"Last seen Nov 8, 2004 in {MapName(_m.lastMap)}", Ink.Type(16f * k), ink, 30f * k);
                GUIStyle wrap = new GUIStyle(Ink.Type(17f * k)) { wordWrap = true };
                Ink.Label(new Rect(r.x + 26f * s, y, r.width - 52f * s, 70f * k * s), FateLine(_m.causes[i]), wrap, ink);
                Ink.Label(new Rect(r.x, r.yMax - 46f * s * k, r.width, 30f * s), "IF FOUND CALL 555-0144", Ink.Type(15f * k), Fa(Ink.Brown, a * 0.8f));
                Paper.Pin(new Vector2(r.center.x, r.y + 10f * s), a);
                GUI.matrix = m0;
            }
        }

        private void DrawCaseFile(float a, float t)
        {
            float s = Ink.S;
            Paper.Table(a);
            float pw = Mathf.Min(1560f * s, Screen.width - 160f * s), ph = 780f * s;
            var r = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            Matrix4x4 m0 = GUI.matrix;
            GUIUtility.RotateAroundPivot(-0.7f, r.center);
            Paper.Sheet(r, a);
            Color ink = Fa(Ink.Brown, a);
            Ink.Label(new Rect(r.x + 70f * s, r.y + 34f * s, pw, 44f * s), "MISSING PERSONS REPORT", Ink.Type(32f, TextAnchor.MiddleLeft), ink);
            Ink.Label(new Rect(r.x + 70f * s, r.y + 76f * s, pw, 34f * s), $"Case No. 04-1129   ·   Filed Nov 29, 2004   ·   {Count} persons", Ink.Type(19f, TextAnchor.MiddleLeft), Fa(Ink.Brown, 0.75f * a));
            Ink.Fill(new Rect(r.x + 70f * s, r.y + 120f * s, pw - 140f * s, 2f * s), Fa(Ink.Brown, 0.5f * a));
            Table(new Rect(r.x + 70f * s, r.y + 145f * s, pw - 140f * s, ph - 220f * s), a, ink, won: false);
            Paper.Stamp(new Rect(r.xMax - 450f * s, r.y + 40f * s, 360f * s, 104f * s), "UNSOLVED", 7f, a * Mathf.Clamp01((t - 1.8f) / 0.12f));
            GUI.matrix = m0;
        }

        /// <summary>Everyone's numbers (and the team's) on paper, typed.</summary>
        private void Table(Rect r, float a, Color ink, bool won)
        {
            float s = Ink.S;
            string[] heads = { "Name", "On foot", "Died", "Revived", "Jump scares", "Hazing won / lost", won ? "" : "Last seen" };
            float[] cols = { 0f, 0.2f, 0.32f, 0.42f, 0.53f, 0.66f, 0.83f };
            GUIStyle head = Ink.Type(19f, TextAnchor.MiddleLeft), cell = Ink.Type(23f, TextAnchor.MiddleLeft);
            for (int c = 0; c < heads.Length; c++)
                Ink.Label(new Rect(r.x + cols[c] * r.width, r.y, r.width * 0.2f, 32f * s), heads[c], head, Fa(Ink.Brown, 0.65f * a));
            float y = r.y + 44f * s;
            float km = 0f;
            for (int i = 0; i < Count; i++)
            {
                km += _m.distance[i] / 1000f;
                string[] row =
                {
                    _m.names[i], $"{_m.distance[i] / 1000f:0.0} km", _m.deaths[i].ToString(), _m.revived[i].ToString(),
                    _m.scares[i].ToString(), $"{_m.gamesWon[i]} / {_m.gamesLost[i]}", won ? "" : ShortFate(_m.causes[i]),
                };
                for (int c = 0; c < row.Length; c++)
                    Ink.Label(new Rect(r.x + cols[c] * r.width, y, r.width * 0.3f, 44f * s), row[c], c == 0 ? Ink.Type(27f, TextAnchor.MiddleLeft) : cell, ink);
                if (won)
                    Ink.Label(new Rect(r.x + cols[6] * r.width, y, r.width * 0.17f, 44f * s), _m.alive[i] ? "made it" : "left behind",
                        Ink.Type(22f, TextAnchor.MiddleLeft), Fa(_m.alive[i] ? new Color(0.15f, 0.35f, 0.15f) : Ink.Blood, a));
                y += 52f * s;
            }
            y += 22f * s;
            Ink.Fill(new Rect(r.x, y, r.width, 1.5f * s), Fa(Ink.Brown, 0.4f * a));
            y += 16f * s;
            Ink.Label(new Rect(r.x, y, r.width, 36f * s),
                $"Team:   forests survived {_m.forests} of {_m.forestsToWin}   ·   rep earned {_m.rep}   ·   objectives {_m.objectives}   ·   {km:0.0} km on foot",
                Ink.Type(21f, TextAnchor.MiddleLeft), ink);
        }

        // ---------------- helpers ----------------

        private int Count => _m.names != null ? _m.names.Length : 0;

        private static Color Fa(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        /// <summary>0 -> 1 over `fade` after `from`, 1 -> 0 over `fade` before `to`.</summary>
        private static float Fade(float t, float from, float to, float fade) =>
            Mathf.Clamp01((t - from) / fade) * Mathf.Clamp01((to - t) / fade);

        private static void Line(Rect paper, ref float y, string text, GUIStyle style, Color c, float advance)
        {
            Ink.Label(new Rect(paper.x, y, paper.width, advance * Ink.S), text, style, c);
            y += advance * Ink.S;
        }

        private static string JoinNames(List<string> names)
        {
            if (names.Count == 1) return names[0];
            if (names.Count == 2) return names[0] + " and " + names[1];
            return string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];
        }

        private static string NumberWord(int n)
        {
            string[] words = { "No", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight" };
            return n >= 0 && n < words.Length ? words[n] : n.ToString();
        }

        private static string MapName(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return "the woods";
            if (scene.StartsWith("Forest")) return "Forest " + scene.Substring(6);
            return scene;
        }

        private static string FateLine(string cause)
        {
            switch (cause)
            {
                case "rake": return "Was heard screaming about something tall and pale.";
                case "blackout": return "Was stumbling through the trees, talking to no one.";
                case "ravine": return "Footprints lead to the edge of the ravine.";
                case "frat": return "Was last with the brothers of Donka Phi Pisa.";
                case "drink": return "Had been drinking something they shouldn't have.";
                default: return "Walked into the trees and didn't come back.";
            }
        }

        private static string ShortFate(string cause)
        {
            switch (cause)
            {
                case "rake": return "something pale";
                case "blackout": return "blacked out";
                case "ravine": return "the ravine";
                case "frat": return "the frat house";
                case "drink": return "drinking";
                default: return "the trees";
            }
        }

        // =====================================================================
        // The credits
        // =====================================================================

        private static class Credits
        {
            // kinds: 0 title (title font), 1 role, 2 name, 3 line, 4 section, 5 gap, 6 hint (types itself out at the end)
            private static readonly List<(string text, int kind)> Lines = new List<(string, int)>();
            private static float _height;
            private const float Speed = 60f; // px per second at 1080p
            private const float Hold = 7f;   // the end stays up this long

            public static float Length => _height / Speed + Hold;

            public static void Load()
            {
                Lines.Clear();
                TextAsset file = Resources.Load<TextAsset>("Ending/Credits");
                string text = file != null ? file.text : "# DONKA PHI PISA\n\nThanks for playing.";
                bool afterName = false;
                foreach (string raw in text.Replace("\r", "").Split('\n'))
                {
                    string line = raw.TrimEnd();
                    if (line.StartsWith("//")) continue;
                    if (line.Length == 0) { Lines.Add(("", 5)); afterName = false; continue; }
                    if (line.StartsWith("### ")) { Lines.Add((line.Substring(4), 4)); afterName = false; }
                    else if (line.StartsWith("## ")) { Lines.Add((line.Substring(3), 2)); afterName = true; }
                    else if (line.StartsWith("# ")) { Lines.Add((line.Substring(2), 0)); afterName = false; }
                    else if (line.StartsWith("> ")) Lines.Add((line.Substring(2), 6));
                    else if (line.StartsWith("- ")) Lines.Add((line.Substring(2), 3));
                    else { Lines.Add((line, afterName ? 1 : 3)); afterName = false; }
                }
                // scrolls until the last title (and the hint under it) sits in the middle of the screen
                float total = 0f, lastBlock = 0f;
                int lastTitle = Lines.FindLastIndex(l => l.kind == 0);
                for (int i = 0; i < Lines.Count; i++)
                {
                    if (i == lastTitle) lastBlock = total;
                    total += Advance(Lines[i].kind);
                }
                _height = lastBlock + 1080f * 0.5f - 90f;
            }

            private static float Size(int kind)
            {
                switch (kind)
                {
                    case 0: return 110f;
                    case 2: return 58f;
                    case 4: return 34f;
                    case 1: return 30f;
                    case 6: return 32f;
                    default: return 28f;
                }
            }

            private static float Advance(int kind) => kind == 5 ? 30f : Size(kind) + (kind == 0 ? 30f : 14f);

            public static void Draw(float t)
            {
                float s = Ink.S, w = Screen.width, h = Screen.height;
                float travel = Mathf.Min(t * Speed, _height) * s;
                float stoppedFor = t - _height / Speed; // seconds since it stopped scrolling (negative before)
                float y = h - travel;
                foreach ((string text, int kind) in Lines)
                {
                    float size = Size(kind);
                    if (kind != 5 && y > -160f * s && y < h + 40f * s)
                    {
                        var r = new Rect(0, y, w, (size + 16f) * s);
                        switch (kind)
                        {
                            case 0: Ink.VText(r, text, Ink.Title(size), Ink.Bone, 2.5f); break;
                            case 2: Ink.VText(r, text, Ink.Vcr(size), Color.white, 1.5f); break;
                            case 4: Ink.VText(r, text, Ink.Vcr(size), new Color(0.86f, 0.2f, 0.16f), 1f); break;
                            case 1: Ink.Text(r, text, Ink.Vcr(size), new Color(1f, 1f, 1f, 0.8f)); break;
                            // the last line types itself once the credits have stopped
                            case 6: Ink.Typed(r, text, Ink.Vcr(size), new Color(0.86f, 0.2f, 0.16f), stoppedFor - 1f, 18f, centred: true); break;
                            default: Ink.Text(r, text, Ink.Vcr(size), new Color(1f, 1f, 1f, 0.62f)); break;
                        }
                    }
                    y += Advance(kind) * s;
                }
            }
        }

        // =====================================================================
        // The camcorder (the title screen's corners: the same places, font and clock format)
        // =====================================================================

        private static class Cam
        {
            private const float Margin = 96f, TextSize = 34f, BlinkPeriod = 1.5f;

            /// <summary>The credits' clock: carries on from the morning after.</summary>
            public static DateTime CreditsClock(float t) => new DateTime(2004, 11, 9, 6, 31, 40).AddSeconds(t);

            /// <summary>● REC top right, the timestamp bottom right (like the title screen). frozen: the dot stops.</summary>
            public static void Corners(bool rec, DateTime clock, float t, bool frozen = false)
            {
                float s = Ink.S, w = Screen.width, h = Screen.height, m = Margin * s;
                GUIStyle right = Ink.Vcr(TextSize, TextAnchor.MiddleRight);
                Ink.Text(new Rect(w - m - 120f * s, m + 20f * s - 22f * s, 120f * s, 44f * s), "REC", right, Color.white);
                bool dotOn = !frozen && t % BlinkPeriod < BlinkPeriod * 2f / 3f;
                if (dotOn)
                {
                    float d = 22f * s;
                    HudTheme.Disc(new Rect(w - m - 76f * s - d * 0.5f, m + 20f * s - d * 0.5f, d, d), new Color(0.88f, 0.08f, 0.08f));
                }
                string stamp = clock.ToString("MMM dd yyyy  hh:mm:ss tt", CultureInfo.InvariantCulture).ToUpperInvariant();
                Ink.Text(new Rect(w - m - 600f * s, h - m - 20f * s - 22f * s, 600f * s, 44f * s), stamp, right, Color.white);
            }
        }

        // =====================================================================
        // Type
        // =====================================================================

        private static class Ink
        {
            public static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f);
            public static readonly Color Brown = new Color(0.17f, 0.12f, 0.09f);
            public static readonly Color Blood = new Color(0.6f, 0.07f, 0.05f);

            public static float S => Screen.height / 1080f;

            private static readonly Dictionary<(Font, int, TextAnchor), GUIStyle> Styles = new Dictionary<(Font, int, TextAnchor), GUIStyle>();

            private static Font VcrFont => EndingAssets.Instance != null && EndingAssets.Instance.camcorderFont != null ? EndingAssets.Instance.camcorderFont : HudTheme.BodyFont;
            private static Font TitleFont => EndingAssets.Instance != null && EndingAssets.Instance.titleFont != null ? EndingAssets.Instance.titleFont : HudTheme.HeadingFont;

            /// <summary>The title screen's camcorder font (VT323).</summary>
            public static GUIStyle Vcr(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(VcrFont, size, anchor);
            /// <summary>The title screen's title font (Bloodseeker).</summary>
            public static GUIStyle Title(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(TitleFont, size, anchor);
            /// <summary>Typewriter (Special Elite), for paper.</summary>
            public static GUIStyle Type(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(HudTheme.BodyFont, size * 0.85f, anchor);

            private static GUIStyle Get(Font font, float size, TextAnchor anchor)
            {
                int px = Mathf.Max(8, Mathf.RoundToInt(size * S));
                var key = (font, px, anchor);
                if (Styles.TryGetValue(key, out GUIStyle style) && style != null) return style;
                style = new GUIStyle(GUI.skin.label) { font = font, fontSize = px, alignment = anchor, richText = false, wordWrap = false, clipping = TextClipping.Overflow };
                Styles[key] = style;
                return style;
            }

            /// <summary>Plain text, no shadow (on paper).</summary>
            public static void Label(Rect r, string text, GUIStyle style, Color c)
            {
                if (Event.current.type != EventType.Repaint) return;
                Color old = style.normal.textColor;
                style.normal.textColor = c;
                GUI.Label(r, text, style);
                style.normal.textColor = old;
            }

            /// <summary>Text with a soft shadow (on screen).</summary>
            public static void Text(Rect r, string text, GUIStyle style, Color c)
            {
                float o = Mathf.Max(1f, 2f * S);
                Label(new Rect(r.x + o, r.y + o, r.width, r.height), text, style, new Color(0f, 0f, 0f, 0.7f * c.a));
                Label(r, text, style, c);
            }

            /// <summary>Text like it's on a worn tape: red and blue ghosts either side.</summary>
            public static void VText(Rect r, string text, GUIStyle style, Color c, float ghost)
            {
                float g = ghost * S * (1f + 0.5f * Mathf.PerlinNoise(Time.unscaledTime * 3f, r.y * 0.01f));
                Label(new Rect(r.x - g, r.y, r.width, r.height), text, style, new Color(1f, 0.15f, 0.1f, 0.4f * c.a));
                Label(new Rect(r.x + g, r.y, r.width, r.height), text, style, new Color(0.1f, 0.6f, 1f, 0.35f * c.a));
                Label(r, text, style, c);
            }

            /// <summary>Types itself out. centred: centred (in r) on the whole line, so it doesn't slide as it types.</summary>
            public static void Typed(Rect r, string text, GUIStyle style, Color c, float t, float perSecond, bool centred = false)
            {
                if (t <= 0f) return;
                int n = Mathf.Clamp((int)(t * perSecond), 0, text.Length);
                bool cursor = n < text.Length || Time.unscaledTime % 1f < 0.5f;
                GUIStyle left = new GUIStyle(style) { alignment = TextAnchor.MiddleLeft };
                float x = r.x;
                if (centred) x = r.center.x - left.CalcSize(new GUIContent(text)).x * 0.5f;
                Text(new Rect(x, r.y, Screen.width, r.height), text.Substring(0, n) + (cursor ? "_" : ""), left, c);
            }

            public static void Fill(Rect r, Color c) => HudTheme.Fill(r, c);
            public static void Border(Rect r, Color c, float t) => HudTheme.Border(r, c, t);
            public static Rect Inset(Rect r, float by) => HudTheme.Inset(r, by);
        }

        // =====================================================================
        // Tape effects
        // =====================================================================

        private static class Vhs
        {
            private static Texture2D _noise, _scan, _vignette;

            /// <summary>A snapshot of the night, full screen, worn: colour ghosts, a little wobble, a tear when it skips.</summary>
            public static void Footage(Texture tex, float a, float t, float tear = 0f)
            {
                if (tex == null || Event.current.type != EventType.Repaint) return;
                float s = Ink.S, w = Screen.width, h = Screen.height;
                float wob = (Mathf.PerlinNoise(t * 2f, 0.3f) - 0.5f) * 4f * s;
                Rect r = Cover(tex, new Rect(wob, 0, w, h));
                Color old = GUI.color;
                GUI.color = new Color(1f, 0.25f, 0.2f, 0.22f * a * old.a);
                GUI.DrawTexture(new Rect(r.x - 4f * s, r.y, r.width, r.height), tex);
                GUI.color = new Color(0.2f, 0.65f, 1f, 0.18f * a * old.a);
                GUI.DrawTexture(new Rect(r.x + 4f * s, r.y, r.width, r.height), tex);
                GUI.color = new Color(1f, 0.95f, 0.86f, 0.85f * a * old.a);
                GUI.DrawTexture(r, tex);
                // a tear: a few slices pulled sideways
                if (tear > 0f)
                {
                    var rng = new System.Random((int)(t * 12f));
                    for (int i = 0; i < 6; i++)
                    {
                        float sy = (float)rng.NextDouble(), sh = 0.03f + (float)rng.NextDouble() * 0.08f;
                        float dx = ((float)rng.NextDouble() - 0.5f) * 160f * s * tear;
                        GUI.color = new Color(1f, 0.95f, 0.86f, a * old.a);
                        GUI.DrawTextureWithTexCoords(new Rect(r.x + dx, h * sy, r.width, h * sh), tex, new Rect(0f, 1f - sy - sh, 1f, sh));
                    }
                    GUI.color = old;
                    Grain(0.35f * tear);
                }
                GUI.color = old;
            }

            /// <summary>The screen-filling rect for a 16:9 snapshot (cropped to fill).</summary>
            private static Rect Cover(Texture tex, Rect area)
            {
                float ta = tex.width / (float)tex.height, aa = area.width / area.height;
                if (aa > ta) { float hh = area.width / ta; return new Rect(area.x, area.y - (hh - area.height) * 0.5f, area.width, hh); }
                float ww = area.height * ta;
                return new Rect(area.x - (ww - area.width) * 0.5f, area.y, ww, area.height);
            }

            /// <summary>A tracking band rolling down the screen (0..1 = top to bottom).</summary>
            public static void Band(float pos, float a)
            {
                if (Event.current.type != EventType.Repaint) return;
                float h = Screen.height, y = Mathf.Repeat(pos, 1.2f) * h - 0.1f * h;
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a * 0.55f * old.a);
                GUI.DrawTextureWithTexCoords(new Rect(0, y, Screen.width, h * 0.07f), Noise, new Rect(UnityEngine.Random.value, UnityEngine.Random.value, 6f, 0.4f));
                GUI.color = old;
            }

            public static void Grain(float a)
            {
                if (a <= 0f || Event.current.type != EventType.Repaint) return;
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a * old.a);
                float tiles = Screen.height / 200f;
                GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, Screen.height), Noise,
                    new Rect(UnityEngine.Random.value, UnityEngine.Random.value, tiles * Screen.width / Screen.height, tiles));
                GUI.color = old;
            }

            public static void Scanlines(float a)
            {
                if (Event.current.type != EventType.Repaint) return;
                if (_scan == null)
                {
                    _scan = new Texture2D(1, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                    _scan.SetPixels(new[] { new Color(0, 0, 0, 1f), new Color(0, 0, 0, 0f), new Color(0, 0, 0, 0f), new Color(0, 0, 0, 0.5f) });
                    _scan.Apply();
                }
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a * old.a);
                GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, Screen.height), _scan, new Rect(0, 0, 1, Screen.height / 4f));
                GUI.color = old;
            }

            /// <summary>Darkness everywhere except a flashlight's circle at `at`. on 0 = all dark.</summary>
            public static void Flashlight(Vector2 at, float radius, float on)
            {
                if (Event.current.type != EventType.Repaint) return;
                if (_vignette == null)
                {
                    const int n = 128;
                    _vignette = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                    var px = new Color[n * n];
                    for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
                        px[y * n + x] = new Color(0, 0, 0, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d)));
                    }
                    _vignette.SetPixels(px);
                    _vignette.Apply();
                }
                float w = Screen.width, h = Screen.height;
                Color black = Color.black;
                if (on <= 0f) { Ink.Fill(new Rect(0, 0, w, h), black); return; }
                var c = new Rect(at.x - radius, at.y - radius, radius * 2f, radius * 2f);
                GUI.DrawTexture(c, _vignette);
                Ink.Fill(new Rect(0, 0, w, Mathf.Max(0f, c.yMin)), black);
                Ink.Fill(new Rect(0, c.yMax, w, Mathf.Max(0f, h - c.yMax)), black);
                Ink.Fill(new Rect(0, c.yMin, Mathf.Max(0f, c.xMin), c.height), black);
                Ink.Fill(new Rect(c.xMax, c.yMin, Mathf.Max(0f, w - c.xMax), c.height), black);
            }

            public static Texture2D Noise
            {
                get
                {
                    if (_noise != null) return _noise;
                    _noise = new Texture2D(256, 256, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                    var px = new Color32[256 * 256];
                    var rng = new System.Random(5);
                    for (int i = 0; i < px.Length; i++) { byte v = (byte)rng.Next(0, 256); px[i] = new Color32(v, v, v, 255); }
                    _noise.SetPixels32(px);
                    _noise.Apply();
                    return _noise;
                }
            }
        }

        // =====================================================================
        // Paper, photos, things on a table
        // =====================================================================

        private static class Paper
        {
            private static readonly Color SheetColor = new Color(0.87f, 0.83f, 0.72f);
            private static Texture2D _paperGrain, _blood;

            /// <summary>
            /// Blood on a dead pledge's photo: a spatter thrown across it from one side, with drips running down.
            /// The same splat turned and flipped differently for each pledge (seed).
            /// </summary>
            public static void Blood(Rect r, int seed, float a)
            {
                if (Event.current.type != EventType.Repaint) return;
                if (_blood == null) _blood = MakeBlood();
                var rng = new System.Random(seed * 7349 + 17);
                bool flip = rng.Next(2) == 0;
                float size = r.width * (0.75f + (float)rng.NextDouble() * 0.25f);
                float x = flip ? r.x - size * 0.18f : r.xMax - size * 0.82f;
                float y = r.y - size * (0.12f + (float)rng.NextDouble() * 0.12f);
                Color old = GUI.color;
                GUI.BeginClip(r); // stays on the photo
                GUI.color = new Color(0.36f, 0.02f, 0.02f, 0.9f * a * old.a);
                GUI.DrawTextureWithTexCoords(new Rect(x - r.x, y - r.y, size, size), _blood, flip ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f));
                GUI.EndClip();
                GUI.color = old;
            }

            private static Texture2D MakeBlood()
            {
                const int n = 256;
                var alpha = new float[n * n];
                var rng = new System.Random(99);
                void Blob(float cx, float cy, float rad)
                {
                    for (int y = Mathf.Max(0, (int)(cy - rad - 2)); y <= Mathf.Min(n - 1, (int)(cy + rad + 2)); y++)
                    for (int x = Mathf.Max(0, (int)(cx - rad - 2)); x <= Mathf.Min(n - 1, (int)(cx + rad + 2)); x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        // a ragged edge
                        float edge = rad * (0.85f + 0.3f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f));
                        float v = Mathf.Clamp01(edge + 0.8f - d);
                        int i = y * n + x;
                        if (v > alpha[i]) alpha[i] = v;
                    }
                }
                // the splat (top-right of the texture; y is up)
                Vector2 hit = new Vector2(n * 0.72f, n * 0.74f);
                for (int i = 0; i < 9; i++)
                    Blob(hit.x + (float)(rng.NextDouble() - 0.5) * 40f, hit.y + (float)(rng.NextDouble() - 0.5) * 34f, 10f + (float)rng.NextDouble() * 14f);
                // spray flung out from it, mostly down and to the left, getting smaller
                for (int i = 0; i < 70; i++)
                {
                    float ang = Mathf.Deg2Rad * (150f + (float)rng.NextDouble() * 140f);
                    float dist = 30f + (float)Mathf.Pow((float)rng.NextDouble(), 0.7f) * 150f;
                    Blob(hit.x + Mathf.Cos(ang) * dist, hit.y + Mathf.Sin(ang) * dist, Mathf.Lerp(5f, 1.2f, dist / 180f) * (0.6f + (float)rng.NextDouble() * 0.6f));
                }
                // drips running down from the splat
                for (int d = 0; d < 4; d++)
                {
                    float x = hit.x + (float)(rng.NextDouble() - 0.5) * 50f;
                    float len = 40f + (float)rng.NextDouble() * 110f, w = 2.5f + (float)rng.NextDouble() * 2f;
                    for (float t = 0; t < len; t += 1f)
                        Blob(x + Mathf.Sin(t * 0.07f + d) * 1.5f, hit.y - 10f - t, w * (1f - t / len * 0.35f));
                    Blob(x, hit.y - 10f - len, w * 1.6f); // the bead at the end
                }
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color[n * n];
                for (int i = 0; i < px.Length; i++)
                {
                    // thicker in the middle of the splat: a little darker
                    float v = alpha[i];
                    px[i] = new Color(1f - v * 0.25f, 1f - v * 0.25f, 1f - v * 0.25f, v);
                }
                tex.SetPixels(px);
                tex.Apply();
                return tex;
            }

            /// <summary>A dark wooden table under a lamp.</summary>
            public static void Table(float a)
            {
                float w = Screen.width, h = Screen.height;
                Ink.Fill(new Rect(0, 0, w, h), new Color(0.11f, 0.075f, 0.05f, a));
                Tinted(new Rect(0, 0, w, h), Vhs.Noise, new Color(0.35f, 0.22f, 0.12f, 0.12f * a), new Rect(0, 0, 1.5f, 40f));
                Lamp(a);
            }

            /// <summary>A cork board.</summary>
            public static void Cork(float a)
            {
                float w = Screen.width, h = Screen.height;
                Ink.Fill(new Rect(0, 0, w, h), new Color(0.36f, 0.25f, 0.15f, a));
                Tinted(new Rect(0, 0, w, h), Vhs.Noise, new Color(0.15f, 0.08f, 0.03f, 0.45f * a), new Rect(0, 0, 9f, 5f));
                Lamp(a * 0.9f);
            }

            /// <summary>Dirt at night.</summary>
            public static void Ground(float a)
            {
                float w = Screen.width, h = Screen.height;
                Ink.Fill(new Rect(0, 0, w, h), new Color(0.13f, 0.11f, 0.08f, a));
                Tinted(new Rect(0, 0, w, h), Vhs.Noise, new Color(0.05f, 0.04f, 0.02f, 0.6f * a), new Rect(0, 0, 7f, 4f));
            }

            private static void Lamp(float a)
            {
                // darker towards the edges
                float w = Screen.width, h = Screen.height;
                for (int i = 0; i < 4; i++)
                {
                    float band = 0.06f + i * 0.04f;
                    Color c = new Color(0f, 0f, 0f, 0.12f * a);
                    Ink.Fill(new Rect(0, 0, w, h * band), c);
                    Ink.Fill(new Rect(0, h * (1f - band), w, h * band), c);
                    Ink.Fill(new Rect(0, 0, w * band, h), c);
                    Ink.Fill(new Rect(w * (1f - band), 0, w * band, h), c);
                }
            }

            public static void Sheet(Rect r, float a)
            {
                float s = Ink.S;
                Ink.Fill(new Rect(r.x + 8f * s, r.y + 10f * s, r.width, r.height), new Color(0f, 0f, 0f, 0.35f * a)); // shadow
                Ink.Fill(r, new Color(SheetColor.r, SheetColor.g, SheetColor.b, a));
                Tinted(r, PaperGrain, new Color(0.5f, 0.42f, 0.3f, 0.35f * a), new Rect(0, 0, r.width / 256f, r.height / 256f));
            }

            /// <summary>Lined notebook paper, a red margin.</summary>
            public static void Ledger(Rect r, float a)
            {
                float s = Ink.S;
                Sheet(r, a);
                for (float y = r.y + 110f * s; y < r.yMax - 60f * s; y += 52f * s)
                    Ink.Fill(new Rect(r.x, y + 44f * s, r.width, 1.2f * s), new Color(0.35f, 0.5f, 0.75f, 0.35f * a));
                Ink.Fill(new Rect(r.x + 100f * s, r.y, 2f * s, r.height), new Color(0.75f, 0.2f, 0.2f, 0.5f * a));
            }

            public static void Polaroid(Rect r, float angle, Texture photo, string caption, float a, bool crossed = false, int seed = 0)
            {
                float s = Ink.S;
                Matrix4x4 m0 = GUI.matrix;
                GUIUtility.RotateAroundPivot(angle, r.center);
                Ink.Fill(new Rect(r.x + 7f * s, r.y + 9f * s, r.width, r.height), new Color(0f, 0f, 0f, 0.4f * a));
                Ink.Fill(r, new Color(0.94f, 0.92f, 0.86f, a));
                float pad = r.width * 0.06f;
                var img = new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.width - pad * 2f);
                if (photo != null) Photo(img, photo, a);
                else NoPhoto(img, a);
                if (crossed && photo != null) Blood(img, seed, a);
                if (crossed)
                {
                    // a red marker X through the ones who didn't make it
                    Color red = new Color(0.7f, 0.06f, 0.05f, 0.85f * a);
                    for (int d = -1; d <= 1; d += 2)
                    {
                        Matrix4x4 mx = GUI.matrix;
                        GUIUtility.RotateAroundPivot(d * 45f, img.center);
                        float len = img.width * 1.25f;
                        Ink.Fill(new Rect(img.center.x - len * 0.5f, img.center.y - 5f * s, len, 10f * s), red);
                        GUI.matrix = mx;
                    }
                }
                Ink.Label(new Rect(r.x, img.yMax + 10f * s, r.width, r.yMax - img.yMax - 20f * s), caption, Ink.Type(22f), new Color(0.15f, 0.15f, 0.3f, a));
                GUI.matrix = m0;
            }

            /// <summary>A snapshot as a printed photo: warm, faded, cropped to fit.</summary>
            public static void Photo(Rect r, Texture tex, float a, bool mono = false)
            {
                Ink.Fill(r, new Color(0.05f, 0.05f, 0.05f, a));
                if (tex == null || Event.current.type != EventType.Repaint) return;
                Color old = GUI.color;
                // a photocopied poster: washed out and grey-brown; a print: warm
                GUI.color = mono ? new Color(0.82f, 0.78f, 0.7f, 0.95f * a * old.a) : new Color(1f, 0.93f, 0.8f, 0.92f * a * old.a);
                float wide = r.width / r.height, square = tex.width / (float)tex.height;
                if (wide > square)
                {
                    // a wider frame than the photo: keep the top (the head), lose the bottom
                    float keep = square / wide;
                    GUI.DrawTextureWithTexCoords(r, tex, new Rect(0f, 1f - keep, 1f, keep));
                }
                else GUI.DrawTexture(r, tex, ScaleMode.ScaleAndCrop);
                GUI.color = new Color(1f, 0.85f, 0.6f, 0.08f * a * old.a);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = old;
            }

            public static void NoPhoto(Rect r, float a)
            {
                Ink.Fill(r, new Color(0.62f, 0.6f, 0.55f, a));
                Color c = new Color(0.32f, 0.3f, 0.28f, a);
                float hd = r.height * 0.36f;
                HudTheme.Disc(new Rect(r.center.x - hd * 0.5f, r.y + r.height * 0.14f, hd, hd), c);
                HudTheme.Disc(new Rect(r.center.x - hd * 1.05f, r.y + r.height * 0.56f, hd * 2.1f, hd * 1.4f), c);
                Ink.Fill(new Rect(r.x, r.yMax, r.width, r.height * 0.4f), new Color(SheetColor.r, SheetColor.g, SheetColor.b, a)); // cut off the shoulders
                Ink.Label(new Rect(r.x, r.yMax - 26f * Ink.S, r.width, 24f * Ink.S), "NO PHOTO AVAILABLE", Ink.Type(13f), new Color(0.15f, 0.15f, 0.15f, a));
            }

            public static void Pin(Vector2 at, float a)
            {
                float d = 18f * Ink.S;
                HudTheme.Disc(new Rect(at.x - d * 0.5f + 2f, at.y - d * 0.5f + 3f, d, d), new Color(0f, 0f, 0f, 0.4f * a));
                HudTheme.Disc(new Rect(at.x - d * 0.5f, at.y - d * 0.5f, d, d), new Color(0.7f, 0.1f, 0.08f, a));
                HudTheme.Disc(new Rect(at.x - d * 0.2f, at.y - d * 0.3f, d * 0.3f, d * 0.3f), new Color(1f, 0.7f, 0.65f, 0.7f * a));
            }

            /// <summary>A rubber stamp, slammed on at an angle.</summary>
            public static void Stamp(Rect r, string word, float angle, float a)
            {
                if (a <= 0f) return;
                float s = Ink.S;
                Matrix4x4 m0 = GUI.matrix;
                GUIUtility.RotateAroundPivot(angle, r.center);
                Color red = new Color(0.68f, 0.08f, 0.06f, 0.82f * a);
                Ink.Border(r, red, 6f * s);
                Ink.Border(Ink.Inset(r, 11f * s), red, 2f * s);
                Ink.Label(r, word, Ink.Type(56f), red);
                GUI.matrix = m0;
            }

            public static void Seal(Rect r, float a, string letters)
            {
                float s = Ink.S;
                HudTheme.Disc(new Rect(r.x + 4f * s, r.y + 5f * s, r.width, r.height), new Color(0f, 0f, 0f, 0.3f * a));
                HudTheme.Disc(r, new Color(0.55f, 0.06f, 0.05f, 0.95f * a));
                HudTheme.Ring(Ink.Inset(r, 10f * s), new Color(1f, 0.8f, 0.7f, 0.45f * a));
                Ink.Label(r, letters, Ink.Type(40f), new Color(1f, 0.86f, 0.78f, 0.9f * a));
            }

            /// <summary>A VHS tape lying in the dirt: black shell, two reels, a hand-written label.</summary>
            public static void Cassette(Rect r, float angle, float a)
            {
                float s = Ink.S;
                Matrix4x4 m0 = GUI.matrix;
                GUIUtility.RotateAroundPivot(angle, r.center);
                Ink.Fill(new Rect(r.x + 10f * s, r.y + 14f * s, r.width, r.height), new Color(0f, 0f, 0f, 0.5f * a));
                Ink.Fill(r, new Color(0.07f, 0.07f, 0.075f, a));
                Ink.Border(r, new Color(0.2f, 0.2f, 0.21f, a), 3f * s);
                // the window and the reels (more tape on one than the other: it was watched)
                var win = new Rect(r.x + r.width * 0.2f, r.y + r.height * 0.5f, r.width * 0.6f, r.height * 0.3f);
                Ink.Fill(win, new Color(0.13f, 0.12f, 0.12f, a));
                Ink.Border(win, new Color(0.25f, 0.25f, 0.26f, a), 2f * s);
                for (int side = -1; side <= 1; side += 2)
                {
                    float rr = win.height * 0.42f, big = side < 0 ? 1.1f : 0.75f;
                    var c = new Vector2(win.center.x + side * win.width * 0.27f, win.center.y);
                    HudTheme.Disc(new Rect(c.x - rr * big, c.y - rr * big, rr * 2f * big, rr * 2f * big), new Color(0.22f, 0.15f, 0.1f, a));
                    HudTheme.Disc(new Rect(c.x - rr * 0.45f, c.y - rr * 0.45f, rr * 0.9f, rr * 0.9f), new Color(0.85f, 0.84f, 0.8f, a));
                    HudTheme.Disc(new Rect(c.x - rr * 0.2f, c.y - rr * 0.2f, rr * 0.4f, rr * 0.4f), new Color(0.07f, 0.07f, 0.075f, a));
                }
                // the label: hand-written, a bit crooked
                var label = new Rect(r.x + r.width * 0.08f, r.y + r.height * 0.1f, r.width * 0.84f, r.height * 0.32f);
                Ink.Fill(label, new Color(0.88f, 0.85f, 0.76f, a));
                Tinted(label, PaperGrain, new Color(0.5f, 0.42f, 0.3f, 0.4f * a), new Rect(0, 0, 2f, 0.5f));
                Ink.Fill(new Rect(label.x, label.y + label.height * 0.22f, label.width, 2f * s), new Color(0.75f, 0.2f, 0.2f, 0.5f * a));
                Matrix4x4 m1 = GUI.matrix;
                GUIUtility.RotateAroundPivot(-2f, label.center);
                Ink.Label(new Rect(label.x, label.y + label.height * 0.22f, label.width, label.height * 0.52f), "HELL NIGHT", Ink.Title(58f), new Color(0.12f, 0.1f, 0.25f, a));
                Ink.Label(new Rect(label.x + 16f * s, label.yMax - 38f * s, label.width - 32f * s, 34f * s), "nov 8 04  -  do not tape over", Ink.Type(19f, TextAnchor.MiddleRight), new Color(0.12f, 0.1f, 0.25f, 0.85f * a));
                GUI.matrix = m1;
                // screws, dirt
                for (int i = 0; i < 4; i++)
                {
                    float d = 10f * s;
                    float x = i % 2 == 0 ? r.x + 18f * s : r.xMax - 28f * s, y = i < 2 ? r.y + r.height * 0.88f : r.y + r.height * 0.45f;
                    HudTheme.Disc(new Rect(x, y, d, d), new Color(0.3f, 0.3f, 0.32f, a));
                }
                Tinted(r, Vhs.Noise, new Color(0.3f, 0.24f, 0.15f, 0.12f * a), new Rect(0, 0, 3f, 2f));
                GUI.matrix = m0;
            }

            private static void Tinted(Rect r, Texture2D tex, Color c, Rect uv)
            {
                if (Event.current.type != EventType.Repaint) return;
                Color old = GUI.color;
                GUI.color = new Color(c.r, c.g, c.b, c.a * old.a);
                GUI.DrawTextureWithTexCoords(r, tex, uv);
                GUI.color = old;
            }

            /// <summary>Soft paper fibres (smooth noise, not pixels).</summary>
            private static Texture2D PaperGrain
            {
                get
                {
                    if (_paperGrain != null) return _paperGrain;
                    const int n = 256;
                    _paperGrain = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
                    var px = new Color[n * n];
                    for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float v = Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.6f + Mathf.PerlinNoise(x * 0.3f, y * 0.04f) * 0.4f;
                        px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01((v - 0.35f) * 1.6f));
                    }
                    _paperGrain.SetPixels(px);
                    _paperGrain.Apply();
                    return _paperGrain;
                }
            }
        }
    }
}
