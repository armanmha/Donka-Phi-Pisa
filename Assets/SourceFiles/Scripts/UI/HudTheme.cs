using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The shared look for every on-screen HUD (issue #44), in the style of R.E.P.O.:
    ///  - no heavy boxes: big, bold condensed text floating on screen, with a soft coloured glow
    ///  - colour-coded stats in the top-left: a big number and a small dim "/max" (health green, battery yellow)
    ///  - small rounded, see-through slots and key hints
    /// Fonts: Barlow Condensed Bold (numbers, headings) and SemiBold (everything else), in Resources/UI/Fonts.
    /// Call these only from OnGUI. Sizes are in pixels at 1080p and scale with the screen.
    ///
    /// Use it in a HUD like:
    ///   HudTheme.Text(rect, "Hello", HudTheme.Body(20), HudTheme.White);
    ///   HudTheme.Prompts(x, y, 28, TextAnchor.MiddleCenter, "E", "Pick up Flashlight");
    ///   HudTheme.Stat(0, HudTheme.Icon.Health, 26, 100, HudTheme.Green);
    /// </summary>
    public static class HudTheme
    {
        // ---------------- palette ----------------

        public static readonly Color White = new Color(0.96f, 0.96f, 0.92f);
        public static readonly Color WhiteDim = new Color(0.96f, 0.96f, 0.92f, 0.6f);
        public static readonly Color Green = new Color(0.56f, 1f, 0.45f);
        public static readonly Color Yellow = new Color(1f, 0.87f, 0.3f);
        public static readonly Color Orange = new Color(1f, 0.6f, 0.22f);
        public static readonly Color Red = new Color(1f, 0.33f, 0.28f);
        public static readonly Color PanelColor = new Color(0.02f, 0.02f, 0.03f, 0.55f);
        public static readonly Color Outline = new Color(0f, 0f, 0f, 0.75f);

        /// <summary>1 at 1080p; multiply pixel sizes by this.</summary>
        public static float Scale => Screen.height / 1080f;

        // ---------------- fonts and styles ----------------

        private static Font _heading, _body;
        private static readonly Dictionary<(Font, int, TextAnchor), GUIStyle> Styles = new Dictionary<(Font, int, TextAnchor), GUIStyle>();

        public static Font HeadingFont => _heading != null ? _heading : _heading = Resources.Load<Font>("UI/Fonts/BarlowCondensed-Bold");
        public static Font BodyFont => _body != null ? _body : _body = Resources.Load<Font>("UI/Fonts/BarlowCondensed-SemiBold");

        /// <summary>Bold condensed: numbers, titles, warnings. size = pixels at 1080p.</summary>
        public static GUIStyle Heading(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(HeadingFont, size, anchor);

        /// <summary>Semi-bold condensed: prompts, names, hints. size = pixels at 1080p.</summary>
        public static GUIStyle Body(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(BodyFont, size, anchor);

        private static GUIStyle Get(Font font, float size, TextAnchor anchor)
        {
            int px = Mathf.Max(8, Mathf.RoundToInt(size * Scale));
            var key = (font, px, anchor);
            if (Styles.TryGetValue(key, out GUIStyle style)) return style;

            style = new GUIStyle(GUI.skin.label) { font = font, fontSize = px, alignment = anchor, richText = true, wordWrap = false, clipping = TextClipping.Overflow };
            Styles[key] = style;
            return style;
        }

        // ---------------- text ----------------

        private static readonly Vector2[] Ring =
        {
            new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f),
            new Vector2(0.7f, 0.7f), new Vector2(-0.7f, 0.7f), new Vector2(0.7f, -0.7f), new Vector2(-0.7f, -0.7f),
        };

        /// <summary>
        /// Text with a soft glow in its own colour and a thin dark outline, so it reads over anything
        /// (a bright flashlight beam or pitch black). glow 0 = outline only.
        /// </summary>
        public static void Text(Rect rect, string text, GUIStyle style, Color color, float glow = 0.12f)
        {
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale;
            Color old = style.normal.textColor;

            // glow: faint copies spread around the text in its own colour
            if (glow > 0f)
            {
                style.normal.textColor = new Color(color.r, color.g, color.b, glow * color.a);
                float radius = Mathf.Max(2f, style.fontSize * 0.09f);
                foreach (Vector2 d in Ring)
                    GUI.Label(new Rect(rect.x + d.x * radius, rect.y + d.y * radius, rect.width, rect.height), text, style);
            }

            // outline: dark copies just outside the letters
            style.normal.textColor = new Color(0f, 0f, 0f, 0.7f * color.a);
            float o = Mathf.Max(1f, 1.5f * s);
            for (int i = 0; i < 4; i++)
                GUI.Label(new Rect(rect.x + Ring[i].x * o, rect.y + Ring[i].y * o + o * 0.5f, rect.width, rect.height), text, style);

            style.normal.textColor = color;
            GUI.Label(rect, text, style);
            style.normal.textColor = old;
        }

        public static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

        /// <summary>
        /// A row of key hints like  [E] Pick up   [G] Drop , drawn as small rounded outlined keys.
        /// pairs = key, label, key, label... x is the left edge, centre or right edge depending on align.
        /// </summary>
        public static void Prompts(float x, float y, float height, TextAnchor align, params string[] pairs)
        {
            float s = Scale;
            float h = height * s;
            GUIStyle keyStyle = Heading(height * 0.62f);
            GUIStyle labelStyle = Body(height * 0.72f, TextAnchor.MiddleLeft);
            float pad = 7f * s, gapAfterKey = 8f * s, gapBetween = 20f * s;

            // measure everything first so the row can be centred or right-aligned
            float total = 0f;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (i > 0) total += gapBetween;
                total += KeyWidth(pairs[i], keyStyle, h, pad) + gapAfterKey + Width(pairs[i + 1], labelStyle);
            }

            float cx = IsCentre(align) ? x - total / 2f : IsRight(align) ? x - total : x;

            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (i > 0) cx += gapBetween;
                float kw = KeyWidth(pairs[i], keyStyle, h, pad);
                Rect key = new Rect(cx, y, kw, h);
                Rounded(key, new Color(0f, 0f, 0f, 0.45f));
                RoundedOutline(key, new Color(1f, 1f, 1f, 0.75f));
                Text(key, pairs[i], keyStyle, White, 0f);
                cx += kw + gapAfterKey;
                float lw = Width(pairs[i + 1], labelStyle);
                Text(new Rect(cx, y, lw + 4f, h), pairs[i + 1], labelStyle, White, 0.08f);
                cx += lw;
            }
        }

        private static float KeyWidth(string key, GUIStyle style, float h, float pad) => Mathf.Max(h, Width(key, style) + pad * 2f);
        private static bool IsCentre(TextAnchor a) => a == TextAnchor.MiddleCenter || a == TextAnchor.UpperCenter || a == TextAnchor.LowerCenter;
        private static bool IsRight(TextAnchor a) => a == TextAnchor.MiddleRight || a == TextAnchor.UpperRight || a == TextAnchor.LowerRight;

        // ---------------- holographic text ----------------

        /// <summary>
        /// See-through "hologram" text, like R.E.P.O.'s stats: soft glow, a slight red/cyan colour split
        /// at the edges, no hard outline, and a gentle flicker. seed keeps different rows flickering differently.
        /// </summary>
        public static void HoloText(Rect rect, string text, GUIStyle style, Color color, float seed = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale;
            float flicker = Flicker(seed);
            Color old = style.normal.textColor;

            // soft glow
            style.normal.textColor = new Color(color.r, color.g, color.b, 0.09f * color.a * flicker);
            float radius = Mathf.Max(2f, style.fontSize * 0.1f);
            foreach (Vector2 d in Ring)
                GUI.Label(new Rect(rect.x + d.x * radius, rect.y + d.y * radius, rect.width, rect.height), text, style);

            // colour split: a red ghost to the right, a cyan ghost to the left
            float split = Mathf.Max(1f, 2f * s);
            style.normal.textColor = new Color(1f, 0.25f, 0.3f, 0.28f * color.a * flicker);
            GUI.Label(new Rect(rect.x + split, rect.y, rect.width, rect.height), text, style);
            style.normal.textColor = new Color(0.25f, 0.95f, 1f, 0.28f * color.a * flicker);
            GUI.Label(new Rect(rect.x - split, rect.y, rect.width, rect.height), text, style);

            // the text itself, see-through
            style.normal.textColor = new Color(color.r, color.g, color.b, HoloAlpha * color.a * flicker);
            GUI.Label(rect, text, style);
            style.normal.textColor = old;
        }

        /// <summary>How solid holographic elements are (1 = fully opaque).</summary>
        public const float HoloAlpha = 0.72f;

        /// <summary>A gentle brightness wobble with the odd quick dip, like an unstable projection.</summary>
        public static float Flicker(float seed)
        {
            float t = Time.unscaledTime;
            float wobble = 0.92f + 0.08f * Mathf.PerlinNoise(t * 3f, seed * 7.3f);
            float dip = Mathf.PerlinNoise(t * 11f, seed * 3.1f + 50f) > 0.8f ? 0.75f : 1f;
            return wobble * dip;
        }

        /// <summary>Thin dark lines drifting down over a rect, for the hologram look.</summary>
        public static void Scanlines(Rect r, float alpha = 0.16f)
        {
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale;
            float spacing = Mathf.Max(3f, 4f * s), thickness = Mathf.Max(1f, s);
            float offset = (Time.unscaledTime * 12f * s) % spacing;
            for (float y = r.y + offset; y < r.yMax; y += spacing)
                Fill(new Rect(r.x, y, r.width, thickness), new Color(0f, 0f, 0f, alpha));
        }

        // ---------------- top-left stats (R.E.P.O. style) ----------------

        public enum Icon { None, Health, Battery }

        /// <summary>
        /// One stat row in the top-left corner: an icon, a big number and a small "/max".
        /// row 0 is the top row (health), row 1 below it (flashlight battery), and so on.
        /// fill (0..1) is only used by the battery icon; shake jolts the row (pixels at 1080p).
        /// Returns the rect of the row, for extra labels next to it.
        /// </summary>
        public static Rect Stat(int row, Icon icon, int value, int max, Color color, float fill = 1f, float shake = 0f)
        {
            float s = Scale;
            float x = 26f * s, y = (18f + row * 62f) * s, h = 58f * s;
            if (shake > 0f) { x += Random.Range(-shake, shake) * s; y += Random.Range(-shake, shake) * s; }

            float seed = row + 1f;
            Color iconColor = new Color(color.r, color.g, color.b, color.a * HoloAlpha * Flicker(seed));

            float iconSize = 30f * s;
            Rect iconRect = new Rect(x, y + (h - iconSize) / 2f + 2f * s, iconSize, iconSize);
            if (icon == Icon.Health) DrawPlus(iconRect, iconColor);
            else if (icon == Icon.Battery) DrawBattery(iconRect, iconColor, fill);

            float nx = x + (icon == Icon.None ? 0f : iconSize + 10f * s);
            GUIStyle numberStyle = Heading(58f, TextAnchor.MiddleLeft);
            string number = value.ToString();
            float nw = Width(number, numberStyle);
            HoloText(new Rect(nx, y, nw + 6f * s, h), number, numberStyle, color, seed);

            // the "/max" sits a little lower, like a subscript
            GUIStyle maxStyle = Heading(28f, TextAnchor.MiddleLeft);
            string maxText = "/" + max;
            float mw = Width(maxText, maxStyle);
            Color dim = new Color(color.r, color.g, color.b, color.a * 0.6f);
            HoloText(new Rect(nx + nw + 6f * s, y + 9f * s, mw + 4f * s, h), maxText, maxStyle, dim, seed);

            Rect rowRect = new Rect(x, y, nx + nw + 6f * s + mw - x, h);
            Scanlines(Grow(rowRect, 4f * s));
            return rowRect;
        }

        private static void DrawPlus(Rect r, Color color)
        {
            float t = r.width * 0.32f;
            Rect bar1 = new Rect(r.x, r.center.y - t / 2f, r.width, t);
            Rect bar2 = new Rect(r.center.x - t / 2f, r.y, t, r.height);
            Glow(bar1, color);
            Glow(bar2, color);
            Fill(bar1, color);
            Fill(bar2, color);
        }

        private static void DrawBattery(Rect r, Color color, float fill)
        {
            float s = Scale;
            Rect body = new Rect(r.x, r.y + r.height * 0.2f, r.width * 0.88f, r.height * 0.6f);
            Rect nub = new Rect(body.xMax, body.center.y - body.height * 0.2f, r.width * 0.12f, body.height * 0.4f);
            float t = Mathf.Max(2f, 3f * s);
            Glow(body, color);
            Border(body, color, t);
            Fill(nub, color);
            Rect inner = Inset(body, t + 2f * s);
            Fill(new Rect(inner.x, inner.y, inner.width * Mathf.Clamp01(fill), inner.height), color);
        }

        /// <summary>A soft halo behind a shape, in its own colour.</summary>
        private static void Glow(Rect r, Color color)
        {
            Rounded(Grow(r, 5f * Scale), new Color(color.r, color.g, color.b, 0.12f * color.a));
            Rounded(Grow(r, 2.5f * Scale), new Color(color.r, color.g, color.b, 0.12f * color.a));
        }

        // ---------------- panels, slots, bars ----------------

        /// <summary>A dark see-through rounded box, for text that needs something behind it.</summary>
        public static void Panel(Rect r) => Rounded(r, PanelColor);

        /// <summary>An inventory slot: dark and see-through; the selected one is lighter with a white outline.</summary>
        public static void Slot(Rect r, bool selected)
        {
            Rounded(r, selected ? new Color(0.25f, 0.25f, 0.25f, 0.6f) : new Color(0.03f, 0.03f, 0.04f, 0.5f));
            RoundedOutline(r, selected ? new Color(1f, 1f, 1f, 0.9f) : new Color(1f, 1f, 1f, 0.12f));
        }

        /// <summary>A slim rounded progress bar (0..1) with a glowing fill.</summary>
        public static void Bar(Rect r, float fill, Color color)
        {
            Rounded(r, new Color(0f, 0f, 0f, 0.55f));
            Rect inner = Inset(r, Mathf.Max(1f, 2f * Scale));
            float f = Mathf.Clamp01(fill);
            if (f <= 0f) return;
            Rect filled = new Rect(inner.x, inner.y, Mathf.Max(inner.height, inner.width * f), inner.height);
            Glow(filled, color);
            Rounded(filled, color);
        }

        /// <summary>A plain coloured rectangle.</summary>
        public static void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = old * c; // multiply, so a fade set by the caller still applies
            GUI.DrawTexture(r, WhiteTexture);
            GUI.color = old;
        }

        public static void Border(Rect r, Color c, float t)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        public static Rect Inset(Rect r, float by) => new Rect(r.x + by, r.y + by, r.width - by * 2f, r.height - by * 2f);
        public static Rect Grow(Rect r, float by) => Inset(r, -by);

        /// <summary>A filled rectangle with rounded corners.</summary>
        public static void Rounded(Rect r, Color c) => DrawSliced(r, RoundedTexture, c);

        /// <summary>Just the rounded outline.</summary>
        public static void RoundedOutline(Rect r, Color c) => DrawSliced(r, RoundedOutlineTexture, c);

        private static GUIStyle _sliced;

        private static void DrawSliced(Rect r, Texture2D texture, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_sliced == null) _sliced = new GUIStyle { border = new RectOffset(CornerPixels, CornerPixels, CornerPixels, CornerPixels) };
            _sliced.normal.background = texture;

            Color old = GUI.color;
            GUI.color = old * c;
            // 9-sliced so the corners stay round at any size; very small rects just stretch
            if (Mathf.Min(r.width, r.height) < CornerPixels * 2f) GUI.DrawTexture(r, texture, ScaleMode.StretchToFill);
            else _sliced.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        // ---------------- generated textures ----------------

        private const int CornerPixels = 8;
        private static Texture2D _white, _rounded, _roundedOutline;

        public static Texture2D WhiteTexture
        {
            get
            {
                if (_white != null) return _white;
                _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
                return _white;
            }
        }

        private static Texture2D RoundedTexture => _rounded != null ? _rounded : _rounded = MakeRounded(Color.white, false);
        private static Texture2D RoundedOutlineTexture => _roundedOutline != null ? _roundedOutline : _roundedOutline = MakeRounded(Color.white, true);

        /// <summary>A small anti-aliased rounded rectangle (filled or outline), drawn 9-sliced so corners stay round at any size.</summary>
        private static Texture2D MakeRounded(Color color, bool outline)
        {
            const int size = CornerPixels * 2 + 4;
            const float radius = CornerPixels;
            const float thickness = 1.6f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // signed distance to the rounded rect's edge (negative = inside)
                float qx = Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius);
                float qy = Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                float a = Mathf.Clamp01(0.5f - outside);                                   // filled shape, soft edge
                if (outline) a = Mathf.Min(a, Mathf.Clamp01(outside + thickness + 0.5f));  // keep only the rim
                pixels[y * size + x] = new Color(color.r, color.g, color.b, color.a * a);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
