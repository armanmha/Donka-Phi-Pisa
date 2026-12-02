using System.Collections;
using DonkaPhiPisa.Characters;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Voice;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// The Were-Donkey: the imposter born from the old paddle at the end of the altar ritual (StoneAltar).
    /// It wears the scary (donkey-head) version of one of the four player models, picked at random by the host,
    /// because it pretends to be one of the pledges.
    ///
    /// For now it appears on the altar, turns to face the nearest player and stares. Its hunting comes next
    /// (<see cref="ServerStartChase"/> is where it will begin).
    ///
    /// It talks in your friends' voices: every so often, with someone in earshot, it says back something a player said
    /// loudly earlier in the match (VoiceMemory keeps those on the host; MimicSpeaker plays them on every game),
    /// preferring the voice of the player whose body it's wearing, and not the voice of whoever's closest to it.
    /// Never anything said in the last few seconds (it would sound like an echo), and never the same thing twice in a
    /// row. Players can opt out in Settings ("Let monsters use my voice").
    /// </summary>
    public class WereDonkey : NetworkBehaviour
    {
        public const string PrefabResource = "OldPaddle/Were-Donkey";

        [Tooltip("The four scary player models (Player1_SCARY ... Player4_SCARY). One is picked at random.")]
        public GameObject[] scaryModels = new GameObject[0];

        [Tooltip("How fast it turns to face the nearest player, degrees per second.")]
        public float turnSpeed = 90f;

        [Header("Mimicry")]
        [Tooltip("Seconds between the things it says (random in this range), while someone's in earshot.")]
        public Vector2 mimicEvery = new Vector2(9f, 20f);
        [Tooltip("Seconds after it appears before it first speaks.")]
        public float firstMimicAfter = 6f;

        [SyncVar] public byte model;
        [SyncVar] public bool hunting;

        private GameObject _visual;
        private float _nextMimic;
        private Coroutine _speaking;
        private ushort _mimicSeq;

        public override void OnStartServer()
        {
            if (scaryModels.Length > 0) model = (byte)Random.Range(0, scaryModels.Length);
            _nextMimic = Time.time + firstMimicAfter;
        }

        public override void OnStartClient() => MimicSpeaker.Hook();

        private void Start()
        {
            if (scaryModels.Length == 0) return;
            GameObject prefab = scaryModels[Mathf.Clamp(model, 0, scaryModels.Length - 1)];
            if (prefab == null) return;
            _visual = Instantiate(prefab, transform);
            _visual.name = "Model";
            _visual.transform.localPosition = Vector3.zero;
            _visual.transform.localRotation = Quaternion.identity;
            // it's a model, not a player: nothing on it should act like one
            foreach (NetworkBehaviour nb in _visual.GetComponentsInChildren<NetworkBehaviour>(true)) Destroy(nb);
            foreach (NetworkIdentity ni in _visual.GetComponentsInChildren<NetworkIdentity>(true)) Destroy(ni);
            foreach (Camera c in _visual.GetComponentsInChildren<Camera>(true)) c.gameObject.SetActive(false);
            foreach (AudioListener l in _visual.GetComponentsInChildren<AudioListener>(true)) Destroy(l);
        }

        [ServerCallback]
        private void Update()
        {
            if (Time.time >= _nextMimic && _speaking == null) TryMimic();

            // face the nearest living player
            Transform target = NearestPlayer(out _);
            if (target == null) return;
            Vector3 to = target.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            Quaternion want = Quaternion.LookRotation(to);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
        }

        /// <summary>Server: the ritual is over and it should start hunting. (Its hunting AI is the next step.)</summary>
        [Server]
        public void ServerStartChase()
        {
            hunting = true;
            Debug.Log("[OldPaddle] The Were-Donkey would start hunting now (hunting AI not built yet).");
        }

        // ---------------- talking in their voices (server) ----------------

        /// <summary>Server: says back a remembered phrase, if someone's close enough to hear and there's one to say.</summary>
        private void TryMimic()
        {
            _nextMimic = Time.time + Random.Range(mimicEvery.x, mimicEvery.y);
            Transform nearest = NearestPlayer(out float d);
            if (nearest == null || d > MimicSpeaker.HearingRange) return;

            int avoid = ConnectionOf(nearest);
            VoiceMemory.Phrase phrase = VoiceMemory.ServerPick(WearerConnection(), avoid);
            if (phrase == null) return;
            _speaking = StartCoroutine(Say(phrase));
        }

        [ContextMenu("Debug: Mimic Someone Now")]
        private void DebugMimicNow()
        {
            if (!isServer) return;
            VoiceMemory.Phrase phrase = VoiceMemory.ServerPick(WearerConnection(), -1, minAge: 0f, reuseAfter: 0f);
            if (phrase == null) { Debug.Log("[WereDonkey] No loud phrases remembered yet: shout something into your mic first."); return; }
            if (_speaking != null) StopCoroutine(_speaking);
            _speaking = StartCoroutine(Say(phrase));
        }

        /// <summary>Sends the phrase's packets to everyone in earshot, at the pace it's played back.</summary>
        private IEnumerator Say(VoiceMemory.Phrase phrase)
        {
            Debug.Log($"[WereDonkey] Saying back {phrase.Seconds:0.0} s of player {phrase.connectionId}'s voice.");
            float interval = VoiceMemory.PacketSeconds; // sent as fast as it was said; close listeners play it slower (their buffer takes up the slack)
            float start = Time.time;
            int sent = 0;
            while (sent < phrase.packets.Count)
            {
                int due = Mathf.Min(phrase.packets.Count, Mathf.FloorToInt((Time.time - start) / interval) + 4); // a few ahead to fill the buffer
                for (; sent < due; sent++)
                {
                    var msg = new MimicVoiceMessage
                    {
                        speaker = netId,
                        voiceOf = phrase.connectionId,
                        seq = _mimicSeq++,
                        phraseStart = sent == 0,
                        data = phrase.packets[sent],
                    };
                    foreach (PlayerVoice listener in PlayerVoice.ServerVoices)
                    {
                        if (listener == null || listener.connectionToClient == null) continue;
                        if (Vector3.Distance(listener.transform.position, transform.position) > MimicSpeaker.HearingRange + 5f) continue;
                        listener.connectionToClient.Send(msg, Channels.Unreliable);
                    }
                }
                yield return null;
            }
            _speaking = null;
        }

        /// <summary>The connection of the player whose model it's wearing (it prefers their voice), or -1.</summary>
        private int WearerConnection()
        {
            foreach (PlayerVoice v in PlayerVoice.ServerVoices)
            {
                if (v == null || v.connectionToClient == null) continue;
                NetworkIdentity player = v.GetComponentInParent<NetworkIdentity>();
                PlayerModelSelector selector = player != null ? player.GetComponentInChildren<PlayerModelSelector>() : null;
                if (selector != null && selector.modelIndex == model) return v.connectionToClient.connectionId;
            }
            return -1;
        }

        private static int ConnectionOf(Transform player)
        {
            NetworkIdentity id = player != null ? player.GetComponentInParent<NetworkIdentity>() : null;
            return id != null && id.connectionToClient != null ? id.connectionToClient.connectionId : -1;
        }

        public Transform NearestPlayer(out float distance)
        {
            distance = float.MaxValue;
            Transform best = null;
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                if (p == null || p.isDead) continue;
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (d < distance) { distance = d; best = p.transform; }
            }
            return best;
        }
    }
}
