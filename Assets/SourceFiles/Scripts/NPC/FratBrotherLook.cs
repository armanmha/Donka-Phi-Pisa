using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// What a frat brother looks like and how he moves: one of the frat bro models (under "Looks"), animated with the
    /// pledges' Idle / Walk / Run, a Cheer lunge when he jump scares you, and a Laugh while he hazes you or watches you
    /// drink. The server picks the model at random (never the same as another brother on the map while there are
    /// enough to go round) and syncs it, so every player sees the same guy.
    /// Set up by Tools > Donka Phi Pisa > Frat Brother NPC > Apply Frat Bro Models + Animations.
    /// </summary>
    [RequireComponent(typeof(FratBrotherNPC))]
    public class FratBrotherLook : NetworkBehaviour
    {
        [Tooltip("The models he can look like (children under Looks). One is shown.")]
        public GameObject[] looks = new GameObject[0];

        [Tooltip("-1 = random. 0, 1, 2... = always this model.")]
        public int fixedLook = -1;

        [Tooltip("Where the jump scare camera looks, relative to his head: forward and up, in metres.")]
        public Vector2 faceOffset = new Vector2(0.12f, 0.04f);

        /// <summary>Which model is showing (synced). -1 until the server picks.</summary>
        [SyncVar(hook = nameof(OnLookChanged))] public int look = -1;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int ActId = Animator.StringToHash("Act");

        private FratBrotherNPC _npc;
        private Animator _animator;
        private Vector3 _lastPosition;
        private float _speed;
        private int _shown = -2;

        private void Awake()
        {
            _npc = GetComponent<FratBrotherNPC>();
            _lastPosition = transform.position;
            Apply(look); // something to see before the network says which one
        }

        public override void OnStartServer()
        {
            if (look < 0) look = PickLook();
            Apply(look);
        }

        public override void OnStartClient() => Apply(look);

        private void OnLookChanged(int before, int after) => Apply(after);

        /// <summary>Server: a model no other brother on the map is using, if there is one.</summary>
        private int PickLook()
        {
            if (looks.Length == 0) return -1;
            if (fixedLook >= 0 && fixedLook < looks.Length) return fixedLook;
            var used = new HashSet<int>();
            foreach (FratBrotherLook other in FindObjectsByType<FratBrotherLook>(FindObjectsSortMode.None))
                if (other != this && other.look >= 0) used.Add(other.look);
            var free = new List<int>();
            for (int i = 0; i < looks.Length; i++) if (!used.Contains(i)) free.Add(i);
            if (free.Count == 0) for (int i = 0; i < looks.Length; i++) free.Add(i);
            return free[Random.Range(0, free.Count)];
        }

        /// <summary>
        /// Every game: shows model <paramref name="index"/> (the first one if it's out of range), hides the rest, and moves
        /// the jump scare Face marker onto that model's head.
        /// </summary>
        private void Apply(int index)
        {
            if (looks == null || looks.Length == 0) return;
            int show = index >= 0 && index < looks.Length ? index : 0;
            if (show == _shown) return;
            _shown = show;
            for (int i = 0; i < looks.Length; i++)
                if (looks[i] != null) looks[i].SetActive(i == show);
            _animator = looks[show] != null ? looks[show].GetComponentInChildren<Animator>() : null;

            // the jump scare camera stares at his face: keep the Face marker on this model's head
            if (_npc != null && _npc.face != null && _npc.face != transform && _animator != null && _animator.isHuman)
            {
                Transform head = _animator.GetBoneTransform(HumanBodyBones.Head);
                if (head != null)
                {
                    _npc.face.SetParent(head, true);
                    _npc.face.position = head.position + transform.forward * faceOffset.x + transform.up * faceOffset.y;
                }
            }
        }

        /// <summary>Every game: feeds the animator his real speed and act (1 = Cheer: jump scare, 2 = Laugh: hazing/watching).</summary>
        private void Update()
        {
            // how fast he's moving, from his position (works the same on the server and on every client)
            Vector3 p = transform.position;
            float dt = Time.deltaTime;
            float v = dt > 0f ? new Vector2(p.x - _lastPosition.x, p.z - _lastPosition.z).magnitude / dt : 0f;
            _lastPosition = p;
            if (v > 15f) v = 0f; // a teleport (he reappears somewhere else), not running
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));

            if (_animator == null || _npc == null) return;
            _animator.SetFloat(SpeedId, _speed);
            FratBrotherNPC.State s = _npc.state;
            int act = s == FratBrotherNPC.State.JumpScaring ? 1
                : s == FratBrotherNPC.State.Hazing || s == FratBrotherNPC.State.Watching ? 2
                : 0;
            _animator.SetInteger(ActId, act);
        }
    }
}
