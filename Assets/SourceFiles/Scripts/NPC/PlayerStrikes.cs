using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// The pledge's strike card (issue #39): failing a hazing minigame earns a strike, crossed off on your
    /// ΔΦΠ PLEDGE CARD in a short animation. It plays after the minigame and its consequence (pantsed, slapped...),
    /// once that banner is gone, and you can keep moving while it's up. The second-to-last
    /// strike is your LAST STRIKE; filling the card gets you DROPPED: you die (teammates can revive you
    /// with your paddle) and start over on a fresh card. Health is still the paddle; strikes are separate.
    ///
    /// Hold TAB to look at your card any time.
    ///
    /// The SERVER counts strikes (listening to PlayerHazing.ServerMinigameFinished); the count is synced.
    /// Lives on the "Robot" object next to PlayerHealth and PlayerHazing.
    /// </summary>
    public class PlayerStrikes : NetworkBehaviour
    {
        [Tooltip("Boxes on the card. Filling them all gets you dropped.")]
        [Range(1, 10)] public int maxStrikes = 4;

        [Tooltip("Filling the card kills you (revive with the paddle as usual) and gives you a fresh card.")]
        public bool dropWhenFull = true;

        /// <summary>Strikes on the card right now (synced).</summary>
        [SyncVar] public int strikes;

        private PlayerHealth _health;
        private PlayerHazing _hazing;
        private FirstPersonController _controller;
        private float _peek; // 0 = card hidden below the screen, 1 = fully up (hold Tab)

        [Header("Strike card animation")]
        [Tooltip("Seconds after the minigame before the card can come up (gives the consequence time to land).")]
        public float cardDelay = 0.9f;
        [Tooltip("Seconds the strike card animation lasts.")]
        public float cardTime = 3.3f;

        // ---- local: the strike card animation ----
        private bool _cardPending;
        private float _cardQueuedAt, _cardStart = -1f;
        private int _cardBefore;
        private bool _cardWritten;
        private PlayerConsequences _consequences;
        private const float StrikeWriteAt = 0.6f; // seconds into the card when the new X starts being drawn

        // ---- server: a full card drops you, but only after you've seen it ----
        private bool _dropPending;
        private float _dropDeadline;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            _hazing = GetComponent<PlayerHazing>();
            _controller = GetComponent<FirstPersonController>();
            _consequences = GetComponent<PlayerConsequences>();
        }

        // ---------------- hold Tab to look at your card ----------------

        /// <summary>
        /// Server: drops a full card if the client never reported the card finished. Local: runs the strike card and the Tab peek.
        /// </summary>
        private void Update()
        {
            if (isServer && _dropPending && Time.time >= _dropDeadline) ServerDrop(); // client never said it finished
            if (!isLocalPlayer) return;
            UpdateStrikeCard();
            // not while paused or while a hazing minigame (with its own strike cutscene) is up
            bool busy = PauseMenu.IsOpen || (_controller != null && _controller.InputLocked);
            float target = TabHeld() && !busy ? 1f : 0f;
            _peek = Mathf.MoveTowards(_peek, target, Time.deltaTime / 0.32f);
        }

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer) return;
            if (CardPlaying) { DrawStrikeCard(Time.time - _cardStart); return; }
            if (_peek <= 0f) return;
            DrawPeekCard(_peek);
        }

        /// <summary>How wide the Tab card is (at 1080p; scales with the HUD).</summary>
        private const float PeekCardWidth = 360f;

        /// <summary>
        /// Hold Tab: the card slides in from the right edge and drops into place under tonight's orders
        /// (ObjectivesHUD), right-aligned with that list. With no orders on screen it hangs in the top-right corner.
        /// </summary>
        private void DrawPeekCard(float peek)
        {
            float s = HudTheme.Scale;
            bool underOrders = Objectives.ObjectivesHUD.LocalPanelBottom >= 0f;
            // its own size, whatever the list's width: the list widens for long orders (e.g. the brothers' wanted list),
            // and a card that matched it got huge. Never wider than the list, right-aligned under it.
            float width = underOrders ? Mathf.Min(PeekCardWidth * s, Objectives.ObjectivesHUD.LocalPanelWidth) : PeekCardWidth * s;
            float right = underOrders ? Objectives.ObjectivesHUD.LocalPanelRight : Screen.width - 34f * s;
            float top = underOrders ? Objectives.ObjectivesHUD.LocalPanelBottom + 26f * s : 34f * s;
            float height = width * 320f / 520f;
            Vector2 rest = new Vector2(right - width / 2f, top + height / 2f);

            // in from the right first...
            float slide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(peek / 0.6f));
            float x = Mathf.Lerp(Screen.width + width * 0.6f, rest.x, slide);
            // ...then it falls the last bit into place, with a small settle
            float fallT = Mathf.Clamp01((peek - 0.3f) / 0.7f);
            float fall = 1f - Mathf.Pow(1f - fallT, 3f) + Mathf.Sin(fallT * Mathf.PI) * 0.08f;
            float y = Mathf.LerpUnclamped(rest.y - 70f * s, rest.y, fall);
            float tilt = Mathf.Lerp(9f, -3f, fall);

            DrawCard(new Vector2(x, y), width, tilt, maxStrikes, strikes, 0f, PledgeNumber, strikes >= maxStrikes - 1, 0f);
        }

        private static bool TabHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Held(GameAction.PledgeCard);
#else
            return Input.GetKey(KeyCode.Tab);
#endif
        }

        public override void OnStartServer() => PlayerHazing.ServerMinigameFinished += OnMinigameFinished;

        public override void OnStopServer() => PlayerHazing.ServerMinigameFinished -= OnMinigameFinished;

        /// <summary>
        /// Server: a failed minigame by this player adds a strike and shows the card; a full card drops them once it's been seen.
        /// </summary>
        [Server]
        private void OnMinigameFinished(PlayerHazing player, int minigame, bool success)
        {
            if (player != _hazing || success) return;

            int before = strikes;
            strikes = Mathf.Min(strikes + 1, maxStrikes);
            TargetStrikeCard(before);

            // card's full: you're dropped, but only once the card has shown it (or after a timeout)
            if (strikes >= maxStrikes && dropWhenFull)
            {
                _dropPending = true;
                _dropDeadline = Time.time + 15f;
            }
        }

        [Command]
        private void CmdStrikeCardDone()
        {
            if (_dropPending) ServerDrop();
        }

        [Server]
        private void ServerDrop()
        {
            _dropPending = false;
            strikes = 0; // fresh card for when you're revived
            if (_health != null && !_health.isDead) _health.TakeDamage(_health.health, "frat");
        }

        // =====================================================================
        // The strike card animation (local, doesn't stop you moving)
        // =====================================================================

        private bool CardPlaying => _cardPending && _cardStart >= 0f;

        [TargetRpc]
        private void TargetStrikeCard(int before)
        {
            _cardBefore = before;
            _cardPending = true;
            _cardQueuedAt = Time.time;
            _cardStart = -1f;
        }

        /// <summary>
        /// Local: holds the strike card until the minigame and the consequence banner are done, plays the pencil scratch,
        /// then tells the server the card finished (that's when a full card drops you).
        /// </summary>
        private void UpdateStrikeCard()
        {
            if (!_cardPending) return;
            if (_cardStart < 0f)
            {
                // wait for the minigame to close and the consequence's banner to finish
                if (_consequences == null) _consequences = GetComponent<PlayerConsequences>();
                bool waiting = Time.time - _cardQueuedAt < cardDelay
                               || (_hazing != null && _hazing.state != HazeState.None)
                               || (_consequences != null && _consequences.BannerShowing);
                if (!waiting || Time.time - _cardQueuedAt > 10f) { _cardStart = Time.time; _cardWritten = false; }
                return;
            }

            // the pencil scratch as the new strike gets written on the card
            if (!_cardWritten && Time.time - _cardStart >= StrikeWriteAt)
            {
                _cardWritten = true;
                if (_hazing != null && _hazing.Brother != null) _hazing.PlayLocal(_hazing.Brother.strikeWriteSound);
            }

            if (Time.time - _cardStart >= cardTime)
            {
                _cardPending = false;
                _cardStart = -1f;
                CmdStrikeCardDone();
            }
        }

        /// <summary>
        /// The strike card animation at t seconds in: slides up, the new X is drawn, LAST STRIKE / DROPPED, then back down.
        /// </summary>
        private void DrawStrikeCard(float t)
        {
            float s = HudTheme.Scale;
            int max = maxStrikes;
            int after = Mathf.Min(_cardBefore + 1, max);
            bool dropped = after >= max && dropWhenFull;
            bool lastStrike = _cardBefore >= max - 1 || (after == max - 1 && t >= 1.3f);

            // slide up from below (lower and smaller than the old cutscene so you can still see where you're going),
            // hold, slide back down
            float inT = Mathf.SmoothStep(0f, 1f, t / 0.4f);
            float outT = Mathf.SmoothStep(0f, 1f, (t - (cardTime - 0.4f)) / 0.4f);
            float width = 460f * s;
            Vector2 centre = new Vector2(Screen.width / 2f, Mathf.Lerp(Screen.height + 220f * s, Screen.height * 0.64f, inT));
            centre.y = Mathf.Lerp(centre.y, Screen.height + 220f * s, outT);

            float newX = Mathf.Clamp01((t - StrikeWriteAt) / 0.6f);
            float stamp = dropped ? Mathf.Clamp01((t - 1.3f) / 0.5f) : 0f;
            DrawCard(centre, width, -4f, max, _cardBefore, newX, PledgeNumber, lastStrike, stamp);

            // the verdict above the card
            if (t >= 1.0f && t < cardTime - 0.3f)
            {
                string caption = dropped ? "YOU'RE DROPPED" : after == max - 1 ? "LAST STRIKE" : $"STRIKE {after} OF {max}";
                Color color = dropped || after == max - 1 ? HudTheme.Red : HudTheme.Orange;
                HudTheme.Text(new Rect(0, Screen.height * 0.16f, Screen.width, 80f * s), caption, HudTheme.Heading(64f), color, 0.18f);
            }
        }

        /// <summary>This player's pledge number (1-4), the same on every screen (players sorted by network id).</summary>
        public int PledgeNumber
        {
            get
            {
                var players = new List<PlayerHealth>(PlayerHealth.ClientPlayers);
                players.RemoveAll(p => p == null);
                players.Sort((a, b) => a.netId.CompareTo(b.netId));
                int index = players.IndexOf(_health);
                return index < 0 ? 1 : index + 1;
            }
        }

        // =====================================================================
        // Drawing the card (used by the strike cutscene)
        // =====================================================================

        private static readonly Color Paper = new Color(0.94f, 0.92f, 0.86f);
        private static readonly Color Ink = new Color(0.16f, 0.14f, 0.13f);
        private static readonly Color Marker = new Color(0.78f, 0.16f, 0.13f);

        /// <summary>
        /// Draws the pledge card centred at `centre`, `width` pixels wide, tilted by `tilt` degrees.
        /// `crossed` boxes already have an X; box number `crossed` gets a new X drawn `newX` (0..1) of the way.
        /// `lastStrike` scribbles LAST STRIKE across the corner; `stamp` (0..1) slams DROPPED across it.
        /// </summary>
        /// <summary>Largest a strike box gets on the card (card units, card is 520 wide).</summary>
        private const float MaxBoxSize = 150f;

        /// <summary>
        /// Draws the pledge card (Tab peek and the strike animation); what each argument does is in the notes above MaxBoxSize.
        /// </summary>
        public static void DrawCard(Vector2 centre, float width, float tilt, int boxes, int crossed, float newX,
            int pledgeNumber, bool lastStrike, float stamp)
        {
            if (Event.current.type != EventType.Repaint) return;
            float u = width / 520f; // card units: designed at 520 px wide
            float height = 320f * u;
            Rect card = new Rect(centre.x - width / 2f, centre.y - height / 2f, width, height);

            Matrix4x4 oldMatrix = GUI.matrix;
            RotateLocal(tilt, centre);

            // shadow, paper, a faint grain, and a darker edge
            HudTheme.Fill(new Rect(card.x + 8f * u, card.y + 10f * u, card.width, card.height), new Color(0f, 0f, 0f, 0.45f));
            HudTheme.Fill(card, Paper);
            HudTheme.Wood(card, new Color(0.55f, 0.5f, 0.42f, 0.12f));
            HudTheme.Border(card, new Color(0.55f, 0.5f, 0.42f, 0.6f), Mathf.Max(1f, 2f * u));

            // header: Paolo's three symbols (Donka, Phi, Pisa), then PLEDGE CARD, then the pledge's number
            float symbol = 34f * u;
            Rect header = new Rect(card.x + 30f * u, card.y + 22f * u, card.width - 60f * u, 44f * u);
            float sx = header.x;
            DrawDonka(new Rect(sx, header.y + 2f * u, symbol * 0.9f, symbol), Ink, u);
            sx += symbol * 0.9f + 8f * u;
            DrawPhi(new Rect(sx, header.y + 2f * u, symbol * 0.8f, symbol), Ink, u);
            sx += symbol * 0.8f + 8f * u;
            DrawPisa(new Rect(sx, header.y + 2f * u, symbol * 0.9f, symbol), Ink, u);
            sx += symbol * 0.9f + 16f * u;
            GUIStyle title = HudTheme.Heading(34f * u / HudTheme.Scale, TextAnchor.UpperLeft);
            DrawInk(new Rect(sx, header.y, header.xMax - sx, header.height), "PLEDGE CARD", title, Ink);
            DrawInk(header, $"No. {pledgeNumber:00}", HudTheme.Body(22f * u / HudTheme.Scale, TextAnchor.UpperRight), Ink);

            // NAME line
            DrawInk(new Rect(card.x + 30f * u, card.y + 76f * u, 200f * u, 26f * u), "NAME", HudTheme.Body(19f * u / HudTheme.Scale, TextAnchor.UpperLeft), Ink);
            HudTheme.Fill(new Rect(card.x + 30f * u, card.y + 102f * u, card.width - 60f * u, Mathf.Max(1f, 2f * u)), Ink);

            // boxes: up to 5 per row, as big as fits in the space under the NAME line (fewer boxes = bigger boxes)
            int columns = Mathf.Min(5, boxes);
            int rows = Mathf.CeilToInt(boxes / (float)columns);
            float gap = 22f * u;
            float areaTop = card.y + 120f * u, areaBottom = card.yMax - 18f * u;
            float areaWidth = card.width - 60f * u, areaHeight = areaBottom - areaTop;
            float box = Mathf.Min(
                (areaWidth - (columns - 1) * gap) / columns,
                (areaHeight - (rows - 1) * gap * 0.8f) / rows,
                MaxBoxSize * u);
            float gridWidth = columns * box + (columns - 1) * gap;
            float gridHeight = rows * box + (rows - 1) * gap * 0.8f;
            float gx = card.center.x - gridWidth / 2f, gy = areaTop + (areaHeight - gridHeight) / 2f;
            for (int i = 0; i < boxes; i++)
            {
                int row = i / columns, col = i % columns;
                Rect r = new Rect(gx + col * (box + gap), gy + row * (box + gap * 0.8f), box, box);
                HudTheme.Border(r, Ink, Mathf.Max(2f, box * 0.055f));

                float x = i < crossed ? 1f : i == crossed ? newX : 0f;
                if (x > 0f) DrawX(r, x, i, u);
            }

            // LAST STRIKE scribbled across the top-right corner
            if (lastStrike)
            {
                Vector2 at = new Vector2(card.xMax - 120f * u, card.y - 6f * u);
                Matrix4x4 before = GUI.matrix;
                RotateLocal(6f, at);
                HudTheme.Text(new Rect(at.x - 170f * u, at.y - 30f * u, 340f * u, 60f * u), "LAST STRIKE",
                    HudTheme.Heading(46f * u / HudTheme.Scale), Marker);
                GUI.matrix = before;
            }

            // DROPPED stamp: slams in big and settles
            if (stamp > 0f)
            {
                float slam = Mathf.Lerp(2.2f, 1f, Mathf.Clamp01(stamp * 1.6f));
                Color c = new Color(Marker.r, Marker.g, Marker.b, Mathf.Clamp01(stamp * 2f) * 0.9f);
                Matrix4x4 before = GUI.matrix;
                ScaleLocal(new Vector2(slam, slam), card.center);
                RotateLocal(-14f, card.center);
                Rect stampRect = new Rect(card.center.x - 210f * u, card.center.y - 50f * u, 420f * u, 100f * u);
                HudTheme.Border(stampRect, c, Mathf.Max(3f, 6f * u));
                HudTheme.Text(stampRect, "DROPPED", HudTheme.Heading(78f * u / HudTheme.Scale), c);
                GUI.matrix = before;
            }

            GUI.matrix = oldMatrix;
        }

        // ---------------- Paolo's symbols, drawn as strokes in a cell (0..1 across and down) ----------------

        /// <summary>DONKA: a delta whose sides carry on past the top into two donkey ears.</summary>
        public static void DrawDonka(Rect cell, Color ink, float u)
        {
            float t = cell.height * 0.13f;
            Line(cell, 0.04f, 0.94f, 0.96f, 0.94f, t, ink);  // base
            Line(cell, 0.06f, 0.96f, 0.80f, 0.02f, t, ink);  // left side, on up into the right ear
            Line(cell, 0.94f, 0.96f, 0.20f, 0.02f, t, ink);  // right side, on up into the left ear
        }

        /// <summary>PHI: a real Greek phi, a ring on a tall stem.</summary>
        public static void DrawPhi(Rect cell, Color ink, float u)
        {
            float t = cell.height * 0.12f;
            Line(cell, 0.5f, 0f, 0.5f, 1f, t, ink);
            Rect ring = new Rect(cell.x + cell.width * 0.08f, cell.y + cell.height * 0.24f, cell.width * 0.84f, cell.height * 0.52f);
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = old * ink;
            GUI.DrawTexture(ring, RingTexture, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        /// <summary>PISA: a pi leaning like the tower: a long top bar, a shorter one under it, and slanted legs.</summary>
        public static void DrawPisa(Rect cell, Color ink, float u)
        {
            float t = cell.height * 0.12f;
            Line(cell, 0.02f, 0.08f, 0.98f, 0.08f, t, ink);   // top bar
            Line(cell, 0.22f, 0.27f, 0.88f, 0.27f, t, ink);   // second bar
            Line(cell, 0.44f, 0.27f, 0.28f, 1.0f, t, ink);    // left leg, leaning
            Line(cell, 0.76f, 0.27f, 0.60f, 1.0f, t, ink);    // right leg, leaning
        }

        /// <summary>A straight stroke between two points given as fractions of the cell.</summary>
        private static void Line(Rect cell, float ax, float ay, float bx, float by, float thick, Color ink)
        {
            Vector2 a = new Vector2(cell.x + ax * cell.width, cell.y + ay * cell.height);
            Vector2 b = new Vector2(cell.x + bx * cell.width, cell.y + by * cell.height);
            Vector2 mid = (a + b) / 2f;
            float length = Vector2.Distance(a, b) + thick * 0.5f; // square-ish ends that meet cleanly
            float angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;

            Matrix4x4 before = GUI.matrix;
            RotateLocal(angle, mid);
            HudTheme.Fill(new Rect(mid.x - length / 2f, mid.y - thick / 2f, length, thick), ink);
            GUI.matrix = before;
        }

        private static Texture2D _ring;

        /// <summary>An anti-aliased white ring (for Phi), drawn once.</summary>
        private static Texture2D RingTexture
        {
            get
            {
                if (_ring != null) return _ring;
                const int size = 64;
                const float outer = 31f, thickness = 7.5f;
                _ring = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                    float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - (outer - thickness) + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
                _ring.SetPixels(pixels);
                _ring.Apply(false, true);
                return _ring;
            }
        }

        // ---------------- rotating inside the tilted card ----------------
        // GUIUtility.RotateAroundPivot treats its pivot as a SCREEN position, so once the card itself is
        // tilted, rotating a stroke around a point on the card puts it in the wrong place. These apply the
        // turn in the card's own space (after whatever GUI.matrix already does), so nested turns line up.

        private static void RotateLocal(float angle, Vector2 pivot)
        {
            GUI.matrix = GUI.matrix
                         * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, angle), Vector3.one)
                         * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
        }

        private static void ScaleLocal(Vector2 scale, Vector2 pivot)
        {
            GUI.matrix = GUI.matrix
                         * Matrix4x4.TRS(pivot, Quaternion.identity, new Vector3(scale.x, scale.y, 1f))
                         * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
        }

        /// <summary>Ink text, no shadow (it's printed on the card).</summary>
        private static void DrawInk(Rect r, string text, GUIStyle style, Color color)
        {
            Color old = style.normal.textColor;
            style.normal.textColor = color;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        /// <summary>A hand-drawn red X: the first stroke, then the second. progress 0..1; seed wobbles each one.</summary>
        private static void DrawX(Rect box, float progress, int seed, float u)
        {
            Random.State saved = Random.state;
            Random.InitState(seed * 7919 + 17);
            float wobbleA = Random.Range(-6f, 6f), wobbleB = Random.Range(-6f, 6f);
            Random.state = saved;

            float first = Mathf.Clamp01(progress * 2f), second = Mathf.Clamp01(progress * 2f - 1f);
            float thick = Mathf.Max(9f * u, box.width * 0.14f), length = box.width * 1.12f; // thicker X on bigger boxes
            Vector2 c = box.center;

            if (first > 0f) Stroke(c, 45f + wobbleA, length, first, thick);
            if (second > 0f) Stroke(c, -45f + wobbleB, length, second, thick);
        }

        /// <summary>One marker stroke through `centre` at `angle`, drawn `amount` (0..1) of its length.</summary>
        private static void Stroke(Vector2 centre, float angle, float length, float amount, float thick)
        {
            Matrix4x4 before = GUI.matrix;
            RotateLocal(angle, centre);
            Rect line = new Rect(centre.x - length / 2f, centre.y - thick / 2f, length * amount, thick);
            HudTheme.Fill(line, Marker);
            HudTheme.Fill(new Rect(line.x, line.y + thick * 0.3f, line.width, thick * 0.4f), new Color(0.55f, 0.08f, 0.06f, 0.5f)); // ink pooling down the middle
            GUI.matrix = before;
        }
    }
}
