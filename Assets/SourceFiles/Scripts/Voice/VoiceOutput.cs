using UnityEngine;

namespace DonkaPhiPisa.Voice
{
    /// <summary>
    /// Thread-safe buffer of decoded voice samples (24 kHz mono) between the network and the audio thread.
    /// Waits for a few frames before playing (smooths out network jitter) and drops the oldest audio if it falls behind.
    /// </summary>
    public class VoiceJitterBuffer
    {
        private readonly float[] _buf;
        private int _read, _write, _count;
        private bool _buffering = true;
        private readonly int _startThreshold, _maxLatency;
        private readonly object _lock = new object();

        public VoiceJitterBuffer(int sampleRate, float startDelaySeconds = 0.12f, float maxLatencySeconds = 0.5f)
        {
            _buf = new float[sampleRate * 2];
            _startThreshold = Mathf.RoundToInt(sampleRate * startDelaySeconds);
            _maxLatency = Mathf.RoundToInt(sampleRate * maxLatencySeconds);
        }

        /// <summary>Adds n received samples. Called from the network side; drops the oldest audio if it's over the latency limit.</summary>
        public void Write(float[] src, int n)
        {
            lock (_lock)
            {
                for (int i = 0; i < n; i++)
                {
                    if (_count >= _buf.Length) { _read = (_read + 1) % _buf.Length; _count--; }
                    _buf[_write] = src[i];
                    _write = (_write + 1) % _buf.Length;
                    _count++;
                }
                // fell too far behind (e.g. a lag spike): skip ahead so the voice stays live
                while (_count > _maxLatency) { _read = (_read + 1) % _buf.Length; _count--; }
            }
        }

        /// <summary>Next sample, or 0 while (re)buffering. Called on the audio thread.</summary>
        public float Next()
        {
            lock (_lock)
            {
                if (_buffering)
                {
                    if (_count < _startThreshold) return 0f;
                    _buffering = false;
                }
                if (_count == 0) { _buffering = true; return 0f; }
                float s = _buf[_read];
                _read = (_read + 1) % _buf.Length;
                _count--;
                return s;
            }
        }
    }

    /// <summary>
    /// Plays one player's voice. Sits on a "Voice" object at their head with an AudioSource playing a constant
    /// "carrier" clip of 1s, so Unity does the 3D distance fade, panning and reverb zones; this multiplies the carrier
    /// by the voice samples (resampled from 24 kHz to the output rate) on the audio thread.
    /// An AudioLowPassFilter after it muffles the voice through walls.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class VoiceOutput : MonoBehaviour
    {
        public VoiceJitterBuffer Buffer;
        public int SourceRate = 24000;

        private int _outputRate;
        private double _phase;
        private float _a, _b;
        private bool _primed;

        private void Awake() => _outputRate = AudioSettings.outputSampleRate;

        /// <summary>Leaves normal speech alone and rounds off peaks above 0.7, so a boosted voice doesn't crackle.</summary>
        private static float SoftLimit(float x)
        {
            float a = x < 0f ? -x : x;
            if (a <= 0.7f) return x;
            float limited = 0.7f + 0.3f * (float)System.Math.Tanh((a - 0.7f) / 0.3f);
            return x < 0f ? -limited : limited;
        }

        /// <summary>Audio thread: multiplies the carrier by the voice, stepping through the 24 kHz samples at the output rate
        /// and blending between neighbours. Silence when there's no buffer yet.</summary>
        private void OnAudioFilterRead(float[] data, int channels)
        {
            VoiceJitterBuffer buffer = Buffer;
            if (buffer == null || _outputRate <= 0) { System.Array.Clear(data, 0, data.Length); return; }

            double step = (double)SourceRate / _outputRate;
            for (int i = 0; i < data.Length; i += channels)
            {
                if (!_primed) { _a = buffer.Next(); _b = buffer.Next(); _primed = true; }
                _phase += step;
                while (_phase >= 1.0) { _a = _b; _b = buffer.Next(); _phase -= 1.0; }
                float v = SoftLimit(_a + (_b - _a) * (float)_phase);
                for (int c = 0; c < channels; c++) data[i + c] *= v;
            }
        }
    }
}
