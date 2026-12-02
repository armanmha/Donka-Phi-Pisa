using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// The spectating overlay (PlayerSpectator) in the title / settings menus' style instead of the wooden HUD board:
    /// the menu's handwriting for "Spectating Donka", its typewriter lettering for everything else, in the same bone,
    /// red and green, straight over the game with only a soft dark fade behind the text so it reads at night.
    ///   top:    YOU ARE DEAD (or YOU REJOINED...), then Spectating NAME, then "carrying your paddle" if they are
    ///   bottom: where your paddle is, then the controls ([Arrows / Click] Switch teammate   [Mouse] Look around ...)
    /// The fonts come from the pause menu prefab (Resources/UI/Pause Menu), so they're always the menu's own.
    /// Made by PlayerSpectator for your own player; <see cref="Create"/> returns null if the fonts can't be found
    /// (the spectator then draws its old board instead).
    /// </summary>
    public class SpectatorHud : MonoBehaviour
    {
        private static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f, 1f);
        private static readonly Color BoneDim = new Color(0.93f, 0.89f, 0.78f, 0.65f);
        private static readonly Color Red = new Color(0.8f, 0.27f, 0.2f, 1f);
        private static readonly Color Green = new Color(0.52f, 0.66f, 0.36f, 1f);
        private static readonly Color Amber = new Color(0.95f, 0.75f, 0.35f, 1f);

        private TMP_Text _status, _watching, _carrying, _paddle, _controls;
        private GameObject _root;

        /// <summary>Makes the overlay (hidden), or null if the menu's fonts aren't available.</summary>
        public static SpectatorHud Create()
        {
            if (!DonkaPhiPisa.UI.MenuFonts.Available) return null;
            TMP_FontAsset hand = DonkaPhiPisa.UI.MenuFonts.Hand, typed = DonkaPhiPisa.UI.MenuFonts.Typed;

            var go = new GameObject("Spectator HUD");
            var hud = go.AddComponent<SpectatorHud>();
            hud.Build(hand, typed);
            return hud;
        }

        private void Build(TMP_FontAsset hand, TMP_FontAsset typed)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5; // over the game, under the pause menu (100)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f; // like the menus: always 1080 tall

            _root = new GameObject("Content", typeof(RectTransform));
            var root = (RectTransform)_root.transform;
            root.SetParent(transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            // soft dark fades at the top and bottom, so the text reads over a bright or busy scene
            Fade(root, top: true, height: 260f);
            Fade(root, top: false, height: 220f);

            _status = Line(root, "Status", top: true, y: 46f, typed, 30f, Red);
            _watching = Line(root, "Watching", top: true, y: 112f, hand, 72f, Bone);
            _carrying = Line(root, "Carrying", top: true, y: 176f, typed, 28f, Green);
            _paddle = Line(root, "Paddle", top: false, y: 112f, typed, 30f, Bone);
            _controls = Line(root, "Controls", top: false, y: 62f, typed, 28f, BoneDim);
            _root.SetActive(false);
        }

        private static TMP_Text Line(RectTransform parent, string name, bool top, float y, TMP_FontAsset font, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            float a = top ? 1f : 0f;
            rt.anchorMin = new Vector2(0f, a);
            rt.anchorMax = new Vector2(1f, a);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, top ? -y : y);
            rt.sizeDelta = new Vector2(-120f, size * 1.4f);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSharedMaterial = DonkaPhiPisa.UI.MenuFonts.ShadowMaterial(font); // reads over the game, like the E prompt
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>A black band that fades out toward the middle of the screen.</summary>
        private static void Fade(RectTransform parent, bool top, float height)
        {
            var go = new GameObject(top ? "Top Fade" : "Bottom Fade", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            float a = top ? 1f : 0f;
            rt.anchorMin = new Vector2(0f, a);
            rt.anchorMax = new Vector2(1f, a);
            rt.pivot = new Vector2(0.5f, a);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
            var image = go.AddComponent<RawImage>();
            image.texture = Gradient(top);
            image.color = new Color(0f, 0f, 0f, 0.6f);
            image.raycastTarget = false;
        }

        private static Texture2D _fadeDown, _fadeUp;

        /// <summary>A 1x64 alpha ramp: opaque at the screen edge, clear toward the middle.</summary>
        private static Texture2D Gradient(bool top)
        {
            ref Texture2D cached = ref top ? ref _fadeDown : ref _fadeUp;
            if (cached != null) return cached;
            var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < 64; y++)
            {
                float edge = top ? y / 63f : 1f - y / 63f; // texture y=0 is the bottom
                float alpha = Mathf.SmoothStep(0f, 1f, edge);
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, alpha));
            }
            tex.Apply();
            cached = tex;
            return tex;
        }

        /// <summary>Shows or hides the overlay.</summary>
        public void Show(bool show)
        {
            if (_root != null && _root.activeSelf != show) _root.SetActive(show);
        }

        /// <summary>Fills it in for this frame.</summary>
        public void Set(bool rejoined, string watching, bool carryingYours, string paddleLine, bool paddleCarried, string chatKey)
        {
            _status.text = rejoined ? "YOU REJOINED  -  SPECTATING UNTIL THE NEXT MAP" : "YOU ARE DEAD";
            _status.color = rejoined ? Amber : Red;
            _watching.text = $"Spectating {watching}";
            _carrying.gameObject.SetActive(carryingYours);
            _carrying.text = "carrying your paddle";
            _paddle.gameObject.SetActive(!string.IsNullOrEmpty(paddleLine));
            _paddle.text = paddleLine ?? "";
            _paddle.color = paddleCarried ? Amber : Bone;
            _controls.text = $"[Arrows / Click]  Switch teammate      [Mouse]  Look around      [{chatKey}]  Dead chat";
        }
    }
}
