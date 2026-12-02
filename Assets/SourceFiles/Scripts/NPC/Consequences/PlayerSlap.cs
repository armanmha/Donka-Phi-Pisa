using System.Collections;
using DonkaPhiPisa.CameraEffects;
using DonkaPhiPisa.Health;
using Mirror;
using Unity.Cinemachine;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Consequence: the frat brother slaps you. Lives on "Robot".
    /// An instant one (it's never "active"): a moment after the minigame ends your head whips to the side,
    /// everyone nearby hears the smack, and you lose a chunk of your max health.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Consequences/Slap")]
    public class PlayerSlap : PlayerConsequence
    {
        public const string ConsequenceId = "slapped";

        [Header("Slap")]
        [Tooltip("Fraction of max health you lose (0.2 = 20%).")]
        [Range(0f, 1f)] public float healthLost = 0.2f;
        [Tooltip("Off: a slap can't kill you (leaves you on 1 health). On: it can drop you.")]
        public bool canKill = false;
        [Tooltip("Seconds after the minigame ends, so you're back in first person to feel it.")]
        public float delay = 0.5f;
        [Tooltip("How far your head whips: x = sideways (degrees), y = tilt (degrees).")]
        public Vector2 headWhip = new Vector2(28f, 10f);
        [Range(0f, 1f)] public float volume = 1f;

        // ---- PlayerConsequence ----
        public override string Id => ConsequenceId;
        public override string DisplayName => "SLAPPED!";
        public override string Description => $"-{Mathf.RoundToInt(healthLost * 100f)}% health";
        public override bool IsActive => false; // instant: nothing lingers
        public override void ServerApply() => StartCoroutine(SlapAfterDelay());
        public override void ServerClear() { }

        private PlayerHealth _health;
        private AudioSource _audio;
        private static AudioClip _smack;

        protected override void Awake()
        {
            base.Awake();
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _health = (root != null ? root.transform : transform).GetComponentInChildren<PlayerHealth>(true);
        }

        public override void OnStartLocalPlayer()
        {
            // make sure the camera can be kicked (normally already on the prefab via the setup menu)
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            CinemachineCamera cam = (root != null ? root.transform : transform).GetComponentInChildren<CinemachineCamera>(true);
            if (cam != null && cam.GetComponent<CameraKick>() == null) cam.gameObject.AddComponent<CameraKick>();
        }

        /// <summary>Server: after the delay, takes the health (never the last point unless canKill), then everyone plays the slap.</summary>
        private IEnumerator SlapAfterDelay()
        {
            yield return new WaitForSeconds(delay);
            if (_health == null || _health.isDead) yield break;

            int damage = Mathf.CeilToInt(_health.maxHealth * healthLost);
            if (!canKill) damage = Mathf.Min(damage, _health.health - 1);
            if (damage > 0) _health.TakeDamage(damage, "frat");

            RpcSlap(Random.value < 0.5f ? (sbyte)-1 : (sbyte)1);
        }

        /// <summary>Every game: the smack sound. The slapped player's own game also whips the camera aside and shows the banner.</summary>
        [ClientRpc]
        private void RpcSlap(sbyte side)
        {
            PlaySmack();
            if (!isLocalPlayer) return;
            // whipped away from the hand: turn and tilt the opposite way, with a little nod
            CameraKick.Kick(new Vector3(4f, side * headWhip.x, -side * headWhip.y));
            ShowBanner();
        }

        /// <summary>Plays the smack from this player: in 3D for everyone else, straight in your ears if it's you.</summary>
        private void PlaySmack()
        {
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 1f; // others hear it from where you are
                _audio.minDistance = 2f;
                _audio.maxDistance = 25f;
            }
            _audio.spatialBlend = isLocalPlayer ? 0f : 1f; // right in your ears if it's you
            _audio.PlayOneShot(GetSmack(), volume);
        }

        /// <summary>Placeholder smack: a sharp bright noise crack over a quick low thud. Swap for a real clip later.</summary>
        private static AudioClip GetSmack()
        {
            if (_smack != null) return _smack;
            const int rate = 44100;
            int n = (int)(rate * 0.35f);
            float[] data = new float[n];
            uint seed = 1234567u;
            float prev = 0f, hp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = (seed / (float)uint.MaxValue) * 2f - 1f;
                hp = 0.85f * (hp + noise - prev); // crude high-pass: skin crack, not hiss
                prev = noise;
                float crack = hp * Mathf.Exp(-t * 45f);
                float thud = Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 30f);
                float attack = Mathf.Clamp01(t / 0.002f);
                data[i] = Mathf.Clamp((crack * 0.9f + thud * 0.6f) * attack, -1f, 1f);
            }
            _smack = AudioClip.Create("Slap (placeholder)", n, 1, rate, false);
            _smack.SetData(data, 0);
            return _smack;
        }
    }
}
