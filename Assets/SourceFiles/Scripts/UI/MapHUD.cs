using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Monsters;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Donkey;
using DonkaPhiPisa.Flashlight;
using DonkaPhiPisa.Levels;
using DonkaPhiPisa.Networking;
using DonkaPhiPisa.Objectives;
using DonkaPhiPisa.Objectives.OldPaddle;
using DonkaPhiPisa.Objectives.TPTrees;
using DonkaPhiPisa.Props;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Press M (Settings > Controls > "Map (Forest)") to open the paper map of the forest you're in.
    /// Only Forest1 and Forest2 have maps: pressing M anywhere else does nothing.
    /// M or Esc closes it. It also closes when the pause menu opens, a cutscene locks input, or the map changes.
    ///
    /// On the map:
    ///   - a drawn X where the van dropped you off (the frat cooler), "dropped off here"
    ///   - you (an arrow pointing where you're looking) and your teammates (a dot with their name; faded if dead)
    ///   - what the team has to do next: for each objective, only its current required step
    ///       The Old Paddle: the pieces still lying out there; the lighter while the candles aren't lit; and a
    ///                       100 m search circle the stone altar is somewhere inside (not centred on it, so the team
    ///                       still has to look; the same circle for everyone, worked out from where the altar spawned)
    ///       TP the Trees:   the cooler with the TP, then the marked trees
    ///       Once every main objective is done: the ways out, the van (where it's parked) and the ravine exit
    ///     plus any objective with a target set (ObjectiveTracker.ServerSetTarget / ObjectiveTarget).
    ///     Optional orders (the wanted junk list) aren't shown.
    ///
    /// Debug ("Show debug info" on in the ` menu): everything else too, as small blue diamonds: the Wendigo and every
    /// frat brother (with their state), the Blackout, the Were-Donkey, the exact altar, every paddle piece, TP tree,
    /// cooler, lighter, donkey and the van.
    ///
    /// The pictures are Resources/Maps/&lt;Scene&gt;_Map.png and cover the scene's terrain exactly (north = +Z = up).
    /// Local only, nothing networked. You can still walk while it's open.
    /// </summary>
    public class MapHUD : MonoBehaviour
    {
        /// <summary>Scenes that have a map (scene name -> Resources path).</summary>
        private static readonly Dictionary<string, string> Maps = new Dictionary<string, string>
        {
            { "Forest1", "Maps/Forest1_Map" },
            { "Forest2", "Maps/Forest2_Map" },
        };

        public static bool IsOpen { get; private set; }
        /// <summary>The frame the map was closed with Esc, so the pause menu doesn't also open on that press.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        private const float FadeTime = 0.15f;
        private const float RefreshSeconds = 0.25f;
        /// <summary>Radius of the circle the stone altar is somewhere inside (m).</summary>
        private const float AltarSearchRadius = 100f;
        /// <summary>How far off-centre the altar can be, as a fraction of the radius (0 = dead centre).</summary>
        private const float AltarMaxOffset = 0.6f;

        // ink colours that sit well on the paper
        private static readonly Color Ink = new Color(0.24f, 0.18f, 0.13f);
        private static readonly Color Paper = new Color(0.89f, 0.84f, 0.73f);
        // what each colour means on the map
        private static readonly Color ObjectiveRed = new Color(0.62f, 0.13f, 0.09f);    // the altar's circle, the drop-off X
        private static readonly Color ObjectiveOrange = new Color(0.9f, 0.42f, 0.04f);  // things to do / pick up
        private static readonly Color InteractBlue = new Color(0.1f, 0.38f, 0.82f);     // things to use (flashlight stations...)
        private static readonly Color FratYellow = new Color(0.86f, 0.66f, 0.02f);      // debug: frat brothers
        private static readonly Color WendigoPink = new Color(1f, 0.12f, 0.6f);         // debug: the Wendigo
        private static readonly Color BlackoutPurple = new Color(0.5f, 0.18f, 0.8f);    // debug: the Blackout
        // players: shades of red (you're the brightest)
        private static readonly Color YouColor = new Color(0.92f, 0.1f, 0.08f);
        private static readonly Color[] TeamColors =
        {
            new Color(0.55f, 0.04f, 0.06f), // dark red
            new Color(0.95f, 0.45f, 0.4f),  // salmon
            new Color(0.75f, 0.1f, 0.3f),   // crimson
            new Color(0.38f, 0.02f, 0.1f),  // maroon
        };

        private struct Marker
        {
            public Vector3 position;
            public string label;
            public Color color;
            public bool pulse;
        }

        private struct PlayerDot
        {
            public Transform transform;
            public string name;
            public bool local, dead;
            public int colorIndex;
        }

        private Texture2D _map;
        private string _mapScene;
        private float _shown; // 0..1 fade
        private FirstPersonController _localFpc;
        private Vector3 _worldMin = Vector3.zero, _worldSize = new Vector3(450f, 0f, 450f);

        private readonly List<Marker> _objectives = new List<Marker>();
        private readonly List<Marker> _debug = new List<Marker>();

        private bool _hasAltarCircle;
        private bool _hasDropOff;
        private Vector3 _dropOff;
        private Vector3 _altarCircleCentre;
        private readonly List<Rect> _labelRects = new List<Rect>();
        private readonly List<PlayerDot> _players = new List<PlayerDot>();
        private float _nextRefresh;

        private static Texture2D _dot, _ring, _arrow, _bigRing;
        private GUIStyle _mapStyle, _playerStyle;

/// <summary>Makes the one Map HUD object when the game starts; it lives across scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<MapHUD>() != null) return;
            GameObject go = new GameObject("Map HUD");
            DontDestroyOnLoad(go);
            go.AddComponent<MapHUD>();
        }

        private void OnEnable() => SceneManager.activeSceneChanged += OnSceneChanged;
        private void OnDisable() => SceneManager.activeSceneChanged -= OnSceneChanged;

        /// <summary>New scene: closes the map and forgets everything found in the old one.</summary>
        private void OnSceneChanged(Scene from, Scene to)
        {
            Close();
            _shown = 0f;
            _localFpc = null;
            _objectives.Clear();
            _players.Clear();
            _debug.Clear();
            _hasAltarCircle = false;
        }

        private static bool InGame => NetworkClient.isConnected && NetworkClient.ready && DonkaPhiPisa.Networking.LobbyMember.HasGameBody;

/// <summary>Opens / closes the map on M (Esc closes it too), closes it when it can't be used, refreshes the markers
/// a few times a second while it's open, and runs the fade.</summary>
        private void Update()
        {
            bool canUse = InGame && !PauseMenu.IsOpen && !SettingsMenu.IsOpen && !InputLocked() && CurrentMap() != null;

            if (IsOpen)
            {
                if (!canUse) Close();
                else if (EscPressed()) { Close(); ClosedFrame = Time.frameCount; }
                else if (Keybinds.Pressed(GameAction.Map)) Close();
            }
            else if (canUse && Keybinds.Pressed(GameAction.Map))
            {
                IsOpen = true;
                FindWorldBounds();
                _nextRefresh = 0f;
            }

            if (IsOpen && Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + RefreshSeconds;
                RefreshObjectives();
                RefreshPlayers();
                RefreshDebug();
                FratCooler cooler = FindAnyObjectByType<FratCooler>();
                _hasDropOff = cooler != null;
                if (_hasDropOff) _dropOff = cooler.transform.position;
            }

            _shown = Mathf.MoveTowards(_shown, IsOpen ? 1f : 0f, Time.unscaledDeltaTime / FadeTime);
        }

        private void Close() => IsOpen = false;

        /// <summary>This scene's map picture, or null if the scene has no map.</summary>
        private Texture2D CurrentMap()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene == _mapScene) return _map;
            _mapScene = scene;
            _map = Maps.TryGetValue(scene, out string path) ? Resources.Load<Texture2D>(path) : null;
            if (Maps.ContainsKey(scene) && _map == null) Debug.LogWarning($"[MapHUD] No map picture at Resources/{path}.");
            return _map;
        }

        /// <summary>The map picture covers the terrain exactly.</summary>
        private void FindWorldBounds()
        {
            Terrain t = Terrain.activeTerrain;
            if (t == null || t.terrainData == null) return;
            _worldMin = t.GetPosition();
            _worldSize = t.terrainData.size;
        }

        private bool InputLocked()
        {
            if (_localFpc == null && NetworkClient.localPlayer != null)
                _localFpc = NetworkClient.localPlayer.GetComponentInChildren<FirstPersonController>();
            return _localFpc != null && _localFpc.InputLocked;
        }

        private static bool EscPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        // =====================================================================
        // What goes on the map
        // =====================================================================

        /// <summary>Lists everyone in the roster with a spawned player (dead or alive), giving teammates their colours.</summary>
        private void RefreshPlayers()
        {
            _players.Clear();
            NetworkIdentity me = NetworkClient.localPlayer;
            int i = 0;
            foreach (RosterEntry e in PlayerRoster.Entries)
            {
                if (e.netId == 0 || !NetworkClient.spawned.TryGetValue(e.netId, out NetworkIdentity id) || id == null) continue;
                PlayerHealth health = id.GetComponentInChildren<PlayerHealth>();
                bool local = id == me;
                _players.Add(new PlayerDot
                {
                    transform = Body(id),
                    name = e.name,
                    local = local,
                    dead = health != null && health.isDead,
                    colorIndex = local ? -1 : i++ % TeamColors.Length,
                });
            }
            // the roster can lag a moment behind: always show yourself
            if (me != null && !_players.Exists(p => p.local))
                _players.Add(new PlayerDot { transform = Body(me), name = "You", local = true, colorIndex = -1 });
        }

        /// <summary>The part of a player that actually moves: the player's root object stays where it spawned, and its
        /// "Robot" child (PlayerHazing) is what walks around.</summary>
        private static Transform Body(NetworkIdentity player)
        {
            PlayerHazing body = player.GetComponentInChildren<PlayerHazing>();
            return body != null ? body.transform : player.transform;
        }

        /// <summary>Works out the objective markers: the current required step of each objective, the altar's search circle,
        /// the ways out once everything's done, the flashlight stations and (while the candles aren't lit) the lighter.</summary>
        private void RefreshObjectives()
        {
            _objectives.Clear();
            _hasAltarCircle = false;
            ObjectiveTracker tracker = ObjectiveTracker.Instance;
            if (tracker == null) return;

            // the current (first unfinished, required) step of each objective group; ungrouped orders each count alone
            var seenGroups = new HashSet<string>();
            var current = new List<ObjectiveState>();
            bool altarLeft = false, candlesLeft = false;
            foreach (ObjectiveState o in tracker.objectives)
            {
                if (o.optional || o.done) continue;
                if (o.id == PaddlePieceSpawner.PlaceStepId || o.id == PaddlePieceSpawner.CandlesStepId || o.id == PaddlePieceSpawner.RitualStepId)
                    altarLeft = true;
                if (o.id == PaddlePieceSpawner.CandlesStepId) candlesLeft = true;
                if (!string.IsNullOrEmpty(o.group) && !seenGroups.Add(o.group)) continue;
                current.Add(o);
            }

            foreach (ObjectiveState o in current)
            {
                if (o.hasTarget) { Add(o.target, ShortTitle(o)); continue; }

                switch (o.id)
                {
                    case PaddlePieceSpawner.ObjectiveId: // find the pieces: the ones still lying out there
                        foreach (PaddlePiece p in FindObjectsByType<PaddlePiece>(FindObjectsSortMode.None))
                            if (p.isActiveAndEnabled && p.GetComponent<WorldItem>() != null) Add(p.transform.position, "Paddle piece"); // lying on the ground, not on the altar
                        break;

                    case TPTreesObjective.ObjectiveId: // grab TP from the cooler
                        foreach (FratCooler c in FindObjectsByType<FratCooler>(FindObjectsSortMode.None))
                            Add(c.transform.position, "TP cooler");
                        break;

                    case TPTreesObjective.TreesStepId:
                        foreach (TPTreeMark t in FindObjectsByType<TPTreeMark>(FindObjectsSortMode.None))
                            if (t.objective) Add(t.transform.position, "Marked tree");
                        break;

                }
            }

            // The Old Paddle, whatever step it's on: roughly where the altar is, and the lighter for its candles
            if (altarLeft)
            {
                StoneAltar altar = FindAnyObjectByType<StoneAltar>();
                if (altar != null)
                {
                    _hasAltarCircle = true;
                    _altarCircleCentre = AltarCircleCentre(altar.transform.position);
                }
            }
            // every main objective done: the ways out (the van where it's parked, and the ravine exit)
            if (tracker.ReadyToLeave)
            {
                foreach (PledgeVan v in FindObjectsByType<PledgeVan>(FindObjectsSortMode.None))
                    if (v.phase == PledgeVan.Phase.AtExit) Add(v.transform.position, "Exit: van");
                foreach (LevelExitZone e in FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None))
                    if (e.enabled) Add(e.transform.position, "Exit: ravine"); // off for now (RavineExit): the van's the way out
            }

            // things to use, always shown
            foreach (RechargeStation st in FindObjectsByType<RechargeStation>(FindObjectsSortMode.None))
                AddInteractable(st.transform.position, "Flashlight station");

            if (candlesLeft)
            {
                foreach (WorldItem w in FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                    if (w.Item != null && w.Item.itemId == PaddlePieceSpawner.LighterItemId) Add(w.transform.position, "Lighter");
            }
        }

        /// <summary>
        /// The search circle's centre: off to one side of the altar by a random amount, so the circle covers it without
        /// giving it away. Seeded from where the altar is, so every player sees the same circle (and it only moves if the
        /// altar does).
        /// </summary>
        private static Vector3 AltarCircleCentre(Vector3 altar)
        {
            int seed = Mathf.RoundToInt(altar.x * 10f) * 73856093 ^ Mathf.RoundToInt(altar.z * 10f) * 19349663;
            var rng = new System.Random(seed);
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = AltarSearchRadius * AltarMaxOffset * Mathf.Sqrt((float)rng.NextDouble());
            return altar + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
        }

        /// <summary>Debug: where everything is, while "Show debug info" is on.</summary>
        private void RefreshDebug()
        {
            _debug.Clear();
            if (!DebugOptions.Allowed || !DebugOptions.ShowAll) return;
            void D(Component c, string label, Color color)
            {
                if (c != null) _debug.Add(new Marker { position = c.transform.position, label = label, color = color });
            }

            foreach (Wendigo w in Wendigo.Active) D(w, "Wendigo: " + w.state, WendigoPink);
            foreach (FratBrotherNPC f in FratBrotherNPC.Active) D(f, "Frat bro: " + f.state, FratYellow);
            foreach (BlackoutMonster b in BlackoutMonster.Active) D(b, "Blackout", BlackoutPurple);
            foreach (WereDonkey d in FindObjectsByType<WereDonkey>(FindObjectsSortMode.None)) D(d, "Were-Donkey", BlackoutPurple);
            foreach (StoneAltar a in FindObjectsByType<StoneAltar>(FindObjectsSortMode.None)) D(a, "Altar (exact)", ObjectiveRed);
            foreach (PaddlePiece p in FindObjectsByType<PaddlePiece>(FindObjectsSortMode.None))
                if (p.GetComponent<WorldItem>() != null) D(p, PaddlePiece.DisplayNames[(int)p.part], ObjectiveOrange);
            foreach (TPTreeMark t in FindObjectsByType<TPTreeMark>(FindObjectsSortMode.None)) D(t, "TP tree", ObjectiveOrange);
            foreach (WorldItem w in FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                if (w.Item != null && w.Item.itemId == PaddlePieceSpawner.LighterItemId) D(w, "Lighter", ObjectiveOrange);
            foreach (FratCooler c in FindObjectsByType<FratCooler>(FindObjectsSortMode.None)) D(c, "Cooler", InteractBlue);
            foreach (PledgeVan v in FindObjectsByType<PledgeVan>(FindObjectsSortMode.None)) D(v, "Van: " + v.phase, InteractBlue);
            foreach (RidableDonkey d in FindObjectsByType<RidableDonkey>(FindObjectsSortMode.None)) D(d, "Donkey", InteractBlue);
        }

        private void Add(Vector3 position, string label) =>
            _objectives.Add(new Marker { position = position, label = label, color = ObjectiveOrange, pulse = true });

        private void AddInteractable(Vector3 position, string label) =>
            _objectives.Add(new Marker { position = position, label = label, color = InteractBlue, pulse = false });

        private static string ShortTitle(ObjectiveState o) => string.IsNullOrEmpty(o.title) ? "Objective" : o.title;

        // =====================================================================
        // Drawing
        // =====================================================================

/// <summary>Draws the open (or fading) map: darkens the game, the paper, then the markers and players, and the close hint.</summary>
        private void OnGUI()
        {
            if (_shown <= 0.001f || _map == null) return;
            EnsureTextures();
            float a = Mathf.SmoothStep(0f, 1f, _shown);
            float s = HudTheme.Scale;
            Color old = GUI.color;

            // darken the game behind it
            HudTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.6f * a));

            // the paper, as big as fits, popping in slightly
            float size = Mathf.Min(Screen.height * 0.86f, Screen.width * 0.9f) * Mathf.Lerp(0.96f, 1f, a);
            Rect r = new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f - 18f * s, size, size);
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.DrawTexture(r, _map, ScaleMode.ScaleToFit);

            float u = size / 1024f; // marker sizes are tuned for a 1024 px map
            _labelRects.Clear();
            DrawAltarCircle(r, u, a);
            DrawDropOff(r, u, a);
            DrawObjectives(r, u, a);
            DrawDebug(r, u, a);
            DrawPlayers(r, u, a);

            // how to close it
            GUI.color = new Color(1f, 1f, 1f, a);
            HudTheme.Prompts(Screen.width / 2f, r.yMax + 12f * s, 34f, TextAnchor.MiddleCenter,
                Keybinds.KeyName(GameAction.Map), "Close");
            GUI.color = old;
        }

        /// <summary>A world position on the map picture in r (north up). clamp keeps it just inside the paper's edge.</summary>
        private Vector2 ToMap(Rect r, Vector3 world, bool clamp = true)
        {
            float x = (world.x - _worldMin.x) / Mathf.Max(1f, _worldSize.x);
            float z = (world.z - _worldMin.z) / Mathf.Max(1f, _worldSize.z);
            if (clamp)
            {
                x = Mathf.Clamp(x, 0.02f, 0.98f);
                z = Mathf.Clamp(z, 0.02f, 0.98f);
            }
            return new Vector2(r.x + x * r.width, r.y + (1f - z) * r.height);
        }

        /// <summary>A hand-drawn X on the cooler: where the van dropped the team off.</summary>
        private void DrawDropOff(Rect r, float u, float a)
        {
            if (!_hasDropOff) return;
            Vector2 p = ToMap(r, _dropOff);
            float len = 30f * u, thick = 5f * u;
            Matrix4x4 old = GUI.matrix;
            // two slightly uneven strokes, like it was scribbled on
            GUIUtility.RotateAroundPivot(42f, p);
            Tint(ObjectiveRed, a * 0.95f);
            GUI.DrawTexture(new Rect(p.x - len / 2f, p.y - thick / 2f, len, thick), Texture2D.whiteTexture);
            GUI.matrix = old;
            GUIUtility.RotateAroundPivot(-47f, p);
            GUI.DrawTexture(new Rect(p.x - len * 0.46f, p.y - thick / 2f + 1f * u, len * 0.95f, thick), Texture2D.whiteTexture);
            GUI.matrix = old;
            Label(new Vector2(p.x, p.y + len * 0.5f + 2f * u), "dropped off here", 20f * u, ObjectiveRed, a);
        }

        /// <summary>The dashed red search circle the stone altar is somewhere inside, clipped to the paper.</summary>
        private void DrawAltarCircle(Rect r, float u, float a)
        {
            if (!_hasAltarCircle) return;
            Vector2 c = ToMap(r, _altarCircleCentre, clamp: false);
            float radiusPx = AltarSearchRadius / Mathf.Max(1f, _worldSize.x) * r.width;
            GUI.BeginGroup(r); // the circle can run off the paper: clip it to the map
            Vector2 local = c - r.position;
            Tint(ObjectiveRed, a * 0.07f);
            GUI.DrawTexture(Centered(local, radiusPx * 2f), _dot);
            Tint(ObjectiveRed, a * 0.85f);
            GUI.DrawTexture(Centered(local, radiusPx * 2f), _bigRing);
            GUI.EndGroup();
            Vector2 lp = ToMap(r, _altarCircleCentre);
            Label(new Vector2(lp.x, lp.y - 12f * u), "The stone altar is\nsomewhere in here", 21f * u, ObjectiveRed, a);
        }

        /// <summary>A ring and dot for each objective marker (objectives pulse), with its label.</summary>
        private void DrawObjectives(Rect r, float u, float a)
        {
            float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 3f);
            foreach (Marker m in _objectives)
            {
                Vector2 p = ToMap(r, m.position);
                float ring = (m.pulse ? 30f * pulse : 24f) * u;
                Tint(m.color, a * 0.9f);
                GUI.DrawTexture(Centered(p, ring), _ring);
                Tint(m.color, a);
                GUI.DrawTexture(Centered(p, 9f * u), _dot);
                Label(new Vector2(p.x, p.y + ring * 0.5f + 2f * u), m.label, 20f * u, Darker(m.color), a);
            }
        }

        /// <summary>Debug: a small coloured diamond and label for everything in <see cref="RefreshDebug"/>.</summary>
        private void DrawDebug(Rect r, float u, float a)
        {
            foreach (Marker m in _debug)
            {
                Vector2 p = ToMap(r, m.position);
                float size = 11f * u;
                Matrix4x4 old = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, p); // a little diamond
                Tint(Paper, a);
                GUI.DrawTexture(Centered(p, size + 4f * u), Texture2D.whiteTexture);
                Tint(m.color, a);
                GUI.DrawTexture(Centered(p, size), Texture2D.whiteTexture);
                GUI.matrix = old;
                Label(new Vector2(p.x, p.y + size * 0.6f), m.label, 16f * u, Darker(m.color), a);
            }
        }

        /// <summary>Teammates as named dots (faded if dead), then you on top as an arrow pointing where the camera looks.</summary>
        private void DrawPlayers(Rect r, float u, float a)
        {
            // teammates first, so you're drawn on top
            foreach (PlayerDot pl in _players)
            {
                if (pl.local || pl.transform == null) continue;
                Vector2 p = ToMap(r, pl.transform.position);
                Color c = TeamColors[pl.colorIndex];
                float alpha = a * (pl.dead ? 0.45f : 1f);
                Tint(Ink, alpha);
                GUI.DrawTexture(Centered(p, 19f * u), _dot);
                Tint(c, alpha);
                GUI.DrawTexture(Centered(p, 14f * u), _dot);
                Label(new Vector2(p.x, p.y + 10f * u), pl.dead ? pl.name + " (dead)" : pl.name, 19f * u, c, alpha, playerFont: true);
            }

            foreach (PlayerDot pl in _players)
            {
                if (!pl.local || pl.transform == null) continue;
                Vector2 p = ToMap(r, pl.transform.position);
                Transform look = Camera.main != null ? Camera.main.transform : pl.transform;
                float yaw = look.eulerAngles.y; // 0 = north (up on the map), clockwise
                float sizePx = 34f * u;
                Matrix4x4 m = GUI.matrix;
                GUIUtility.RotateAroundPivot(yaw, p);
                Tint(Ink, a);
                GUI.DrawTexture(Centered(p, sizePx + 6f * u), _arrow);
                Tint(YouColor, a);
                GUI.DrawTexture(Centered(p, sizePx), _arrow);
                GUI.matrix = m;
                Label(new Vector2(p.x, p.y + sizePx * 0.5f + 2f * u), "You", 21f * u, YouColor, a, playerFont: true);
            }
        }

        private static Rect Centered(Vector2 p, float size) => new Rect(p.x - size / 2f, p.y - size / 2f, size, size);

        private static void Tint(Color c, float alpha) => GUI.color = new Color(c.r, c.g, c.b, alpha);

        /// <summary>Ink text with a soft paper-coloured halo so it reads over the forest wash.</summary>
        /// <summary>
        /// Map text with a soft halo so it reads over the forest wash. Places and objectives use the typewriter font with a
        /// paper halo; player names (playerFont) use plain bold Arial with a white halo, so people stand out from places.
        /// </summary>
        private void Label(Vector2 topCentre, string text, float fontSize, Color color, float alpha, bool playerFont = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_mapStyle == null)
            {
                _mapStyle = new GUIStyle(HudTheme.Body(18f)) { alignment = TextAnchor.UpperCenter, wordWrap = false };
                _mapStyle.hover = _mapStyle.active = _mapStyle.normal; // no hover effect on plain labels
                _playerStyle = new GUIStyle(GUI.skin.label) { font = DebugMenu.Arial, alignment = TextAnchor.UpperCenter, wordWrap = false };
                _playerStyle.hover = _playerStyle.active = _playerStyle.normal;
            }
            GUIStyle style = playerFont ? _playerStyle : _mapStyle;
            Color halo = playerFont ? Color.white : Paper;
            style.fontSize = Mathf.Max(9, Mathf.RoundToInt(fontSize * (playerFont ? 0.85f : 1f)));
            style.fontStyle = FontStyle.Bold;
            Vector2 sz = style.CalcSize(new GUIContent(text));
            Rect rect = new Rect(topCentre.x - sz.x / 2f, topCentre.y, sz.x, sz.y);
            foreach (Rect other in _labelRects)
                if (rect.Overlaps(other)) return; // a label's already there (e.g. two pieces close together): the ring is enough
            _labelRects.Add(rect);

            style.normal.textColor = new Color(halo.r, halo.g, halo.b, alpha * 0.85f);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) GUI.Label(new Rect(rect.x + dx * 1.5f, rect.y + dy * 1.5f, rect.width, rect.height), text, style);
            style.normal.textColor = new Color(color.r, color.g, color.b, alpha);
            GUI.Label(rect, text, style);
        }

        /// <summary>A label colour a little darker than its marker, so it reads on the paper.</summary>
        private static Color Darker(Color c) => new Color(c.r * 0.8f, c.g * 0.8f, c.b * 0.8f, c.a);

        // ---------------- little textures, made once ----------------

        /// <summary>Makes the marker textures the first time the map is drawn: dot, ring, the altar's dashed ring and your arrow.</summary>
        private static void EnsureTextures()
        {
            if (_dot != null) return;
            const int n = 64;
            _dot = MakeTexture(n, (x, y) => Mathf.Clamp01(n / 2f - Mathf.Sqrt(x * x + y * y)));
            _ring = MakeTexture(n, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                return Mathf.Clamp01(1f - Mathf.Abs(d - (n / 2f - 5f)) / 2.5f);
            });
            // the altar's search circle: a big thin dashed ring
            const int big = 512;
            _bigRing = MakeTexture(big, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                float line = Mathf.Clamp01(1f - Mathf.Abs(d - (big / 2f - 4f)) / 1.6f);
                float dash = Mathf.Repeat(Mathf.Atan2(y, x) / (Mathf.PI * 2f) * 64f, 1f) < 0.6f ? 1f : 0f;
                return line * dash;
            });
            // arrow pointing up: a dart with a notch cut out of the back
            _arrow = MakeTexture(n, (x, y) =>
            {
                float py = -y;                                       // up = +
                float tip = n * 0.44f, back = -n * 0.4f, notch = -n * 0.14f, halfW = n * 0.34f;
                bool inDart = py <= tip && py >= back && Mathf.Abs(x) <= (tip - py) * halfW / (tip - back);
                bool inNotch = py <= notch && Mathf.Abs(x) <= (notch - py) * halfW / (notch - back);
                return inDart && !inNotch ? 1f : 0f;
            });
        }

        /// <summary>A white n x n texture whose alpha comes from alpha(x, y), measured from the centre with +y up, smoothed
        /// with 2x2 supersampling.</summary>
        private static Texture2D MakeTexture(int n, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // 2x2 supersampling for smooth edges
                    float sum = 0f;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                            sum += alpha(x + 0.25f + sx * 0.5f - n / 2f, (n - 1 - y) + 0.25f + sy * 0.5f - n / 2f);
                    px[y * n + x] = new Color(1f, 1f, 1f, sum / 4f);
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }
    }
}
