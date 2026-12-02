using System.Collections.Generic;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Objectives
{
    /// <summary>
    /// Tonight's orders, top-right (local, visual only). Lives next to ObjectiveTracker.
    ///
    /// Normally only a row of hand-carved tally marks shows: one per required order, bright when it's done,
    /// faint when it isn't. Hold Tab and the full list slides out from the right edge (Tab also shows your
    /// strike card at the bottom). A new order glows with a small NEW tag for a few seconds.
    ///
    /// When an order is finished, every player hears a chime (Complete Sound, or Resources/Sounds/ObjectiveComplete
    /// if that's empty). It listens to the synced list, so it works on the host and on clients with no extra
    /// network messages, and players who join late don't hear chimes for orders that were already done.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Objectives HUD")]
    public class ObjectivesHUD : MonoBehaviour
    {
        [Header("Look")]
        [Tooltip("How dark the board behind the list is (0 = none).")]
        [Range(0f, 1f)] public float panelOpacity = 0.3f;
        [Tooltip("Narrowest the list gets at 1080p. It widens to fit long orders.")]
        public float panelWidth = 440f;
        [Tooltip("Widest the list may get, as a fraction of the screen width.")]
        [Range(0.2f, 0.8f)] public float maxWidthFraction = 0.45f;
        [Tooltip("Height of the tally marks at 1080p.")]
        public float tallyHeight = 46f;
        [Tooltip("Seconds a new order glows with its NEW tag.")]
        public float newGlowTime = 6f;
        [Tooltip("Seconds to slide in / out.")]
        public float slideTime = 0.22f;
        [Tooltip("Show \"You can leave.\" / \"You can't leave yet.\" under the list. Off in the frat house tutorial.")]
        public bool showLeaveLine = true;

        [Header("Sound")]
        [Tooltip("Played for every player when an order is finished. Empty = Resources/Sounds/ObjectiveComplete.")]
        public AudioClip completeSound;
        [Range(0f, 1f)] public float completeVolume = 0.5f;

        /// <summary>Where the full list sits when it's out (screen pixels), so other HUD pieces can line up under it
        /// (the strike card does). Bottom is -1 when there's no list on screen.</summary>
        public static float LocalPanelBottom { get; private set; } = -1f;
        public static float LocalPanelRight { get; private set; }
        public static float LocalPanelWidth { get; private set; }

        private static readonly Color Rust = new Color(0.79f, 0.38f, 0.31f);
        /// <summary>The line through a finished order.</summary>
        private static readonly Color DoneLine = new Color(0.2f, 0.5f, 0.16f);
        private const float Margin = 34f;

        private ObjectiveTracker _tracker;
        private float _open;        // 0 = tucked away, 1 = fully out
        private float _visible;     // fades everything out during cutscenes
        private float _startTime;
        private readonly Dictionary<string, float> _firstSeen = new Dictionary<string, float>();
        private FirstPersonController _localFpc;

        private const string DefaultCompleteSound = "Sounds/ObjectiveComplete";
        private ObjectiveTracker _listening;
        private AudioSource _audio;
        private int _lastChimeFrame = -1;

        private void Awake()
        {
            _tracker = GetComponent<ObjectiveTracker>();
            _startTime = Time.time;
        }

        /// <summary>
        /// Fades the HUD out while paused or in a cutscene, slides the list out while Tab is held, and notes when each order first appeared
        /// (for NEW).
        /// </summary>
        private void Update()
        {
            if (_tracker == null) _tracker = ObjectiveTracker.Instance;
            Listen(_tracker);
            FindLocalPlayer();

            bool busy = PauseMenu.IsOpen || (_localFpc != null && _localFpc.InputLocked);
            bool show = NetworkClient.active && _tracker != null && _tracker.objectives.Count > 0 && !busy;
            _visible = Mathf.MoveTowards(_visible, show ? 1f : 0f, Time.deltaTime / 0.25f);
            _open = Mathf.MoveTowards(_open, show && TabHeld() ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, slideTime));

            // remember when each order first showed up (the ones there from the start don't count as new)
            if (_tracker != null)
                foreach (ObjectiveState o in _tracker.objectives)
                    if (!_firstSeen.ContainsKey(o.id))
                        _firstSeen[o.id] = Time.time - _startTime < 2f ? -100f : Time.time;
        }

        // =====================================================================
        // Completion chime
        // =====================================================================

        private void OnDestroy() => Listen(null);

        private void Listen(ObjectiveTracker tracker)
        {
            if (tracker == _listening) return;
            if (_listening != null) _listening.objectives.OnSet -= OnObjectiveSet;
            _listening = tracker;
            if (_listening != null) _listening.objectives.OnSet += OnObjectiveSet;
        }

        /// <summary>True when this change is the moment an order got finished.</summary>
        public static bool JustFinished(ObjectiveState before, ObjectiveState after) => !before.done && after.done;

        // Mirror calls this on the host when the server changes an order, and on clients when the change arrives.
        private void OnObjectiveSet(int index, ObjectiveState before)
        {
            if (_listening == null || index < 0 || index >= _listening.objectives.Count) return;
            if (JustFinished(before, _listening.objectives[index])) PlayCompleteSound();
        }

        /// <summary>The completion chime, once per frame even if several orders finish together (not on a dedicated server).</summary>
        private void PlayCompleteSound()
        {
            if (!NetworkClient.active) return;                // a dedicated server has nobody to hear it
            if (Time.frameCount == _lastChimeFrame) return;   // two orders finished at once: one chime
            _lastChimeFrame = Time.frameCount;

            if (completeSound == null) completeSound = Resources.Load<AudioClip>(DefaultCompleteSound);
            if (completeSound == null)
            {
                Debug.LogWarning($"[Objectives] No completion sound: set Complete Sound or add Resources/{DefaultCompleteSound}.");
                return;
            }
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f; // a HUD sound: same volume wherever you are
            }
            _audio.PlayOneShot(completeSound, completeVolume);
        }

        private void FindLocalPlayer()
        {
            if (_localFpc != null) return;
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me != null) _localFpc = me.GetComponentInChildren<FirstPersonController>();
        }

        private static bool TabHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Held(GameAction.PledgeCard);
#else
            return Input.GetKey(KeyCode.Tab);
#endif
        }

        // =====================================================================
        // Drawing
        // =====================================================================

        /// <summary>
        /// The tally marks, or the full list as it slides out. Also publishes where the list sits (LocalPanelBottom etc.)
        /// so the strike card can line up under it.
        /// </summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (_tracker == null || _visible <= 0.001f) { LocalPanelBottom = -1f; return; }
            float s = HudTheme.Scale;
            LocalPanelWidth = PanelWidth(s);
            LocalPanelRight = Screen.width - Margin * s;
            LocalPanelBottom = Margin * s + ListHeight(s);
            float open = Mathf.SmoothStep(0f, 1f, _open);

            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _visible);

            // tally marks when tucked away (fade as the list slides out)
            int total = 0, done = 0;
            foreach (ObjectiveState o in _tracker.objectives)
            {
                if (o.optional) continue;
                total++;
                if (o.done) done++;
            }
            if (open < 0.99f)
            {
                GUI.color = new Color(1f, 1f, 1f, _visible * (1f - open));
                Color bright = new Color(HudTheme.White.r, HudTheme.White.g, HudTheme.White.b, 0.95f);
                Color faint = new Color(HudTheme.White.r, HudTheme.White.g, HudTheme.White.b, 0.22f);
                // a soft dark smudge behind them so they read over a bright flashlight beam
                TallyMarks.Draw(Screen.width - (Margin + 2f) * s + 1.5f * s, Margin * s + 2f * s, tallyHeight * s, total, done,
                    new Color(0f, 0f, 0f, 0.7f), new Color(0f, 0f, 0f, 0.35f));
                TallyMarks.Draw(Screen.width - (Margin + 2f) * s, Margin * s, tallyHeight * s, total, done, bright, faint);
            }

            // the list, sliding in from the right edge
            if (open > 0.001f)
            {
                GUI.color = new Color(1f, 1f, 1f, _visible * Mathf.Clamp01(open * 1.5f));
                float w = PanelWidth(s);
                float x = Screen.width - Margin * s - w + (1f - open) * (w + Margin * s);
                DrawList(new Rect(x, Margin * s, w, 0f), s);
            }
            GUI.color = old;
        }

        /// <summary>
        /// The full list: TONIGHT, each objective's heading and orders (crossed out when done, glowing when new), the leave line and the
        /// team's rep.
        /// </summary>
        private void DrawList(Rect r, float s)
        {
            float pad = 18f * s, rowH = 30f * s, valueW = 74f * s, gap = 18f * s;
            r.height = ListHeight(s);
            HudTheme.Fill(r, new Color(0.024f, 0.031f, 0.027f, panelOpacity));
            DrawScratchedBorder(r, s);

            float right = r.xMax - pad, y = r.y + pad;
            Color bone = HudTheme.White;

            // heading
            HudTheme.Text(new Rect(r.x, y, right - r.x, 24f * s), "T O N I G H T",
                HudTheme.Body(18f, TextAnchor.MiddleRight), WithAlpha(bone, 0.55f));
            y += 30f * s;

            Vector3 me = _localFpc != null ? _localFpc.transform.position : Vector3.zero;
            GUIStyle titleStyle = HudTheme.Body(22f, TextAnchor.MiddleRight);
            GUIStyle valueStyle = HudTheme.Body(19f, TextAnchor.MiddleRight);
            GUIStyle tagStyle = HudTheme.Body(14f, TextAnchor.MiddleRight);

            float titleW = right - valueW - gap - (r.x + pad);
            GUIStyle groupStyle = HudTheme.Body(16f, TextAnchor.MiddleRight);
            string group = null;
            foreach (ObjectiveState o in _tracker.objectives)
            {
                // each objective's steps sit under its own heading (THE OLD PADDLE, TP THE FOREST...)
                if (StartsGroup(o, group))
                {
                    y += GroupGap(group, s);
                    if (!string.IsNullOrEmpty(o.group))
                    {
                        HudTheme.Text(new Rect(r.x + pad, y, right - r.x - pad, GroupRowHeight(s)), Spaced(o.group), groupStyle, WithAlpha(Rust, 0.9f));
                        y += GroupRowHeight(s);
                    }
                }
                group = o.group ?? "";

                // a long order wraps onto more lines instead of running out of the box
                List<string> lines = TitleLines(o, titleStyle, titleW);
                float rowFull = RowHeight(lines.Count, s);
                Rect valueRect = new Rect(right - valueW, y, valueW, rowH);
                Rect titleRect = new Rect(r.x + pad, y, titleW, rowH);
                string title = lines[0];

                if (o.done)
                {
                    Color faded = WithAlpha(bone, 0.32f);
                    HudTheme.Text(valueRect, "done", valueStyle, faded);
                    for (int li = 0; li < lines.Count; li++)
                    {
                        Rect lr = LineRect(titleRect, li, lines.Count, s);
                        HudTheme.Text(lr, lines[li], titleStyle, faded);
                        float tw = Mathf.Min(HudTheme.Width(lines[li], titleStyle), titleRect.width);
                        // the line through it is dark green (a bit thicker so the colour reads)
                        HudTheme.Fill(new Rect(titleRect.xMax - tw, lr.y + lr.height * 0.52f - s, tw, Mathf.Max(2f, 2.5f * s)), DoneLine);
                    }
                }
                else
                {
                    bool isNew = _firstSeen.TryGetValue(o.id, out float seen) && Time.time - seen < newGlowTime;
                    float glow = isNew ? 1f - Mathf.Clamp01((Time.time - seen) / newGlowTime) : 0f;
                    Color titleColor = Color.Lerp(WithAlpha(bone, o.optional ? 0.7f : 0.88f), new Color(1f, 0.97f, 0.9f, 1f), glow);

                    if (glow > 0f)
                    {
                        // soft glow: the title drawn a few times faintly around itself
                        Color halo = WithAlpha(bone, 0.18f * glow);
                        float o2 = 1.5f * s;
                        foreach (Vector2 d in new[] { new Vector2(o2, 0), new Vector2(-o2, 0), new Vector2(0, o2), new Vector2(0, -o2) })
                            for (int li = 0; li < lines.Count; li++)
                            {
                                Rect lr = LineRect(titleRect, li, lines.Count, s);
                                HudTheme.Text(new Rect(lr.x + d.x, lr.y + d.y, lr.width, lr.height), lines[li], titleStyle, halo);
                            }
                        float tw = Mathf.Min(HudTheme.Width(title, titleStyle), titleRect.width);
                        HudTheme.Text(new Rect(titleRect.xMax - tw - 70f * s, y, 60f * s, rowH), "NEW", tagStyle, WithAlpha(bone, 0.55f * glow + 0.1f));
                    }
                    for (int li = 0; li < lines.Count; li++)
                        HudTheme.Text(LineRect(titleRect, li, lines.Count, s), lines[li], titleStyle, titleColor);
                    HudTheme.Text(valueRect, ValueText(o, me), valueStyle, WithAlpha(bone, 0.5f));
                }
                y += rowFull;
            }

            // rule + whether you can leave
            y += 6f * s;
            HudTheme.Fill(new Rect(right - 160f * s, y, 160f * s, Mathf.Max(1f, s)), WithAlpha(bone, 0.14f));
            y += 10f * s;
            if (showLeaveLine)
            {
                bool canLeave = _tracker.ReadyToLeave;
                HudTheme.Text(new Rect(r.x, y, right - r.x, 24f * s), canLeave ? "You can leave." : "You can't leave yet.",
                    HudTheme.Body(18f, TextAnchor.MiddleRight), Rust);
                y += 26f * s;
            }

            // the team's rep with the brothers (party junk), ticking up when someone hands junk in at the van
            if (!ShowRep) return;
            if (Event.current.type == EventType.Repaint)
            {
                float behind = DonkaPhiPisa.Junk.TeamRep.Rep - _shownRep;
                if (behind > 0f) _repGlowUntil = Time.unscaledTime + 0.6f;
                _shownRep = Mathf.MoveTowards(_shownRep, DonkaPhiPisa.Junk.TeamRep.Rep, Mathf.Max(30f, Mathf.Abs(behind) * 3f) * Time.unscaledDeltaTime);
            }
            float glowK = Mathf.Clamp01((_repGlowUntil - Time.unscaledTime) / 0.6f);
            Color repColor = Color.Lerp(WithAlpha(bone, 0.75f), HudTheme.Yellow, glowK);
            HudTheme.Text(new Rect(r.x, y, right - r.x, 26f * s), $"Rep {Mathf.RoundToInt(_shownRep)}", HudTheme.Body(21f, TextAnchor.MiddleRight), repColor);
        }

        private float _shownRep, _repGlowUntil;

        /// <summary>The rep line shows on maps with party junk, or once the team has any.</summary>
        private static bool ShowRep => DonkaPhiPisa.Junk.TeamRep.Rep > 0 || DonkaPhiPisa.Junk.TeamRep.Wanted.Count > 0;

        // ---------------- the border: scratched in by hand, not a clean frame ----------------

        /// <summary>
        /// A rough, hand-scratched frame: one uneven outer line that wavers and breaks, and short gouged brackets
        /// at the corners. Deterministic (same every frame), so it doesn't shimmer.
        /// </summary>
        private void DrawScratchedBorder(Rect r, float s)
        {
            Color bone = HudTheme.White;
            float t1 = Mathf.Max(1f, 1.3f * s);

            // one uneven outer line that wavers a little and breaks now and then
            RoughEdges(r, s, 18f * s, t1, 0.12f, 0.26f, 0.1f, 0.9f * s, 11);

            // short gouged brackets at the corners
            float len = 16f * s, th = Mathf.Max(2f, 2f * s);
            Color corner = WithAlpha(bone, 0.5f);
            Corner(new Vector2(r.xMin, r.yMin), 1, 1, len, th, corner);
            Corner(new Vector2(r.xMax, r.yMin), -1, 1, len, th, corner);
            Corner(new Vector2(r.xMin, r.yMax), 1, -1, len, th, corner);
            Corner(new Vector2(r.xMax, r.yMax), -1, -1, len, th, corner);
        }

        /// <summary>The four edges as short pieces that waver a pixel or two, vary in strength, and sometimes break.</summary>
        private static void RoughEdges(Rect r, float s, float piece, float thick, float minA, float maxA, float gapChance, float wobble, int seed)
        {
            Color bone = HudTheme.White;
            for (int side = 0; side < 4; side++)
            {
                bool horizontal = side < 2;
                float length = horizontal ? r.width : r.height;
                int n = Mathf.Max(1, Mathf.CeilToInt(length / piece));
                for (int i = 0; i < n; i++)
                {
                    float h = Hash(seed + side * 131 + i * 17);
                    if (h < gapChance) continue; // a break in the line
                    float a = Mathf.Lerp(minA, maxA, Hash(seed + side * 71 + i * 29));
                    float off = (Hash(seed + side * 53 + i * 41) - 0.5f) * 2f * wobble;
                    float from = i * piece, to = Mathf.Min(length, from + piece + 1f);
                    Rect seg;
                    if (side == 0) seg = new Rect(r.xMin + from, r.yMin + off, to - from, thick);
                    else if (side == 1) seg = new Rect(r.xMin + from, r.yMax - thick + off, to - from, thick);
                    else if (side == 2) seg = new Rect(r.xMin + off, r.yMin + from, thick, to - from);
                    else seg = new Rect(r.xMax - thick + off, r.yMin + from, thick, to - from);
                    HudTheme.Fill(seg, WithAlpha(bone, a));
                }
            }
        }

        /// <summary>An L bracket at a corner; dx/dy say which way the arms go.</summary>
        private static void Corner(Vector2 c, int dx, int dy, float len, float th, Color color)
        {
            float x = dx > 0 ? c.x : c.x - len, y = dy > 0 ? c.y : c.y - th;
            HudTheme.Fill(new Rect(x, y, len, th), color);
            float vx = dx > 0 ? c.x : c.x - th, vy = dy > 0 ? c.y : c.y - len;
            HudTheme.Fill(new Rect(vx, vy, th, len), color);
        }

        private static float Hash(int n)
        {
            float x = Mathf.Sin(n * 12.9898f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        /// <summary>Wide enough for the longest order (title + its count/distance), never narrower than panelWidth.</summary>
        private float PanelWidth(float s)
        {
            float pad = 18f * s, valueW = 74f * s, gap = 18f * s;
            GUIStyle titleStyle = HudTheme.Body(22f, TextAnchor.MiddleRight);
            float widest = 0f;
            foreach (ObjectiveState o in _tracker.objectives)
            {
                string title = o.optional ? "Optional: " + o.title : o.title;
                widest = Mathf.Max(widest, HudTheme.Width(title, titleStyle));
                if (!string.IsNullOrEmpty(o.group))
                    widest = Mathf.Max(widest, HudTheme.Width(Spaced(o.group), HudTheme.Body(16f, TextAnchor.MiddleRight)) - gap - valueW);
            }
            float needed = pad + widest + 6f * s + gap + valueW + pad; // long ones wrap instead (see TitleLines)
            return Mathf.Clamp(needed, panelWidth * s, Mathf.Max(panelWidth * s, Screen.width * maxWidthFraction));
        }

        /// <summary>
        /// How tall the full list is, worked out the same way DrawList lays it out (wrapped titles, headings, leave line, rep).
        /// </summary>
        private float ListHeight(float s)
        {
            float pad = 18f * s, valueW = 74f * s, gap = 18f * s;
            float titleW = PanelWidth(s) - pad - valueW - gap - pad;
            GUIStyle titleStyle = HudTheme.Body(22f, TextAnchor.MiddleRight);
            float rows = 0f;
            string group = null;
            foreach (ObjectiveState o in _tracker.objectives)
            {
                if (StartsGroup(o, group))
                {
                    rows += GroupGap(group, s);
                    if (!string.IsNullOrEmpty(o.group)) rows += GroupRowHeight(s);
                }
                group = o.group ?? "";
                rows += RowHeight(TitleLines(o, titleStyle, titleW).Count, s);
            }
            return 18f * s + 30f * s + rows + 16f * s + 26f * s + 18f * s + (ShowRep ? 26f * s : 0f);
        }

        private static float LineHeight(float s) => 25f * s;

        // ---------------- objective headings ----------------

        /// <summary>True when this order starts a new block: the first one, or a different objective than the one above it.</summary>
        private static bool StartsGroup(ObjectiveState o, string previousGroup) => previousGroup == null || (o.group ?? "") != previousGroup;

        /// <summary>Space above a block: none for the first, a little between objectives (and before "Find the exit").</summary>
        private static float GroupGap(string previousGroup, float s) => previousGroup == null ? 0f : 12f * s;

        private static float GroupRowHeight(float s) => 24f * s;

        /// <summary>A heading in spaced capitals, like the board's "T O N I G H T" (but words kept apart).</summary>
        private static string Spaced(string group)
        {
            var sb = new System.Text.StringBuilder();
            string upper = group.ToUpperInvariant();
            for (int i = 0; i < upper.Length; i++)
            {
                if (upper[i] == ' ') { sb.Append("   "); continue; }
                sb.Append(upper[i]);
                if (i < upper.Length - 1 && upper[i + 1] != ' ') sb.Append(' ');
            }
            return sb.ToString();
        }
        private static float RowHeight(int lines, float s) => lines <= 1 ? 30f * s : lines * LineHeight(s) + 6f * s;

        /// <summary>Where line <paramref name="i"/> of a wrapped title goes (a one-line title fills the row as before).</summary>
        private static Rect LineRect(Rect row, int i, int count, float s) =>
            count <= 1 ? row : new Rect(row.x, row.y + 3f * s + i * LineHeight(s), row.width, LineHeight(s));

        /// <summary>An order's title split into lines that fit <paramref name="width"/> (breaking between words).</summary>
        private static List<string> TitleLines(ObjectiveState o, GUIStyle style, float width)
        {
            string title = o.optional ? "Optional: " + o.title : o.title;
            var lines = new List<string>();
            if (string.IsNullOrEmpty(title) || width <= 0f || HudTheme.Width(title, style) <= width) { lines.Add(title ?? ""); return lines; }
            string line = "";
            foreach (string word in title.Split(' '))
            {
                string attempt = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && HudTheme.Width(attempt, style) > width) { lines.Add(line); line = word; }
                else line = attempt;
            }
            if (line.Length > 0) lines.Add(line);
            return lines;
        }

        private void OnDisable() => LocalPanelBottom = -1f;

        private string ValueText(ObjectiveState o, Vector3 me)
        {
            // no distance to the objective: players find things themselves
            if (o.goal > 1) return $"{o.progress}/{o.goal}";
            return "";
        }

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
    }
}
