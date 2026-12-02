using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Damage sounds for the local player only (issue #37): an impact on every hit, a heartbeat
    /// that fades in at low health and speeds up as health drops, and a sound when you die.
    /// Nothing plays from the character, so teammates don't hear it. Lives on the "Robot" object next to PlayerHealth.
    /// Set up with Tools > Donka Phi Pisa > Sound > 4. Add Damage Sounds To PlayerRobot.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    [AddComponentMenu("Donka Phi Pisa/Player Damage Sounds")]
    public class PlayerDamageSounds : NetworkBehaviour
    {
        [Header("Hit")]
        [Tooltip("One is picked at random on each hit. Add several so repeated hits don't sound identical.")]
        public AudioClip[] impactSounds;

        [Range(0f, 1f)] public float impactVolume = 0.8f;

        [Tooltip("Random pitch change per hit (0.1 = up to 10% higher or lower).")]
        [Range(0f, 0.5f)] public float impactPitchVariation = 0.08f;

        [Header("Death")]
        [Tooltip("Plays when you die.")]
        public AudioClip deathSound;

        [Range(0f, 1f)] public float deathVolume = 0.9f;

        [Header("Heartbeat")]
        [Tooltip("A looping heartbeat.")]
        public AudioClip heartbeatLoop;

        [Tooltip("Below this fraction of health the heartbeat fades in.")]
        [Range(0f, 1f)] public float heartbeatBelow = 0.3f;

        [Tooltip("Heartbeat volume at nearly-dead health.")]
        [Range(0f, 1f)] public float heartbeatVolume = 0.9f;

        [Tooltip("How much faster the heartbeat plays at nearly-dead health (1.4 = 40% faster).")]
        [Range(1f, 2f)] public float heartbeatMaxSpeed = 1.4f;

        [Tooltip("Seconds for the heartbeat to fade in or out.")]
        public float heartbeatFade = 1f;

        private PlayerHealth _health;
        private AudioSource _impactSource;
        private AudioSource _heartbeatSource;
        private float _heartbeatLevel; // 0..1, eased
        private bool _wasDead;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
        }

        /// <summary>Your own player only: makes the 2D impact and heartbeat sources and starts listening for health changes.</summary>
        public override void OnStartLocalPlayer()
        {
            // 2D sources: these are "in your head", not coming from somewhere in the world
            _impactSource = CreateSource("Damage Impact Audio");
            _heartbeatSource = CreateSource("Heartbeat Audio");
            _heartbeatSource.clip = heartbeatLoop;
            _heartbeatSource.loop = true;

            _health.HealthChanged += OnHealthChanged;
        }

        public override void OnStopLocalPlayer()
        {
            _health.HealthChanged -= OnHealthChanged;
        }

        /// <summary>Plays a random impact sound (slightly re-pitched) whenever health goes down. Healing is silent.</summary>
        private void OnHealthChanged(int oldValue, int newValue)
        {
            if (newValue >= oldValue || impactSounds == null || impactSounds.Length == 0) return;

            AudioClip clip = impactSounds[Random.Range(0, impactSounds.Length)];
            if (clip == null) return;
            _impactSource.pitch = 1f + Random.Range(-impactPitchVariation, impactPitchVariation);
            _impactSource.PlayOneShot(clip, impactVolume);
        }

        /// <summary>Local player: plays the death sound when you die, and fades/speeds the heartbeat with how low your health is.</summary>
        private void Update()
        {
            if (!isLocalPlayer || _heartbeatSource == null) return;

            if (_health.isDead != _wasDead)
            {
                _wasDead = _health.isDead;
                if (_wasDead && deathSound != null)
                {
                    _impactSource.pitch = 1f;
                    _impactSource.PlayOneShot(deathSound, deathVolume);
                }
            }

            if (heartbeatLoop == null) return;

            // 0 above the threshold, rising to 1 as health approaches 0; silent once dead
            float fraction = _health.Fraction;
            float target = !_health.isDead && heartbeatBelow > 0f && fraction < heartbeatBelow
                ? 1f - fraction / heartbeatBelow
                : 0f;
            // even a little below the threshold should be clearly audible
            if (target > 0f) target = Mathf.Lerp(0.35f, 1f, target);

            _heartbeatLevel = Mathf.MoveTowards(_heartbeatLevel, target, Time.deltaTime / Mathf.Max(0.01f, heartbeatFade));

            if (_heartbeatLevel > 0f && !_heartbeatSource.isPlaying) _heartbeatSource.Play();
            else if (_heartbeatLevel <= 0f && _heartbeatSource.isPlaying) _heartbeatSource.Stop();

            _heartbeatSource.volume = _heartbeatLevel * heartbeatVolume;
            _heartbeatSource.pitch = Mathf.Lerp(1f, heartbeatMaxSpeed, _heartbeatLevel);
        }

        /// <summary>A child object with a non-3D AudioSource, so it plays "in your head" rather than from a spot in the world.</summary>
        private AudioSource CreateSource(string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }
    }
}
