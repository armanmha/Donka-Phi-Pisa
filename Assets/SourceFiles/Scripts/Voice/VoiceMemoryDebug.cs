using System;
using System.Collections.Generic;
using Concentus;
using DonkaPhiPisa.Networking;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Voice
{
    /// <summary>
    /// Debug menu (` key) > Voice Mimic: a play button for every voice line the Were-Donkey has saved (VoiceMemory),
    /// newest first, so you can hear exactly what it would say. Played to you only, in your head. Tick "Play them as
    /// the donkey says them" to hear them slowed and deepened like the Were-Donkey does (MimicSpeaker.Pitch).
    /// The lines are kept on the host, so the buttons are on the host's menu. Creates itself.
    /// </summary>
    public static class VoiceMemoryDebug
    {
        private const string Group = "Voice Mimic";
        private static readonly object Owner = new object();
        private static AudioSource _player;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Register() => DebugOptions.AddButtons(Owner, Group, Rows);

        private static List<(string, Action)> Rows()
        {
            var rows = new List<(string, Action)>();
            if (!NetworkClient.active && !NetworkServer.active) return rows;
            if (!NetworkServer.active) { rows.Add(("Saved lines are on the host", null)); return rows; }

            bool asDonkey = DebugOptions.Get("voicemimic.asDonkey", "Play as the donkey (slower, deeper)",
                false, Group, ignoreMaster: true);
            List<VoiceMemory.Phrase> all = VoiceMemory.ServerAll();
            if (all.Count == 0) { rows.Add(("No lines saved yet - say something", null)); return rows; }

            if (_player != null && _player.isPlaying) rows.Add(("Stop playing", Stop));
            foreach (VoiceMemory.Phrase p in all)
            {
                VoiceMemory.Phrase phrase = p;
                string ago = Ago(Time.time - phrase.recordedAt);
                string used = phrase.lastUsed > 0f ? ", donkey used it" : "";
                rows.Add(($"Play   {NameOf(phrase.connectionId)}   {phrase.Seconds:0.0} s   ({ago} ago{used})", () => Play(phrase, asDonkey)));
            }
            return rows;
        }

        private static string Ago(float seconds) => seconds < 90f ? $"{seconds:0} s" : $"{seconds / 60f:0} min";

        private static string NameOf(int connectionId)
        {
            foreach (RosterEntry e in PlayerRoster.Entries)
                if (e.connectionId == connectionId) return string.IsNullOrEmpty(e.name) ? $"Player {connectionId}" : e.name;
            return $"Player {connectionId}";
        }

        /// <summary>Decodes the line and plays it to you (2D, at your Voice Chat Volume).</summary>
        private static void Play(VoiceMemory.Phrase phrase, bool asDonkey)
        {
            const int rate = MimicSpeaker.SampleRate;
            IOpusDecoder decoder = OpusCodecFactory.CreateDecoder(rate, 1);
            var pcm = new short[5760];
            var samples = new List<float>(phrase.packets.Count * MimicSpeaker.FrameSize);
            foreach (byte[] packet in phrase.packets)
            {
                int n = decoder.Decode(packet, pcm.AsSpan(), pcm.Length);
                for (int i = 0; i < n; i++) samples.Add(Mathf.Clamp(pcm[i] / 32768f * 2.5f, -1f, 1f)); // voice chat's own boost, roughly
            }
            if (samples.Count == 0) return;

            AudioClip clip = AudioClip.Create("Saved voice line", samples.Count, 1, rate, false);
            clip.SetData(samples.ToArray(), 0);
            if (_player == null)
            {
                var go = new GameObject("Voice Line Player");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _player = go.AddComponent<AudioSource>();
                _player.spatialBlend = 0f;
                _player.playOnAwake = false;
            }
            Stop();
            _player.clip = clip;
            _player.pitch = asDonkey ? MimicSpeaker.Pitch : 1f;
            _player.volume = Mathf.Clamp01(GameSettings.VoiceVolume);
            _player.Play();
            Debug.Log($"[VoiceMemory] Playing {NameOf(phrase.connectionId)}'s saved line ({phrase.Seconds:0.0} s){(asDonkey ? " as the donkey" : "")}.");
        }

        private static void Stop()
        {
            if (_player == null) return;
            _player.Stop();
            if (_player.clip != null) UnityEngine.Object.Destroy(_player.clip);
            _player.clip = null;
        }
    }
}
