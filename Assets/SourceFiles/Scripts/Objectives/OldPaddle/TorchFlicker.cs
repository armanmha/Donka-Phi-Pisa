using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>Fire light: brightness wavers and the light shivers a little, like a real flame. Local, visual only.
    /// Holds steady when Reduce Flashing is on.</summary>
    [RequireComponent(typeof(Light))]
    public class TorchFlicker : MonoBehaviour
    {
        [Range(0f, 1f)] public float flicker = 0.22f;
        public float speed = 6f;
        public float wobble = 0.03f;

        private Light _light;
        private float _base, _seed;
        private Vector3 _home;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _base = _light.intensity;
            _seed = Random.value * 100f;
            _home = transform.localPosition;
        }

        private void Update()
        {
            if (DonkaPhiPisa.UI.GameSettings.ReduceFlashing)
            {
                _light.intensity = _base;
                transform.localPosition = _home;
                return;
            }
            float t = Time.time * speed + _seed;
            float n = Mathf.PerlinNoise(t, _seed) * 0.7f + Mathf.PerlinNoise(t * 2.7f, _seed + 3f) * 0.3f;
            _light.intensity = _base * (1f + flicker * (n * 2f - 1f));
            transform.localPosition = _home + new Vector3(Mathf.PerlinNoise(t * 0.8f, 1f) - 0.5f,
                Mathf.PerlinNoise(t * 0.8f, 2f) - 0.5f, Mathf.PerlinNoise(t * 0.8f, 3f) - 0.5f) * wobble * 2f;
        }
    }
}
