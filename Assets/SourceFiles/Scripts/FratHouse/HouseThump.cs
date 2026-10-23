using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// The low end of the DJ music, felt through the whole house: a heavily low-passed copy of the track
    /// (started in sync by <see cref="DjMusic"/>) that fades in whenever there's a wall or floor between you and the booth,
    /// so the kick and bass thump through the ceiling from anywhere downstairs. In the party room itself the speakers
    /// already carry the bass, so it fades out there. Purely local.
    /// </summary>
    [RequireComponent(typeof(AudioSource), typeof(AudioLowPassFilter))]
    [AddComponentMenu("Donka Phi Pisa/House Thump")]
    public class HouseThump : MonoBehaviour
    {
        [Tooltip("Volume of the thump anywhere behind a wall or floor.")]
        [Range(0f, 1f)] public float volume = 0.85f;
        [Tooltip("Only frequencies below this come through, Hz (kick and bass).")]
        public float cutoff = 140f;
        [Tooltip("Boost right at the cutoff, for more punch (1 = none).")]
        [Range(1f, 3f)] public float punch = 1.6f;
        [Tooltip("Line-of-sight checks per second.")]
        public float checksPerSecond = 6f;
        [Tooltip("How fast it fades in and out (higher = snappier).")]
        public float fadeSpeed = 3f;

        private AudioSource _source;
        private float _target, _nextCheck;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            AudioLowPassFilter filter = GetComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = cutoff;
            filter.lowpassResonanceQ = punch;
            _source.volume = 0f;
        }

        private void Update()
        {
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 1f / Mathf.Max(1f, checksPerSecond);
                bool behindWall = SoundOcclusion.TryGetEar(out Vector3 ear) && SoundOcclusion.WallsBetween(transform.position, ear, transform, 1) > 0;
                _target = behindWall ? volume : 0f;
            }
            _source.volume = Mathf.Lerp(_source.volume, _target, 1f - Mathf.Exp(-fadeSpeed * Time.deltaTime));
        }
    }
}
