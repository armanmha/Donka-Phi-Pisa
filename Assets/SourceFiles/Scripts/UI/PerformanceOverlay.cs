using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// "60 FPS   42 ms" in the top-left corner when Settings > Video > Ping / FPS is on. Small VT323 text in the
    /// menu's style. Ping shows only while you're connected to someone else's game (the host has no ping, so it
    /// says HOST), coloured by how playable it is using the HUD's colorblind-aware colours.
    /// Creates itself when the game starts; no scene setup.
    /// </summary>
    public class PerformanceOverlay : MonoBehaviour
    {
        private const float Margin = 20f, TextSize = 26f;
        private const float SampleSeconds = 0.5f; // how often the numbers refresh, so they're readable

        private Canvas _canvas;
        private TMP_Text _text;
        private int _frames;
        private float _sampleStart;
        private int _fps;

/// <summary>Makes the one overlay object when the game starts; it lives across scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<PerformanceOverlay>() != null) return;
            var go = new GameObject("Performance Overlay");
            DontDestroyOnLoad(go);
            go.AddComponent<PerformanceOverlay>();
        }

/// <summary>Builds its own top-most canvas and text in code, hidden until the setting is turned on.</summary>
        private void Awake()
        {
            var canvasGo = new GameObject("Performance Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 200; // over everything, menus included, so it's always readable
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.layer = 5;
            textGo.transform.SetParent(canvasGo.transform, false);
            var rect = (RectTransform)textGo.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(Margin, -Margin * 0.6f);
            rect.sizeDelta = new Vector2(400f, 34f);

            _text = textGo.AddComponent<TextMeshProUGUI>();
            MenuStyle style = MenuStyle.Instance;
            if (style != null && style.textFont != null) _text.font = style.textFont;
            _text.fontSize = TextSize;
            _text.richText = true;
            _text.color = MenuStyle.Bone;
            _text.alignment = TextAlignmentOptions.Left;
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _text.raycastTarget = false;
            _text.outlineWidth = 0.2f; // readable over bright ground without a box
            _text.outlineColor = new Color32(0, 0, 0, 160);

            _sampleStart = Time.unscaledTime;
            _canvas.enabled = false;
        }

/// <summary>Counts frames and refreshes the text every half second; shows / hides the canvas as the setting changes.</summary>
        private void Update()
        {
            _frames++;
            float elapsed = Time.unscaledTime - _sampleStart;
            if (elapsed >= SampleSeconds)
            {
                _fps = Mathf.RoundToInt(_frames / elapsed);
                _frames = 0;
                _sampleStart = Time.unscaledTime;
                if (GameSettings.ShowStats) _text.text = Describe(_fps);
            }

            if (_canvas.enabled != GameSettings.ShowStats)
            {
                _canvas.enabled = GameSettings.ShowStats;
                if (GameSettings.ShowStats) _text.text = Describe(_fps);
            }
        }

        /// <summary>The overlay's text: FPS, then HOST for the host, or the coloured ping when connected to someone else's game.</summary>
        private static string Describe(int fps)
        {
            string text = $"{fps} FPS";
            if (NetworkServer.active && NetworkClient.active) return text + "   HOST";
            if (!NetworkClient.isConnected) return text;

            int ms = Mathf.RoundToInt((float)(NetworkTime.rtt * 1000.0));
            Color color = PingColor(ms);
            return $"{text}   <color=#{ColorUtility.ToHtmlStringRGB(color)}>{ms} ms</color>";
        }

        /// <summary>Good under 80 ms, noticeable under 150 ms, laggy above.</summary>
        public static Color PingColor(int ms) => ms < 80 ? HudTheme.Green : ms < 150 ? HudTheme.Yellow : HudTheme.Red;
    }
}
