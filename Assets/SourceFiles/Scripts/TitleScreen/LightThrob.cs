using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// Makes a light slowly throb (brighter, dimmer, brighter) like an old bulb on a weak circuit,
    /// with a little random buzz on top so it never looks like a perfect loop.
    /// Put it on any Light: its Intensity when the scene starts is the middle of the throb.
    /// </summary>
    [RequireComponent(typeof(Light))]
    [AddComponentMenu("Donka Phi Pisa/Light Throb")]
    public class LightThrob : MonoBehaviour
    {
        [Tooltip("Seconds for one full throb (bright, dim, bright again).")]
        public float period = 2.5f;

        [Tooltip("How far the throb swings, as a fraction of the starting intensity (0.3 = 30% up and down).")]
        [Range(0f, 1f)] public float depth = 0.3f;

        [Tooltip("Random buzz on top of the throb (0 = perfectly smooth).")]
        [Range(0f, 0.5f)] public float buzz = 0.08f;

        [Tooltip("How fast the buzz wobbles.")]
        public float buzzSpeed = 12f;

        private Light _light;
        private float _baseIntensity;
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _baseIntensity = _light.intensity;
            _seed = Random.value * 100f; // so two throbbing lights don't pulse in sync
        }

        private void Update()
        {
            float t = Time.time;
            float throb = Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(0.01f, period)) * depth;
            float b = GameSettings.ReduceFlashing ? 0f : buzz; // the slow throb stays, the fast buzz goes
            float noise = (Mathf.PerlinNoise(_seed, t * buzzSpeed) - 0.5f) * 2f * b;
            _light.intensity = _baseIntensity * (1f + throb + noise);
        }
    }
}
