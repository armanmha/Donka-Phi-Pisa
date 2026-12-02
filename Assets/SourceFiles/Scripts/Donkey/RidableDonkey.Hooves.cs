using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// Hoofbeats, on every screen: a hoof sound each time one of the donkey's hooves actually lands in the animation
    /// that's playing, so the sound always matches the legs whatever the speed (the gait clips speed up and slow down
    /// to keep the hooves from sliding, and the hoofbeats follow).
    ///   - Walk (and the in-between trot) use Walk Steps; the gallop ("run" clip) uses Run Steps.
    ///   - The recordings aren't played whole: they're cut into single hoofbeats once (silence and the faint
    ///     fade-in / fade-out beats at either end dropped, each beat evened out in volume), and one of those is played
    ///     per footfall with a little pitch and volume variety, so it never sounds like one recording on a loop.
    ///   - When each hoof lands is read from the clip itself (the hoof bones' height over one loop), once per clip.
    /// Nothing here is networked: every game sees the same animation, so it hears the same steps.
    /// </summary>
    public partial class RidableDonkey
    {
        [Header("Hoofbeats")]
        [Tooltip("A recording of the donkey walking (several hoofbeats). Cut into single steps, played as each hoof lands in the walk and trot.")]
        public AudioClip walkSteps;
        [Tooltip("A recording of the donkey galloping. Cut into single hoofbeats, played as each hoof lands in the gallop (\"run\" clip).")]
        public AudioClip runSteps;
        [Range(0f, 1f)] public float walkStepVolume = 0.55f;
        [Range(0f, 1f)] public float runStepVolume = 0.8f;
        [Tooltip("Full volume within this many metres of the donkey.")]
        public float hoofNearDistance = 3f;
        [Tooltip("Silent beyond this many metres.")]
        public float hoofFarDistance = 30f;

        private AudioSource _hoofAudio;
        private string _stepClip;     // the gait clip the last step check saw
        private float _stepCycle;     // where in that clip it was (loops, counting up)
        private AudioClip _lastStep;

        /// <summary>Per gait clip: when in one loop (0-1) a hoof lands. Shared by every donkey.</summary>
        private static readonly Dictionary<AnimationClip, float[]> Footfalls = new Dictionary<AnimationClip, float[]>();
        /// <summary>Per recording: its single hoofbeats.</summary>
        private static readonly Dictionary<AudioClip, AudioClip[]> Hoofbeats = new Dictionary<AudioClip, AudioClip[]>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHooves()
        {
            Footfalls.Clear();
            Hoofbeats.Clear();
        }

        /// <summary>
        /// Every game, after the animation's picked (LateUpdate): plays a hoofbeat for each footfall the walk / trot /
        /// gallop clip passed since last frame.
        /// </summary>
        private void Hooves()
        {
            if (_animation == null) return;
            bool walking = _currentClip == walkAnimation || _currentClip == trotAnimation;
            bool galloping = _currentClip == gallopAnimation;
            string name = walking || galloping ? Resolve(_currentClip) : null;
            AnimationState state = name != null ? _animation[name] : null;
            if (state == null || state.clip == null || state.length <= 0f || !_animation.IsPlaying(name))
            {
                _stepClip = null;
                return;
            }

            float cycle = state.time / state.length;
            if (_stepClip != name)
            {
                // a new gait: start counting from here
                _stepClip = name;
                _stepCycle = cycle;
                return;
            }
            float from = _stepCycle;
            if (cycle < from)
            {
                // the clip's time went back: wrapped round to the start of a loop (count on from just before it), or restarted
                float fromInLoop = from - Mathf.Floor(from);
                if (fromInLoop > 0.5f && cycle < 0.5f) from = fromInLoop - 1f;
                else { _stepCycle = cycle; return; }
            }
            _stepCycle = cycle;
            if (cycle - from > 2f) return; // a hitch (e.g. a long frame): don't fire a burst

            AudioClip recording = galloping ? runSteps : walkSteps;
            if (recording == null || !InHearingRange()) return;

            float[] lands = FootfallsOf(state.clip);
            for (int loop = Mathf.FloorToInt(from); loop <= Mathf.FloorToInt(cycle); loop++)
                foreach (float f in lands)
                {
                    float t = loop + f;
                    if (t > from && t <= cycle) PlayHoofbeat(recording, galloping);
                }
        }

        /// <summary>Is a listener close enough to hear it? (No point playing steps nobody can hear.)</summary>
        private bool InHearingRange()
        {
            AudioListener listener = _listener != null && _listener.isActiveAndEnabled ? _listener : (_listener = FindListener());
            return listener == null || (listener.transform.position - transform.position).sqrMagnitude < (hoofFarDistance + 2f) * (hoofFarDistance + 2f);
        }

        private static AudioListener _listener;

        private static AudioListener FindListener()
        {
            foreach (AudioListener l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled) return l;
            return null;
        }

        /// <summary>One hoofbeat from the recording (a different one from last time), from the donkey's feet.</summary>
        private void PlayHoofbeat(AudioClip recording, bool galloping)
        {
            AudioClip[] beats = HoofbeatsOf(recording);
            if (beats.Length == 0) return;
            AudioClip beat = beats[Random.Range(0, beats.Length)];
            if (beats.Length > 1 && beat == _lastStep) beat = beats[(System.Array.IndexOf(beats, beat) + 1) % beats.Length];
            _lastStep = beat;

            if (_hoofAudio == null)
            {
                _hoofAudio = gameObject.AddComponent<AudioSource>();
                _hoofAudio.playOnAwake = false;
                _hoofAudio.spatialBlend = 1f;
                _hoofAudio.rolloffMode = AudioRolloffMode.Linear;
                _hoofAudio.dopplerLevel = 0f;
            }
            _hoofAudio.minDistance = hoofNearDistance;
            _hoofAudio.maxDistance = hoofFarDistance;
            _hoofAudio.pitch = Random.Range(0.94f, 1.06f);
            float volume = (galloping ? runStepVolume : walkStepVolume) * Random.Range(0.85f, 1f);
            // a whole recording (couldn't be cut up) is only played once at a time, not stacked on every footfall
            if (beats.Length == 1 && beat == recording && _hoofAudio.isPlaying) return;
            _hoofAudio.PlayOneShot(beat, volume);
        }

        // ---------------- when the hooves land ----------------

        /// <summary>
        /// When in one loop of this clip (0-1) a hoof touches down, from the hoof bones' height over the loop: the moment
        /// each one comes down onto its lowest point. Worked out once per clip; the donkey's pose is put back after.
        /// Four evenly spaced beats if the skeleton has no hoof bones.
        /// </summary>
        private float[] FootfallsOf(AnimationClip clip)
        {
            if (Footfalls.TryGetValue(clip, out float[] known)) return known;

            var hooves = new List<Transform>();
            foreach (Transform t in _animation.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith("Hoof_end")) hooves.Add(t);
            if (hooves.Count == 0)
                foreach (Transform t in _animation.GetComponentsInChildren<Transform>(true))
                    if (t.name.EndsWith("Hoof")) hooves.Add(t);

            var lands = new List<float>();
            if (hooves.Count > 0)
            {
                const int samples = 60;
                var height = new float[hooves.Count, samples];
                Transform root = _animation.transform;
                Transform[] bones = _animation.GetComponentsInChildren<Transform>(true);
                var positions = new Vector3[bones.Length];
                var rotations = new Quaternion[bones.Length];
                for (int i = 0; i < bones.Length; i++) { positions[i] = bones[i].localPosition; rotations[i] = bones[i].localRotation; }
                try
                {
                    for (int s = 0; s < samples; s++)
                    {
                        clip.SampleAnimation(_animation.gameObject, clip.length * s / samples);
                        for (int h = 0; h < hooves.Count; h++) height[h, s] = root.InverseTransformPoint(hooves[h].position).y;
                    }
                }
                finally
                {
                    for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
                }

                for (int h = 0; h < hooves.Count; h++)
                {
                    float low = float.MaxValue, high = float.MinValue;
                    for (int s = 0; s < samples; s++) { low = Mathf.Min(low, height[h, s]); high = Mathf.Max(high, height[h, s]); }
                    if (high - low < 0.02f) continue; // this hoof hardly lifts: no clear footfall
                    float down = low + Mathf.Max(0.015f, (high - low) * 0.15f);
                    for (int s = 0; s < samples; s++)
                    {
                        float before = height[h, (s + samples - 1) % samples];
                        if (before > down && height[h, s] <= down) lands.Add(s / (float)samples);
                    }
                }
                lands.Sort();
                // two hooves landing together is one beat, not two sounds on top of each other
                for (int i = lands.Count - 1; i > 0; i--)
                    if (lands[i] - lands[i - 1] < 0.05f) lands.RemoveAt(i);
                if (lands.Count > 1 && lands[0] + 1f - lands[lands.Count - 1] < 0.05f) lands.RemoveAt(lands.Count - 1);
            }
            if (lands.Count == 0) lands.AddRange(new[] { 0f, 0.25f, 0.5f, 0.75f });

            float[] result = lands.ToArray();
            Footfalls[clip] = result;
            Debug.Log($"[Donkey] Hoofbeats for the \"{clip.name}\" clip: {result.Length} per loop, at " +
                      string.Join(", ", System.Array.ConvertAll(result, f => f.ToString("0.00"))) + ".");
            return result;
        }

        // ---------------- cutting the recordings into single hoofbeats ----------------

        /// <summary>
        /// The recording cut into single hoofbeats (cached): each beat from just before it starts to just before the next
        /// (at most half a second for a walk, a quarter for a gallop), with soft edges, quieter ones brought up to match.
        /// Beats much fainter than the loudest (a recording fading in or out) are left out. If the clip can't be read,
        /// the whole recording is used as it is.
        /// </summary>
        private static AudioClip[] HoofbeatsOf(AudioClip recording)
        {
            if (Hoofbeats.TryGetValue(recording, out AudioClip[] known)) return known;
            AudioClip[] beats = Cut(recording);
            Hoofbeats[recording] = beats;
            return beats;
        }

        private static AudioClip[] Cut(AudioClip recording)
        {
            if (recording.loadState != AudioDataLoadState.Loaded) recording.LoadAudioData();
            int channels = Mathf.Max(1, recording.channels);
            int rate = recording.frequency;
            var raw = new float[recording.samples * channels];
            if (rate <= 0 || recording.samples == 0 || !recording.GetData(raw, 0))
            {
                Debug.LogWarning($"[Donkey] Couldn't read \"{recording.name}\" to cut it into hoofbeats (set its Load Type to Decompress On Load). Playing it whole.");
                return new[] { recording };
            }
            var mono = new float[recording.samples];
            for (int i = 0; i < mono.Length; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++) sum += raw[i * channels + c];
                mono[i] = sum / channels;
            }

            // loudness every 5 ms
            int window = Mathf.Max(1, rate / 200);
            var env = new float[mono.Length / window];
            float peak = 0f;
            for (int w = 0; w < env.Length; w++)
            {
                double sq = 0;
                for (int i = w * window; i < (w + 1) * window; i++) sq += mono[i] * mono[i];
                env[w] = Mathf.Sqrt((float)(sq / window));
                peak = Mathf.Max(peak, env[w]);
            }
            if (peak <= 0f) return new[] { recording };

            // where each beat starts: loudness jumping up after a quiet moment
            var onsets = new List<int>();
            bool armed = true;
            for (int w = 0; w < env.Length; w++)
            {
                if (armed && env[w] > peak * 0.35f)
                {
                    if (onsets.Count == 0 || w - onsets[onsets.Count - 1] > 16) onsets.Add(w); // at least 80 ms apart
                    armed = false;
                }
                else if (env[w] < peak * 0.2f) armed = true;
            }

            // how long a beat runs: about the usual gap between beats (a walk's are long, a gallop's short)
            var gaps = new List<int>();
            for (int i = 1; i < onsets.Count; i++) gaps.Add(onsets[i] - onsets[i - 1]);
            gaps.Sort();
            int typicalGap = gaps.Count > 0 ? gaps[gaps.Count / 2] : 100;
            int maxLength = Mathf.Clamp(typicalGap * window, rate / 8, rate / 2);

            var beats = new List<AudioClip>();
            for (int i = 0; i < onsets.Count; i++)
            {
                int w0 = onsets[i];
                float loudest = 0f;
                for (int w = w0; w < Mathf.Min(env.Length, w0 + 12); w++) loudest = Mathf.Max(loudest, env[w]);
                if (loudest < peak * 0.45f) continue; // a faint one (fading in or out): skip

                int start = Mathf.Max(0, w0 * window - rate / 100);                // 10 ms before it starts
                int end = i + 1 < onsets.Count ? onsets[i + 1] * window - rate / 200 : mono.Length;
                end = Mathf.Min(end, start + maxLength, mono.Length);
                int length = end - start;
                if (length < rate / 20) continue; // too short to be a step

                float gain = Mathf.Clamp(peak / loudest, 1f, 2.5f); // even them out
                int fadeIn = Mathf.Max(1, rate / 500), fadeOut = Mathf.Min(length / 3, rate / 25);
                var data = new float[length];
                for (int s = 0; s < length; s++)
                {
                    float edge = 1f;
                    if (s < fadeIn) edge = s / (float)fadeIn;
                    else if (s > length - fadeOut) edge = (length - s) / (float)fadeOut;
                    data[s] = Mathf.Clamp(mono[start + s] * gain * edge, -1f, 1f);
                }
                AudioClip beat = AudioClip.Create($"{recording.name} beat {beats.Count + 1}", length, 1, rate, false);
                beat.SetData(data, 0);
                beats.Add(beat);
            }

            if (beats.Count == 0)
            {
                Debug.LogWarning($"[Donkey] Couldn't find separate hoofbeats in \"{recording.name}\". Playing it whole.");
                return new[] { recording };
            }
            Debug.Log($"[Donkey] Cut \"{recording.name}\" into {beats.Count} hoofbeats.");
            return beats.ToArray();
        }
    }
}
