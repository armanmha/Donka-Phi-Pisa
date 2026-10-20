using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// The pledge-paddle health bar, bottom-left, for the local player only.
    /// The paddle breaks in 5 stages as health drops (a letter snaps off at 60% and 40%),
    /// the screen flashes red on every hit, a red vignette pulses at critical health,
    /// and a death screen counts down to respawn.
    /// Images and font load from Assets/SourceFiles/Resources/HUD.
    /// Uses OnGUI like InventoryHUD, so it needs no Canvas setup.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    public class PlayerHealthHUD : MonoBehaviour
    {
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
        private Font _font;
        private GUIStyle _hpStyle, _hpLabelStyle, _deathStyle, _countdownStyle;
        private float _styleScale = -1f;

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
            _font = Resources.Load<Font>("HUD/Graduate-Regular");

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
            DrawPaddle(stage, hit, scale);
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

            // HP number above the paddle; turns red at critical
            _hpStyle.normal.textColor = stage >= 4 ? new Color(0.88f, 0.28f, 0.31f) : new Color(0.97f, 0.95f, 0.89f);
            Rect number = new Rect(x + 10f * scale, y - 34f * scale, 90f * scale, 36f * scale);
            GUI.Label(number, _health.health.ToString(), _hpStyle);
            Vector2 size = _hpStyle.CalcSize(new GUIContent(_health.health.ToString()));
            GUI.Label(new Rect(number.x + size.x + 6f * scale, number.y + 12f * scale, 40f * scale, 20f * scale), "HP", _hpLabelStyle);
        }

        private void DrawDeathScreen(float scale)
        {
            DrawTinted(new Rect(0, 0, Screen.width, Screen.height), _white, new Color(0f, 0f, 0f, 0.7f));
            GUI.Label(new Rect(0, Screen.height * 0.38f, Screen.width, 80f * scale), "YOU DIED", _deathStyle);
            Rect line = new Rect(0, Screen.height * 0.38f + 84f * scale, Screen.width, 30f * scale);
            if (_health.autoRespawn)
            {
                int seconds = Mathf.Max(0, Mathf.CeilToInt(_health.RespawnAt - Time.time));
                GUI.Label(line, seconds > 0 ? $"Respawning in {seconds}" : "Respawning...", _countdownStyle);
            }
            else if (PlayerHealth.EveryoneDead)
            {
                GUI.Label(line, "Everyone is dead. Starting over...", _countdownStyle);
            }
            else
            {
                GUI.Label(line, "Your paddle fell where you died.", _countdownStyle);
                line.y += 34f * scale;
                GUI.Label(line, "A teammate has to carry it to a respawn point to bring you back.", _countdownStyle);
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
            if (Mathf.Approximately(scale, _styleScale) && _hpStyle != null) return;
            _styleScale = scale;

            _hpStyle = new GUIStyle(GUI.skin.label) { font = _font, fontSize = Mathf.RoundToInt(30 * scale), alignment = TextAnchor.LowerLeft };
            _hpLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(12 * scale) };
            _hpLabelStyle.normal.textColor = new Color(0.73f, 0.76f, 0.75f);
            _deathStyle = new GUIStyle(GUI.skin.label) { font = _font, fontSize = Mathf.RoundToInt(64 * scale), alignment = TextAnchor.MiddleCenter };
            _deathStyle.normal.textColor = new Color(0.8f, 0.12f, 0.16f);
            _countdownStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(18 * scale), alignment = TextAnchor.MiddleCenter };
            _countdownStyle.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
        }

        private void OnDestroy()
        {
            if (_white != null) Destroy(_white);
        }
    }
}
