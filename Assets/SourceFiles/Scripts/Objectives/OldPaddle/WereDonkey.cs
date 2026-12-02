using DonkaPhiPisa.Health;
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
    /// </summary>
    public class WereDonkey : NetworkBehaviour
    {
        public const string PrefabResource = "OldPaddle/Were-Donkey";

        [Tooltip("The four scary player models (Player1_SCARY ... Player4_SCARY). One is picked at random.")]
        public GameObject[] scaryModels = new GameObject[0];

        [Tooltip("How fast it turns to face the nearest player, degrees per second.")]
        public float turnSpeed = 90f;

        [SyncVar] public byte model;
        [SyncVar] public bool hunting;

        private GameObject _visual;

        public override void OnStartServer()
        {
            if (scaryModels.Length > 0) model = (byte)Random.Range(0, scaryModels.Length);
        }

        /// <summary>Every game: spawns the scary model the host picked and strips it of anything player-like (network scripts,
        /// camera, listener).</summary>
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

        /// <summary>The closest living player (null if none), with how far away they are. Uses the server's player list.</summary>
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
