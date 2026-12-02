using System;
using Concentus;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Voice
{
    /// <summary>Server -> nearby players: one 20 ms packet of a player's voice, said by a monster.</summary>
    public struct MimicVoiceMessage : NetworkMessage
    {
        public uint speaker;     // the monster's netId (the voice comes out of its head)
        public int voiceOf;      // whose voice it is (connection id), so muting that player mutes this too
        public ushort seq;
        public bool phraseStart; // a new phrase: start the decoder afresh
        public byte[] data;
    }

    /// <summary>
    /// Every player's game: plays a voice a monster is mimicking (the Were-Donkey saying back what a player said
    /// loudly earlier, from VoiceMemory). Works like a player's voice (PlayerVoice): decoded from the same compressed
    /// packets, from head height, fading with distance and muffled through walls, at the listener's Voice Chat Volume.
    /// From a distance it sounds exactly like them; get close to the Were-Donkey and it drags slower and deeper
    /// (down to <see cref="Pitch"/> within <see cref="WarpNear"/> m), so it gives itself away once you're near.
    /// If you've muted that player (Tab list), you don't hear the monster using their voice either.
    /// Added to the monster on its own when the first packet arrives.
    /// </summary>
    public class MimicSpeaker : MonoBehaviour
    {
        public const int SampleRate = 48000, FrameSize = SampleRate / 50;
        /// <summary>How fast the mimicked voice plays up close (1 = as said). Below 1 is slower and deeper.</summary>
        public const float Pitch = 0.93f;
        /// <summary>Within this many metres it's fully slowed; beyond <see cref="WarpFar"/> it's the real voice.</summary>
        public const float WarpNear = 5f, WarpFar = 12f;
        public const float HearingRange = 30f;

        private const float Volume = 3.5f, MuffledCutoff = 900f, MuffledVolume = 0.55f;

        private IOpusDecoder _decoder;
        private VoiceJitterBuffer _buffer;
        private AudioSource _source;
        private AudioLowPassFilter _lowPass;
        private readonly short[] _pcmIn = new short[5760];
        private readonly float[] _floatIn = new float[5760];
        private ushort _lastSeq;
        private bool _hasLastSeq;
        private int _voiceOf;
        private float _nextWallCheck, _wallTarget, _wallBlend, _pitch = 1f;
        private VoiceOutput _output;

        /// <summary>Registers the client handler (MimicVoiceMessage). Safe to call more than once.</summary>
        public static void Hook()
        {
            if (NetworkClient.active) NetworkClient.ReplaceHandler<MimicVoiceMessage>(OnPacket, false);
        }

        private static void OnPacket(MimicVoiceMessage msg)
        {
            // (a mistake in a message handler makes Mirror drop the connection, so it's caught)
            try
            {
                if (!NetworkClient.spawned.TryGetValue(msg.speaker, out NetworkIdentity who) || who == null) return;
                if (!who.TryGetComponent(out MimicSpeaker speaker)) speaker = who.gameObject.AddComponent<MimicSpeaker>();
                speaker.Receive(msg);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        private void Receive(MimicVoiceMessage msg)
        {
            if (msg.data == null || msg.data.Length == 0) return;
            EnsurePlayback();
            if (msg.phraseStart)
            {
                _decoder = OpusCodecFactory.CreateDecoder(SampleRate, 1); // a different voice: no leftovers from the last one
                _hasLastSeq = false;
                _voiceOf = msg.voiceOf;
            }
            if (_hasLastSeq)
            {
                int gap = (short)(msg.seq - _lastSeq);
                if (gap <= 0) return; // late or duplicate
                if (gap > 1 && gap <= 4)
                    for (int k = 1; k < gap; k++)
                        Push(_decoder.Decode(ReadOnlySpan<byte>.Empty, _pcmIn.AsSpan(0, FrameSize), FrameSize));
            }
            _lastSeq = msg.seq;
            _hasLastSeq = true;
            Push(_decoder.Decode(msg.data, _pcmIn.AsSpan(), _pcmIn.Length));
        }

        private void Push(int samples)
        {
            if (samples <= 0) return;
            float gain = Volume * DonkaPhiPisa.UI.GameSettings.VoiceVolume / 32768f;
            if (VoiceMutes.IsMuted(_voiceOf)) gain = 0f;
            for (int i = 0; i < samples; i++) _floatIn[i] = _pcmIn[i] * gain;
            _buffer.Write(_floatIn, samples);
        }

        private void EnsurePlayback()
        {
            if (_decoder == null) _decoder = OpusCodecFactory.CreateDecoder(SampleRate, 1);
            if (_source != null) return;
            _buffer = new VoiceJitterBuffer(SampleRate, 0.12f, 1f);

            var go = new GameObject("Mimic Voice");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            _source = go.AddComponent<AudioSource>();
            int outRate = AudioSettings.outputSampleRate;
            AudioClip carrier = AudioClip.Create("MimicCarrier", outRate, 1, outRate, false);
            var ones = new float[outRate];
            for (int i = 0; i < ones.Length; i++) ones[i] = 1f;
            carrier.SetData(ones, 0);
            _source.clip = carrier;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.dopplerLevel = 0f;
            _source.spatialBlend = 1f;
            // like a player's voice: full volume close up, still clear across a clearing, gone at HearingRange
            var curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.1f, 1f), new Keyframe(0.5f, 0.6f), new Keyframe(1f, 0f));
            _source.rolloffMode = AudioRolloffMode.Custom;
            _source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);
            _source.minDistance = 3f;
            _source.maxDistance = HearingRange;

            _output = go.AddComponent<VoiceOutput>();
            _output.Buffer = _buffer;
            _output.SourceRate = SampleRate; // the real voice until you're close (Update)
            _lowPass = go.AddComponent<AudioLowPassFilter>();
            _lowPass.cutoffFrequency = 22000f;
            _source.Play();
        }

        private void Update()
        {
            if (_source == null) return;
            AudioListener listener = FindAnyObjectByType<AudioListener>();
            // muffled through walls and hills, like a player's voice
            if (Time.time >= _nextWallCheck)
            {
                _nextWallCheck = Time.time + 0.2f;
                _wallTarget = listener != null && !NPCVision.Clear(listener.transform.position, _source.transform.position) ? 1f : 0f;
            }
            // the real voice from a distance, dragging slower and deeper as you get close (eased, so it doesn't jump)
            float d = listener != null ? Vector3.Distance(listener.transform.position, _source.transform.position) : WarpFar;
            float want = Mathf.Lerp(Pitch, 1f, Mathf.InverseLerp(WarpNear, WarpFar, d));
            _pitch = Mathf.MoveTowards(_pitch, want, Time.deltaTime * 0.15f);
            if (_output != null) _output.SourceRate = Mathf.RoundToInt(SampleRate * _pitch);
            _wallBlend = Mathf.MoveTowards(_wallBlend, _wallTarget, Time.deltaTime * 4f);
            _lowPass.cutoffFrequency = Mathf.Lerp(22000f, MuffledCutoff, _wallBlend);
            _source.volume = Mathf.Lerp(1f, MuffledVolume, _wallBlend);
        }
    }
}
