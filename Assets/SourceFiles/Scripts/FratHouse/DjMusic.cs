using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// Plays the DJ track out of the booth speakers (3D sources, so it's loud up close and fades with distance;
    /// <see cref="SoundOcclusion"/> muffles it through walls and floors) and drives every <see cref="PartyLight"/>
    /// from a beat map baked from the song's stems, so the lights hit on the kick and follow the song's energy.
    /// Local only; in multiplayer every client starts at the same point of the song using the network clock.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/DJ Music")]
    public class DjMusic : MonoBehaviour
    {
        /// <summary>The music playing in this scene, if any. Party lights fall back to their own beat clock without it.</summary>
        public static DjMusic Current { get; private set; }

        [Tooltip("Sources that play the track (the speakers, then the house thump), started together so they stay in sync. " +
                 "The first one is the clock for the lights.")]
        public AudioSource[] speakers;
        [Tooltip("Beat map baked from the stems: a byte of frames per second, a byte of channel count, " +
                 "then kick, snare, level (0-255) per frame.")]
        public TextAsset beatMap;

        /// <summary>Kick drum loudness right now (0-1). Jumps on each kick and decays with it.</summary>
        public float Kick { get; private set; }
        /// <summary>Snare loudness right now (0-1).</summary>
        public float Snare { get; private set; }
        /// <summary>How loud the song is overall, smoothed (0-1). Low in the intro and breakdowns, high in the drops.</summary>
        public float Level { get; private set; }
        /// <summary>Kicks heard so far. Lights step through their palettes on it.</summary>
        public int Beats { get; private set; }

        public bool Playing => speakers != null && speakers.Length > 0 && speakers[0] != null && speakers[0].isPlaying;

        private byte[] _map;
        private int _fps, _channels, _frames;
        private bool _onKick;

        private void OnEnable() => Current = this;

        private void OnDisable()
        {
            if (Current == this) Current = null;
        }

        /// <summary>
        /// Reads the beat map, then starts every speaker together at the song position the network clock says, so
        /// everyone in the game hears the same part of the song.
        /// </summary>
        private void Start()
        {
            if (beatMap != null && beatMap.bytes.Length > 2)
            {
                _map = beatMap.bytes;
                _fps = _map[0];
                _channels = _map[1];
                _frames = (_map.Length - 2) / Mathf.Max(1, _channels);
            }

            if (speakers == null || speakers.Length == 0 || speakers[0] == null || speakers[0].clip == null) return;

            // join the party mid-song, at the same spot as everyone else
            AudioClip clip = speakers[0].clip;
            double offset = NetworkClient.active ? NetworkTime.time % clip.length : 0d;
            int sample = Mathf.Clamp((int)(offset * clip.frequency), 0, clip.samples - 1);
            double start = AudioSettings.dspTime + 0.1d;
            foreach (AudioSource s in speakers)
            {
                if (s == null) continue;
                s.loop = true;
                s.timeSamples = sample;
                s.PlayScheduled(start);
            }
        }

        /// <summary>
        /// Looks up Kick, Snare and Level at the first speaker's playback position and counts beats on each new kick.
        /// With no beat map or music, kick and snare are 0 and the level is full.
        /// </summary>
        private void Update()
        {
            if (_map == null || !Playing)
            {
                Kick = Snare = 0f;
                Level = 1f;
                return;
            }

            AudioSource s = speakers[0];
            float frame = (float)s.timeSamples / s.clip.frequency * _fps;
            Kick = Sample(frame, 0);
            Snare = Sample(frame, 1);
            Level = Sample(frame, 2);

            if (!_onKick && Kick > 0.5f) { _onKick = true; Beats++; }
            else if (_onKick && Kick < 0.25f) _onKick = false;
        }

        /// <summary>One beat-map channel (0 = kick, 1 = snare, 2 = level) at a fractional frame, blended between frames, 0-1.</summary>
        private float Sample(float frame, int channel)
        {
            if (channel >= _channels) return 0f;
            int i = Mathf.Clamp((int)frame, 0, _frames - 1);
            int j = Mathf.Min(i + 1, _frames - 1);
            float a = _map[2 + i * _channels + channel], b = _map[2 + j * _channels + channel];
            return Mathf.Lerp(a, b, frame - i) / 255f;
        }
    }
}
