using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The shared look for every on-screen HUD (issues #44 and #41): rugged, "lost in the woods at night",
    /// matching the menus (MenuTheme).
    ///  - Fonts: Rubik Dirt (headings, numbers, warnings) and Special Elite typewriter (everything else).
    ///  - Colours: bone text, moss for good / selected, amber for warnings, rust for danger.
    ///  - Weathered wood boards, carved wooden slots and wooden keycaps (the wood comes from MenuTheme).
    ///  - Text gets a drop shadow so it stays readable over a bright flashlight beam.
    /// Call these only from OnGUI. Sizes are in pixels at 1080p and scale with the screen.
    ///
    /// Use it in a HUD like:
    ///   HudTheme.Panel(rect);
    ///   HudTheme.Text(rect, "Hello", HudTheme.Body(20), HudTheme.White);
    ///   HudTheme.Prompts(x, y, 28, TextAnchor.MiddleCenter, "E", "Pick up Flashlight");
    /// </summary>
    public static class HudTheme
    {
        // ---------------- palette ----------------

        /// <summary>Bone: the main text colour.</summary>
        public static readonly Color White = new Color(0.93f, 0.89f, 0.78f);
        public static readonly Color WhiteDim = new Color(0.93f, 0.89f, 0.78f, 0.62f);
        /// <summary>Moss: good, selected, passed. Sky blue in the red-green colorblind palette.</summary>
        public static Color Green => Current.good;
        /// <summary>Amber: warnings, the beer in the cup, a dimming battery.</summary>
        public static Color Yellow => Current.warning;
        /// <summary>Burnt orange: the frat brother's commands.</summary>
        public static Color Orange => Current.command;
        /// <summary>Rust: danger, failed, critical.</summary>
        public static Color Red => Current.bad;

        // Green / Yellow / Orange / Red carry meaning (passed vs failed, last strike, low battery), so they follow
        // GameSettings.Colorblind. The colorblind palettes were picked by simulating each kind of colour blindness
        // (Machado et al. 2009) and keeping every pair at least ~19 CIELAB units apart; the standard palette drops
        // to 11 (warning vs command) and 16-18 (good vs bad) for red-green colour blindness.
        private struct Palette
        {
            public Color good, warning, command, bad;
        }

        private static readonly Palette Standard = new Palette
        {
            good = new Color(0.55f, 0.7f, 0.37f),
            warning = new Color(0.92f, 0.68f, 0.28f),
            command = new Color(0.9f, 0.48f, 0.2f),
            bad = new Color(0.82f, 0.25f, 0.18f),
        };

        /// <summary>Protanopia / deuteranopia: blue for good, so good and bad never rely on red vs green.</summary>
        private static readonly Palette RedGreenSafe = new Palette
        {
            good = new Color(0.3f, 0.62f, 0.95f),
            warning = new Color(0.96f, 0.9f, 0.35f),
            command = new Color(0.95f, 0.55f, 0.15f),
            bad = new Color(0.8f, 0.3f, 0.05f),
        };

        /// <summary>Tritanopia: teal for good and a deeper red for bad, away from the yellows.</summary>
        private static readonly Palette BlueYellowSafe = new Palette
        {
            good = new Color(0.25f, 0.75f, 0.7f),
            warning = new Color(0.98f, 0.7f, 0.4f),
            command = new Color(0.95f, 0.55f, 0.15f),
            bad = new Color(0.86f, 0.16f, 0.2f),
        };

        private static Palette Current
        {
            get
            {
                switch (GameSettings.Colorblind)
                {
                    case ColorblindMode.Protanopia:
                    case ColorblindMode.Deuteranopia: return RedGreenSafe;
                    case ColorblindMode.Tritanopia: return BlueYellowSafe;
                    default: return Standard;
                }
            }
        }
        /// <summary>Dark bark: board colour.</summary>
        public static readonly Color PanelColor = new Color(0.19f, 0.14f, 0.1f, 0.9f);
        public static readonly Color Outline = new Color(0f, 0f, 0f, 0.8f);

        /// <summary>1 at 1080p; multiply pixel sizes by this.</summary>
        public static float Scale => Screen.height / 1080f;

        // ---------------- fonts and styles ----------------

        private static readonly Dictionary<(Font, int, TextAnchor), GUIStyle> Styles = new Dictionary<(Font, int, TextAnchor), GUIStyle>();

        public static Font HeadingFont => MenuTheme.TitleFont;
        public static Font BodyFont => MenuTheme.TextFont;

        /// <summary>Distressed Rubik Dirt: numbers, titles, warnings. size = pixels at 1080p.</summary>
        public static GUIStyle Heading(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(HeadingFont, size, anchor);

        /// <summary>Worn typewriter Special Elite: prompts, names, hints. size = pixels at 1080p.</summary>
        public static GUIStyle Body(float size, TextAnchor anchor = TextAnchor.MiddleCenter) => Get(BodyFont, size * 0.85f, anchor); // it runs large

        /// <summary>A cached label style for this font, scaled size and alignment, made the first time it's asked for.</summary>
        private static GUIStyle Get(Font font, float size, TextAnchor anchor)
        {
            int px = Mathf.Max(8, Mathf.RoundToInt(size * Scale));
            var key = (font, px, anchor);
            if (Styles.TryGetValue(key, out GUIStyle style)) return style;

            style = new GUIStyle(GUI.skin.label) { font = font, fontSize = px, alignment = anchor, richText = true, wordWrap = false, clipping = TextClipping.Overflow };
            // HUD text isn't clickable: with the cursor over it, the hover state's own colour was used for both the
            // shadow and the text (a doubled "echo"). Share one state so it always draws the colour asked for.
            style.hover = style.active = style.focused = style.normal;
            Styles[key] = style;
            return style;
        }

        // ---------------- text ----------------

        /// <summary>Text with a soft drop shadow. (glow is accepted for older callers and ignored.)</summary>
        public static void Text(Rect rect, string text, GUIStyle style, Color color, float glow = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            float o = Mathf.Max(1f, 2f * Scale);
            Color old = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.85f * color.a);
            GUI.Label(new Rect(rect.x + o, rect.y + o, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
            style.normal.textColor = old;
        }

        public static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

        /// <summary>
        /// A row of key hints like  [E] Pick up   [G] Drop , drawn as little wooden keycaps.
        /// pairs = key, label, key, label... x is the left edge, centre or right edge depending on align.
        /// </summary>
        public static void Prompts(float x, float y, float height, TextAnchor align, params string[] pairs)
        {
            float s = Scale;
            float h = height * s;
            GUIStyle labelStyle = Body(height * 0.66f, TextAnchor.MiddleLeft);
            float gapAfterKey = 8f * s, gapBetween = 22f * s;

            // measure everything first so the row can be centred or right-aligned
            float total = 0f;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (i > 0) total += gapBetween;
                total += KeycapWidth(pairs[i], height) + gapAfterKey + Width(pairs[i + 1], labelStyle);
            }

            float cx = IsCentre(align) ? x - total / 2f : IsRight(align) ? x - total : x;

            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (i > 0) cx += gapBetween;
                float kw = KeycapWidth(pairs[i], height);
                Keycap(new Rect(cx, y, kw, h), pairs[i], height);
                cx += kw + gapAfterKey;
                float lw = Width(pairs[i + 1], labelStyle);
                Text(new Rect(cx, y, lw + 4f, h), pairs[i + 1], labelStyle, White);
                cx += lw;
            }
        }

        /// <summary>How wide a keycap for this key is, in screen pixels (height in pixels at 1080p).</summary>
        public static float KeycapWidth(string key, float height)
        {
            float h = height * Scale;
            return Mathf.Max(h, Width(key, Heading(height * 0.55f)) + 16f * Scale);
        }

        /// <summary>A small worn wooden key with the key's name on it (height in pixels at 1080p).</summary>
        public static void Keycap(Rect r, string key, float height)
        {
            Wood(r, new Color(0.45f, 0.35f, 0.24f, 0.95f));
            Border(r, new Color(0f, 0f, 0f, 0.75f), Mathf.Max(1f, 2f * Scale));
            Fill(new Rect(r.x + 2f * Scale, r.y + 2f * Scale, r.width - 4f * Scale, Mathf.Max(1f, 1.5f * Scale)), new Color(1f, 0.95f, 0.85f, 0.2f)); // worn top edge
            Text(r, key, Heading(height * 0.55f), White);
        }

        private static bool IsCentre(TextAnchor a) => a == TextAnchor.MiddleCenter || a == TextAnchor.UpperCenter || a == TextAnchor.LowerCenter;
        private static bool IsRight(TextAnchor a) => a == TextAnchor.MiddleRight || a == TextAnchor.UpperRight || a == TextAnchor.LowerRight;

        // ---------------- boards, slots, bars ----------------

        /// <summary>A dark weathered-wood board to put text on.</summary>
        public static void Panel(Rect r)
        {
            Wood(r, PanelColor);
            Border(r, Outline, Mathf.Max(1f, 2f * Scale));
            Border(Inset(r, 2f * Scale), new Color(White.r, White.g, White.b, 0.12f), Mathf.Max(1f, Scale));
        }

        /// <summary>
        /// A carved wooden inventory box: a dark recessed centre inside a lighter wooden rim.
        /// The selected one is lighter wood, framed in moss green and nudged up a little.
        /// </summary>
        /// <summary>How solid inventory slots are (0 = invisible, 1 = solid wood).</summary>
        public static float SlotAlpha = 0.1f;
        public static float SlotSelectedAlpha = 0.2f;

        /// <summary>Draws one inventory slot (see above): see-through wood with a carved centre; the selected one is raised and
        /// framed in <see cref="Green"/>.</summary>
        public static void Slot(Rect r, bool selected)
        {
            float s = Scale;
            if (selected) r.y -= 4f * s;

            // see-through, like the flashlight gauge: the world shows through; the selected one is a bit more solid
            float rimAlpha = selected ? SlotSelectedAlpha : SlotAlpha;
            float wellAlpha = rimAlpha * 0.85f;

            // rim
            Wood(r, selected ? new Color(0.5f, 0.39f, 0.26f, rimAlpha) : new Color(0.33f, 0.25f, 0.17f, rimAlpha));
            Border(r, new Color(0f, 0f, 0f, 0.5f), Mathf.Max(1f, 2f * s));
            // recessed centre, shadowed along its top edge like it's carved in
            Rect well = Inset(r, 6f * s);
            Wood(well, selected ? new Color(0.24f, 0.18f, 0.12f, wellAlpha) : new Color(0.14f, 0.1f, 0.07f, wellAlpha));
            Fill(new Rect(well.x, well.y, well.width, Mathf.Max(2f, 3f * s)), new Color(0f, 0f, 0f, 0.3f));
            Fill(new Rect(well.x, well.yMax - Mathf.Max(1f, s), well.width, Mathf.Max(1f, s)), new Color(1f, 0.95f, 0.85f, 0.1f));
            if (selected) Border(Grow(r, 2f * s), Green, Mathf.Max(2f, 3f * s));
        }

        /// <summary>A progress bar (0..1): a dark groove with a grainy coloured fill.</summary>
        public static void Bar(Rect r, float fill, Color color)
        {
            Fill(r, new Color(0f, 0f, 0f, 0.65f));
            Rect inner = Inset(r, Mathf.Max(1f, 1.5f * Scale));
            Rect filled = new Rect(inner.x, inner.y, inner.width * Mathf.Clamp01(fill), inner.height);
            if (filled.width > 0f)
            {
                Fill(filled, color);
                // a darker, see-through layer of grain over the colour so it doesn't look flat
                Wood(filled, new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, 0.45f));
            }
            Border(r, Outline, Mathf.Max(1f, 1.5f * Scale));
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

        /// <summary>A filled block (kept for older callers; boards are square-cut wood now).</summary>
        public static void Rounded(Rect r, Color c) => Fill(r, c);

        /// <summary>An outline (kept for older callers).</summary>
        public static void RoundedOutline(Rect r, Color c) => Border(r, c, Mathf.Max(2f, 2.5f * Scale));

        public static Rect Inset(Rect r, float by) => new Rect(r.x + by, r.y + by, r.width - by * 2f, r.height - by * 2f);
        public static Rect Grow(Rect r, float by) => Inset(r, -by);

        /// <summary>Weathered planks tinted by `tint`, tiled (not stretched) so the grain looks the same at any size.</summary>
        public static void Wood(Rect r, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            Texture2D wood = MenuTheme.WoodTexture;
            float texScale = 1.4f * Scale; // screen pixels per texture pixel
            Rect uv = new Rect(r.x / (wood.width * texScale), 0f, r.width / (wood.width * texScale), r.height / (wood.height * texScale));
            Color old = GUI.color;
            GUI.color = old * tint;
            GUI.DrawTextureWithTexCoords(r, wood, uv, true);
            GUI.color = old;
        }

        /// <summary>A filled circle (soft edge) inside r.</summary>
        public static void Disc(Rect r, Color c) => DrawRound(r, DiscTexture, c);

        /// <summary>A thin circular outline inside r.</summary>
        public static void Ring(Rect r, Color c) => DrawRound(r, RingTexture, c);

        private static void DrawRound(Rect r, Texture2D texture, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = old * c;
            GUI.DrawTexture(r, texture, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        private static Texture2D _disc, _ring;
        private static Texture2D DiscTexture => _disc != null ? _disc : _disc = MakeCircle(1f);
        private static Texture2D RingTexture => _ring != null ? _ring : _ring = MakeCircle(0.06f);

        /// <summary>A white anti-aliased circle; thickness is a fraction of the radius (1 = filled).</summary>
        private static Texture2D MakeCircle(float thickness)
        {
            const int size = 128;
            float outer = size / 2f - 1f, inner = outer * (1f - thickness);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                float a = Mathf.Clamp01(outer - d + 0.5f);
                if (thickness < 1f) a *= Mathf.Clamp01(d - inner + 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D _white;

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
    }
}
