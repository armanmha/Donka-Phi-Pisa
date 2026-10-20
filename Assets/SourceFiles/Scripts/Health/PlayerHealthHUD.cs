using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// The pledge-paddle health bar, bottom-left, for the local player only.
    /// The paddle breaks in 5 stages as health drops (a letter snaps off at 60% and 40%),
    /// the screen flashes red on every hit, a red vignette pulses at critical health,
    /// and a death screen counts down to respawn.
    /// Images load from Assets/SourceFiles/Resources/HUD; text is styled by HudTheme.
    /// Uses OnGUI like InventoryHUD, so it needs no Canvas setup.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    public class PlayerHealthHUD : MonoBehaviour
    {
        [Tooltip("Show the breaking pledge-paddle art in the bottom-left, as well as the holographic health number in the top-left.")]
        public bool showPaddleArt = true;

        [Tooltip("Show blood on the paddle. Turn off for a clean version.")]
        public bool showBlood = true;

        [Tooltip("Paddle width in pixels on a 1080p screen (scales with resolution).")]
        public float paddleWidth = 226f;

        [Tooltip("Gap from the left and bottom screen edges at 1080p. Matches the hotbar's 20px.")]
        public float margin = 20f;

        [Tooltip("How long the red flash lasts after a hit, in seconds.")]
        public float hitFlashTime = 0.35f;

        // percent thresholds where the paddle moves to the next stage
        public static int StageFor(int health, int maxHealth)
        {
            float pct = maxHealth > 0 ? health * 100f / maxHealth : 0f;
            if (pct > 80f) return 0; // full
            if (pct > 60f) return 1; // cracked, blade end snapped
            if (pct > 40f) return 2; // Pisa letter broken off
            if (pct > 20f) return 3; // Phi broken off
            return 4;                // critical: only Donka left
        }

        private static readonly string[] StageNames =
        {
            "Paddle_Stage0_Full", "Paddle_Stage1_Cracked", "Paddle_Stage2_PisaGone",
            "Paddle_Stage3_PhiGone", "Paddle_Stage4_Critical"
        };

        private PlayerHealth _health;
        private Texture2D[] _bloody, _clean;
        private Texture2D _vignette, _white;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();

            _bloody = new Texture2D[StageNames.Length];
            _clean = new Texture2D[StageNames.Length];
            for (int i = 0; i < StageNames.Length; i++)
            {
                _bloody[i] = Resources.Load<Texture2D>("HUD/" + StageNames[i]);
                _clean[i] = Resources.Load<Texture2D>("HUD/" + StageNames[i] + "_Clean");
            }
            _vignette = Resources.Load<Texture2D>("HUD/Vignette");

            if (_bloody[0] == null)
                Debug.LogWarning("[PlayerHealthHUD] Paddle images not found in a Resources/HUD folder.");
        }

        private void OnGUI()
        {
            if (_health == null || !_health.isLocalPlayer) return;

            float scale = Screen.height / 1080f;
            EnsureStyles(scale);

            int stage = StageFor(_health.health, _health.maxHealth);
            float hit = Mathf.Clamp01(1f - (Time.time - _health.LastHitTime) / hitFlashTime);

            DrawVignette(stage, hit);
            if (_health.isDead)
            {
                // while watching a teammate, PlayerSpectator draws its own lighter overlay instead
                PlayerSpectator spectator = GetComponent<PlayerSpectator>();
                if (spectator == null || !spectator.IsSpectating) DrawDeathScreen(scale);
                return;
            }
            if (showPaddleArt) DrawPaddle(stage, hit, scale);
            DrawHealthStat(hit);
        }

        /// <summary>Top-left "+ 26 /100": green when healthy, yellow when hurt, pulsing red when critical; jolts when hit.</summary>
        private void DrawHealthStat(float hit)
        {
            float fraction = _health.Fraction;
            Color color = fraction > 0.6f ? HudTheme.Green : fraction > 0.3f ? HudTheme.Yellow : HudTheme.Red;
            if (fraction <= 0.2f) color.a = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
            HudTheme.Stat(0, HudTheme.Icon.Health, _health.health, _health.maxHealth, color, shake: 6f * hit);
        }

        // ---------------- pieces ----------------

        private void DrawVignette(int stage, float hit)
        {
            if (_vignette == null) return;
            Rect screen = new Rect(0, 0, Screen.width, Screen.height);

            // darker edges the more hurt you are
            float dark = stage >= 4 ? 0.6f : stage >= 2 ? 0.4f : stage >= 1 ? 0.2f : 0f;
            if (dark > 0f) DrawTinted(screen, _vignette, new Color(0f, 0f, 0f, dark));

            // pulsing red at critical, like a heartbeat
            if (stage >= 4 && !_health.isDead)
            {
                float pulse = 0.45f + 0.2f * Mathf.Sin(Time.time * 5f);
                DrawTinted(screen, _vignette, new Color(0.55f, 0.02f, 0.05f, pulse));
            }

            // quick red flash on every hit
            if (hit > 0f) DrawTinted(screen, _vignette, new Color(0.7f, 0.02f, 0.05f, 0.55f * hit));
        }

        private void DrawPaddle(int stage, float hit, float scale)
        {
            Texture2D tex = (showBlood ? _bloody : _clean)[stage];
            if (tex == null) return;

            float w = paddleWidth * scale;
            float h = w * tex.height / tex.width;
            float x = margin * scale;
            float y = Screen.height - margin * scale - h;

            // the paddle jolts when you get hit
            if (hit > 0f)
            {
                float shake = 5f * scale * hit;
                x += Random.Range(-shake, shake);
                y += Random.Range(-shake, shake);
            }

            GUI.DrawTexture(new Rect(x, y, w, h), tex, ScaleMode.StretchToFill, true);
            // the health number is shown holographically in the top-left (DrawHealthStat)
        }

        private void DrawDeathScreen(float scale)
        {
            DrawTinted(new Rect(0, 0, Screen.width, Screen.height), _white, new Color(0f, 0f, 0f, 0.75f));
            HudTheme.Text(new Rect(0, Screen.height * 0.34f, Screen.width, 120f * scale), "YOU DIED", HudTheme.Heading(110f), HudTheme.Red);
            Rect line = new Rect(0, Screen.height * 0.34f + 128f * scale, Screen.width, 32f * scale);
            GUIStyle lineStyle = HudTheme.Body(24f);
            if (_health.autoRespawn)
            {
                int seconds = Mathf.Max(0, Mathf.CeilToInt(_health.RespawnAt - Time.time));
                HudTheme.Text(line, seconds > 0 ? $"Respawning in {seconds}" : "Respawning...", lineStyle, HudTheme.White);
            }
            else if (PlayerHealth.EveryoneDead)
            {
                HudTheme.Text(line, "Everyone is dead. Starting over...", lineStyle, HudTheme.White);
            }
            else
            {
                HudTheme.Text(line, "Your paddle fell where you died.", lineStyle, HudTheme.White);
                line.y += 36f * scale;
                HudTheme.Text(line, "A teammate has to carry it to a respawn point to bring you back.", lineStyle, HudTheme.WhiteDim);
            }
        }

        // ---------------- helpers ----------------

        private void DrawTinted(Rect r, Texture2D tex, Color c)
        {
            if (tex == null) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        private void EnsureStyles(float scale)
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
        }

        private void OnDestroy()
        {
            if (_white != null) Destroy(_white);
        }
    }
}
