using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// A pop-up in the title menu's style for lobby events ("A player joined"): a dark box with a thin bone frame,
    /// like the menu's "are you sure?" popups, a red Bloodseeker heading after the camcorder's REC dot, and VT323
    /// text underneath. It slides in at the top left, stays a few seconds, then fades. A new message while one is
    /// showing replaces it and restarts the timer. Hidden while the pause menu is open.
    /// </summary>
    public class LobbyNotificationHUD : MonoBehaviour
    {
        [SerializeField] private float displaySeconds = 3.5f;
        [SerializeField] private float slideSeconds = 0.25f;
        [SerializeField] private float fadeSeconds = 0.4f;
        [SerializeField, Range(0f, 1f)] private float soundVolume = 0.5f;

        // laid out on a 1920 x 1080 canvas, like the menus
        private const float Margin = 48f, Width = 470f, Height = 112f;

        private CanvasGroup _group;
        private RectTransform _panel;
        private TMP_Text _heading, _detail;
        private AudioSource _audio;
        private float _shownAt = float.NegativeInfinity;

        /// <summary>Shows a notification; the detail line is optional.</summary>
        public void ShowNotification(string heading, string detail = "")
        {
            if (_panel == null) Build();
            _heading.text = heading;
            _detail.text = detail;
            _detail.gameObject.SetActive(!string.IsNullOrEmpty(detail));

            // a second join while the first is still up just updates it, without sliding in again
            bool alreadyUp = Time.unscaledTime - _shownAt < displaySeconds;
            _shownAt = alreadyUp ? Time.unscaledTime - slideSeconds : Time.unscaledTime;

            MenuStyle style = MenuStyle.Instance;
            if (style != null && style.notifySound != null) _audio.PlayOneShot(style.notifySound, soundVolume);
        }

        private void Update()
        {
            if (_group == null) return;
            float t = Time.unscaledTime - _shownAt;
            float total = displaySeconds + fadeSeconds;
            if (t >= total || PauseMenu.IsOpen)
            {
                _group.alpha = 0f;
                return;
            }

            // ease out as it slides in from off the left edge; ReduceFlashing doesn't change this (nothing flashes)
            float slide = slideSeconds > 0f ? Mathf.Clamp01(t / slideSeconds) : 1f;
            slide = 1f - (1f - slide) * (1f - slide) * (1f - slide);
            _panel.anchoredPosition = new Vector2(Mathf.Lerp(-Width, Margin, slide), -Margin);
            _group.alpha = t < displaySeconds ? Mathf.Min(1f, slide * 2f) : 1f - (t - displaySeconds) / fadeSeconds;
        }

        private void Build()
        {
            MenuStyle style = MenuStyle.Instance;
            TMP_FontAsset title = style != null && style.titleFont != null ? style.titleFont : TMP_Settings.defaultFontAsset;
            TMP_FontAsset text = style != null && style.textFont != null ? style.textFont : TMP_Settings.defaultFontAsset;

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;

            var canvasGo = new GameObject("Lobby Notification Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50; // over the HUD, under the pause menu (100)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            _group = canvasGo.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            _panel = NewUI("Panel", canvasGo.transform);
            _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(0f, 1f);
            _panel.sizeDelta = new Vector2(Width, Height);
            _panel.anchoredPosition = new Vector2(-Width, -Margin);
            var dim = _panel.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.75f);
            dim.raycastTarget = false;
            Frame(_panel, MenuStyle.Bone, 2f);

            RectTransform dot = NewUI("REC Dot", _panel);
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 1f);
            dot.pivot = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = new Vector2(18f, 18f);
            dot.anchoredPosition = new Vector2(34f, -38f);
            var dotImage = dot.gameObject.AddComponent<Image>();
            dotImage.sprite = style != null ? style.dot : null;
            dotImage.color = MenuStyle.RecRed;
            dotImage.raycastTarget = false;

            _heading = Text("Heading", _panel, title, 32f, MenuStyle.Red, new Vector2(56f, -14f), new Vector2(Width - 76f, 48f));
            _detail = Text("Detail", _panel, text, 30f, MenuStyle.Bone, new Vector2(56f, -60f), new Vector2(Width - 76f, 38f));
        }

        private static RectTransform NewUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, float size, Color color,
            Vector2 topLeft, Vector2 boxSize)
        {
            RectTransform rect = NewUI(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = boxSize;
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>A thin outline drawn as four bars, like TitleMenuBuilder's.</summary>
        private static void Frame(RectTransform box, Color color, float thickness)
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
