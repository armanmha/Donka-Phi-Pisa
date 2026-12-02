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
        [Tooltip("Show the breaking pledge-paddle art in the bottom-left. Off = just the HP number.")]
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
        private float _wipeSeenAt = -1f; // when this screen first saw the whole team dead (for the countdown)
        private DonkaPhiPisa.NPC.PlayerStrikes _strikes;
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

        /// <summary>Local player only: the vignette, then the death screen (unless spectating) or, alive, the paddle and HP.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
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

        /// <summary>Darker screen edges the more hurt you are, a pulsing red edge at critical, and a red flash on each hit.</summary>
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
                float pulse = GameSettings.ReduceFlashing ? 0.45f : 0.45f + 0.2f * Mathf.Sin(Time.time * 5f);
                DrawTinted(screen, _vignette, new Color(0.55f, 0.02f, 0.05f, pulse));
            }

            // quick red flash on every hit
            if (hit > 0f) DrawTinted(screen, _vignette, new Color(0.7f, 0.02f, 0.05f, (GameSettings.ReduceFlashing ? 0.2f : 0.55f) * hit));
        }

        /// <summary>The bottom-left paddle for this stage (shaking on a hit), the HP number above it, and your strikes if any.</summary>
        private void DrawPaddle(int stage, float hit, float scale)
        {
            Texture2D tex = (showBlood ? _bloody : _clean)[stage];
            bool art = showPaddleArt && tex != null;

            float w = paddleWidth * scale;
            float h = art ? w * tex.height / tex.width : 0f;
            float x = margin * scale;
            float y = Screen.height - margin * scale - h;

            // the paddle jolts when you get hit
            if (hit > 0f)
            {
                float shake = 5f * scale * hit;
                x += Random.Range(-shake, shake);
                y += Random.Range(-shake, shake);
            }

            if (art) GUI.DrawTexture(new Rect(x, y, w, h), tex, ScaleMode.StretchToFill, true);

            // HP number right above the paddle: bone when healthy, amber when hurt, rust at critical
            string hp = _health.health.ToString();
            GUIStyle numberStyle = HudTheme.Heading(40f, TextAnchor.LowerLeft);
            Color numberColor = stage >= 4 ? HudTheme.Red : stage >= 2 ? HudTheme.Yellow : HudTheme.White;
            if (stage >= 4) numberColor.a = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f); // throbs at critical
            Rect number = new Rect(x + 8f * scale, y - 48f * scale, 140f * scale, 48f * scale);
            HudTheme.Text(number, hp, numberStyle, numberColor);
            float numberWidth = HudTheme.Width(hp, numberStyle);
            HudTheme.Text(new Rect(number.x + numberWidth + 8f * scale, number.y + 8f * scale, 60f * scale, 34f * scale),
                $"/ {_health.maxHealth}", HudTheme.Body(19f, TextAnchor.LowerLeft), HudTheme.WhiteDim);

            // strikes from failed hazing minigames (PlayerStrikes), once you have any
            if (_strikes == null) _strikes = GetComponent<DonkaPhiPisa.NPC.PlayerStrikes>();
            if (_strikes != null && _strikes.strikes > 0)
            {
                bool last = _strikes.strikes >= _strikes.maxStrikes - 1;
                HudTheme.Text(new Rect(number.x, number.y - 22f * scale, 220f * scale, 24f * scale),
                    last ? $"LAST STRIKE  {_strikes.strikes}/{_strikes.maxStrikes}" : $"STRIKES  {_strikes.strikes}/{_strikes.maxStrikes}",
                    HudTheme.Heading(17f, TextAnchor.MiddleLeft), last ? HudTheme.Red : HudTheme.WhiteDim);
            }
        }

        /// <summary>
        /// "YOU DIED" over a dark screen, with a line underneath: the respawn countdown (autoRespawn), the team-wipe
        /// countdown back to the main menu, or how a teammate can revive you.
        /// </summary>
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
                if (_wipeSeenAt < 0f) _wipeSeenAt = Time.time;
                int seconds = Mathf.Max(0, Mathf.CeilToInt(_health.teamWipeRestartDelay - (Time.time - _wipeSeenAt)));
                HudTheme.Text(line, "The whole pledge class is dead.", lineStyle, HudTheme.White);
                line.y += 36f * scale;
                HudTheme.Text(line, seconds > 0 ? $"Back to the main menu in {seconds}" : "Back to the main menu...",
                    lineStyle, HudTheme.WhiteDim);
                return;
            }
            else
            {
                HudTheme.Text(line, "Your paddle fell where you died.", lineStyle, HudTheme.White);
                line.y += 36f * scale;
                HudTheme.Text(line, "A teammate has to find the Paddle Tree and hang it there to bring you back.", lineStyle, HudTheme.WhiteDim);
            }
        }

        // ---------------- helpers ----------------

        /// <summary>Draws a texture stretched over r in color c (alpha included), then restores GUI.color.</summary>
        private void DrawTinted(Rect r, Texture2D tex, Color c)
        {
            if (tex == null) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        /// <summary>Makes the 1x1 white texture the death screen's dark overlay uses (text styles come from HudTheme now).</summary>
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
