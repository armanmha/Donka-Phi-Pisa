using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// Party lighting: color cycling, pulsing on the beat, sweeping (moving heads) and spinning (mirror ball).
    /// Every PartyLight shares one beat clock, so the whole floor pulses together. Purely local and visual.
    /// While <see cref="DjMusic"/> is playing the lights follow the song instead: they hit on the kick and snare,
    /// step colors on the kick, and dim in the quiet parts.
    /// Renderers listed in <see cref="tint"/> (LED strips, lenses) glow in the light's current color.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Party Light")]
    public class PartyLight : MonoBehaviour
    {
        /// <summary>Tempo of the whole party when there's no music, in beats per minute.</summary>
        public static float Bpm = 124f;

        [Header("Color")]
        [Tooltip("Smoothly cycle through the rainbow.")]
        public bool cycleColor = true;
        [Tooltip("Rainbow loops per second.")]
        public float hueSpeed = 0.06f;
        [Tooltip("Where this light starts in the cycle (0-1). Offsets lights from each other.")]
        [Range(0f, 1f)] public float hueOffset;
        [Range(0f, 1f)] public float saturation = 0.9f;
        [Tooltip("If set, steps through these colors on the beat instead of the rainbow.")]
        public Color[] palette;
        [Tooltip("Beats each palette color is held for.")]
        public int beatsPerColor = 4;

        [Header("Pulse")]
        [Tooltip("How far it dips between beats (0 = steady, 1 = full strobe-ish).")]
        [Range(0f, 1f)] public float pulse = 0.3f;
        [Tooltip("With music: brightness in the quietest part of the song, relative to the loudest.")]
        [Range(0f, 1f)] public float quietBrightness = 0.4f;

        [Header("Motion")]
        [Tooltip("Constant spin, degrees per second (mirror ball).")]
        public Vector3 spin;
        [Tooltip("Side-to-side sweep, degrees either way (moving head).")]
        public float sweepYaw;
        [Tooltip("Up-and-down sweep, degrees either way.")]
        public float sweepPitch;
        [Tooltip("Sweeps per second.")]
        public float sweepSpeed = 0.15f;

        [Header("Glow")]
        [Tooltip("Emissive renderers that glow in this light's color (LED strips, lenses).")]
        public Renderer[] tint;
        public float tintEmission = 3f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Light _light;
        private float _baseIntensity;
        private Color _baseColor;
        private Quaternion _rest;
        private MaterialPropertyBlock _block;

        private void Awake()
        {
            _light = GetComponent<Light>();
            if (_light != null) { _baseIntensity = _light.intensity; _baseColor = _light.color; }
            _rest = transform.localRotation;
            _block = new MaterialPropertyBlock();
        }

        /// <summary>
        /// Every frame: sets the light's color and beat pulse (from the song if the DJ music is playing, otherwise the shared Bpm clock),
        /// tints the glowing renderers to match, and spins/sweeps the light if it moves.
        /// </summary>
        private void Update()
        {
            float t = Time.time;
            DjMusic music = DjMusic.Current;
            bool live = music != null && music.Playing;
            float beat = live ? music.Beats : t * Bpm / 60f;
            Color color = CurrentColor(t, beat);

            if (_light != null)
            {
                _light.color = color;
                float hit, energy = 1f;
                if (live)
                {
                    hit = Mathf.Sqrt(Mathf.Max(music.Kick, music.Snare * 0.6f));
                    energy = Mathf.Lerp(quietBrightness, 1f, music.Level);
                }
                else
                {
                    float phase = beat + hueOffset;
                    hit = 1f - (phase - Mathf.Floor(phase)); // 1 right on the beat, fading to 0
                }
                float p = GameSettings.ReduceFlashing ? 0f : pulse; // no beat strobing for photosensitive players
                _light.intensity = _baseIntensity * energy * (1f - p + p * hit * hit);
            }

            if (tint != null)
            {
                foreach (Renderer r in tint)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(_block);
                    _block.SetColor(BaseColorId, color);
                    _block.SetColor(EmissionId, color * tintEmission);
                    r.SetPropertyBlock(_block);
                }
            }

            if (spin != Vector3.zero || sweepYaw > 0f || sweepPitch > 0f)
            {
                Quaternion rot = _rest * Quaternion.Euler(spin * t);
                float s = (t * sweepSpeed + hueOffset) * Mathf.PI * 2f;
                rot *= Quaternion.Euler(Mathf.Sin(s * 2f) * sweepPitch, Mathf.Sin(s) * sweepYaw, 0f);
                transform.localRotation = rot;
            }
        }

        /// <summary>The light's color now: this beat's palette color if there's a palette, else the rainbow (or its own color).</summary>
        private Color CurrentColor(float t, float beat)
        {
            if (palette != null && palette.Length > 0)
            {
                int step = Mathf.FloorToInt(beat / Mathf.Max(1, beatsPerColor) + hueOffset * palette.Length);
                return palette[((step % palette.Length) + palette.Length) % palette.Length];
            }
            if (!cycleColor) return _baseColor;
            float hue = Mathf.Repeat(t * hueSpeed + hueOffset, 1f);
            return Color.HSVToRGB(hue, saturation, 1f);
        }
    }
}
