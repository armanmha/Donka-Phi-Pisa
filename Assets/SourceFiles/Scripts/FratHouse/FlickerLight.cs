using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>A light that buzzes and occasionally cuts out, like a dying bulb. Purely local and visual.
    /// Holds steady when Reduce Flashing is on (GameSettings).</summary>
    [RequireComponent(typeof(Light))]
    [AddComponentMenu("Donka Phi Pisa/Flicker Light")]
    public class FlickerLight : MonoBehaviour
    {
        [Tooltip("How much the brightness jitters (0 = steady).")]
        [Range(0f, 1f)] public float jitter = 0.15f;
        [Tooltip("Average seconds between short blackouts.")]
        public float blackoutEvery = 6f;
        [Tooltip("How long a blackout lasts (random between x and y).")]
        public Vector2 blackoutLength = new Vector2(0.05f, 0.35f);

        private Light _light;
        private float _base, _seed, _offUntil, _nextOff;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _base = _light.intensity;
            _seed = Random.value * 100f;
            _nextOff = Time.time + Random.Range(0.5f, blackoutEvery * 2f);
        }

        private void Update()
        {
            if (GameSettings.ReduceFlashing)
            {
                _light.intensity = _base;
                return;
            }
            if (Time.time >= _nextOff)
            {
                _offUntil = Time.time + Random.Range(blackoutLength.x, blackoutLength.y);
                _nextOff = _offUntil + Random.Range(blackoutEvery * 0.3f, blackoutEvery * 1.7f);
            }
            bool off = Time.time < _offUntil;
            float noise = Mathf.PerlinNoise(_seed, Time.time * 12f) - 0.5f;
            _light.intensity = off ? _base * 0.05f : _base * (1f + noise * 2f * jitter);
        }
    }
}
