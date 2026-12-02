using System.Collections;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// Recorded voice lines for anyone who talks: players' emotes and the frat brothers. One line at a time from their
    /// head (about 1.6 m up, following them), heard in 3D: full volume close up, fading out by <see cref="range"/>
    /// (jump scares carry further), muffled through walls and hills like a player's voice (checked every 0.2 s), at
    /// the listener's Voice Lines Volume (Settings), boosted (<see cref="Boost"/>) to sit level with voice chat.
    /// The recordings are all brought to the same average loudness (about -14 dB), so no take is quieter than another. Nothing's networked here: whoever calls Say decides (an RPC, so every game
    /// plays the same line at once).
    ///
    /// Each line has a priority. While one's playing (and for a short breather after), a new line only plays if it
    /// matters more: a jump scare cuts off a lurking whisper, but two taunts never talk over each other.
    /// The takes live in Resources/Sounds/Voice/...; a random one plays each time, never the same twice in a row.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Sound/Voice Lines")]
    public class VoiceLines : MonoBehaviour
    {
        [Tooltip("How high their mouth is (m).")]
        public float headHeight = 1.6f;
        [Tooltip("How far an ordinary line carries (m). Lines can ask for more or less.")]
        public float range = 30f;
        [Tooltip("Seconds of quiet after a line before the next ordinary one can play.")]
        public float cooldown = 0.6f;

        /// <summary>
        /// How much louder than recorded every line plays (before the listener's Voice Lines Volume), so lines sit level
        /// with players' voice chat, which is boosted the same way. Above 1 works: VoiceLineGain soft-limits the peaks.
        /// </summary>
        public static float Boost = 2f;

        // through a wall: dull and a bit quieter (the same as a muffled player's voice)
        private const float MuffledCutoff = 900f, MuffledVolume = 0.55f;

        private AudioSource _source;
        private AudioLowPassFilter _lowPass;
        private VoiceLineGain _gain;
        private float _busyUntil, _lineVolume = 1f, _nextWallCheck, _wallTarget, _wallBlend;
        private int _priority;

        /// <summary>The VoiceLines on this object (added the first time anyone talks).</summary>
        public static VoiceLines On(GameObject speaker)
        {
            if (speaker == null) return null;
            if (!speaker.TryGetComponent(out VoiceLines lines)) lines = speaker.AddComponent<VoiceLines>();
            return lines;
        }

        /// <summary>
        /// Says a random take from Resources/Sounds/<paramref name="folder"/> (e.g. "Voice/FratBro/JumpScare"). Skipped if
        /// something as important or more is still being said. <paramref name="maxDistance"/> 0 = the usual range.
        /// Returns whether it played.
        /// </summary>
        public bool Say(string folder, int priority = 1, float volume = 1f, float maxDistance = 0f)
        {
            if (!isActiveAndEnabled) return false;
            if (Time.time < _busyUntil && priority <= _priority) return false; // one at a time, unless this one matters more
            AudioClip clip = Footsteps.Pick(folder);
            if (clip == null) return false;
            EnsureSource();
            _source.Stop();
            _source.clip = clip;
            _source.maxDistance = maxDistance > 0f ? maxDistance : range;
            _lineVolume = volume;
            _priority = priority;
            _busyUntil = Time.time + clip.length + cooldown;
            ApplyVolume();
            _source.Play();
            return true;
        }

        /// <summary>The same, a little later (e.g. a punishment line after the taunt).</summary>
        public void SayLater(string folder, float delay, int priority = 1, float volume = 1f, float maxDistance = 0f)
        {
            if (!isActiveAndEnabled) return;
            if (delay <= 0f) { Say(folder, priority, volume, maxDistance); return; }
            StartCoroutine(Later(folder, delay, priority, volume, maxDistance));
        }

        private IEnumerator Later(string folder, float delay, int priority, float volume, float maxDistance)
        {
            yield return new WaitForSeconds(delay);
            Say(folder, priority, volume, maxDistance);
        }

        /// <summary>Makes the "Voice" source at head height the first time a line plays, with its gain boost and wall muffle filter.</summary>
        private void EnsureSource()
        {
            if (_source != null) return;
            var go = new GameObject("Voice");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, headHeight, 0f);
            _source = go.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.dopplerLevel = 0f;
            _source.spatialBlend = 1f;
            // like a player's voice: full volume close up, still clear across a clearing, gone at the edge of its range
            var curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.1f, 1f), new Keyframe(0.5f, 0.6f), new Keyframe(1f, 0f));
            _source.rolloffMode = AudioRolloffMode.Custom;
            _source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);
            _source.minDistance = 2f;
            _source.maxDistance = range;
            _gain = go.AddComponent<VoiceLineGain>();          // after the AudioSource: louder than Unity's 1x cap...
            _lowPass = go.AddComponent<AudioLowPassFilter>();  // ...then muffled through walls
            _lowPass.cutoffFrequency = 22000f;
        }

        /// <summary>While a line plays: checks a few times a second if a wall is in the way of the listener, and fades the muffle in or out.</summary>
        private void Update()
        {
            if (_source == null || !_source.isPlaying) return;
            // muffled through walls and hills
            if (Time.time >= _nextWallCheck)
            {
                _nextWallCheck = Time.time + 0.2f;
                AudioListener listener = FindAnyObjectByType<AudioListener>();
                _wallTarget = listener != null && !NPCVision.Clear(listener.transform.position, _source.transform.position) ? 1f : 0f;
            }
            _wallBlend = Mathf.MoveTowards(_wallBlend, _wallTarget, Time.deltaTime * 4f);
            _lowPass.cutoffFrequency = Mathf.Lerp(22000f, MuffledCutoff, _wallBlend);
            ApplyVolume();
        }

        /// <summary>Sets this line's volume (quieter through walls) and the boost times the player's Voice Lines Volume.</summary>
        private void ApplyVolume()
        {
            if (_source == null) return;
            // the source does this line's volume and the wall muffle (0-1); the gain stage does the boost and the
            // listener's Voice Lines Volume, which can both go past 1 (Unity caps an AudioSource's volume at 1)
            _source.volume = Mathf.Clamp01(_lineVolume * Mathf.Lerp(1f, MuffledVolume, _wallBlend));
            if (_gain != null) _gain.gain = Boost * GameSettings.VoiceLinesVolume; // Settings > Voice Lines Volume
        }
    }
}
