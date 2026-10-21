using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The rugged, "lost in the woods" look for menus (Host / Client, pause menu, and later the main menu):
    /// weathered wood boards and buttons, Rubik Dirt titles, Special Elite typewriter text, bone-coloured on dark bark.
    /// The in-game HUD uses HudTheme (R.E.P.O. style) instead.
    ///
    /// Sizes here are raw pixels: menus scale themselves with GUI.matrix (see MenuScale), so text, buttons and
    /// spacing grow together. Call only from OnGUI.
    /// </summary>
    public static class MenuTheme
    {
        // ---------------- palette ----------------

        public static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f);
        public static readonly Color BoneDim = new Color(0.93f, 0.89f, 0.78f, 0.65f);
        public static readonly Color Moss = new Color(0.52f, 0.66f, 0.36f);
        public static readonly Color Rust = new Color(0.8f, 0.27f, 0.2f);
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.8f);

        /// <summary>How much to scale a menu designed at 1080p (multiply by your own size factor).</summary>
        public static float MenuScale => Mathf.Max(0.5f, Screen.height / 1080f);

        // ---------------- fonts and styles ----------------

        private static Font _title, _text;
        public static Font TitleFont => _title != null ? _title : _title = Resources.Load<Font>("UI/Fonts/RubikDirt-Regular");
        public static Font TextFont => _text != null ? _text : _text = Resources.Load<Font>("UI/Fonts/SpecialElite-Regular");

        private static readonly Dictionary<(string, int), GUIStyle> Styles = new Dictionary<(string, int), GUIStyle>();

        /// <summary>A dark wooden board, for GUILayout.BeginVertical(MenuTheme.Panel).</summary>
        public static GUIStyle Panel => Cached("panel", 0, () =>
        {
            var style = new GUIStyle
            {
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(18, 18, 16, 18),
            };
            style.normal.background = TintedWood(new Color(0.2f, 0.15f, 0.1f), frame: true);
            return style;
        });

        /// <summary>Distressed title text.</summary>
        public static GUIStyle Title(int size) => Cached("title", size, () =>
        {
            var style = new GUIStyle(GUI.skin.label) { font = TitleFont, fontSize = size, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            style.normal.textColor = Bone;
            return style;
        });

        /// <summary>Typewriter text.</summary>
        public static GUIStyle Label(int size) => Cached("label", size, () =>
        {
            var style = new GUIStyle(GUI.skin.label) { font = TextFont, fontSize = size, richText = true, wordWrap = true };
            style.normal.textColor = Bone;
            return style;
        });

        /// <summary>A wooden button: lighter wood on hover, moss-green text when pressed.</summary>
        public static GUIStyle Button(int size) => Cached("button", size, () =>
        {
            var style = new GUIStyle(GUI.skin.button)
            {
                font = TitleFont,
                fontSize = size,
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(14, 14, 9, 9),
                margin = new RectOffset(0, 0, 5, 5),
            };
            style.normal.background = style.focused.background = TintedWood(new Color(0.42f, 0.32f, 0.22f), frame: true);
            style.hover.background = TintedWood(new Color(0.55f, 0.43f, 0.29f), frame: true);
            style.active.background = TintedWood(new Color(0.28f, 0.21f, 0.14f), frame: true);
            style.normal.textColor = style.focused.textColor = Bone;
            style.hover.textColor = Color.white;
            style.active.textColor = Moss;
            return style;
        });

        /// <summary>A dark carved-in text box.</summary>
        public static GUIStyle Field(int size) => Cached("field", size, () =>
        {
            var style = new GUIStyle(GUI.skin.textField)
            {
                font = TextFont,
                fontSize = size,
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(10, 10, 8, 8),
                margin = new RectOffset(0, 0, 5, 5),
            };
            style.normal.background = style.focused.background = style.hover.background = TintedWood(new Color(0.1f, 0.075f, 0.055f), frame: true);
            style.normal.textColor = style.focused.textColor = style.hover.textColor = Bone;
            return style;
        });

        /// <summary>A dark carved groove for GUILayout.HorizontalSlider.</summary>
        public static GUIStyle SliderTrack => Cached("sliderTrack", 0, () =>
        {
            var style = new GUIStyle(GUI.skin.horizontalSlider)
            {
                border = new RectOffset(4, 4, 4, 4),
                fixedHeight = 18,
                margin = new RectOffset(4, 4, 8, 8),
                padding = new RectOffset(0, 0, 0, 0),
            };
            style.normal.background = TintedWood(new Color(0.1f, 0.075f, 0.055f), frame: true);
            return style;
        });

        /// <summary>A light wooden peg for the slider handle.</summary>
        public static GUIStyle SliderThumb => Cached("sliderThumb", 0, () =>
        {
            var style = new GUIStyle(GUI.skin.horizontalSliderThumb)
            {
                border = new RectOffset(3, 3, 3, 3),
                fixedWidth = 14,
                fixedHeight = 18,
            };
            style.normal.background = TintedWood(new Color(0.85f, 0.77f, 0.6f), frame: true);
            style.hover.background = style.active.background = TintedWood(new Color(1f, 0.93f, 0.75f), frame: true);
            return style;
        });

        /// <summary>A worn wooden key with the key's name on it, for the controls list.</summary>
        public static GUIStyle Keycap(int size) => Cached("keycap", size, () =>
        {
            var style = new GUIStyle(GUI.skin.box)
            {
                font = TitleFont,
                fontSize = size,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(8, 8, 4, 4),
                margin = new RectOffset(0, 10, 3, 3),
            };
            style.normal.background = TintedWood(new Color(0.5f, 0.39f, 0.27f), frame: true);
            style.normal.textColor = Bone;
            return style;
        });

        /// <summary>A checkbox with typewriter text.</summary>
        public static GUIStyle Toggle(int size) => Cached("toggle", size, () =>
        {
            var style = new GUIStyle(GUI.skin.toggle) { font = TextFont, fontSize = size };
            style.normal.textColor = style.onNormal.textColor = Bone;
            style.hover.textColor = style.onHover.textColor = Color.white;
            style.active.textColor = style.onActive.textColor = Moss;
            return style;
        });

        private static GUIStyle Cached(string kind, int size, System.Func<GUIStyle> make)
        {
            var key = (kind, size);
            if (!Styles.TryGetValue(key, out GUIStyle style) || style == null) Styles[key] = style = make();
            return style;
        }

        /// <summary>Text with a drop shadow (for menu text drawn outside GUILayout).</summary>
        public static void Text(Rect rect, string text, GUIStyle style, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = style.normal.textColor;
            style.normal.textColor = Shadow;
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
            style.normal.textColor = old;
        }

        // ---------------- weathered wood ----------------

        private static Texture2D _wood;
        private static readonly Dictionary<(Color, bool), Texture2D> Tinted = new Dictionary<(Color, bool), Texture2D>();

        /// <summary>The greyscale plank texture (tiles seamlessly), shared with HudTheme. Tint it with GUI.color.</summary>
        public static Texture2D WoodTexture => Wood;

        /// <summary>Greyscale planks with grain, seams and the odd knot.</summary>
        private static Texture2D Wood
        {
            get
            {
                if (_wood != null) return _wood;
                const int w = 256, h = 96, plank = 24;
                _wood = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                };

                var pixels = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    int p = y / plank;
                    float shade = 0.85f + 0.15f * Mathf.PerlinNoise(p * 3.1f, 0.5f); // each plank a little different
                    for (int x = 0; x < w; x++)
                    {
                        // long horizontal grain, wobbling slightly, plus fine streaks
                        float wobble = Mathf.PerlinNoise(x * 0.015f, p * 5.3f) * 6f;
                        float grain = Mathf.PerlinNoise(x * 0.01f + p * 11f, (y + wobble) * 0.45f);
                        float streak = Mathf.PerlinNoise(x * 0.002f + p * 7f, y * 1.3f);
                        float v = shade * (0.62f + 0.28f * grain + 0.12f * streak);

                        // knots
                        float kx = (x + p * 61) % 128 - 64f, ky = y % plank - plank / 2f;
                        float knot = Mathf.Sqrt(kx * kx * 0.25f + ky * ky);
                        if (knot < 4f) v *= 0.7f + 0.3f * (knot / 4f);

                        // dark seam between planks, lighter worn edge just below it
                        int inPlank = y % plank;
                        if (inPlank == 0) v *= 0.35f;
                        else if (inPlank == 1) v *= 1.12f;

                        pixels[y * w + x] = new Color(v, v, v, 1f);
                    }
                }
                _wood.SetPixels(pixels);
                _wood.Apply(false, false); // stays readable so TintedWood can copy it
                return _wood;
            }
        }

        /// <summary>The wood, coloured, optionally with a dark frame and a faint worn inner edge (for 9-sliced backgrounds).</summary>
        private static Texture2D TintedWood(Color color, bool frame)
        {
            var key = (color, frame);
            if (Tinted.TryGetValue(key, out Texture2D existing) && existing != null) return existing;

            Texture2D source = Wood;
            int w = source.width, h = source.height;
            Color[] pixels = source.GetPixels();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color p = pixels[y * w + x];
                Color c = new Color(p.r * color.r, p.g * color.g, p.b * color.b, 1f);
                if (frame)
                {
                    int edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                    if (edge < 2) c = Color.Lerp(c, Color.black, 0.75f);                  // dark outer frame
                    else if (edge < 3) c = Color.Lerp(c, new Color(1f, 0.95f, 0.85f), 0.15f); // worn lighter rim
                }
                pixels[y * w + x] = c;
            }

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            Tinted[key] = texture;
            return texture;
        }
    }
}
