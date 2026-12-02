using DonkaPhiPisa.CameraEffects;
using DonkaPhiPisa.Health;
using Mirror;
using StarterAssets;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    // Server -> everyone: the Founder's Paddle came down
    public struct WarCryMessage : NetworkMessage
    {
        public Vector3 at;
        public int revived;
        public float seconds;
    }

    /// <summary>
    /// The Founder's Paddle's war cry, on every game: a huge crack where it hit the ground, the camera kicks, a notice,
    /// and for <c>seconds</c> your own pledge runs faster and never tires (the stamina bar stays full).
    /// Creates itself; no scene setup.
    /// </summary>
    public class WarCry : MonoBehaviour
    {
        public const float SpeedBoost = 1.3f;

        private static WarCry _instance;
        private bool _hooked;
        private FirstPersonController _boosted;
        private float _baseMove, _baseSprint, _until;
        private static AudioClip _slam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("War Cry");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WarCry>();
        }

        /// <summary>
        /// Hooks the war cry message once a client is running (and unhooks when it stops), and ends your speed boost
        /// when its time is up.
        /// </summary>
        private void Update()
        {
            if (!NetworkClient.active) { _hooked = false; EndBoost(); return; }
            if (!_hooked)
            {
                NetworkClient.ReplaceHandler<WarCryMessage>(OnWarCry);
                _hooked = true;
            }
            if (_boosted != null && Time.unscaledTime >= _until) EndBoost();
        }

        /// <summary>
        /// Every game: plays the slam where the paddle hit, kicks the camera if you're close, shows the notice, and
        /// (if your pledge is up) gives you full stamina and faster running for <c>msg.seconds</c>.
        /// </summary>
        private void OnWarCry(WarCryMessage msg)
        {
            if (_slam == null) _slam = MakeSlam(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            AudioSource.PlayClipAtPoint(_slam, msg.at, 1f);
            if (Camera.main != null && Vector3.Distance(Camera.main.transform.position, msg.at) < 40f)
                CameraKick.Kick(new Vector3(4f, Random.Range(-1.5f, 1.5f), Random.Range(-2f, 2f)));
            VanShop.ShowNotice("THE FOUNDER'S PADDLE",
                msg.revived == 1 ? "A pledge rises. Everyone's fired up: run!" : $"{msg.revived} pledges rise. Everyone's fired up: run!");

            // your own pledge: faster, and tireless, for a while (if you're up)
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return;
            PlayerHealth health = me.GetComponentInChildren<PlayerHealth>();
            if (health != null && health.isDead) return;
            if (me.GetComponentInChildren<PlayerStamina>() is PlayerStamina stamina) stamina.Boost(msg.seconds);
            FirstPersonController fpc = me.GetComponentInChildren<FirstPersonController>();
            if (fpc == null) return;
            if (_boosted != fpc)
            {
                EndBoost();
                _boosted = fpc;
                _baseMove = fpc.MoveSpeed;
                _baseSprint = fpc.SprintSpeed;
                fpc.MoveSpeed = _baseMove * SpeedBoost;
                fpc.SprintSpeed = _baseSprint * SpeedBoost;
            }
            _until = Time.unscaledTime + msg.seconds;
        }

        /// <summary>Puts the boosted pledge's walk and sprint speeds back to what they were before the war cry.</summary>
        private void EndBoost()
        {
            if (_boosted != null)
            {
                _boosted.MoveSpeed = _baseMove;
                _boosted.SprintSpeed = _baseSprint;
            }
            _boosted = null;
        }

        /// <summary>A paddle slammed into the ground: a huge crack over a deep boom.</summary>
        private static AudioClip MakeSlam()
        {
            const int rate = 44100;
            const float length = 1.6f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(77);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float crack = white * Mathf.Exp(-t * 40f);
                float wood = Mathf.Sin(t * Mathf.PI * 2f * 380f) * Mathf.Exp(-t * 22f) * 0.5f;
                float boom = Mathf.Sin(t * Mathf.PI * 2f * (55f - 15f * t)) * Mathf.Exp(-t * 3.2f);
                data[i] = Mathf.Clamp((crack + wood + boom) * 0.85f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("FoundersSlam", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
