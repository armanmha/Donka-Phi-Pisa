using System;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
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
    /// Debug switches and readouts any script can add to the debug menu (` key).
    ///   Checkbox:  if (DebugOptions.Get("wendigo.compass", "Compass", group: "Wendigo")) { ...draw it... }
    ///   Readout:   DebugOptions.AddInfo(this, "Wendigo", () => $"State: {state}");   (RemoveInfo(this) in OnDestroy)
    /// The first Get() adds the checkbox. Get() returns false when "Show debug info" is off (unless ignoreMaster),
    /// when the box is unticked, or in a real (non-development) build. Checkboxes are remembered between runs.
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

        private const string Prefix = "debug.";
        private static readonly List<Option> Options = new List<Option>();
        private static readonly Dictionary<string, Option> ByKey = new Dictionary<string, Option>();
        private static readonly List<Info> Infos = new List<Info>();
        private static bool? _showAll;

        /// <summary>Only in the editor and development builds, so players can't turn this on in the real game.</summary>
        public static bool Allowed => Application.isEditor || Debug.isDebugBuild;

        /// <summary>The master switch: off hides every debug display at once.</summary>
        public static bool ShowAll
        {
            get => _showAll ??= PlayerPrefs.GetInt(Prefix + "showAll", 1) == 1;
            set { _showAll = value; PlayerPrefs.SetInt(Prefix + "showAll", value ? 1 : 0); }
        }

        public static IReadOnlyList<Option> AllOptions => Options;
        public static IReadOnlyList<Info> AllInfo => Infos;

        /// <summary>Is this debug option on right now? Registers it (label, group, default) the first time.</summary>
        /// <param name="ignoreMaster">For switches that change behaviour (e.g. freeze) rather than show something.</param>
        public static bool Get(string key, string label, bool defaultOn = true, string group = "General", bool ignoreMaster = false)
        {
            if (!Allowed) return false;
            if (!ByKey.TryGetValue(key, out Option o))
            {
                o = new Option { key = key, label = label, group = group, on = PlayerPrefs.GetInt(Prefix + key, defaultOn ? 1 : 0) == 1 };
                ByKey[key] = o;
                Options.Add(o);
            }
            return o.on && (ignoreMaster || ShowAll);
        }

        public static void Set(Option o, bool on)
        {
            o.on = on;
            PlayerPrefs.SetInt(Prefix + o.key, on ? 1 : 0);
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
            Infos.Add(new Info { owner = owner, group = group, text = text });
        }

        public static void RemoveInfo(object owner) => Infos.RemoveAll(i => i.owner == owner);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Infos.Clear(); // play mode without domain reload keeps statics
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!DebugOptions.Allowed || FindAnyObjectByType<DebugMenu>() != null) return;
            var go = new GameObject("Debug Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<DebugMenu>();
        }

        private void Update()
        {
            bool inGame = NetworkClient.localPlayer != null;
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

        private static int PlayerCount()
        {
            if (NetworkServer.active) return NetworkServer.connections.Count;
            int n = 0;
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers) if (p != null) n++;
            return n;
        }

        private void OnGUI()
        {
            if (!IsOpen) return;

            float s = HudTheme.Scale;
            _toggle ??= new GUIStyle(GUI.skin.toggle);
            _toggle.fontSize = Mathf.RoundToInt(20f * s);
            _toggle.normal.textColor = _toggle.onNormal.textColor = _toggle.hover.textColor = _toggle.onHover.textColor = HudTheme.White;
            _toggle.padding.left = Mathf.RoundToInt(26f * s);

            IReadOnlyList<DebugOptions.Option> options = DebugOptions.AllOptions;
            IReadOnlyList<DebugOptions.Info> infos = DebugOptions.AllInfo;

            // sections: every group that has a checkbox or a readout, in the order they appeared
            _groups.Clear();
            foreach (DebugOptions.Option o in options) if (!_groups.Contains(o.group)) _groups.Add(o.group);
            foreach (DebugOptions.Info i in infos) if (!_groups.Contains(i.group)) _groups.Add(i.group);

            float row = 30f * s, heading = 40f * s, pad = 18f * s, width = 440f * s;
            float contentHeight = 0f;
            foreach (string g in _groups)
            {
                contentHeight += heading;
                foreach (DebugOptions.Info i in infos) if (i.group == g) contentHeight += row;
                foreach (DebugOptions.Option o in options) if (o.group == g) contentHeight += row;
            }
            if (_groups.Count == 0) contentHeight = row;

            float top = 50f * s + 3f * row + 10f * s + row + 12f * s; // title, game info, master switch, divider
            float height = Mathf.Min(pad * 2f + top + contentHeight, Screen.height - 60f * s);
            var panel = new Rect(30f * s, 30f * s, width, height);
            HudTheme.Panel(panel);

            float x = panel.x + pad, y = panel.y + pad, w = width - pad * 2f;
            Color dim = new Color(1f, 1f, 1f, 0.6f);
            GUIStyle body = HudTheme.Body(19f, TextAnchor.MiddleLeft);

            HudTheme.Text(new Rect(x, y, w, 36f * s), "Debug", HudTheme.Heading(30f, TextAnchor.MiddleLeft), HudTheme.White);
            HudTheme.Text(new Rect(x, y, w, 36f * s), "` to close", HudTheme.Body(18f, TextAnchor.MiddleRight), dim);
            y += 50f * s;

            // game info
            string role = NetworkServer.active ? "Host" : "Client";
            HudTheme.Text(new Rect(x, y, w, row), $"Scene: {SceneManager.GetActiveScene().name}", body, HudTheme.White); y += row;
            HudTheme.Text(new Rect(x, y, w, row), $"Players in lobby: {PlayerCount()}", body, HudTheme.White); y += row;
            HudTheme.Text(new Rect(x, y, w, row), $"You are: {role}", body, HudTheme.White); y += row + 10f * s;

            // master switch
            bool all = GUI.Toggle(new Rect(x, y, w, row), DebugOptions.ShowAll, "  Show debug info", _toggle);
            if (all != DebugOptions.ShowAll) DebugOptions.ShowAll = all;
            y += row + 4f * s;
            HudTheme.Fill(new Rect(x, y, w, Mathf.Max(1f, 2f * s)), new Color(1f, 1f, 1f, 0.25f));
            y += 8f * s;

            if (_groups.Count == 0)
            {
                HudTheme.Text(new Rect(x, y, w, row), "Nothing in this scene has debug options.", HudTheme.Body(18f, TextAnchor.MiddleLeft), dim);
                return;
            }

            // each section: heading, readouts, checkboxes
            var view = new Rect(x, y, w, panel.yMax - pad - y);
            var content = new Rect(0f, 0f, w - 20f * s, contentHeight);
            _scroll = GUI.BeginScrollView(view, _scroll, content);
            float cy = 0f;
            foreach (string g in _groups)
            {
                HudTheme.Text(new Rect(0f, cy, content.width, heading), g, HudTheme.Heading(24f, TextAnchor.LowerLeft), HudTheme.Yellow);
                cy += heading;
                foreach (DebugOptions.Info i in infos)
                {
                    if (i.group != g) continue;
                    string text;
                    try { text = i.text(); } catch { text = "-"; }
                    HudTheme.Text(new Rect(10f * s, cy, content.width, row), text, HudTheme.Body(18f, TextAnchor.MiddleLeft), HudTheme.White);
                    cy += row;
                }
                foreach (DebugOptions.Option o in options)
                {
                    if (o.group != g) continue;
                    bool usable = o.Available;
                    bool wasEnabled = GUI.enabled;
                    GUI.enabled = usable;
                    string text = "  " + o.label + (usable || string.IsNullOrEmpty(o.waitingNote) ? "" : "  (" + o.waitingNote + ")");
                    bool on = GUI.Toggle(new Rect(0f, cy, content.width, row), o.on, text, _toggle);
                    GUI.enabled = wasEnabled;
                    if (usable && on != o.on) DebugOptions.Set(o, on);
                    cy += row;
                }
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

            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, fontSize = 12, fontStyle = FontStyle.Bold };
            string label = (offScreen ? "" : "\u25BC\n") + text + "\n" + Mathf.RoundToInt(distance) + " m";
            var rect = new Rect(x - 150f, y - 90f, 300f, 90f);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label, _style);
            _style.normal.textColor = offScreen ? new Color(color.r, color.g, color.b, 0.8f) : color;
            GUI.Label(rect, label, _style);
        }
    }
}
