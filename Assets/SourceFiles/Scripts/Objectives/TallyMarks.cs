using UnityEngine;

namespace DonkaPhiPisa.Objectives
{
    /// <summary>
    /// Hand-carved tally marks, generated at runtime (no art needed). Each mark is a thick gouge with a dark
    /// groove down the middle, a couple of faint extra scratches beside it, chipped burrs at the ends and a nick.
    /// White texture: tint it with GUI.color (bright = done, faint = still to do).
    /// </summary>
    public static class TallyMarks
    {
        public const int Width = 28, Height = 72;
        private const int Variants = 5;
        private static Texture2D[] _marks;

        /// <summary>A mark (a few slightly different ones so a row doesn't look copy-pasted).</summary>
        public static Texture2D Get(int index)
        {
            if (_marks == null || _marks[0] == null)
            {
                _marks = new Texture2D[Variants];
                for (int i = 0; i < Variants; i++) _marks[i] = Make(1234 + i * 97);
            }
            return _marks[((index % Variants) + Variants) % Variants];
        }

        /// <summary>Draws the tally for <paramref name="total"/> orders with <paramref name="done"/> finished, right-aligned at (right, top).
        /// Every fifth mark is the classic slash across the four before it.</summary>
        public static void Draw(float right, float top, float markHeight, int total, int done, Color doneColor, Color todoColor)
        {
            if (total <= 0 || Event.current.type != EventType.Repaint) return;
            float h = markHeight, w = h * Width / Height;
            float step = w * 0.78f;            // marks overlap a little, like real scratches
            float groupGap = w * 0.9f;

            // lay out from the left, then shift so the whole row ends at `right`
            int groups = (total - 1) / 5 + 1;
            int lastGroupUprights = Mathf.Min(4, total - (groups - 1) * 5);
            float groupWidth = step * 3 + w;
            float rowWidth = (groups - 1) * (groupWidth + groupGap) + (lastGroupUprights - 1) * step + w;
            float x0 = right - rowWidth;

            Color old = GUI.color;
            for (int i = 0; i < total; i++)
            {
                int g = i / 5, k = i % 5;
                float gx = x0 + g * (groupWidth + groupGap);
                GUI.color = old * (i < done ? doneColor : todoColor);
                if (k < 4)
                {
                    GUI.DrawTexture(new Rect(gx + k * step, top, w, h), Get(i));
                }
                else
                {
                    // the fifth: a long scratch diagonally across the four
                    Matrix4x4 m = GUI.matrix;
                    float cx = gx + groupWidth / 2f, cy = top + h / 2f;
                    float len = h * 1.35f;
                    GUIUtility.RotateAroundPivot(62f, new Vector2(cx, cy));
                    GUI.DrawTexture(new Rect(cx - w / 2f, cy - len / 2f, w, len), Get(i));
                    GUI.matrix = m;
                }
            }
            GUI.color = old;
        }

        /// <summary>Draws one carved mark into a new white texture; the seed varies its bend, scratches, nick and burrs.</summary>
        private static Texture2D Make(int seed)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "Tally mark (generated)",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };

            // the gouge: top -> a bent middle -> bottom
            float cx = Width / 2f;
            Vector2 a = new Vector2(cx + R(-2.5f, 2.5f), 5f);
            Vector2 b = new Vector2(cx + R(-2.5f, 2.5f), Height - 5f);
            Vector2 mid = (a + b) / 2f + new Vector2(R(-1.8f, 1.8f), R(-4f, 4f));
            const float radius = 3.1f;

            // faint extra passes beside it, a nick, and chipped burrs at both ends
            Vector2 s1a = a + new Vector2(-2.2f, R(2f, 5f)), s1b = b + new Vector2(-1.8f, -R(1f, 4f));
            Vector2 s2a = a + new Vector2(2.4f, R(5f, 9f)), s2b = b + new Vector2(2.0f, -R(5f, 9f));
            float nt = R(0.3f, 0.6f);
            Vector2 nick = Vector2.Lerp(a, b, nt) + new Vector2(1.5f, 0f);
            Vector2 nickEnd = nick + new Vector2(R(3.5f, 5f), R(-2.5f, -1f));
            Vector2[] burrs =
            {
                a, a + new Vector2(-3f, -2.2f), a, a + new Vector2(2.6f, -2.6f),
                b, b + new Vector2(-3f, 2f), b, b + new Vector2(2.2f, 2.8f),
            };

            var px = new Color32[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                // texture rows go bottom-up; flip so `a` is at the top on screen
                Vector2 p = new Vector2(x + 0.5f, Height - y - 0.5f);

                float d = Mathf.Min(SegDist(p, a, mid), SegDist(p, mid, b));
                float main = Mathf.Clamp01(radius - d + 0.5f);
                // narrower towards the tips, like a blade digging in then lifting off
                float along = Mathf.InverseLerp(a.y, b.y, p.y);
                main *= Mathf.Lerp(0.55f, 1f, Mathf.Sin(Mathf.Clamp01(along) * Mathf.PI) * 1.4f);

                float groove = Mathf.Clamp01(0.9f - d) * main;         // dark centre line
                float extra = Mathf.Max(Line(p, s1a, s1b, 0.6f), Line(p, s2a, s2b, 0.45f)) * 0.55f;
                extra = Mathf.Max(extra, Line(p, nick, nickEnd, 0.55f) * 0.6f);
                for (int i = 0; i < burrs.Length; i += 2) extra = Mathf.Max(extra, Line(p, burrs[i], burrs[i + 1], 0.55f) * 0.6f);

                float alpha = Mathf.Max(main, extra);
                float shade = Mathf.Lerp(1f, 0.18f, groove * 0.9f);
                byte v = (byte)(shade * 255f);
                px[y * Width + x] = new Color32(v, v, v, (byte)(Mathf.Clamp01(alpha) * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static float Line(Vector2 p, Vector2 a, Vector2 b, float radius) => Mathf.Clamp01(radius - SegDist(p, a, b) + 0.5f);

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
