using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// The forest at night (issue #37). Put one in the scene.
    ///  - Loops: background layers that always play, everywhere (wind, insects, a low drone...).
    ///  - Random sounds: one-offs (an owl, a twig snapping, distant knocking...) every so often,
    ///    placed somewhere in the dark around you so they come from a direction.
    ///
    /// Each player hears their own ambience (nothing here is networked): the random sounds
    /// happen at different times for different players, which makes it more unsettling, not less.
    /// Add with Tools > Donka Phi Pisa > Sound > Add Ambient Soundscape To Open Scene, then drop clips in.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Ambient Soundscape")]
    public class AmbientSoundscape : MonoBehaviour
    {
        [Serializable]
        public class Loop
        {
            [Tooltip("Just a label for the Inspector (e.g. Wind).")]
            public string name;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.5f;
        }

        [Serializable]
        public class RandomSound
        {
            [Tooltip("Just a label for the Inspector (e.g. Owl).")]
            public string name;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.7f;

            [Tooltip("Higher = picked more often than the others.")]
            [Min(0f)] public float weight = 1f;
        }

        [Header("Loops (always playing)")]
        public List<Loop> loops = new List<Loop>();

        [Tooltip("Seconds to fade the loops in when the game starts.")]
        public float fadeInTime = 4f;

        [Header("Random sounds (every so often, from a direction)")]
        public List<RandomSound> randomSounds = new List<RandomSound>();

        [Tooltip("Seconds between random sounds: picked between these two each time.")]
        public Vector2 interval = new Vector2(8f, 25f);

        [Tooltip("How far away (metres) random sounds happen: picked between these two each time.")]
        public Vector2 distance = new Vector2(12f, 35f);

        [Tooltip("Random pitch change, so repeats don't sound identical (0.1 = up to 10% higher or lower).")]
        [Range(0f, 0.5f)] public float pitchVariation = 0.08f;

        [Header("Overall")]
        [Range(0f, 1f)] public float masterVolume = 1f;

        /// <summary>The player's Ambience Volume setting (0..1), applied on top of masterVolume.</summary>
        public static float VolumeScale = 1f;

        private readonly List<AudioSource> _loopSources = new List<AudioSource>();
        private readonly List<AudioSource> _oneShotPool = new List<AudioSource>();
        private float _fade;
        private float _nextRandomAt;
        private AudioListener _listener;

        /// <summary>Starts every loop silently at a random point in its clip (Update fades them in). Off on a dedicated server.</summary>
        private void Start()
        {
            // a dedicated server has nobody listening
            if (Application.isBatchMode) { enabled = false; return; }

            foreach (Loop loop in loops)
            {
                if (loop.clip == null) continue;
                AudioSource source = CreateSource("Loop: " + loop.clip.name, spatial: false);
                source.clip = loop.clip;
                source.loop = true;
                source.volume = 0f;
                // start each loop at a random point so layers don't line up the same way every time
                source.time = Random.Range(0f, loop.clip.length);
                source.Play();
                _loopSources.Add(source);
            }

            ScheduleNextRandom();
        }

        /// <summary>Fades the loops in and keeps them at the right volume, and plays a random sound when it's time.</summary>
        private void Update()
        {
            _fade = fadeInTime > 0f ? Mathf.MoveTowards(_fade, 1f, Time.deltaTime / fadeInTime) : 1f;

            int s = 0;
            foreach (Loop loop in loops)
            {
                if (loop.clip == null) continue;
                _loopSources[s++].volume = loop.volume * masterVolume * VolumeScale * _fade;
            }

            if (Time.time >= _nextRandomAt)
            {
                PlayRandomSound();
                ScheduleNextRandom();
            }
        }

        private void ScheduleNextRandom()
        {
            _nextRandomAt = Time.time + Random.Range(Mathf.Min(interval.x, interval.y), Mathf.Max(interval.x, interval.y));
        }

        /// <summary>Plays one random sound out in the dark at a random direction and distance from the local player.</summary>
        private void PlayRandomSound()
        {
            RandomSound pick = PickWeighted();
            if (pick == null) return;

            Transform listener = ListenerTransform();
            if (listener == null) return;

            // somewhere around you, roughly at ground level, out in the dark
            Vector2 direction = Random.insideUnitCircle.normalized;
            float range = Random.Range(Mathf.Min(distance.x, distance.y), Mathf.Max(distance.x, distance.y));
            Vector3 position = listener.position + new Vector3(direction.x, Random.Range(-0.5f, 2f), direction.y) * range;

            AudioSource source = GetPooledSource();
            source.transform.position = position;
            source.clip = pick.clip;
            source.volume = pick.volume * masterVolume * VolumeScale;
            source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
            source.maxDistance = Mathf.Max(distance.x, distance.y) * 1.5f;
            source.Play();
        }

        /// <summary>A random sound, picked by weight (ones without a clip never are). Null if there's nothing to pick.</summary>
        private RandomSound PickWeighted()
        {
            float total = 0f;
            foreach (RandomSound r in randomSounds)
                if (r.clip != null) total += r.weight;
            if (total <= 0f) return null;

            float roll = Random.Range(0f, total);
            foreach (RandomSound r in randomSounds)
            {
                if (r.clip == null) continue;
                roll -= r.weight;
                if (roll <= 0f) return r;
            }
            return null;
        }

        /// <summary>The local player's ears (only the local player's AudioListener is switched on).</summary>
        private Transform ListenerTransform()
        {
            if (_listener != null && _listener.isActiveAndEnabled) return _listener.transform;

            // other players' listeners exist too, but switched off
            _listener = null;
            foreach (AudioListener candidate in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (candidate.isActiveAndEnabled) { _listener = candidate; break; }
            return _listener != null ? _listener.transform : null;
        }

        /// <summary>A 3D source that isn't playing right now, reused from the pool or made new.</summary>
        private AudioSource GetPooledSource()
        {
            foreach (AudioSource source in _oneShotPool)
                if (!source.isPlaying) return source;

            AudioSource created = CreateSource("Random Sound", spatial: true);
            _oneShotPool.Add(created);
            return created;
        }

        /// <summary>A new child AudioSource: 2D for loops, 3D with linear fall-off and no Doppler for random sounds.</summary>
        private AudioSource CreateSource(string name, bool spatial)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 5f;
            source.dopplerLevel = 0f;
            return source;
        }
    }
}
