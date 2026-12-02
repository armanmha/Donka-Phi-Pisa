using System;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Debug switches and readouts any script can add to the debug menu (` key).
    ///   Checkbox:  if (DebugOptions.Get("wendigo.compass", "Compass", group: "Wendigo")) { ...draw it... }
    ///   Readout:   DebugOptions.AddInfo(this, "Wendigo", () => $"State: {state}");   (RemoveInfo(this) in OnDestroy)
    ///   Buttons:   DebugOptions.AddButtons(this, "World", () => list of (label, action));  (a row each, rebuilt every frame)
    /// The first Get() adds the checkbox. Get() returns false when "Show debug info" is off (unless ignoreMaster),
    /// when the box is unticked, or in a real (non-development) build. Nothing is saved: every run starts with
    /// "Show debug info" off and every box at its default (off), so a playtest looks like the real game.
    /// </summary>
    public static class DebugOptions
    {
        public class Option
        {
            public string key, label, group;
            public bool on;
            /// <summary>Null = always usable. Otherwise the checkbox is greyed out while this returns false
            /// (e.g. the monster it's about hasn't spawned yet), with <see cref="waitingNote"/> next to it.</summary>
            public Func<bool> available;
            public string waitingNote;
            /// <summary>Set for a button (AddAction) instead of a checkbox: run when it's clicked.</summary>
            public Action action;
            public bool Available
            {
                get
                {
                    if (available == null) return true;
                    try { return available(); } catch { return false; }
                }
            }
        }

        public class Info
        {
            public object owner;
            public string group;
            public Func<string> text;
        }

        public class Buttons
        {
            public object owner;
            public string group;
            public Func<List<(string label, Action click)>> list;
        }

        private const string Prefix = "debug.";
        private static readonly List<Option> Options = new List<Option>();
        private static readonly Dictionary<string, Option> ByKey = new Dictionary<string, Option>();
        private static readonly List<Info> Infos = new List<Info>();
        private static readonly List<Buttons> ButtonLists = new List<Buttons>();
        private static bool? _showAll;

        /// <summary>Only in the editor and development builds, so players can't turn this on in the real game.</summary>
        public static bool Allowed => Application.isEditor || Debug.isDebugBuild;

        /// <summary>The master switch: off hides every debug display at once.</summary>
        public static bool ShowAll
        {
            get => _showAll ??= false;
            set => _showAll = value;
        }

        public static IReadOnlyList<Option> AllOptions => Options;
        public static IReadOnlyList<Info> AllInfo => Infos;
        public static IReadOnlyList<Buttons> AllButtons => ButtonLists;

        /// <summary>Is this debug option on right now? Registers it (label, group, default) the first time.</summary>
        /// <param name="ignoreMaster">For switches that change behaviour (e.g. freeze) rather than show something.</param>
        public static bool Get(string key, string label, bool defaultOn = true, string group = "General", bool ignoreMaster = false)
        {
            if (!Allowed) return false;
            if (!ByKey.TryGetValue(key, out Option o))
            {
                o = new Option { key = key, label = label, group = GroupOf(group), on = defaultOn };
                ByKey[key] = o;
                Options.Add(o);
            }
            return o.on && (ignoreMaster || ShowAll);
        }

        public static void Set(Option o, bool on)
        {
            o.on = on;
            if (on) ShowAll = true; // ticking a box means you want to see it: turn the master switch on with it
        }

        /// <summary>
        /// Greys an option's checkbox out while <paramref name="available"/> is false (the thing it shows doesn't exist yet),
        /// showing <paramref name="note"/> next to it, e.g. "spawns after the van leaves". Registers the option if needed.
        /// </summary>
        public static void SetAvailability(string key, string label, bool defaultOn, string group, Func<bool> available, string note,
            bool ignoreMaster = false)
        {
            if (!Allowed) return;
            Get(key, label, defaultOn, group, ignoreMaster);
            Option o = ByKey[key];
            o.available = available;
            o.waitingNote = note;
        }

        /// <summary>
        /// A button in the debug menu (not a checkbox): runs <paramref name="run"/> when clicked. Greyed out with
        /// <paramref name="note"/> while <paramref name="available"/> returns false. Shown under group like the checkboxes.
        /// </summary>
        public static void AddAction(string key, string label, string group, Action run, Func<bool> available = null, string note = null)
        {
            if (!Allowed) return;
            if (!ByKey.TryGetValue(key, out Option o))
            {
                o = new Option { key = key, group = GroupOf(group) };
                ByKey[key] = o;
                Options.Add(o);
            }
            o.label = label;
            o.group = GroupOf(group);
            o.action = run;
            o.available = available;
            o.waitingNote = note;
        }

        /// <summary>Section order in the menu. A group "NPCs/Name" is listed under an "NPCs" heading as its own sub-section.</summary>
        public static readonly string[] GroupOrder =
            { "World", "NPCs/Frat Brothers", "NPCs/Wendigo", "NPCs/Blackout", "NPCs/Were-Donkey", "You" };

        /// <summary>Sections listed under another name, e.g. { "Old Name", "NPCs/Were-Donkey" }. None right now.</summary>
        private static readonly Dictionary<string, string> GroupAliases = new Dictionary<string, string>
        {
        };

        /// <summary>The section a group is shown in (after <see cref="GroupAliases"/>).</summary>
        public static string GroupOf(string group) =>
            group != null && GroupAliases.TryGetValue(group, out string to) ? to : group ?? "General";

        /// <summary>Sort key for a section: its place in <see cref="GroupOrder"/>, other NPC groups after the Were-Donkey,
        /// and anything else just before You.</summary>
        public static int GroupRank(string group)
        {
            int i = Array.IndexOf(GroupOrder, group);
            if (i >= 0) return i * 10;
            if (group.StartsWith("NPCs/")) return 42;       // any other NPC: after the Were-Donkey
            return 47;                                      // anything else: before You
        }

        /// <summary>Turns an option on or off by key (registering it first if nothing has asked for it yet).</summary>
        public static void Set(string key, string label, bool on, string group = "General")
        {
            if (!Allowed) return;
            Get(key, label, on, group);
            Set(ByKey[key], on);
        }

        /// <summary>Adds a live readout line to the debug menu under group. Call RemoveInfo(owner) when the owner goes away.</summary>
        public static void AddInfo(object owner, string group, Func<string> text)
        {
            if (!Allowed) return;
            Infos.Add(new Info { owner = owner, group = GroupOf(group), text = text });
        }

        /// <summary>
        /// Adds a list of buttons to the debug menu under group, one row each. The list is asked for every frame, so it
        /// can change (e.g. one button per saved voice line). Call RemoveInfo(owner) when the owner goes away.
        /// </summary>
        public static void AddButtons(object owner, string group, Func<List<(string label, Action click)>> list)
        {
            if (!Allowed) return;
            ButtonLists.Add(new Buttons { owner = owner, group = GroupOf(group), list = list });
        }

        public static void RemoveInfo(object owner)
        {
            Infos.RemoveAll(i => i.owner == owner);
            ButtonLists.RemoveAll(b => b.owner == owner);
        }

/// <summary>Every play: clears the readouts and buttons and turns every switch off, so nothing carries over.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            // play mode without domain reload keeps statics: start clean
            Infos.Clear();
            ButtonLists.Clear();
            _showAll = false;
            foreach (Option o in Options) o.on = false;
        }
    }

    /// <summary>
    /// Press ` (backtick, left of 1) in game to open the debug menu: game info (scene, players), a "Show debug info"
    /// master switch, and each script's readouts and checkboxes in sections (DebugOptions). The cursor shows and your
    /// character stops while it's open; press ` again to close. Editor and development builds only. Creates itself.
    /// </summary>
    public class DebugMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        private StarterAssetsInputs _inputs;
#if ENABLE_INPUT_SYSTEM
        private PlayerInput _playerInput;
        private bool _disabledPlayerInput;
#endif
        private bool _blockedKeys;
        private Vector2 _scroll;
        private GUIStyle _toggle;
        private readonly List<string> _groups = new List<string>();

/// <summary>Makes the one Debug Menu object when the game starts (editor and development builds only).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!DebugOptions.Allowed || FindAnyObjectByType<DebugMenu>() != null) return;
            var go = new GameObject("Debug Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<DebugMenu>();
        }

/// <summary>Opens / closes on `, closes itself when you leave the game or the Esc menu opens, and keeps the cursor
/// free and the character still while it's open (other scripts try to lock the cursor again).</summary>
        private void Update()
        {
            bool inGame = DonkaPhiPisa.Networking.LobbyMember.HasGameBody;
            if (IsOpen && (!inGame || PauseMenu.IsOpen)) { Close(); return; } // left the game, or Esc menu took over

            if (IsOpen)
            {
                // other scripts (the van wake-up, the player's own input on focus) can lock the cursor again while the
                // menu's up, which left the checkboxes unclickable: keep it free and the character still
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (_inputs != null) { _inputs.cursorLocked = false; _inputs.cursorInputForLook = false; _inputs.look = Vector2.zero; }
                if (!Keybinds.Blocked) { Keybinds.Blocked = true; _blockedKeys = true; }
            }

            if (!inGame || PauseMenu.IsOpen || Networking.TextChat.IsTyping) return;
            if (TogglePressed())
            {
                if (IsOpen) Close();
                else Open();
            }
        }

        private static bool TogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.backquoteKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.BackQuote);
#endif
        }

        // ---------------- open / close (frees the cursor and stops your character, like the pause menu) ----------------

        private void Open()
        {
            IsOpen = true;
            NetworkIdentity player = NetworkClient.localPlayer;
            _inputs = player != null ? player.GetComponentInChildren<StarterAssetsInputs>() : null;
            if (_inputs != null)
            {
                _inputs.cursorLocked = false;
                _inputs.cursorInputForLook = false;
                _inputs.move = Vector2.zero;
                _inputs.look = Vector2.zero;
                _inputs.jump = false;
                _inputs.sprint = false;
            }
#if ENABLE_INPUT_SYSTEM
            _playerInput = player != null ? player.GetComponentInChildren<PlayerInput>() : null;
            _disabledPlayerInput = _playerInput != null && _playerInput.enabled;
            if (_disabledPlayerInput) _playerInput.enabled = false;
#endif
            _blockedKeys = !Keybinds.Blocked;
            if (_blockedKeys) Keybinds.Blocked = true; // E, F etc. don't fire while you click boxes

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>Gives the character and keys back and locks the cursor again (unless the pause menu is up).</summary>
        private void Close()
        {
            IsOpen = false;
            if (_inputs != null)
            {
                _inputs.cursorLocked = true;
                _inputs.cursorInputForLook = true;
            }
#if ENABLE_INPUT_SYSTEM
            if (_disabledPlayerInput && _playerInput != null) _playerInput.enabled = true;
            _disabledPlayerInput = false;
#endif
            if (_blockedKeys) Keybinds.Blocked = false;
            _blockedKeys = false;
            _inputs = null;

            if (!PauseMenu.IsOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void OnDisable()
        {
            if (IsOpen) Close();
        }

        // ---------------- the panel ----------------

        /// <summary>Players in the lobby: the host counts connections, a client counts the players it can see.</summary>
        private static int PlayerCount()
        {
            if (NetworkServer.active) return NetworkServer.connections.Count;
            int n = 0;
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers) if (p != null) n++;
            return n;
        }

        // ---------------- look: plain Arial everywhere, no hover effects except red on the checkboxes ----------------

        private static Font _arial;
        private GUIStyle _label, _labelRight, _heading, _subHeading, _title, _button;

        internal static Font Arial
        {
            get
            {
                if (_arial != null) return _arial;
                _arial = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Helvetica", "Liberation Sans" }, 16);
                if (_arial == null) _arial = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); // Unity's built-in Arial
                return _arial;
            }
        }

        private static readonly Color HoverRed = Color.white; // hover: text goes pure white
        private static readonly Color OnGreen = new Color(0.55f, 1f, 0.5f);

        /// <summary>An on/off switch drawn as a button: "● label" while on (pressed in, green), "○ label" while off.
        /// Sized to its text, like the action buttons.</summary>
        private bool Switch(float x, float y, float maxWidth, float rowHeight, bool on, string text, float s)
        {
            string shown = (on ? "\u25CF  " : "\u25CB  ") + text;
            float w = Mathf.Min(maxWidth, _toggle.CalcSize(new GUIContent(shown)).x + 24f * s);
            return GUI.Toggle(new Rect(x, y + 2f * s, w, rowHeight - 4f * s), on, shown, _toggle);
        }

        /// <summary>A plain Arial label style that doesn't change on hover or click.</summary>
        private static GUIStyle MakeLabel(int size, TextAnchor anchor, FontStyle fontStyle = FontStyle.Normal)
        {
            var st = new GUIStyle(GUI.skin.label) { font = Arial, fontSize = size, alignment = anchor, fontStyle = fontStyle,
                                                    wordWrap = false, clipping = TextClipping.Clip, richText = false };
            st.hover = st.normal; // plain text: looks the same whether the mouse is over it or not
            st.active = st.normal;
            st.focused = st.normal;
            return st;
        }

        /// <summary>Makes the menu's text, button and switch styles for this HUD scale. Only rebuilds when the scale changes.</summary>
        private void BuildStyles(float s)
        {
            int body = Mathf.RoundToInt(17f * s), head = Mathf.RoundToInt(20f * s), title = Mathf.RoundToInt(26f * s);
            if (_label != null && _label.fontSize == body) return;
            _label = MakeLabel(body, TextAnchor.MiddleLeft);
            _labelRight = MakeLabel(body, TextAnchor.MiddleRight);
            _heading = MakeLabel(head, TextAnchor.LowerLeft, FontStyle.Bold);
            _subHeading = MakeLabel(Mathf.RoundToInt(17.5f * s), TextAnchor.LowerLeft, FontStyle.Bold);

            _button = new GUIStyle(GUI.skin.button) { font = Arial, fontSize = body, wordWrap = false, alignment = TextAnchor.MiddleLeft };
            _button.padding.left = _button.padding.right = Mathf.RoundToInt(10f * s);
            _button.normal.textColor = _button.focused.textColor = HudTheme.White;
            _button.hover.textColor = _button.active.textColor = HoverRed; // hover: just pure white text, like the switches
            _title = MakeLabel(title, TextAnchor.MiddleLeft, FontStyle.Bold);

            // the on/off switches look like the buttons too: a button that stays pressed in (green text) while it's on
            Color white = HudTheme.White;
            _toggle = new GUIStyle(_button) { alignment = TextAnchor.MiddleLeft };
            _toggle.padding.left = _toggle.padding.right = Mathf.RoundToInt(10f * s);
            Texture2D up = GUI.skin.button.normal.background, down = GUI.skin.button.active.background;
            _toggle.normal.background = _toggle.hover.background = _toggle.focused.background = up;
            _toggle.onNormal.background = _toggle.onHover.background = _toggle.onFocused.background = down;
            _toggle.active.background = _toggle.onActive.background = down;
            _toggle.normal.textColor = _toggle.focused.textColor = white;
            _toggle.onNormal.textColor = _toggle.onFocused.textColor = OnGreen;
            _toggle.hover.textColor = _toggle.onHover.textColor = HoverRed;
            _toggle.active.textColor = _toggle.onActive.textColor = HoverRed;
        }

        private static void Label(Rect r, string text, GUIStyle style, Color color)
        {
            style.normal.textColor = style.hover.textColor = style.active.textColor = color;
            GUI.Label(r, text, style);
        }

        private readonly List<(string group, string label, Action click)> _buttonRows = new List<(string, string, Action)>();

/// <summary>Draws the panel: title, game info and the master switch, then (when it's on) every section's readouts,
/// switches and buttons in a scroll view, sorted by <see cref="DebugOptions.GroupRank"/>.</summary>
        private void OnGUI()
        {
            if (!IsOpen) return;

            float s = HudTheme.Scale;
            BuildStyles(s);

            IReadOnlyList<DebugOptions.Option> options = DebugOptions.AllOptions;
            IReadOnlyList<DebugOptions.Info> infos = DebugOptions.AllInfo;
            // this frame's buttons (each list is built once per frame, for measuring and drawing)
            _buttonRows.Clear();
            foreach (DebugOptions.Buttons b in DebugOptions.AllButtons)
            {
                List<(string, Action)> list = null;
                try { list = b.list(); } catch { }
                if (list == null) continue;
                foreach ((string label, Action click) in list) _buttonRows.Add((b.group, label, click));
            }

            // sections: World, NPCs (Frat Brothers, Wendigo, Blackout), You; anything else before You
            _groups.Clear();
            foreach (DebugOptions.Option o in options) if (!_groups.Contains(o.group)) _groups.Add(o.group);
            foreach (DebugOptions.Info i in infos) if (!_groups.Contains(i.group)) _groups.Add(i.group);
            foreach ((string group, string, Action) b in _buttonRows) if (!_groups.Contains(b.group)) _groups.Add(b.group);
            var appeared = new List<string>(_groups);
            _groups.Sort((a, b) =>
            {
                int c = DebugOptions.GroupRank(a).CompareTo(DebugOptions.GroupRank(b));
                return c != 0 ? c : appeared.IndexOf(a).CompareTo(appeared.IndexOf(b));
            });

            // rows never shrink below what a button needs (on a small window they used to overlap the next line)
            float row = Mathf.Max(30f * s, 24f), heading = Mathf.Max(36f * s, 30f), subHeading = Mathf.Max(30f * s, 24f), pad = 18f * s;
            float width = Mathf.Min(Mathf.Max(540f * s, 420f), Screen.width - 60f * s);
            float contentHeight = 0f;
            bool npcHeadingCounted = false;
            foreach (string g in _groups)
            {
                bool npc = g.StartsWith("NPCs/");
                if (npc && !npcHeadingCounted) { contentHeight += heading; npcHeadingCounted = true; }
                contentHeight += npc ? subHeading : heading;
                foreach (DebugOptions.Info i in infos) if (i.group == g) contentHeight += row;
                foreach (DebugOptions.Option o in options) if (o.group == g) contentHeight += row;
                foreach ((string group, string, Action) b in _buttonRows) if (b.group == g) contentHeight += row;
            }
            if (_groups.Count == 0) contentHeight = row;

            // "Show debug info" off: just the title, game info and that switch; the sections only appear when it's on
            bool expanded = DebugOptions.ShowAll;
            contentHeight += 6f * s * _groups.Count; // a little air under each section
            float top = 46f * s + 3f * row + 10f * s + row + (expanded ? 12f * s : 0f); // title, game info, master switch, divider
            float height = Mathf.Min(pad * 2f + top + (expanded ? contentHeight : 0f), Screen.height - 60f * s);
            var panel = new Rect(30f * s, 30f * s, width, height);
            HudTheme.Panel(panel);

            float x = panel.x + pad, y = panel.y + pad, w = width - pad * 2f;
            Color white = HudTheme.White;
            Color dim = new Color(white.r, white.g, white.b, 0.6f);

            Label(new Rect(x, y, w, 34f * s), "Debug", _title, white);
            Label(new Rect(x, y, w, 34f * s), "` to close", _labelRight, dim);
            y += 46f * s;

            // game info
            string role = NetworkServer.active ? "Host" : "Client";
            Label(new Rect(x, y, w, row), $"Scene: {SceneManager.GetActiveScene().name}", _label, white); y += row;
            Label(new Rect(x, y, w, row), $"Players in lobby: {PlayerCount()}", _label, white); y += row;
            Label(new Rect(x, y, w, row), $"You are: {role}", _label, white); y += row + 10f * s;

            // master switch
            bool all = Switch(x, y, w, row, DebugOptions.ShowAll, "Show debug info", s);
            if (all != DebugOptions.ShowAll) DebugOptions.ShowAll = all;
            if (!expanded) return;
            y += row + 4f * s;
            HudTheme.Fill(new Rect(x, y, w, Mathf.Max(1f, 2f * s)), new Color(1f, 1f, 1f, 0.25f));
            y += 8f * s;

            if (_groups.Count == 0)
            {
                Label(new Rect(x, y, w, row), "Nothing in this scene has debug options.", _label, dim);
                return;
            }

            // each section: heading, readouts, checkboxes
            var view = new Rect(x, y, w, panel.yMax - pad - y);
            var content = new Rect(0f, 0f, w - 20f * s, contentHeight);
            _scroll = GUI.BeginScrollView(view, _scroll, content);
            float cy = 0f;
            bool npcHeadingDrawn = false;
            foreach (string g in _groups)
            {
                bool npc = g.StartsWith("NPCs/");
                float indent = npc ? 14f * s : 0f;
                if (npc && !npcHeadingDrawn)
                {
                    Label(new Rect(0f, cy, content.width, heading), "NPCs", _heading, HudTheme.Yellow);
                    cy += heading;
                    npcHeadingDrawn = true;
                }
                if (npc)
                {
                    Label(new Rect(indent, cy, content.width - indent, subHeading), g.Substring(5), _subHeading, HudTheme.Yellow);
                    cy += subHeading;
                }
                else
                {
                    Label(new Rect(0f, cy, content.width, heading), g, _heading, HudTheme.Yellow);
                    cy += heading;
                    HudTheme.Fill(new Rect(0f, cy - 2f * s, content.width, Mathf.Max(1f, 1f * s)), new Color(1f, 0.85f, 0.4f, 0.25f)); // under the heading
                }

                foreach (DebugOptions.Info i in infos)
                {
                    if (i.group != g) continue;
                    string text;
                    try { text = i.text(); } catch { text = "-"; }
                    Label(new Rect(indent + 10f * s, cy, content.width - indent - 10f * s, row), text, _label, white);
                    cy += row;
                }
                foreach (DebugOptions.Option o in options)
                {
                    if (o.group != g) continue;
                    bool usable = o.Available;
                    bool wasEnabled = GUI.enabled;
                    GUI.enabled = usable;
                    string text = o.label + (usable || string.IsNullOrEmpty(o.waitingNote) ? "" : "  (" + o.waitingNote + ")");
                    if (o.action != null)
                    {
                        // a button, not a checkbox
                        var br = new Rect(indent, cy + 2f * s, Mathf.Min(content.width - indent, _button.CalcSize(new GUIContent(text)).x + 24f * s), row - 4f * s);
                        if (GUI.Button(br, text, _button) && usable)
                        {
                            try { o.action(); } catch (Exception e) { Debug.LogException(e); }
                        }
                    }
                    else
                    {
                        bool on = Switch(indent, cy, content.width - indent, row, o.on, text, s);
                        if (usable && on != o.on) DebugOptions.Set(o, on);
                    }
                    GUI.enabled = wasEnabled;
                    cy += row;
                }
                foreach ((string group, string label, Action click) b in _buttonRows)
                {
                    if (b.group != g) continue;
                    if (b.click == null)
                        Label(new Rect(indent + 10f * s, cy, content.width - indent - 10f * s, row), b.label, _label, dim); // a note, not a button
                    else
                    {
                        // same look as every other button in the menu
                        var br = new Rect(indent, cy + 2f * s, Mathf.Min(content.width - indent, _button.CalcSize(new GUIContent(b.label)).x + 24f * s), row - 4f * s);
                        if (GUI.Button(br, b.label, _button))
                        {
                            try { b.click(); } catch (Exception e) { Debug.LogException(e); }
                        }
                    }
                    cy += row;
                }
                cy += 6f * s;
            }
            GUI.EndScrollView();
        }
    }

    /// <summary>
    /// A debug waypoint: text over a world position, through walls, with the distance. Pinned to the screen edge when
    /// it's off screen or behind you, so you can always find it. Used by the frat brothers' and the Wendigo's labels.
    /// </summary>
    public static class DebugWaypoint
    {
        private static GUIStyle _style;

        /// <summary>Draws the waypoint label with a shadow. Call from OnGUI; hidden while the pause menu or map is open.</summary>
        public static void Draw(Vector3 world, string text, Color color)
        {
            if (PauseMenu.IsOpen || MapHUD.IsOpen) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 screen = cam.WorldToScreenPoint(world);
            float distance = Vector3.Distance(cam.transform.position, world);
            bool behind = screen.z < 0f;
            if (behind) { screen.x = Screen.width - screen.x; screen.y = Screen.height - screen.y; }

            const float margin = 50f;
            bool offScreen = behind || screen.x < margin || screen.x > Screen.width - margin ||
                             screen.y < margin || screen.y > Screen.height - margin;
            if (behind) screen.y = margin; // things behind you show along the bottom edge
            float x = Mathf.Clamp(screen.x, margin, Screen.width - margin);
            float y = Mathf.Clamp(Screen.height - screen.y, margin, Screen.height - margin);

            _style ??= new GUIStyle(GUI.skin.label) { font = DebugMenu.Arial, alignment = TextAnchor.LowerCenter, fontSize = 12, fontStyle = FontStyle.Bold };
            string label = (offScreen ? "" : "\u25BC\n") + text + "\n" + Mathf.RoundToInt(distance) + " m";
            var rect = new Rect(x - 150f, y - 90f, 300f, 90f);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label, _style);
            _style.normal.textColor = offScreen ? new Color(color.r, color.g, color.b, 0.8f) : color;
            GUI.Label(rect, label, _style);
        }
    }

    /// <summary>
    /// Debug: stopping NPCs where they stand. "Freeze all NPCs (host only)" under World freezes every one of them;
    /// each kind also has its own Freeze box (Wendigo, Frat Brothers, Blackout). Only the host's boxes count, since
    /// the host runs the AI. Like every debug box, they start off each run.
    /// </summary>
    public static class NPCFreeze
    {
        private const string AllKey = "world.freezeall", AllLabel = "Freeze all NPCs (host only)", Group = "World";

        public static bool All => DebugOptions.Get(AllKey, AllLabel, false, Group, ignoreMaster: true);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Register() => _ = All;

        /// <summary>
        /// Server, every frame: true while the NPC should stand still (skip its thinking). Stops its NavMeshAgent when it
        /// freezes and lets it go again when it's unfrozen.
        /// </summary>
        public static bool Hold(NavMeshAgent agent, bool frozen, ref bool wasFrozen)
        {
            if (frozen)
            {
                if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
                wasFrozen = true;
                return true;
            }
            if (wasFrozen)
            {
                wasFrozen = false;
                if (agent != null && agent.isOnNavMesh) agent.isStopped = false;
            }
            return false;
        }
    }

    /// <summary>
    /// Debug buttons under World (host only, since the host runs the objectives):
    ///   "Complete all objectives"      - every required order except "Find the exit", so the van pulls up and you can leave
    ///   "Complete optional objectives" - every optional one (the wanted list, the paddle when it isn't tonight's objective...)
    /// Each greys out once there's nothing left for it to do.
    /// </summary>
    public static class WorldDebugActions
    {
/// <summary>Adds the two buttons to the debug menu when the game starts.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Register()
        {
            DebugOptions.AddAction("world.completeobjectives", "Complete all objectives (host only)", "World",
                () => Complete(optional: false), () => AnyLeft(optional: false), "host only, none left");
            DebugOptions.AddAction("world.completeoptional", "Complete optional objectives (host only)", "World",
                () => Complete(optional: true), () => AnyLeft(optional: true), "host only, none left");
        }

        private static bool Matches(DonkaPhiPisa.Objectives.ObjectiveState o, bool optional) =>
            !o.done && o.optional == optional && o.id != DonkaPhiPisa.Objectives.ObjectiveTracker.ExitId;

        /// <summary>True on the host while there's still a required (or optional) objective left to complete.</summary>
        private static bool AnyLeft(bool optional)
        {
            var tracker = DonkaPhiPisa.Objectives.ObjectiveTracker.Instance;
            if (!NetworkServer.active || tracker == null) return false;
            foreach (DonkaPhiPisa.Objectives.ObjectiveState o in tracker.objectives)
                if (Matches(o, optional)) return true;
            return false;
        }

        /// <summary>Host only: completes every unfinished required (or optional) objective, except Find the exit, and logs which.</summary>
        private static void Complete(bool optional)
        {
            var tracker = DonkaPhiPisa.Objectives.ObjectiveTracker.Instance;
            if (!NetworkServer.active || tracker == null) return;
            var ids = new List<string>();
            foreach (DonkaPhiPisa.Objectives.ObjectiveState o in tracker.objectives)
                if (Matches(o, optional)) ids.Add(o.id);
            foreach (string id in ids) tracker.ServerComplete(id);
            Debug.Log($"[Debug] Completed {ids.Count} {(optional ? "optional" : "required")} objective(s): {string.Join(", ", ids)}");
        }
    }
}