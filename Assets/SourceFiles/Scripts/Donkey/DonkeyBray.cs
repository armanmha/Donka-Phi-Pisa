using UnityEngine;

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// A donkey's bray ("hee-haw"), made in code so the donkeys need no sound file. Each bray is a few breaths: a
    /// squeaky, breathy "hee" (breathing in) and a loud, buzzy, falling "haw" (breathing out). A few versions are made
    /// once and reused, so the herd doesn't sound like one recording. The nervous one (the Rake's near) is quicker,
    /// higher and shorter. A real recording can be used instead: RidableDonkey's Bray Sound.
    /// (The Were-Donkey's roar in StoneAltar.Ritual is the same idea, pitched down and torn up.)
    /// </summary>
    public static class DonkeyBray
    {
        private const int Rate = 44100;
        private static AudioClip[] _calm, _nervous;

        /// <summary>One of the bray versions, at random.</summary>
        public static AudioClip Get(bool nervous)
        {
            AudioClip[] set = nervous ? _nervous : _calm;
            if (set == null || set.Length == 0 || set[0] == null)
            {
                set = new AudioClip[3];
                for (int i = 0; i < set.Length; i++) set[i] = Make(nervous, 17 + i * 31 + (nervous ? 1000 : 0));
                if (nervous) _nervous = set; else _calm = set;
            }
            return set[Random.Range(0, set.Length)];
        }

        /// <summary>
        /// Synthesises one bray clip: a few hee-haw breaths, each a bit weaker and lower. The seed picks the lengths and pitch,
        /// so the same seed always sounds the same.
        /// </summary>
        private static AudioClip Make(bool nervous, int seed)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            int breaths = nervous ? rng.Next(2, 4) : rng.Next(3, 5);
            float heeLength = nervous ? R(0.14f, 0.2f) : R(0.24f, 0.32f);
            float hawLength = nervous ? R(0.2f, 0.28f) : R(0.38f, 0.5f);
            float gap = 0.03f;
            float pitch = nervous ? R(1.15f, 1.3f) : R(0.92f, 1.08f);
            float lead = R(0.05f, 0.15f); // a little quiet before it starts
            float length = lead + breaths * (heeLength + hawLength + gap * 2f) + 0.25f;

            int n = (int)(Rate * length);
            var data = new float[n];
            float phase = 0f, noise = 0f, low1 = 0f, low2 = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate - lead;
                if (t < 0f) continue;
                float cycle = heeLength + hawLength + gap * 2f;
                int breath = (int)(t / cycle);
                if (breath >= breaths) continue;
                float c = t - breath * cycle;
                float tired = 1f - breath * 0.12f; // each breath a little weaker and lower

                float freq, amp, breathy, local;
                if (c < heeLength)
                {
                    // "hee": high, squeaky, breathy, falling
                    local = c / heeLength;
                    freq = Mathf.Lerp(820f, 600f, local);
                    amp = 0.5f;
                    breathy = 0.55f;
                }
                else if (c < heeLength + gap) continue;
                else if (c < heeLength + gap + hawLength)
                {
                    // "haw": low, loud, buzzy, falling
                    local = (c - heeLength - gap) / hawLength;
                    freq = Mathf.Lerp(250f, 165f, local);
                    amp = 1f;
                    breathy = 0.15f;
                }
                else continue;

                freq *= pitch * Mathf.Lerp(1f, 0.94f, breath / 3f);
                freq *= 1f + 0.03f * Mathf.Sin(t * Mathf.PI * 2f * 6.5f); // a wobble in the voice
                phase += freq / Rate;
                float saw = (phase % 1f) * 2f - 1f;                        // buzzy, like a voice
                float pulse = (phase % 1f) < 0.3f ? 1f : -0.43f;          // the rasp
                float voice = saw * 0.6f + pulse * 0.4f;

                noise += (((float)rng.NextDouble() * 2f - 1f) - noise) * 0.5f;
                float s = voice * (1f - breathy) + noise * breathy * 1.6f;

                // soften the top end (two gentle low-pass filters), brighter on the "hee"
                float cutoff = c < heeLength ? 0.35f : 0.22f;
                low1 += (s - low1) * cutoff;
                low2 += (low1 - low2) * cutoff;

                float env = Mathf.Sin(Mathf.Clamp01(local) * Mathf.PI);   // each half swells and fades
                env = Mathf.Pow(env, 0.6f);
                float v = low2 * amp * env * tired;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(v * 2.4f) * 0.8f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(nervous ? "DonkeyBrayNervous" : "DonkeyBray", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
