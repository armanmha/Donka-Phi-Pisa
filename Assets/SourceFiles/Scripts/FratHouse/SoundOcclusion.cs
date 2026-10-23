using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// Muffles a sound heard through walls and floors: counts the solid geometry between the source and the listener
    /// and closes a low-pass filter and turns it down for each one, so music through a floor is mostly bass.
    /// Only static colliders count (players, NPCs with rigidbodies and items don't block it). Purely local.
    /// </summary>
    [RequireComponent(typeof(AudioSource), typeof(AudioLowPassFilter))]
    [AddComponentMenu("Donka Phi Pisa/Sound Occlusion")]
    public class SoundOcclusion : MonoBehaviour
    {
        [Tooltip("Low-pass cutoff with nothing in the way, Hz.")]
        public float openCutoff = 22000f;
        [Tooltip("Low-pass cutoff through one wall or floor, Hz. Each extra one halves it.")]
        public float wallCutoff = 1100f;
        [Tooltip("Volume kept through each wall or floor.")]
        [Range(0f, 1f)] public float wallVolume = 0.3f;
        [Tooltip("Walls/floors past this many don't muffle it any further.")]
        public int maxWalls = 3;
        [Tooltip("Line-of-sight checks per second.")]
        public float checksPerSecond = 10f;
        [Tooltip("How fast it eases between muffled and clear (higher = snappier).")]
        public float fadeSpeed = 5f;

        /// <summary>Hits this close to the ear don't count (the floor under you, the thing you're standing on).</summary>
        private const float EarClearance = 0.5f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static AudioListener _listener;

        private AudioSource _source;
        private AudioLowPassFilter _filter;
        private float _baseVolume, _volume = 1f, _targetVolume = 1f, _targetCutoff;
        private float _nextCheck;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _filter = GetComponent<AudioLowPassFilter>();
            _baseVolume = _source.volume;
            _targetCutoff = _filter.cutoffFrequency = openCutoff;
        }

        private void Update()
        {
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 1f / Mathf.Max(1f, checksPerSecond);
                int walls = TryGetEar(out Vector3 ear) ? WallsBetween(transform.position, ear, transform, maxWalls) : 0;
                _targetCutoff = walls == 0 ? openCutoff : wallCutoff / Mathf.Pow(2f, walls - 1);
                _targetVolume = Mathf.Pow(wallVolume, walls);
            }

            float k = 1f - Mathf.Exp(-fadeSpeed * Time.deltaTime);
            // ease the cutoff in log space so it sounds even across the whole range
            _filter.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(_filter.cutoffFrequency), Mathf.Log(_targetCutoff), k));
            _volume = Mathf.Lerp(_volume, _targetVolume, k);
            _source.volume = _baseVolume * _volume;
        }

        /// <summary>
        /// Where the local player hears from: the camera (your head, or the spectator view), else any listener that's on.
        /// Not just the first listener: the player carries one at the feet too, and from there the floor would count as a wall.
        /// </summary>
        public static bool TryGetEar(out Vector3 ear)
        {
            Camera cam = Camera.main;
            if (cam != null) { ear = cam.transform.position; return true; }

            if (_listener == null || !_listener.isActiveAndEnabled)
            {
                _listener = null;
                foreach (AudioListener l in FindObjectsByType<AudioListener>())
                    if (l.isActiveAndEnabled) { _listener = l; break; }
            }
            ear = _listener != null ? _listener.transform.position : default;
            return _listener != null;
        }

        /// <summary>How many walls/floors (static colliders) are between a sound and the ear, up to max.</summary>
        public static int WallsBetween(Vector3 from, Vector3 ear, Transform ignore, int max)
        {
            Vector3 dir = ear - from;
            float dist = dir.magnitude;
            if (dist <= EarClearance) return 0;

            int n = Physics.RaycastNonAlloc(from, dir / dist, Hits, dist - EarClearance, ~0, QueryTriggerInteraction.Ignore);
            int walls = 0;
            for (int i = 0; i < n && walls < max; i++)
            {
                Collider c = Hits[i].collider;
                if (c.attachedRigidbody != null || c is CharacterController || c.transform.IsChildOf(ignore)) continue;
                walls++;
            }
            return walls;
        }
    }
}
