using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Networking;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Hold Tab (the Pledge Card key) to see everyone in the game, next to the objectives list: a framed dark panel
    /// in the title menu's style, top left, with each player's name, whether they're alive or dead, and their ping.
    /// Names and pings come from PlayerRoster; alive/dead from each player's PlayerHealth.
    /// Creates itself when the game starts; no scene setup.
    /// </summary>
    public class PlayerListHUD : MonoBehaviour
    {
        // laid out on a 1920 x 1080 canvas, like the menus
        protected const float Left = 24f, Top = 70f, Width = 520f, Pad = 22f;
        protected const float HeadingH = 54f, RowH = 40f, NameW = 250f, StatusW = 110f;
        private const float RefreshSeconds = 0.25f;

        /// <summary>True while the list is on screen.</summary>
        public static bool IsShowing { get; private set; }

        protected class Row
        {
            public RectTransform root;
            public TMP_Text name, status, ping;
            public RosterEntry entry;
        }

        protected readonly List<Row> Rows = new List<Row>();
        protected RectTransform Panel;
        protected TMP_FontAsset TitleFont, TextFont;
        private Canvas _canvas;
        private TMP_Text _heading;
        private float _nextRefresh;
        private bool _dirty = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<PlayerListHUD>() != null) return;
            var go = new GameObject("Player List HUD");
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerListHUD>();
        }

        protected virtual void Awake()
        {
            MenuStyle style = MenuStyle.Instance;
            TitleFont = style != null && style.titleFont != null ? style.titleFont : TMP_Settings.defaultFontAsset;
            TextFont = style != null && style.textFont != null ? style.textFont : TMP_Settings.defaultFontAsset;

            var canvasGo = new GameObject("Player List Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 60; // over the HUD and notices, under the pause menu (100)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();

            Panel = NewUI("Panel", canvasGo.transform);
            Panel.anchorMin = Panel.anchorMax = Panel.pivot = new Vector2(0f, 1f);
            Panel.anchoredPosition = new Vector2(Left, -Top);
            var dim = Panel.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.75f);
            dim.raycastTarget = false;
            Frame(Panel, MenuStyle.Bone, 2f);

            _heading = Text("Heading", Panel, TitleFont, 32f, MenuStyle.Red, TextAlignmentOptions.Left);
            Place(_heading.rectTransform, Pad, -10f, Width - Pad * 2f, HeadingH);

            PlayerRoster.Changed += MarkDirty;
            _canvas.enabled = false;
        }

        protected virtual void OnDestroy() => PlayerRoster.Changed -= MarkDirty;

        private void MarkDirty() => _dirty = true;

        protected virtual void Update()
        {
            bool show = WantShow();
            if (show != IsShowing)
            {
                IsShowing = show;
                _canvas.enabled = show;
                if (show) _dirty = true;
                OnShowChanged(show);
            }
            if (!show) return;

            if (_dirty || Time.unscaledTime >= _nextRefresh)
            {
                _dirty = false;
                _nextRefresh = Time.unscaledTime + RefreshSeconds;
                Refresh();
            }
        }

        private static bool WantShow()
        {
            if (!NetworkClient.isConnected || NetworkClient.localPlayer == null) return false;
            if (PauseMenu.IsOpen || SettingsMenu.IsOpen || TextChat.IsTyping) return false;
            return Keybinds.Held(GameAction.PledgeCard);
        }

        /// <summary>Called when the list opens or closes.</summary>
        protected virtual void OnShowChanged(bool showing) { }

        private void Refresh()
        {
            IReadOnlyList<RosterEntry> entries = PlayerRoster.Entries;
            _heading.text = entries.Count == 1 ? "1 pledge" : $"{entries.Count} pledges";

            while (Rows.Count < entries.Count) Rows.Add(NewRow());
            uint me = NetworkClient.localPlayer != null ? NetworkClient.localPlayer.netId : 0;
            for (int i = 0; i < Rows.Count; i++)
            {
                Row row = Rows[i];
                bool used = i < entries.Count;
                row.root.gameObject.SetActive(used);
                if (!used) continue;

                RosterEntry e = entries[i];
                row.entry = e;
                row.root.anchoredPosition = new Vector2(Pad, -(HeadingH + 4f + i * RowH));
                bool isMe = e.netId != 0 && e.netId == me;
                row.name.text = isMe ? $"{e.name} <alpha=#80>(you)" : e.name;

                (string status, Color statusColor) = StatusOf(e);
                row.status.text = status;
                row.status.color = statusColor;

                row.ping.text = e.isHost ? "HOST" : $"{e.pingMs} ms";
                row.ping.color = e.isHost ? MenuStyle.Bone : PingColor(e.pingMs);
                RefreshRow(row, isMe);
            }
            Panel.sizeDelta = new Vector2(Width, HeadingH + 4f + entries.Count * RowH + ExtraHeight + 14f);
        }

        /// <summary>Room below the rows for anything extra.</summary>
        protected virtual float ExtraHeight => 0f;

        /// <summary>Per-row extras, after the name, status and ping are filled in.</summary>
        protected virtual void RefreshRow(Row row, bool isMe) { }

        private static (string, Color) StatusOf(RosterEntry e)
        {
            if (e.netId == 0 || !NetworkClient.spawned.TryGetValue(e.netId, out NetworkIdentity identity) || identity == null)
                return ("Loading", WithAlpha(MenuStyle.Bone, 0.5f));
            PlayerHealth health = identity.GetComponentInChildren<PlayerHealth>();
            if (health != null && health.isDead) return ("Dead", HudTheme.Red);
            return ("Alive", HudTheme.Green);
        }

        /// <summary>Good under 80 ms, noticeable under 150 ms, laggy above (colorblind-aware HUD colours).</summary>
        public static Color PingColor(int ms) => ms < 80 ? HudTheme.Green : ms < 150 ? HudTheme.Yellow : HudTheme.Red;

        protected virtual Row NewRow()
        {
            var row = new Row { root = NewUI("Row", Panel) };
            row.root.anchorMin = row.root.anchorMax = row.root.pivot = new Vector2(0f, 1f);
            row.root.sizeDelta = new Vector2(Width - Pad * 2f, RowH);

            row.name = Text("Name", row.root, TextFont, 30f, MenuStyle.Bone, TextAlignmentOptions.Left);
            Place(row.name.rectTransform, 0f, 0f, NameW, RowH);
            row.name.richText = true;
            row.name.overflowMode = TextOverflowModes.Ellipsis;

            row.status = Text("Status", row.root, TextFont, 26f, MenuStyle.Bone, TextAlignmentOptions.Left);
            Place(row.status.rectTransform, NameW + 10f, 0f, StatusW, RowH);

            row.ping = Text("Ping", row.root, TextFont, 26f, MenuStyle.Bone, TextAlignmentOptions.Right);
            Place(row.ping.rectTransform, NameW + StatusW + 20f, 0f, 90f, RowH);
            return row;
        }

        // ---------------- building blocks ----------------

        protected static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        protected static RectTransform NewUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Top-left anchored at (x, -y) inside its parent.</summary>
        protected static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        protected static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, float size, Color color,
            TextAlignmentOptions alignment)
        {
            RectTransform rect = NewUI(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment; // Left and Right are already centred vertically
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>A thin outline drawn as four bars, like TitleMenuBuilder's.</summary>
        protected static void Frame(RectTransform box, Color color, float thickness)
        {
            void Edge(string edgeName, Vector2 min, Vector2 max, Vector2 size)
            {
                RectTransform edge = NewUI(edgeName, box);
                edge.anchorMin = min;
                edge.anchorMax = max;
                edge.pivot = new Vector2(0.5f, 0.5f);
                edge.anchoredPosition = Vector2.zero;
                edge.sizeDelta = size;
                var image = edge.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }

            Edge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, thickness * 2f));
            Edge("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, thickness * 2f));
            Edge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(thickness * 2f, 0f));
            Edge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(thickness * 2f, 0f));
        }
    }
}
