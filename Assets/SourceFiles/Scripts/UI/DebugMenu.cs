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
    ///   Buttons:   DebugOptions.AddButtons(this, "Voice Mimic", () => list of (label, action));  (a row each, rebuilt every frame)
    /// The first Get() adds the checkbox. Get() returns false when "Show debug info" is off (unless ignoreMaster),
    /// when the box is unticked, or in a real (non-development) build. Checkboxes are remembered between runs.
    /// </summary>
    public static class DebugOptions
    {
        public class Option
        {
            public string key, label, group;
            public bool on;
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
            get => _showAll ??= PlayerPrefs.GetInt(Prefix + "showAll", 1) == 1;
            set { _showAll = value; PlayerPrefs.SetInt(Prefix + "showAll", value ? 1 : 0); }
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

        /// <summary>
        /// Adds a list of buttons to the debug menu under group, one row each. The list is asked for every frame, so it
        /// can change (e.g. one button per saved voice line). Call RemoveInfo(owner) when the owner goes away.
        /// </summary>
        public static void AddButtons(object owner, string group, Func<List<(string label, Action click)>> list)
        {
            if (!Allowed) return;
            ButtonLists.Add(new Buttons { owner = owner, group = group, list = list });
        }

        public static void RemoveInfo(object owner)
        {
            Infos.RemoveAll(i => i.owner == owner);
            ButtonLists.RemoveAll(b => b.owner == owner);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() // play mode without domain reload keeps statics
        {
            Infos.Clear();
            ButtonLists.Clear();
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

        private readonly List<(string group, string label, Action click)> _buttonRows = new List<(string, string, Action)>();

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
            // this frame's buttons (each list is built once per frame, for measuring and drawing)
            _buttonRows.Clear();
            foreach (DebugOptions.Buttons b in DebugOptions.AllButtons)
            {
                List<(string, Action)> list = null;
                try { list = b.list(); } catch { }
                if (list == null) continue;
                foreach ((string label, Action click) in list) _buttonRows.Add((b.group, label, click));
            }

            // sections: every group that has a checkbox or a readout, in the order they appeared
            _groups.Clear();
            foreach (DebugOptions.Option o in options) if (!_groups.Contains(o.group)) _groups.Add(o.group);
            foreach (DebugOptions.Info i in infos) if (!_groups.Contains(i.group)) _groups.Add(i.group);
            foreach ((string group, string, Action) b in _buttonRows) if (!_groups.Contains(b.group)) _groups.Add(b.group);

            // rows never shrink below what a checkbox needs (on a small window they used to overlap the next line)
            float row = Mathf.Max(30f * s, 24f), heading = Mathf.Max(42f * s, 30f), pad = 18f * s;
            float width = Mathf.Min(Mathf.Max(540f * s, 420f), Screen.width - 60f * s);
            float contentHeight = 0f;
            foreach (string g in _groups)
            {
                contentHeight += heading;
                foreach (DebugOptions.Info i in infos) if (i.group == g) contentHeight += row;
                foreach (DebugOptions.Option o in options) if (o.group == g) contentHeight += row;
                foreach ((string group, string, Action) b in _buttonRows) if (b.group == g) contentHeight += row;
            }
            if (_groups.Count == 0) contentHeight = row;

            float top = 50f * s + 3f * row + 10f * s + row + 12f * s; // title, game info, master switch, divider
            contentHeight += 6f * s * _groups.Count;                   // a little air under each section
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
                HudTheme.Fill(new Rect(0f, cy - 2f * s, content.width, Mathf.Max(1f, 1f * s)), new Color(1f, 0.85f, 0.4f, 0.25f)); // under the heading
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
                    bool on = GUI.Toggle(new Rect(0f, cy, content.width, row), o.on, "  " + o.label, _toggle);
                    if (on != o.on) DebugOptions.Set(o, on);
                    cy += row;
                }
                foreach ((string group, string label, Action click) b in _buttonRows)
                {
                    if (b.group != g) continue;
                    if (b.click == null)
                        HudTheme.Text(new Rect(10f * s, cy, content.width, row), b.label, HudTheme.Body(18f, TextAnchor.MiddleLeft), dim);
                    else
                    {
                        // a flat dark bar that lights up under the mouse
                        var r = new Rect(10f * s, cy + 2f, content.width - 10f * s, row - 4f);
                        bool hover = r.Contains(Event.current.mousePosition);
                        HudTheme.Fill(r, hover ? new Color(1f, 0.85f, 0.4f, 0.28f) : new Color(0f, 0f, 0f, 0.3f));
                        HudTheme.Text(new Rect(r.x + 8f * s, r.y, r.width - 8f * s, r.height), b.label,
                            HudTheme.Body(17f, TextAnchor.MiddleLeft), hover ? HudTheme.Yellow : HudTheme.White);
                        if (GUI.Button(r, GUIContent.none, GUIStyle.none))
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
}
