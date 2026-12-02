using UnityEngine;

namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// Turns a recorded voice line up past Unity's 1x volume cap, the way voice chat is (VoiceOutput): multiplies the
    /// sound by <see cref="gain"/> on the audio thread, then rounds off peaks above 0.7 so a loud line never crackles.
    /// Sits on VoiceLines' "Voice" object, after the AudioSource and before the wall-muffling low-pass.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class VoiceLineGain : MonoBehaviour
    {
        /// <summary>1 = as recorded. Set every frame by VoiceLines (its boost times the listener's Voice Lines Volume).</summary>
        public volatile float gain = 1f;

        private static float SoftLimit(float x)
        {
            float a = x < 0f ? -x : x;
            if (a <= 0.7f) return x;
            float limited = 0.7f + 0.3f * (float)System.Math.Tanh((a - 0.7f) / 0.3f);
            return x < 0f ? -limited : limited;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float g = gain;
            if (g > 0.999f && g < 1.001f) return;
            for (int i = 0; i < data.Length; i++) data[i] = SoftLimit(data[i] * g);
        }
    }
}
