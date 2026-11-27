using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Random = System.Random;

namespace DonkaPhiPisa.Props.EditorTools
{
    /// <summary>
    /// The frat's letters (Donka Phi Pisa) as spray paint, for anything the brothers tagged: the letters are read straight
    /// off the paddle art (the Delta with ears, the Phi, the two-bar leaning Pi), given a soft overspray halo, and paint
    /// drips that run down from the bottom of the letters and end in round drops.
    /// Returns the pixels (rows bottom-up, ready for Texture2D.SetPixels32): paint colour, alpha = how much paint.
    /// </summary>
    public static class FratSprayPaint
    {
        /// <summary>The paddle art the letters are traced from.</summary>
        public const string PaddleArtPath = "Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png";

        public static readonly Color Maroon = new Color(0.55f, 0.06f, 0.07f);

        /// <param name="w">Texture width.</param>
        /// <param name="h">Texture height.</param>
        /// <param name="pad">Empty space around the letters, in pixels.</param>
        /// <param name="dripRoom">Space under the letters for the drips, in pixels.</param>
        /// <param name="drips">How many drips.</param>
        /// <param name="seed">Which drips (the same seed always gives the same paint job).</param>
        public static Color32[] Pixels(int w, int h, int pad, int dripRoom, int drips, int seed, Color paint)
        {
            float[] ink = Letters(w, h, pad, dripRoom);
            ink = BoxBlur(ink, w, h, 2); // soften the paddle art's small, stepped edges
            float[] halo = BoxBlur(BoxBlur(ink, w, h, 6), w, h, 6);
            var alpha = new float[w * h];
            for (int i = 0; i < alpha.Length; i++)
                alpha[i] = Mathf.Max(Mathf.Clamp01((ink[i] - 0.42f) / 0.16f), Mathf.Clamp01(halo[i] * 1.6f) * 0.35f);

            // drips: start on the bottom edge of a letter, run straight down, thin out, and end in a round drop
            var edges = new List<Vector2Int>();
            for (int y = 0; y < h - 1; y++)
            for (int x = 0; x < w; x += 2)
                if (ink[y * w + x] > 0.5f && ink[(y + 1) * w + x] < 0.5f) edges.Add(new Vector2Int(x, y));
            var rng = new Random(seed);
            float scale = h / 384f; // drip sizes were tuned on a 384-pixel-tall texture
            for (int i = 0; i < drips && edges.Count > 0; i++)
            {
                Vector2Int e = edges[rng.Next(edges.Count)];
                float len = (18f + (float)rng.NextDouble() * 70f) * scale, dw = (2.5f + (float)rng.NextDouble() * 3.5f) * scale, bead = dw * 1.35f;
                int xa = Mathf.Max(0, Mathf.FloorToInt(e.x - bead - 2)), xb = Mathf.Min(w - 1, Mathf.CeilToInt(e.x + bead + 2));
                int ya = Mathf.Max(0, e.y - 2), yb = Mathf.Min(h - 1, Mathf.CeilToInt(e.y + len + bead + 2));
                for (int y = ya; y <= yb; y++)
                for (int x = xa; x <= xb; x++)
                {
                    float below = y - e.y, dx = Mathf.Abs(x - e.x);
                    float stem = below <= len ? Mathf.Clamp01((dw * (1f - Mathf.Clamp01(below / len) * 0.45f) - dx) / 1.2f) : 0f;
                    float drop = Mathf.Clamp01((bead - Mathf.Sqrt(dx * dx + (below - len) * (below - len))) / 1.2f);
                    int k = y * w + x;
                    alpha[k] = Mathf.Max(alpha[k], Mathf.Max(stem, drop));
                }
            }

            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[(h - 1 - y) * w + x] = new Color(paint.r, paint.g, paint.b, Mathf.Clamp01(alpha[y * w + x]) * 0.95f);
            return px;
        }

        /// <summary>
        /// How much letter ink covers each pixel of a w x h image (rows going down): the maroon letters cut out of the
        /// paddle art (the wood and the letters' drop shadow are left out), scaled to fit, with room under them for drips.
        /// </summary>
        public static float[] Letters(int w, int h, int pad, int dripRoom)
        {
            var ink = new float[w * h];
            if (!File.Exists(PaddleArtPath))
            {
                Debug.LogWarning($"[Spray] {PaddleArtPath} is missing, so there are no letters to spray.");
                return ink;
            }
            var art = new Texture2D(2, 2);
            art.LoadImage(File.ReadAllBytes(PaddleArtPath));
            int sw = art.width, sh = art.height;
            Color32[] src = art.GetPixels32();
            Object.DestroyImmediate(art);
            float Cover(int x, int y) // x, y in image coordinates (y going down)
            {
                x = Mathf.Clamp(x, 0, sw - 1); y = Mathf.Clamp(y, 0, sh - 1);
                Color32 c = src[(sh - 1 - y) * sw + x];
                if (c.a < 128 || c.r < 77) return 0f;
                return Mathf.Clamp01((56f - c.g) / 30f); // the ink is deep maroon (green ~22); wood and shadow are far greener
            }
            // the three letters sit in this box on the 800 x 284 paddle art
            float x0 = 300f * sw / 800f, x1 = 642f * sw / 800f, y0 = 74f * sh / 284f, y1 = 182f * sh / 284f;
            float scale = Mathf.Min((w - 2f * pad) / (x1 - x0), (h - pad - dripRoom) / (y1 - y0));
            float ox = (w - (x1 - x0) * scale) * 0.5f, oy = pad;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x0 + (x + 0.5f - ox) / scale, v = y0 + (y + 0.5f - oy) / scale;
                if (u < x0 || u > x1 || v < y0 || v > y1) continue;
                int iu = Mathf.FloorToInt(u), iv = Mathf.FloorToInt(v);
                float fu = u - iu, fv = v - iv;
                ink[y * w + x] = Mathf.Lerp(Mathf.Lerp(Cover(iu, iv), Cover(iu + 1, iv), fu), Mathf.Lerp(Cover(iu, iv + 1), Cover(iu + 1, iv + 1), fu), fv);
            }
            return ink;
        }

        /// <summary>A separable box blur of radius r (edges clamped).</summary>
        public static float[] BoxBlur(float[] a, int w, int h, int r)
        {
            var tmp = new float[a.Length];
            var outp = new float[a.Length];
            float n = 2 * r + 1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += a[y * w + Mathf.Clamp(x + k, 0, w - 1)];
                tmp[y * w + x] = sum / n;
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += tmp[Mathf.Clamp(y + k, 0, h - 1) * w + x];
                outp[y * w + x] = sum / n;
            }
            return outp;
        }
    }
}
