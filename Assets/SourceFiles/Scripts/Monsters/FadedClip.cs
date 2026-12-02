using UnityEngine;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// Plays one stretch of a (long) sound on an AudioSource: starting <c>startAt</c> seconds into the clip (to skip
    /// silence at its start), for <c>length</c> seconds, fading in at the start and out at the end so it never starts or
    /// cuts off abruptly. Call <see cref="Tick"/> every frame. Used for the Rake's screech (RakeAnimation, RakeSoundPreview).
    /// </summary>
    public class FadedClip
    {
        private AudioSource _source;
        private float _volume, _length, _fadeIn, _fadeOut, _startedAt, _stopAt = -1f, _stopFadeFrom;
        private bool _playing;

        public bool Playing => _playing;

        /// <summary>
        /// Starts <paramref name="clip"/> on <paramref name="source"/> from <paramref name="startAt"/> seconds in, for
        /// <paramref name="length"/> seconds, with the given fades. Stops whatever the source was playing.
        /// </summary>
        public void Play(AudioSource source, AudioClip clip, float volume, float pitch, float startAt, float length,
            float fadeIn, float fadeOut)
        {
            if (source == null || clip == null) return;
            _source = source;
            _volume = volume;
            _length = Mathf.Max(0.1f, length);
            _fadeIn = Mathf.Max(0f, fadeIn);
            _fadeOut = Mathf.Clamp(fadeOut, 0f, _length);
            _stopAt = -1f;

            source.Stop();
            source.clip = clip;
            source.loop = false;
            source.pitch = pitch;
            source.volume = _fadeIn > 0f ? 0f : volume;
            source.time = Mathf.Clamp(startAt, 0f, Mathf.Max(0f, clip.length - 0.05f));
            source.Play();
            _startedAt = Time.time;
            _playing = true;
        }

        /// <summary>Ends it early, fading out over <paramref name="fade"/> seconds (e.g. the Rake ran off mid-screech).</summary>
        public void FadeOutNow(float fade)
        {
            if (!_playing) return;
            _stopFadeFrom = _source != null ? _source.volume : 0f;
            _stopAt = Time.time + Mathf.Max(0.01f, fade);
            _fadeOut = Mathf.Max(0.01f, fade);
        }

        /// <summary>Call every frame: sets the volume for the fade in / out and stops it once its stretch is over.</summary>
        public void Tick()
        {
            if (!_playing || _source == null) return;
            float t = Time.time - _startedAt;

            if (_stopAt >= 0f)
            {
                // fading out early
                float left = _stopAt - Time.time;
                if (left <= 0f) { Stop(); return; }
                _source.volume = _stopFadeFrom * (left / _fadeOut);
                return;
            }

            if (t >= _length || !_source.isPlaying) { Stop(); return; }
            float v = _volume;
            if (_fadeIn > 0f && t < _fadeIn) v *= t / _fadeIn;                                // fade in
            if (_fadeOut > 0f && t > _length - _fadeOut) v *= Mathf.Max(0f, _length - t) / _fadeOut; // fade out
            _source.volume = v;
        }

        public void Stop()
        {
            _playing = false;
            _stopAt = -1f;
            if (_source != null) _source.Stop();
        }
    }
}
