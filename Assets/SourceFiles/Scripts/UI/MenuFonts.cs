using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The title / settings menus' two fonts, for in-game overlays that should look like the menus (the spectating
    /// screen, the E prompt and item cards): <see cref="Hand"/> (the handwriting of "PAUSED") and <see cref="Typed"/>
    /// (the typewriter lettering of the settings). Taken from the pause menu prefab (Resources/UI/Pause Menu), so they're
    /// always the menu's own. Also makes text with a soft drop shadow, so it reads straight over the game with no board.
    /// </summary>
    public static class MenuFonts
    {
        public static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f, 1f);
        public static readonly Color BoneDim = new Color(0.93f, 0.89f, 0.78f, 0.7f);
        public static readonly Color Red = new Color(0.8f, 0.27f, 0.2f, 1f);
        public static readonly Color Green = new Color(0.52f, 0.66f, 0.36f, 1f);
        public static readonly Color Amber = new Color(0.95f, 0.75f, 0.35f, 1f);

        private static bool _looked;
        private static TMP_FontAsset _hand, _typed;
        private static readonly Dictionary<TMP_FontAsset, Material> Shadowed = new Dictionary<TMP_FontAsset, Material>();

        public static TMP_FontAsset Hand { get { Find(); return _hand; } }
        public static TMP_FontAsset Typed { get { Find(); return _typed; } }

        /// <summary>Both fonts were found (otherwise callers keep their old look).</summary>
        public static bool Available { get { Find(); return _hand != null && _typed != null; } }

        private static void Find()
        {
            if (_looked) return;
            _looked = true;
            GameObject pause = Resources.Load<GameObject>("UI/Pause Menu");
            if (pause == null) return;
            foreach (TMP_Text t in pause.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.font == null) continue;
                if (_hand == null && t.gameObject.name == "Paused") _hand = t.font;   // the big handwritten title
                if (_typed == null && t.gameObject.name == "Detail") _typed = t.font; // the typewriter text
            }
        }

        /// <summary>The font's material with a soft dark drop shadow (one per font, shared).</summary>
        public static Material ShadowMaterial(TMP_FontAsset font)
        {
            if (font == null) return null;
            if (Shadowed.TryGetValue(font, out Material m) && m != null) return m;
            m = new Material(font.material) { name = font.name + " (shadow)" };
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.9f));
            m.SetFloat("_UnderlayOffsetX", 0.5f);
            m.SetFloat("_UnderlayOffsetY", -0.5f);
            m.SetFloat("_UnderlayDilate", 0.3f);
            m.SetFloat("_UnderlaySoftness", 0.4f);
            Shadowed[font] = m;
            return m;
        }

        /// <summary>A screen-space canvas laid out like the menus (1920x1080, always 1080 tall).</summary>
        public static Canvas NewCanvas(string name, int order)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            return canvas;
        }

        /// <summary>A line of menu-style text with a drop shadow.</summary>
        public static TextMeshProUGUI NewText(Transform parent, string name, TMP_FontAsset font, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSharedMaterial = ShadowMaterial(font);
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }
    }
}
