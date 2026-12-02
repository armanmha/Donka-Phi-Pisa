using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// A quiet one-line notice for lobby events ("Player joined - 2 in lobby"): small VT323 text in the title
    /// menu's bone colour after a tiny red REC dot, low on the left edge (just under where the dead-player chat
    /// sits, above the health bar). It drifts up a little as it fades in, stays a few seconds, then fades out.
    /// No box and no sound, so it doesn't pull attention mid-game. A new notice replaces the current one.
    /// The timer only runs while the game window has focus, so you don't miss one while tabbed out.
    /// Hidden while the pause menu is open.
    /// </summary>
    public class LobbyNotificationHUD : MonoBehaviour
    {
        [SerializeField] private float displaySeconds = 4f;
        [SerializeField] private float fadeInSeconds = 0.35f;
        [SerializeField] private float fadeOutSeconds = 0.8f;
        [SerializeField, Range(0f, 1f)] private float opacity = 0.8f;

        // laid out on a 1920 x 1080 canvas, like the menus
        private const float Left = 24f, Top = 800f, Rise = 8f, TextSize = 28f;

        private CanvasGroup _group;
        private RectTransform _line;
        private TMP_Text _text, _shadow;
        private float _elapsed = float.PositiveInfinity;

        /// <summary>Shows a notice; the detail is optional and follows the heading after a dash.</summary>
        public void ShowNotification(string heading, string detail = "")
        {
            if (_line == null) Build();
            string message = string.IsNullOrEmpty(detail) ? heading : $"{heading} - {detail}";
            _text.text = message;
            _shadow.text = message;

            // a second notice while one is still up just swaps the text, without fading in again
            bool alreadyUp = _elapsed < displaySeconds;
            _elapsed = alreadyUp ? Mathf.Min(_elapsed, fadeInSeconds) : 0f;
        }

        /// <summary>Runs the fade in, hold and fade out (the clock pauses while the window is out of focus); hidden while paused.</summary>
        private void Update()
        {
            if (_group == null) return;
            if (Application.isFocused || _elapsed < fadeInSeconds) _elapsed += Time.unscaledDeltaTime;

            float total = displaySeconds + fadeOutSeconds;
            if (_elapsed >= total || PauseMenu.IsOpen)
            {
                _group.alpha = 0f;
                return;
            }

            float fadeIn = fadeInSeconds > 0f ? Mathf.Clamp01(_elapsed / fadeInSeconds) : 1f;
            float eased = 1f - (1f - fadeIn) * (1f - fadeIn);
            float fadeOut = _elapsed < displaySeconds ? 1f : 1f - (_elapsed - displaySeconds) / fadeOutSeconds;
            _group.alpha = opacity * eased * fadeOut;
            _line.anchoredPosition = new Vector2(Left, -Top - (1f - eased) * Rise);
        }

        /// <summary>
        /// Makes the notice's own overlay canvas the first time one is shown: the red REC dot and the text over a soft shadow copy.
        /// </summary>
        private void Build()
        {
            MenuStyle style = MenuStyle.Instance;
            TMP_FontAsset font = style != null && style.textFont != null ? style.textFont : TMP_Settings.defaultFontAsset;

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

            _line = NewUI("Line", canvasGo.transform);
            _line.anchorMin = _line.anchorMax = _line.pivot = new Vector2(0f, 1f);
            _line.sizeDelta = new Vector2(700f, 36f);
            _line.anchoredPosition = new Vector2(Left, -Top);

            RectTransform dot = NewUI("REC Dot", _line);
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
            dot.pivot = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = new Vector2(10f, 10f);
            dot.anchoredPosition = new Vector2(6f, 0f);
            var dotImage = dot.gameObject.AddComponent<Image>();
            dotImage.sprite = style != null ? style.dot : null;
            dotImage.color = MenuStyle.RecRed;
            dotImage.raycastTarget = false;

            // a soft dark copy underneath keeps it readable over bright ground without needing a box
            _shadow = Text("Shadow", _line, font, new Color(0f, 0f, 0f, 0.6f), new Vector2(22f, -2f));
            _text = Text("Text", _line, font, MenuStyle.Bone, new Vector2(20f, 0f));
        }

        private static RectTransform NewUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>One unwrapped line of text filling the parent, nudged by offset (used for the text and its shadow).</summary>
        private static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, Color color, Vector2 offset)
        {
            RectTransform rect = NewUI(name, parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offset;
            rect.offsetMax = offset;
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = TextSize;
            text.color = color;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }
    }
}
