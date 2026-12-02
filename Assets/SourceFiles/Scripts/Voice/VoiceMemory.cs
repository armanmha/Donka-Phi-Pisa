using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Voice
{
    /// <summary>
    /// Server: remembers the moments players were talking loudly, so the Were-Donkey can say them back in their voice
    /// (MimicSpeaker). Every voice packet already passes through the host on its way to the other players
    /// (PlayerVoice.CmdVoice); this keeps copies of the compressed packets of loud phrases. Nothing is recorded on
    /// anyone's computer, nothing is saved to disk, and it's all forgotten when hosting stops.
    ///
    /// A phrase starts when someone talks (with a moment of what they said just before), and ends at a pause or
    /// after a few seconds. Everything said is kept (anything from 0.2 s to 4 s), the newest 20 lines per player. Players who turned off
    /// Settings > "Let monsters use my voice" are never kept (and anything kept is dropped when they turn it off).
    /// </summary>
    public static class VoiceMemory
    {
        public const float PacketSeconds = 0.02f; // PlayerVoice sends 20 ms packets

        public class Phrase
        {
            public int connectionId;              // whose voice
            public readonly List<byte[]> packets = new List<byte[]>();
            public float peak;                    // 0..1, how loud it got
            public float recordedAt;
            public float lastUsed = -1000f;
            public float Seconds => packets.Count * PacketSeconds;
        }

        // how loud counts as "talking loudly" (PlayerVoice's loudness: 0 quiet talking, 1 yelling)
        /// <summary>
        /// How loud (0-255, PlayerVoice's loudness: 0 is quiet talking, 255 yelling) you have to get for it to start
        /// remembering. Very low: any talking counts (the mic only sends at all once you're talking).
        /// </summary>
        public const byte LoudEnough = 0;
        private const int PreRoll = 10;            // 0.2 s from just before they got loud, so the phrase doesn't start mid-word
        private const int MinPackets = 10;         // shortest line worth keeping (0.2 s): pretty much anything said
        private const int MaxPackets = 200;        // cut off at 4 s
        private const int QuietToEnd = 25;         // 0.5 s of quiet ends a phrase
        private const float GapToEnd = 0.6f;       // packets stopped coming for this long: the line is over (short breaths don't split it)
        private const int KeepPerPlayer = 20;

        private class Recorder
        {
            public readonly List<byte[]> before = new List<byte[]>();
            public Phrase current;
            public float lastPacket;
            public int quietRun;
        }

        private static readonly Dictionary<int, Recorder> Recorders = new Dictionary<int, Recorder>();
        private static readonly Dictionary<int, List<Phrase>> Kept = new Dictionary<int, List<Phrase>>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => ServerClear();

        /// <summary>Server: a voice packet from a player (called by PlayerVoice for every packet it relays).</summary>
        public static void ServerHeard(int connectionId, byte[] data, byte loudness, bool allowed)
        {
            if (!allowed) { ServerForget(connectionId); return; }
            if (data == null || data.Length == 0) return;
            if (!Recorders.TryGetValue(connectionId, out Recorder r)) Recorders[connectionId] = r = new Recorder();

            float now = Time.time;
            if (r.current != null && now - r.lastPacket > GapToEnd) Close(connectionId, r);
            r.lastPacket = now;
            byte[] copy = (byte[])data.Clone(); // keep our own copy: the network may reuse its buffer

            if (r.current == null)
            {
                if (loudness >= LoudEnough)
                {
                    r.current = new Phrase { connectionId = connectionId, peak = loudness / 255f, recordedAt = now };
                    r.current.packets.AddRange(r.before);
                    r.current.packets.Add(copy);
                    r.before.Clear();
                    r.quietRun = 0;
                }
                else
                {
                    r.before.Add(copy);
                    if (r.before.Count > PreRoll) r.before.RemoveAt(0);
                }
                return;
            }

            r.current.packets.Add(copy);
            r.current.peak = Mathf.Max(r.current.peak, loudness / 255f);
            // a pause: much quieter than they've been in this phrase (a quiet mic, where everything reads 0, just
            // runs until the packets stop or it's 4 s long)
            bool quiet = r.current.peak > 0.12f && loudness / 255f < r.current.peak * 0.15f;
            r.quietRun = quiet ? r.quietRun + 1 : 0;
            if (r.quietRun >= QuietToEnd || r.current.packets.Count >= MaxPackets) Close(connectionId, r);
        }

        private static void Close(int connectionId, Recorder r)
        {
            Phrase p = r.current;
            bool endedOnPause = r.quietRun >= QuietToEnd;
            r.current = null;
            r.quietRun = 0;
            r.before.Clear();
            if (p == null) return;
            // leave just a little of the quiet at the end (when it ended on a pause)
            int quietTail = endedOnPause ? Mathf.Max(0, Mathf.Min(QuietToEnd, p.packets.Count) - 8) : 0;
            if (quietTail > 0 && p.packets.Count - quietTail >= MinPackets) p.packets.RemoveRange(p.packets.Count - quietTail, quietTail);
            if (p.packets.Count < MinPackets) return;

            if (!Kept.TryGetValue(connectionId, out List<Phrase> list)) Kept[connectionId] = list = new List<Phrase>();
            list.Add(p);
            if (list.Count > KeepPerPlayer) list.RemoveAt(0);
            Debug.Log($"[VoiceMemory] Remembered {p.Seconds:0.0} s of player {connectionId}'s voice for the Were-Donkey " +
                      $"({list.Count} kept for them).");
        }

        /// <summary>
        /// Server: a phrase to say back. Prefers <paramref name="prefer"/>'s voice (-1 = anyone's), avoids
        /// <paramref name="avoid"/>'s if there's another choice, never anything said in the last
        /// <paramref name="minAge"/> seconds (it would sound like an echo) or used in the last <paramref name="reuseAfter"/>.
        /// Null if nothing fits.
        /// </summary>
        public static Phrase ServerPick(int prefer, int avoid, float minAge = 12f, float reuseAfter = 60f)
        {
            float now = Time.time;
            var preferred = new List<Phrase>();
            var others = new List<Phrase>();
            var avoided = new List<Phrase>();
            foreach (KeyValuePair<int, List<Phrase>> pair in Kept)
                foreach (Phrase p in pair.Value)
                {
                    if (now - p.recordedAt < minAge || now - p.lastUsed < reuseAfter) continue;
                    if (pair.Key == prefer) preferred.Add(p);
                    else if (pair.Key == avoid) avoided.Add(p);
                    else others.Add(p);
                }
            List<Phrase> from = preferred.Count > 0 ? preferred : others.Count > 0 ? others : avoided;
            if (from.Count == 0) return null;
            // louder phrases are better material
            from.Sort((a, b) => b.peak.CompareTo(a.peak));
            Phrase pick = from[Random.Range(0, Mathf.Min(3, from.Count))];
            pick.lastUsed = now;
            return pick;
        }

        /// <summary>Server: every phrase kept, newest first (for the debug menu's play buttons).</summary>
        public static List<Phrase> ServerAll()
        {
            var all = new List<Phrase>();
            foreach (List<Phrase> list in Kept.Values) all.AddRange(list);
            all.Sort((a, b) => b.recordedAt.CompareTo(a.recordedAt));
            return all;
        }

        /// <summary>Server: how many phrases are kept for this player (for the debug readout).</summary>
        public static int ServerCount(int connectionId) => Kept.TryGetValue(connectionId, out List<Phrase> l) ? l.Count : 0;

        /// <summary>Server: drops everything kept of this player's voice.</summary>
        public static void ServerForget(int connectionId)
        {
            Kept.Remove(connectionId);
            Recorders.Remove(connectionId);
        }

        /// <summary>Server: forgets every voice (hosting stopped).</summary>
        public static void ServerClear()
        {
            Kept.Clear();
            Recorders.Clear();
        }
    }
}
