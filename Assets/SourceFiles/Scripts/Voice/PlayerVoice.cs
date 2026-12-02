using System;
using System.Collections.Generic;
using Concentus;
using Concentus.Enums;
using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Voice
{
    /// <summary>
    /// Proximity voice chat. Lives on the "Robot" object of the player prefab.
    ///
    /// LOCAL PLAYER: records the microphone, decides whether you're talking (voice activation, or hold the push-to-talk
    /// key, V by default; press N or use Settings to switch), warbles your voice if you're drunk, compresses it with Opus
    /// (~24 kbps, 48 kHz) and sends 20 ms packets to the server.
    /// SERVER: remembers how loud you are (the frat brother can hear you) and forwards each packet only to
    /// players within hearing range.
    /// EVERYONE ELSE: decodes it and plays it in 3D from your head, muffled if a wall is in the way.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Player Voice")]
    public class PlayerVoice : NetworkBehaviour
    {
        /// <summary>Server: every player's voice, for relaying and for the frat brother's hearing.</summary>
        public static readonly HashSet<PlayerVoice> ServerVoices = new HashSet<PlayerVoice>();

        private const string PrefPushToTalk = "voice.pushToTalk";
        private const string PrefMic = "voice.microphone";

        /// <summary>Saved microphone name ("" = automatic).</summary>
        public static string ChosenMicrophone
        {
            get => PlayerPrefs.GetString(PrefMic, "");
            set { PlayerPrefs.SetString(PrefMic, value ?? ""); PlayerPrefs.Save(); }
        }

        /// <summary>F8 toggles the voice debug overlay (mic level, packets sent/received).</summary>
        public static bool ShowDebugOverlay;

        /// <summary>Push-to-talk instead of voice activation. Saved on this computer. N or Settings toggles it.</summary>
        public static bool PushToTalk
        {
            get => PlayerPrefs.GetInt(PrefPushToTalk, 0) == 1;
            set { PlayerPrefs.SetInt(PrefPushToTalk, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        // Opus rate we encode at. Must NOT be 24000: the bundled Concentus 2.2.2 outputs silence/hiss instead of
        // the voice at 24 kHz in its speech modes (tested). 48 kHz works and matches what mics record anyway.
        private const int SampleRate = 48000;
        private const int FrameSize = SampleRate / 50; // 20 ms frames
        private const int MaxPacketBytes = 400;

        [Header("Hearing")]
        [Tooltip("Voices fade out completely at this distance (metres).")]
        public float hearingRange = 25f;
        [Tooltip("Full volume up to this distance.")]
        public float fullVolumeDistance = 3f;
        [Tooltip("How loud a voice still is halfway to the hearing range (0-1). Higher = carries further.")]
        [Range(0.05f, 1f)] public float halfRangeVolume = 0.65f;
        [Tooltip("Overall voice loudness. Above 1 is boosted; a soft limiter stops loud voices from crackling.")]
        [Range(0f, 6f)] public float voiceVolume = 3.5f;

        [Header("Microphone")]
        [Tooltip("Voice activation: how loud you have to be to transmit (RMS 0-1). Raise it if background noise keeps your mic open.")]
        [Range(0.001f, 0.2f)] public float activationThreshold = 0.015f;
        [Tooltip("Keep transmitting this long after you stop talking, so the ends of words don't get cut off.")]
        public float activationHold = 0.4f;
        [Tooltip("Boost quiet microphones so everyone sounds about equally loud.")]
        public bool autoGain = true;
        [Tooltip("Most that auto gain will boost a quiet mic.")]
        [Range(1f, 12f)] public float maxAutoGain = 8f;
        [Range(0f, 4f)] public float micGain = 1f;
        [Tooltip("Opus bitrate in bits per second. 24000 is clear speech; lower saves bandwidth.")]
        public int bitrate = 24000;

        [Header("Walls")]
        public bool muffleThroughWalls = true;
        [Tooltip("Low-pass cutoff (Hz) when a wall is between you.")]
        public float muffledCutoff = 900f;
        [Range(0f, 1f)] public float muffledVolume = 0.55f;

        [Header("Drunk voice")]
        public bool drunkVoice = true;
        [Tooltip("How much your voice warbles at full drunkenness.")]
        [Range(0f, 1f)] public float drunkWarble = 1f;

        [Header("Testing")]
        [Tooltip("Hear your own voice (after compression and drunk effects). Handy for testing alone. Wear headphones.")]
        public bool hearMyself;

        /// <summary>Your own player's voice (for Settings: mic picker, level meter, test), or null when not in a game.</summary>
        public static PlayerVoice Local { get; private set; }

        /// <summary>Local player: the microphone in use, or null if none works.</summary>
        public string CurrentMicrophone => _micFailed || _micClip == null ? null : _device;

        /// <summary>Local player: how loud the mic is right now (RMS 0-1) and how loud it has to be to transmit.</summary>
        public float MicLevel => _lastLevel;
        public float ActivationLevel => _effectiveThreshold;

        /// <summary>Local player: hear yourself through the voice codec, to test your mic (wear headphones).</summary>
        public bool HearMyself
        {
            get => hearMyself;
            set { hearMyself = value; if (value) _monitorRaw = false; _hasLastSeq = false; }
        }

        /// <summary>Local player: is your mic sending right now?</summary>
        public bool IsTransmitting { get; private set; }

        /// <summary>Server: how loud this player is talking (0 = quiet, 1 = yelling), fades when they stop.</summary>
        public float ServerLoudness { get; private set; }

        /// <summary>This player is talking right now (on this computer: your mic is sending, or we're hearing them).</summary>
        public bool Speaking => isLocalPlayer ? IsTransmitting : Time.time - _heardAt < 0.3f;

        /// <summary>Server: talked within the last moment.</summary>
        public bool ServerIsTalking => Time.time - _serverLastVoice < 0.3f;

        // ---- capture (local) ----
        private string _device;
        private AudioClip _micClip;
        private int _micRate, _micReadPos;
        private float[] _micChunk = new float[4096];
        private double _resamplePhase;
        private float _prevMicSample;
        private readonly float[] _frame = new float[FrameSize];
        private int _frameFill;
        private readonly short[] _pcmOut = new short[FrameSize];
        private readonly byte[] _packet = new byte[MaxPacketBytes];
        private IOpusEncoder _encoder;
        private ushort _sendSeq;
        private float _holdUntil;
        private bool _micFailed;

        // silent-mic detection: virtual/disconnected mics (or a Mac without mic permission) record pure zeros
        private const float SilentMicTimeout = 2f;
        private float _micStartTime;
        private bool _micHasSignal;
        private readonly HashSet<string> _silentDevices = new HashSet<string>();

        // drunk warble (modulated delay line)
        private readonly float[] _warble = new float[2048];
        private int _warbleWrite;
        private double _wobblePhase, _wowPhase, _swayPhase;

        // ---- playback (everyone else, or yourself with hearMyself) ----
        private IOpusDecoder _decoder;
        private readonly short[] _pcmIn = new short[5760];
        private readonly float[] _floatIn = new float[5760];
        private VoiceJitterBuffer _buffer;
        private AudioSource _source;
        private AudioLowPassFilter _lowPass;
        private ushort _lastSeq;
        private bool _hasLastSeq;
        private float _nextWallCheck, _wallBlend;

        // ---- server ----
        private float _serverLastVoice;

        // ---- debug ----
        private float _lastLevel;
        private float _noiseFloor = 0.003f;   // background level of this mic, tracked over time
        private float _effectiveThreshold;
        private float _agcGain = 1f;
        private const float AgcTargetRms = 0.2f;
        private int _packetsSent, _packetsReceived;

        // ---- speaker icon (issue #262) ----
        private float _heardAt = -10f;   // when we last got a packet of this player's voice
        private float _heardLevel;       // how loud it was (0-1), smoothed
        private float _iconAlpha;
        private DonkaPhiPisa.Health.PlayerHealth _health;
        private static Texture2D _speakerIcon;

        // ---- toast ----
        private string _toast;
        private float _toastUntil;
        private GUIStyle _toastStyle;

        // =====================================================================
        // Lifecycle
        // =====================================================================

        public override void OnStartServer() => ServerVoices.Add(this);
        public override void OnStopServer()
        {
            ServerVoices.Remove(this);
        }

        /// <summary>Your own player: becomes <see cref="Local"/>, keeps running in the background and starts the mic.</summary>
        public override void OnStartLocalPlayer()
        {
            // keep capturing/playing voice even if this window loses focus (otherwise Unity throttles or pauses)
            Application.runInBackground = true;
            Local = this;
            StartMicrophone();
            // push-to-talk is remembered per computer, so make it obvious when it's on
            if (PushToTalk) Toast($"Push-to-talk is ON (hold {Keybinds.KeyName(GameAction.PushToTalk)} to talk). Press N for open mic.", 6f);
        }

        private void OnDestroy()
        {
            DebugOptions.RemoveInfo(this);
            if (Local == this) Local = null;
            if (_micClip != null) Microphone.End(_device);
        }

/// <summary>Server: fades the loudness. Your own player: F8 / test keys / N, and reads the mic. Everyone: wall muffle.</summary>
        private void Update()
        {
            if (isServer) ServerLoudness = Mathf.MoveTowards(ServerLoudness, 0f, Time.deltaTime * 2f);

            if (isLocalPlayer)
            {
                if (KeyPressed(KeyDebug)) ShowDebugOverlay = !ShowDebugOverlay;
                HandleTestKeys();
                HandleModeToggle();
                CaptureMicrophone();
            }

            UpdateWallMuffle();
        }

        // =====================================================================
        // Microphone -> packets (local player)
        // =====================================================================

        private void StartMicrophone() => StartMicrophone(null);

        /// <summary>Opens forcedDevice (or the best mic, see <see cref="PickMicrophone"/>) at 48 kHz if it can, and makes the
        /// Opus encoder the first time. Marks the mic as failed if there's none or it won't start.</summary>
        private void StartMicrophone(string forcedDevice)
        {
            if (Microphone.devices.Length == 0)
            {
                Debug.LogWarning("[PlayerVoice] No microphone found, so you can hear others but they can't hear you.");
                _micFailed = true;
                return;
            }

            _device = forcedDevice ?? PickMicrophone(_silentDevices);
            Debug.Log("[PlayerVoice] Microphones on this computer: " + string.Join(", ", Microphone.devices));
            Microphone.GetDeviceCaps(_device, out int minRate, out int maxRate);
            _micRate = (minRate == 0 && maxRate == 0) ? 48000 : Mathf.Clamp(48000, minRate, maxRate);
            _micClip = Microphone.Start(_device, true, 1, _micRate);
            if (_micClip == null)
            {
                Debug.LogWarning("[PlayerVoice] Couldn't start the microphone (permission denied?).");
                _micFailed = true;
                return;
            }
            _micRate = _micClip.frequency;
            _micReadPos = 0;
            _resamplePhase = 0;
            _frameFill = 0;
            _micStartTime = Time.time;
            _micHasSignal = false;
            Debug.Log($"[PlayerVoice] Using microphone '{_device}' at {_micRate} Hz, {_micClip.channels} channel(s).");

            if (_encoder != null) return;
            _encoder = OpusCodecFactory.CreateEncoder(SampleRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            _encoder.Bitrate = bitrate;
            _encoder.Complexity = 5;
            _encoder.UseInbandFEC = true;
            _encoder.PacketLossPercent = 10;
            _encoder.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
        }

        /// <summary>
        /// The saved mic if it's still plugged in; otherwise avoid Bluetooth headsets (AirPods etc.): opening their mic
        /// switches them to low-quality "headset" mode, and on macOS that can silence Unity's audio output completely.
        /// </summary>
        private static string PickMicrophone(HashSet<string> skip)
        {
            string[] devices = Microphone.devices;
            string saved = ChosenMicrophone;
            if (!string.IsNullOrEmpty(saved) && Array.IndexOf(devices, saved) >= 0 && !skip.Contains(saved)) return saved;

            // best: a real, wired/built-in mic; then anything not Bluetooth; then anything at all
            foreach (string d in devices) if (!skip.Contains(d) && !LooksBluetooth(d) && !LooksVirtual(d)) return d;
            foreach (string d in devices) if (!skip.Contains(d) && !LooksBluetooth(d)) return d;
            foreach (string d in devices) if (!skip.Contains(d)) return d;
            return null;
        }

        /// <summary>Software "microphones" that usually record nothing (streaming, meeting and routing apps).</summary>
        private static bool LooksVirtual(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("steam") || n.Contains("nvidia") || n.Contains("broadcast") || n.Contains("virtual") ||
                   n.Contains("vb-audio") || n.Contains("cable output") || n.Contains("voicemeeter") || n.Contains("zoom") ||
                   n.Contains("teams") || n.Contains("blackhole") || n.Contains("loopback") || n.Contains("soundflower") ||
                   n.Contains("aggregate") || n.Contains("oculus") || n.Contains("obs") || n.Contains("discord") ||
                   n.Contains("krisp") || n.Contains("stereo mix");
        }

        /// <summary>The current mic recorded pure silence: remember it and try the next one.</summary>
        private void TrySilentMicFallback()
        {
            string silent = _device;
            if (silent != null) _silentDevices.Add(silent);
            Debug.LogWarning($"[PlayerVoice] Microphone '{silent}' records only silence.");

            if (_micClip != null) Microphone.End(_device);
            _micClip = null;

            string next = PickMicrophone(_silentDevices);
            if (next != null)
            {
                Toast($"Mic '{silent}' is silent, trying '{next}'", 3f);
                StartMicrophone(next);
                return;
            }

            _micFailed = true;
            string help = Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer
                ? "Allow Unity in System Settings > Privacy & Security > Microphone, then restart Unity."
                : "Check Settings > Privacy & security > Microphone > Let desktop apps access your microphone.";
            Debug.LogWarning("[PlayerVoice] Every microphone is silent, so nobody can hear you. " + help);
            Toast("Every microphone is silent. " + help, 10f);
        }

        private static bool LooksBluetooth(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("airpods") || n.Contains("bluetooth") || n.Contains("headset") || n.Contains("beats") ||
                   n.Contains("buds") || n.Contains("hands-free") || n.Contains("handsfree") || n.Contains("bose") || n.Contains("sony wh");
        }

        /// <summary>Local player: switch to this microphone and remember it (null or "" = pick automatically).</summary>
        public void UseMicrophone(string device)
        {
            ChosenMicrophone = device;
            if (_micClip != null) Microphone.End(_device);
            _micClip = null;
            _micFailed = false;
            if (!string.IsNullOrEmpty(device)) _silentDevices.Remove(device); // picking it by hand gives it another chance
            StartMicrophone(string.IsNullOrEmpty(device) ? null : device);
            string now = CurrentMicrophone ?? "none";
            Toast($"Mic: {now}" + (now != "none" && LooksBluetooth(now) ? "  (Bluetooth mics can mute game audio on Mac)" : ""));
        }

        /// <summary>Whether a mic's name suggests a Bluetooth headset (for a warning in Settings).</summary>
        public static bool IsBluetoothMic(string name) => !string.IsNullOrEmpty(name) && LooksBluetooth(name);

        /// <summary>Local player, every frame: reads whatever the mic recorded since last time (skipping a big backlog) and
        /// feeds it on. Switches to another mic if this one stays completely silent.</summary>
        private void CaptureMicrophone()
        {
            if (_micFailed || _micClip == null) return;

            // a mic that never produces a single non-zero sample is dead (virtual device, unplugged, no permission)
            if (!_micHasSignal && Time.time - _micStartTime > SilentMicTimeout)
            {
                TrySilentMicFallback();
                return;
            }

            int total = _micClip.samples;
            if (total <= 0) return;

            int pos = Microphone.GetPosition(_device);
            if (pos < 0) return;
            // Unity can briefly report positions outside the clip (right after a mic starts or switches): wrap them
            pos %= total;
            if (_micReadPos < 0 || _micReadPos >= total) _micReadPos = pos;
            if (pos == _micReadPos) return;

            int available = (pos - _micReadPos + total) % total;
            // fell far behind (a hitch): skip to the most recent 100 ms so the voice stays live
            int maxBacklog = Mathf.Max(_micRate / 10, FrameSize);
            if (available > maxBacklog)
            {
                _micReadPos = (pos - maxBacklog + total) % total;
                available = maxBacklog;
            }
            if (available > _micChunk.Length) _micChunk = new float[Mathf.NextPowerOfTwo(available)];

            // read up to the end of the looping clip, then from the start
            int first = Mathf.Min(available, total - _micReadPos);
            ReadMic(_micReadPos, first, 0);
            if (available > first) ReadMic(0, available - first, first);
            _micReadPos = pos;

            if (!_micHasSignal)
            {
                for (int i = 0; i < available; i++)
                    if (_micChunk[i] != 0f) { _micHasSignal = true; break; }
            }

            Resample(_micChunk, available);
        }

        private float[] _readTemp = new float[1];

        /// <summary>Copies count mic samples from the looping clip into _micChunk at into, averaging stereo mics to mono.</summary>
        private void ReadMic(int offset, int count, int into)
        {
            if (count <= 0) return;
            // some USB mics record in stereo: GetData then returns interleaved L,R,L,R... so average to mono
            int channels = Mathf.Max(1, _micClip.channels);
            int need = count * channels;
            if (_readTemp.Length != need) _readTemp = new float[need];
            _micClip.GetData(_readTemp, offset);

            if (channels == 1)
            {
                Array.Copy(_readTemp, 0, _micChunk, into, count);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++) sum += _readTemp[i * channels + c];
                _micChunk[into + i] = sum / channels;
            }
        }

        /// <summary>Streams mic audio at whatever rate the mic gives us to the voice rate, 48 kHz (linear interpolation).</summary>
        private void Resample(float[] src, int count)
        {
            if (count <= 0) return;
            double step = (double)_micRate / SampleRate;
            while (true)
            {
                int i0 = (int)Math.Floor(_resamplePhase);
                if (i0 + 1 >= count) break;
                float a = i0 < 0 ? _prevMicSample : src[i0];
                float b = src[i0 + 1];
                float s = a + (b - a) * (float)(_resamplePhase - i0);

                _frame[_frameFill++] = s * micGain;
                if (_frameFill == FrameSize) { _frameFill = 0; ProcessFrame(); }

                _resamplePhase += step;
            }
            _resamplePhase -= count;
            _prevMicSample = src[count - 1];
        }

        /// <summary>One 20 ms frame: decides if you're talking (push-to-talk or voice activation), applies auto gain, Mic Volume
        /// and the drunk warble, then Opus-encodes it and sends it to the server.</summary>
        private void ProcessFrame()
        {
            float sum = 0f;
            for (int i = 0; i < FrameSize; i++) sum += _frame[i] * _frame[i];
            float rms = Mathf.Sqrt(sum / FrameSize);

            // learn this mic's background noise: drop quickly to quiet moments, rise slowly
            _noiseFloor = rms < _noiseFloor ? Mathf.Lerp(_noiseFloor, rms, 0.2f) : Mathf.Lerp(_noiseFloor, rms, 0.002f);
            // talk trigger: the set threshold, lowered for quiet mics (but always well above their background noise)
            _effectiveThreshold = Mathf.Min(activationThreshold, Mathf.Max(_noiseFloor * 4f, 0.004f))
                                  / Mathf.Max(0.05f, GameSettings.MicSensitivity); // Settings: Voice Activation Sensitivity

            bool talking;
            if (PushToTalk) talking = PushToTalkHeld();
            else
            {
                if (rms >= _effectiveThreshold) _holdUntil = Time.time + activationHold;
                talking = Time.time < _holdUntil;
            }

            // auto gain: while speaking, steer the volume toward a steady level so quiet mics are audible
            if (autoGain)
            {
                if (talking && rms >= _effectiveThreshold)
                {
                    // never boost so much that the mic's background hiss itself becomes audible static
                    float hissLimit = Mathf.Max(1f, 0.03f / Mathf.Max(_noiseFloor, 1e-4f)); // was 0.01: noisy laptop mics were barely boosted
                    float desired = Mathf.Clamp(AgcTargetRms / Mathf.Max(rms, 1e-4f), 1f, Mathf.Min(maxAutoGain, hissLimit));
                    _agcGain = Mathf.Lerp(_agcGain, desired, desired < _agcGain ? 0.5f : 0.05f); // duck fast, rise slowly
                }
                if (_agcGain > 1.001f)
                    for (int i = 0; i < FrameSize; i++)
                        _frame[i] = Mathf.Clamp(_frame[i] * _agcGain, -1f, 1f);
            }

            // Settings: Mic Volume, after auto gain so it isn't evened out again (0 = muted)
            float micVolume = GameSettings.MicVolume;
            if (micVolume < 0.01f) talking = false;
            else if (Mathf.Abs(micVolume - 1f) > 0.01f)
                for (int i = 0; i < FrameSize; i++)
                    _frame[i] = Mathf.Clamp(_frame[i] * micVolume, -1f, 1f);

            // always run the warble so the delay line stays continuous
            float drunk = drunkVoice ? DrunkEffects.LocalLevel * drunkWarble : 0f;
            if (drunk > 0.001f) Warble(_frame, drunk);

            // F9 test: hear exactly what your mic records (after boost), before compression and networking
            if (_monitorRaw)
            {
                EnsurePlayback();
                _buffer.Write(_frame, FrameSize);
            }

            _lastLevel = rms;
            IsTransmitting = talking;
            if (!talking) return;

            for (int i = 0; i < FrameSize; i++)
                _pcmOut[i] = (short)Mathf.Clamp(Mathf.RoundToInt(_frame[i] * 32767f), short.MinValue, short.MaxValue);

            int length = _encoder.Encode(_pcmOut, FrameSize, _packet, _packet.Length);
            if (length <= 0) return;

            byte[] data = new byte[length];
            Buffer.BlockCopy(_packet, 0, data, 0, length);
            _sendSeq++;
            byte loudness = (byte)Mathf.RoundToInt(Loudness01(rms) * 255f);

            if (_packetsSent == 0) Debug.Log("[PlayerVoice] Your mic picked up your voice; sending it to the server.");
            CmdVoice(data, _sendSeq, loudness);
            _packetsSent++;
            if (hearMyself) ReceivePacket(data, _sendSeq);
        }

        /// <summary>Drunk voice: a wobbling delay line bends the pitch up and down (vibrato + slow "wow").</summary>
        private void Warble(float[] samples, float amount)
        {
            double wobbleStep = 2.0 * Math.PI * 5.5 / SampleRate;
            double wowStep = 2.0 * Math.PI * 0.6 / SampleRate;
            double swayStep = 2.0 * Math.PI * 1.3 / SampleRate;
            int n = _warble.Length;

            for (int i = 0; i < samples.Length; i++)
            {
                _warble[_warbleWrite] = samples[i];

                // delay always stays positive: base grows with how drunk you are
                double delayMs = 2.0 + 10.0 * amount + amount * (3.5 * Math.Sin(_wobblePhase) + 6.0 * Math.Sin(_wowPhase));
                double delay = delayMs * SampleRate / 1000.0;
                double readPos = _warbleWrite - delay;
                while (readPos < 0) readPos += n;
                int r0 = (int)readPos;
                int r1 = (r0 + 1) % n;
                float frac = (float)(readPos - r0);
                float delayed = _warble[r0] + (_warble[r1] - _warble[r0]) * frac;

                // and a little slurred volume sway
                float sway = 1f - 0.15f * amount * (0.5f + 0.5f * (float)Math.Sin(_swayPhase));
                samples[i] = delayed * sway;

                _warbleWrite = (_warbleWrite + 1) % n;
                _wobblePhase += wobbleStep;
                _wowPhase += wowStep;
                _swayPhase += swayStep;
            }
            if (_wobblePhase > 2 * Math.PI) _wobblePhase -= 2 * Math.PI;
            if (_wowPhase > 2 * Math.PI) _wowPhase -= 2 * Math.PI;
            if (_swayPhase > 2 * Math.PI) _swayPhase -= 2 * Math.PI;
        }

        /// <summary>Maps loudness to 0 (quiet talking, about -40 dB) .. 1 (yelling, about -8 dB).</summary>
        private static float Loudness01(float rms)
        {
            float db = 20f * Mathf.Log10(Mathf.Max(rms, 1e-5f));
            return Mathf.InverseLerp(-40f, -8f, db);
        }

        // =====================================================================
        // Network
        // =====================================================================

/// <summary>Server: notes how loud you are (for the frat brother's hearing) and forwards the packet to every player in
/// hearing range, or linked by walkie-talkie. Logs who it reaches every 10 s.</summary>
        [Command(channel = Channels.Unreliable)]
        private void CmdVoice(byte[] data, ushort seq, byte loudness)
        {
            if (data == null || data.Length == 0 || data.Length > MaxPacketBytes) return;

            _serverLastVoice = Time.time;
            ServerLoudness = Mathf.Max(ServerLoudness, loudness / 255f);

            // only send it to people close enough to hear it
            float range = hearingRange + 5f;
            int sentTo = 0;
            float nearest = float.MaxValue;
            foreach (PlayerVoice other in ServerVoices)
            {
                if (other == null || other == this || other.connectionToClient == null) continue;
                float distance = Vector3.Distance(other.transform.position, transform.position);
                nearest = Mathf.Min(nearest, distance);
                if (distance > range && !WalkieTalkie.Linked(this, other)) continue; // out of earshot, unless on the radio
                TargetVoice(other.connectionToClient, data, seq);
                sentTo++;
            }

            // server console: say (at most every 10 s) who this voice reaches, so problems are obvious
            if (Time.time >= _nextRelayLog)
            {
                _nextRelayLog = Time.time + 10f;
                string where = nearest < float.MaxValue ? $" (nearest player {nearest:0.0} m away, range {range:0} m)" : " (no other players connected)";
                Debug.Log($"[PlayerVoice] Server: relaying {name} (netId {netId}) to {sentTo} player(s){where}.");
            }
        }

        private float _nextRelayLog;

        [TargetRpc(channel = Channels.Unreliable)]
        private void TargetVoice(NetworkConnectionToClient target, byte[] data, ushort seq) => ReceivePacket(data, seq);

        // =====================================================================
        // Packets -> speaker (everyone who hears this player)
        // =====================================================================

        /// <summary>Every listener: decodes a packet into the jitter buffer. Drops late ones, and lets Opus fill in a few
        /// lost ones.</summary>
        private void ReceivePacket(byte[] data, ushort seq)
        {
            if (_packetsReceived == 0 && !isLocalPlayer)
                Debug.Log($"[PlayerVoice] Receiving voice from {name} (netId {netId}); playing it from their head.");
            _packetsReceived++;
            EnsurePlayback();

            if (_hasLastSeq)
            {
                int gap = (short)(seq - _lastSeq);
                if (gap <= 0) return; // late or duplicate
                // a few packets lost: let Opus fill the hole instead of clicking
                if (gap > 1 && gap <= 4)
                    for (int k = 1; k < gap; k++)
                        PushDecoded(_decoder.Decode(ReadOnlySpan<byte>.Empty, _pcmIn.AsSpan(0, FrameSize), FrameSize));
            }
            _lastSeq = seq;
            _hasLastSeq = true;

            PushDecoded(_decoder.Decode(data, _pcmIn.AsSpan(), _pcmIn.Length));
        }

        /// <summary>Turns decoded samples into floats at the listener's voice volume (silent if muted) and buffers them.</summary>
        private void PushDecoded(int samples)
        {
            if (samples <= 0) return;
            float gain = voiceVolume * DonkaPhiPisa.UI.GameSettings.VoiceVolume / 32768f; // the listener's Voice Chat Volume setting too
            if (VoiceMutes.IsMuted(netIdentity)) gain = 0f; // muted from the Tab player list
            else
            {
                // for the speaker icon over their head: they're talking, and this loud
                int peak = 0;
                for (int i = 0; i < samples; i += 8) { int a = Math.Abs((int)_pcmIn[i]); if (a > peak) peak = a; }
                _heardAt = Time.time;
                _heardLevel = Mathf.Max(_heardLevel * 0.8f, Mathf.Clamp01(peak / 12000f));
            }
            for (int i = 0; i < samples; i++) _floatIn[i] = _pcmIn[i] * gain;
            _buffer.Write(_floatIn, samples);
        }

        /// <summary>Makes the decoder and the "Voice" object at head height the first time something plays: a looping carrier
        /// AudioSource, then VoiceOutput, then the wall low-pass, in that order.</summary>
        private void EnsurePlayback()
        {
            if (_decoder == null) _decoder = OpusCodecFactory.CreateDecoder(SampleRate, 1);
            if (_source != null) return;

            _buffer = new VoiceJitterBuffer(SampleRate);

            // the voice comes out of a point at head height
            GameObject go = new GameObject("Voice");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1.6f, 0f);

            _source = go.AddComponent<AudioSource>();
            int outRate = AudioSettings.outputSampleRate;
            AudioClip carrier = AudioClip.Create("VoiceCarrier", outRate, 1, outRate, false);
            float[] ones = new float[outRate];
            for (int i = 0; i < ones.Length; i++) ones[i] = 1f;
            carrier.SetData(ones, 0);
            _source.clip = carrier;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.dopplerLevel = 0f;
            _source.spread = 0f;
            bool self = isLocalPlayer; // hearMyself: in your head, not in 3D
            _source.spatialBlend = self ? 0f : 1f;
            ApplyFalloff();

            VoiceOutput output = go.AddComponent<VoiceOutput>(); // after the AudioSource...
            output.Buffer = _buffer;
            output.SourceRate = SampleRate;

            _lowPass = go.AddComponent<AudioLowPassFilter>();   // ...and before the low-pass, so walls muffle the voice
            _lowPass.cutoffFrequency = 22000f;

            _source.Play();
        }

        /// <summary>
        /// How a voice fades with distance: full volume up close, still clearly audible across a room
        /// (halfRangeVolume at half the range), then a gentle fade to silence at hearingRange.
        /// (Unity's linear fade dropped off too early, so nearby voices sounded quiet.)
        /// </summary>
        private void ApplyFalloff()
        {
            if (_source == null) return;
            float range = Mathf.Max(1f, hearingRange);
            float full = Mathf.Clamp01(fullVolumeDistance / range);
            var curve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(full, 1f),
                new Keyframe(Mathf.Max(full + 0.01f, 0.5f), Mathf.Clamp01(halfRangeVolume)),
                new Keyframe(1f, 0f));
            for (int i = 1; i < curve.length - 1; i++) curve.SmoothTangents(i, 0f);
            _source.rolloffMode = AudioRolloffMode.Custom;
            _source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);
            _source.minDistance = Mathf.Min(fullVolumeDistance, range);
            _source.maxDistance = range;
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            ApplyFalloff(); // tweak the falloff live in Play mode
        }

        /// <summary>Muffle the voice when there's a wall between the speaker and whoever is listening.</summary>
        private void UpdateWallMuffle()
        {
            if (_source == null || _lowPass == null) return;
            bool self = isLocalPlayer;

            if (Time.time >= _nextWallCheck)
            {
                _nextWallCheck = Time.time + 0.2f;
                bool blocked = false;
                if (muffleThroughWalls && !self)
                {
                    AudioListener listener = FindListener();
                    if (listener != null) blocked = !NPCVision.Clear(listener.transform.position, _source.transform.position);
                }
                _wallTarget = blocked ? 1f : 0f;
            }

            _wallBlend = Mathf.MoveTowards(_wallBlend, _wallTarget, Time.deltaTime * 4f);
            _lowPass.cutoffFrequency = Mathf.Lerp(22000f, muffledCutoff, _wallBlend);
            _source.volume = Mathf.Lerp(1f, muffledVolume, _wallBlend);
            UpdateRadio(self);
        }

        // ---------------- walkie-talkies ----------------

        private AudioHighPassFilter _radioHighPass;
        private AudioDistortionFilter _radioCrackle;
        private float _radioBlend, _nextRadioCheck;
        private bool _onRadio;

        /// <summary>
        /// Out of earshot but you both have walkie-talkies: the voice comes through the radio, in your head, thin and
        /// crackly, instead of from where they're standing (WalkieTalkie).
        /// </summary>
        private void UpdateRadio(bool self)
        {
            if (self) return;
            if (Time.time >= _nextRadioCheck)
            {
                _nextRadioCheck = Time.time + 0.25f;
                Mirror.NetworkIdentity me = Mirror.NetworkClient.localPlayer;
                Component mine = me != null ? me.GetComponentInChildren<PlayerVoice>() : null;
                AudioListener listener = FindListener();
                float distance = listener != null ? Vector3.Distance(listener.transform.position, _source.transform.position) : 0f;
                _onRadio = WalkieTalkie.Linked(mine, this) && distance > hearingRange * 0.6f;
            }
            _radioBlend = Mathf.MoveTowards(_radioBlend, _onRadio ? 1f : 0f, Time.deltaTime * 3f);
            if (_radioBlend <= 0f && _radioHighPass == null) return;
            if (_radioHighPass == null)
            {
                _radioHighPass = _source.gameObject.AddComponent<AudioHighPassFilter>();
                _radioCrackle = _source.gameObject.AddComponent<AudioDistortionFilter>();
            }
            _source.spatialBlend = 1f - _radioBlend;                 // in your head on the radio
            _radioHighPass.cutoffFrequency = Mathf.Lerp(10f, 450f, _radioBlend);
            _radioCrackle.distortionLevel = 0.35f * _radioBlend;
            if (_radioBlend > 0f)
            {
                _lowPass.cutoffFrequency = Mathf.Min(_lowPass.cutoffFrequency, Mathf.Lerp(22000f, 3200f, _radioBlend));
                _source.volume = Mathf.Lerp(_source.volume, 0.85f, _radioBlend);
            }
        }

        private float _wallTarget;
        private static AudioListener _listener;

        private static AudioListener FindListener()
        {
            if (_listener != null && _listener.isActiveAndEnabled) return _listener;
            foreach (AudioListener l in FindObjectsByType<AudioListener>())
                if (l.isActiveAndEnabled) { _listener = l; break; }
            return _listener;
        }

        // =====================================================================
        // Input + toast
        // =====================================================================

        private void HandleModeToggle()
        {
            if (!KeyPressed(KeyMode)) return;
            PushToTalk = !PushToTalk;
            _holdUntil = 0f;
            Toast(PushToTalk ? $"Voice: push-to-talk (hold {Keybinds.KeyName(GameAction.PushToTalk)})" : "Voice: open mic");
        }

        private static bool PushToTalkHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Held(GameAction.PushToTalk);
#else
            return Input.GetKey(KeyCode.V);
#endif
        }

        // ---------------- self tests (local player) ----------------

        private bool _monitorRaw;

        /// <summary>
        /// F9: hear your raw mic (no compression, no network).
        /// F10: hear yourself after Opus compression + decompression (no network).
        /// If F9 is static, the mic/device is the problem. If F9 is clean but F10 is static, it's the codec.
        /// If both are clean but other players hear static, it's the network/playback on their side.
        /// </summary>
        private void HandleTestKeys()
        {
            if (KeyPressed(VoiceKey.TestRaw))
            {
                _monitorRaw = !_monitorRaw;
                if (_monitorRaw) hearMyself = false;
                _hasLastSeq = false;
                Toast(_monitorRaw ? "TEST: hearing your RAW mic (F9 to stop). Wear headphones." : "Raw mic test off", 4f);
            }
            if (KeyPressed(VoiceKey.TestCodec))
            {
                hearMyself = !hearMyself;
                if (hearMyself) _monitorRaw = false;
                _hasLastSeq = false;
                Toast(hearMyself ? "TEST: hearing yourself through the voice codec (F10 to stop). Wear headphones." : "Codec test off", 4f);
            }
        }

        private enum VoiceKey { Mode, Debug, TestRaw, TestCodec }
        private const VoiceKey KeyMode = VoiceKey.Mode, KeyDebug = VoiceKey.Debug;

        /// <summary>The fixed voice keys: N (push-to-talk / open mic), F8 (debug), F9 / F10 (self tests).
        /// False while typing in chat.</summary>
        private static bool KeyPressed(VoiceKey key)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            if (k == null || Keybinds.Blocked) return false; // typing in the text chat
            switch (key)
            {
                case VoiceKey.Mode: return k.nKey.wasPressedThisFrame;
                case VoiceKey.TestRaw: return k.f9Key.wasPressedThisFrame;
                case VoiceKey.TestCodec: return k.f10Key.wasPressedThisFrame;
                default: return k.f8Key.wasPressedThisFrame;
            }
#else
            switch (key)
            {
                case VoiceKey.Mode: return Input.GetKeyDown(KeyCode.N);
                case VoiceKey.TestRaw: return Input.GetKeyDown(KeyCode.F9);
                case VoiceKey.TestCodec: return Input.GetKeyDown(KeyCode.F10);
                default: return Input.GetKeyDown(KeyCode.F8);
            }
#endif
        }

        private void Toast(string text, float seconds = 2f)
        {
            _toast = text;
            _toastUntil = Time.time + seconds;
        }

/// <summary>Draws this voice's F8 debug line, and for your own player the current toast message at the top of the screen.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (ShowDebugOverlay) DrawDebugLine();
            DrawSpeakerIcon();
            if (!isLocalPlayer) return;
            if (_micFailed && Microphone.devices.Length == 0 && Time.time < 8f) Toast("No microphone: others can't hear you");
            if (string.IsNullOrEmpty(_toast) || Time.time > _toastUntil) return;

            _toastStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 14, wordWrap = true };
            _toastStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(20f, 40f, Screen.width - 40f, 44f), _toast, _toastStyle);
        }

        // ---------------- speaker icon (issue #262) ----------------

        /// <summary>
        /// A speaker over the head of anyone you can hear talking (it pulses with how loud they are and fades when they
        /// stop), smaller the further off they are. For you: a small one beside your hotbar while your mic is sending,
        /// so you know you're being heard. Not over dead players or people you've muted.
        /// </summary>
        private void DrawSpeakerIcon()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (GetComponent<DonkaPhiPisa.Networking.LobbyMember>() != null) return; // the lobby lists who's talking itself
            if (_health == null) _health = GetComponent<DonkaPhiPisa.Health.PlayerHealth>();
            bool dead = _health != null && _health.isDead;

            bool talking = isLocalPlayer ? IsTransmitting : Time.time - _heardAt < 0.3f;
            _iconAlpha = Mathf.MoveTowards(_iconAlpha, talking && !dead ? 1f : 0f, Time.unscaledDeltaTime / (talking ? 0.08f : 0.35f));
            if (!isLocalPlayer) _heardLevel = Mathf.MoveTowards(_heardLevel, 0f, Time.unscaledDeltaTime * 2f);
            if (_iconAlpha <= 0.01f) return;

            float s = HudTheme.Scale;
            float level = isLocalPlayer ? Mathf.Clamp01(Loudness01(_lastLevel)) : _heardLevel;
            Rect r;
            if (isLocalPlayer)
            {
                // to the left of the hotbar
                var hud = GetComponent<DonkaPhiPisa.Inventory.InventoryHUD>();
                if (hud != null && hud.Hidden) return; // dead: the hotbar's gone
                Rect bar = hud != null ? hud.HotbarRect : new Rect(Screen.width / 2f - 160f * s, Screen.height - 92f * s, 320f * s, 72f * s);
                float size = 34f * s;
                r = new Rect(bar.x - size - 14f * s, bar.center.y - size / 2f, size, size);
            }
            else
            {
                Camera cam = Camera.main;
                if (cam == null) return;
                Vector3 head = HeadTop();
                Vector3 p = cam.WorldToScreenPoint(head);
                if (p.z <= 0.1f) return; // behind you
                float distance = Vector3.Distance(cam.transform.position, head);
                if (distance > hearingRange + 5f && !WalkieTalkie.Linked(Local, this)) return;
                float size = Mathf.Lerp(40f, 20f, Mathf.InverseLerp(2f, hearingRange, distance)) * s;
                r = new Rect(p.x - size / 2f, Screen.height - p.y - size / 2f, size, size);
            }

            // a little bigger and brighter the louder they are
            float grow = 1f + 0.18f * level;
            r = new Rect(r.center.x - r.width * grow / 2f, r.center.y - r.height * grow / 2f, r.width * grow, r.height * grow);
            Texture2D icon = SpeakerIcon();
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f * _iconAlpha); // drop shadow, readable on bright and dark
            GUI.DrawTexture(new Rect(r.x + 2f * s, r.y + 2f * s, r.width, r.height), icon);
            Color tint = Color.Lerp(new Color(0.85f, 0.95f, 0.85f), HudTheme.Green, 0.4f + 0.6f * level);
            tint.a = _iconAlpha;
            GUI.color = tint;
            GUI.DrawTexture(r, icon);
            GUI.color = old;
        }

        private Transform _headBone;
        private float _nextHeadSearch;

        /// <summary>
        /// Just above this player's head: their model's head bone (it follows crouching, emotes and every model's
        /// height), else a fixed height over their feet.
        /// </summary>
        private Vector3 HeadTop()
        {
            if ((_headBone == null || !_headBone.gameObject.activeInHierarchy) && Time.unscaledTime >= _nextHeadSearch)
            {
                _nextHeadSearch = Time.unscaledTime + 1f; // models can switch; look again now and then, not every frame
                _headBone = null;
                foreach (Animator animator in GetComponentsInChildren<Animator>())
                {
                    if (animator.isHuman && animator.avatar != null) _headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                    if (_headBone != null) break;
                }
                if (_headBone == null)
                    foreach (Transform t in GetComponentsInChildren<Transform>())
                        if (t.name.EndsWith("Head") && t.gameObject.activeInHierarchy) { _headBone = t; break; } // e.g. "mixamorig:Head"
            }
            return _headBone != null ? _headBone.position + Vector3.up * 0.35f : transform.position + Vector3.up * 2.05f;
        }

        /// <summary>A white speaker with two sound waves, drawn once (smoothed edges), tinted when drawn.</summary>
        public static Texture2D SpeakerIcon()
        {
            if (_speakerIcon != null) return _speakerIcon;
            const int size = 64, sub = 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < sub; sy++)
                for (int sx = 0; sx < sub; sx++)
                {
                    float fx = x + (sx + 0.5f) / sub, fy = size - (y + (sy + 0.5f) / sub); // y down, like the screen
                    if (InSpeaker(fx, fy)) hits++;
                }
                px[y * size + x] = new Color32(255, 255, 255, (byte)(255 * hits / (sub * sub)));
            }
            _speakerIcon = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave,
            };
            _speakerIcon.SetPixels32(px);
            _speakerIcon.Apply();
            return _speakerIcon;
        }

        /// <summary>Is this point (64x64, y down) part of the speaker shape: the box, the cone, or one of the two waves?</summary>
        private static bool InSpeaker(float x, float y)
        {
            const float cy = 32f;
            if (x >= 6f && x <= 18f && y >= 24f && y <= 40f) return true;                   // the box
            if (x >= 18f && x <= 32f)                                                         // the cone, opening right
            {
                float half = Mathf.Lerp(8f, 20f, (x - 18f) / 14f);
                if (Mathf.Abs(y - cy) <= half) return true;
            }
            float dx = x - 32f, dy = y - cy, d = Mathf.Sqrt(dx * dx + dy * dy);
            if (dx <= 0f || Mathf.Abs(Mathf.Atan2(dy, dx)) > 0.85f) return false;           // waves only to the right
            return d >= 9f && d <= 14f || d >= 19f && d <= 24f;
        }

        // ---------------- debug overlay (F8) ----------------

        private static GUIStyle _debugStyle;
        private static int _debugFrame = -1, _debugRow;

        /// <summary>One yellow line per voice in the F8 overlay, stacked down the screen: your mic state, or packets received.</summary>
        private void DrawDebugLine()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_debugFrame != Time.frameCount) { _debugFrame = Time.frameCount; _debugRow = 0; }
            _debugStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _debugStyle.normal.textColor = Color.yellow;

            string line;
            if (isLocalPlayer)
            {
                string mic = _micFailed ? "NO WORKING MIC" : $"'{_device}' {_micRate}Hz{(_micHasSignal ? "" : " (no signal yet)")}";
                string level = new string('|', Mathf.Clamp(Mathf.RoundToInt(_lastLevel / 0.005f), 0, 40));
                line = $"YOU  mic {mic}  {(PushToTalk ? "PTT" : "open")}  level {_lastLevel:0.000} (needs {_effectiveThreshold:0.000}) boost x{_agcGain:0.0} {level}  " +
                       $"{(IsTransmitting ? "SENDING" : "quiet")}  sent {_packetsSent}  ch {(_micClip != null ? _micClip.channels : 0)}  " +
                       $"test {(_monitorRaw ? "RAW MIC" : hearMyself ? "CODEC" : "off")} (F9 raw / F10 codec)";
            }
            else
            {
                line = $"{name} (netId {netId})  received {_packetsReceived} packets" + (_source != null ? $"  playing:{_source.isPlaying}" : "  (no audio yet)");
            }
            GUI.Label(new Rect(10f, 120f + 18f * _debugRow, Screen.width - 20f, 18f), line, _debugStyle);
            _debugRow++;
        }
    }
}
