using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.NPC.Minigames
{
    /// <summary>
    /// Minigame 0: PUSH-UPS. A skill-check wheel like Dead by Daylight.
    /// Every push-up, a zone appears somewhere on the wheel and a needle sweeps around once.
    /// Press SPACE while the needle is in the zone. Pressing outside the zone, pressing between checks,
    /// or letting the needle go all the way round is a miss.
    /// Each push-up the needle gets faster and the zone smaller.
    /// </summary>
    public class TimingMinigame : HazingMinigame
    {
        public override string Title => "GIVE ME PUSH-UPS, PLEDGE";
        public override string Instructions => "Press SPACE when the needle hits the white zone.";

        [Header("Goal")]
        public int pushUpsToWin = 5;
        public int maxMisses = 3;

        [Header("Needle")]
        [Tooltip("Needle speed for the first push-up, in degrees per second (DbD is roughly 330).")]
        public float startSpeed = 330f;
        public float speedUpPerRep = 25f;
        public float maxSpeed = 560f;

        [Header("Zone")]
        [Tooltip("Zone size for the first push-up, in degrees.")]
        public float startZone = 38f;
        public float zoneShrinkPerRep = 2.5f;
        public float minZone = 18f;

        [Header("Pacing")]
        [Tooltip("Pause between checks (random between x and y) so you can't just get into a rhythm.")]
        public Vector2 gapBetweenChecks = new Vector2(0.35f, 1.1f);

        private enum Phase { Waiting, Spinning, Feedback }
        private Phase _phase;
        private float _phaseUntil;

        private float _needle;              // degrees, 0 = top, clockwise
        private float _speed;
        private float _zoneStart, _zoneSize;
        private int _reps, _misses;
        private string _feedback;
        private Color _feedbackColor;

        private Texture2D _wheel;
        private const int WheelRes = 256;

        private static readonly string[] Good = { "One more!", "Lower, pledge!", "Chest to the ground!", "Keep going." };
        private static readonly string[] Bad = { "Pathetic.", "That doesn't count!", "Start over in your head.", "My grandma does better push-ups." };

        protected override void OnBegin()
        {
            _speed = startSpeed;
            _zoneSize = startZone;
            BrotherLine = $"{pushUpsToWin} push-ups. Now.";
            StartWaiting(0.2f);
        }

        /// <summary>
        /// Waits a random beat (pressing early is a miss), then sweeps the needle until you press SPACE or it goes all the way round.
        /// </summary>
        protected override void Tick(float dt)
        {
            switch (_phase)
            {
                case Phase.Waiting:
                    if (SpacePressed()) { Miss("Too early!"); return; } // no spamming
                    if (Time.time >= _phaseUntil) StartCheck();
                    break;

                case Phase.Spinning:
                    _needle += _speed * dt;
                    if (SpacePressed()) Judge();
                    else if (_needle >= 360f) Miss("Too slow!"); // went all the way round
                    break;

                case Phase.Feedback:
                    if (Time.time >= _phaseUntil) StartWaiting(Random.Range(gapBetweenChecks.x, gapBetweenChecks.y));
                    break;
            }
        }

        private void StartWaiting(float seconds)
        {
            _phase = Phase.Waiting;
            _phaseUntil = Time.time + seconds;
        }

        /// <summary>Starts a new sweep from the top with the zone at a random spot later in the circle.</summary>
        private void StartCheck()
        {
            _phase = Phase.Spinning;
            _needle = 0f;
            // zone somewhere in the second half-ish of the sweep, so there's a moment to react
            _zoneStart = Random.Range(110f, 340f - _zoneSize);
            BuildWheel();
        }

        /// <summary>
        /// SPACE during a sweep: in the zone counts a push-up (faster needle, smaller zone next time), outside is a miss.
        /// </summary>
        private void Judge()
        {
            float into = _needle - _zoneStart;
            if (into < 0f || into > _zoneSize) { Miss("Missed!"); return; }

            _reps++;
            _speed = Mathf.Min(maxSpeed, _speed + speedUpPerRep);
            _zoneSize = Mathf.Max(minZone, _zoneSize - zoneShrinkPerRep);
            BrotherLine = Pick(Good);
            ShowFeedback("GOOD", HudTheme.Green);

            if (_reps >= pushUpsToWin) { ResultLine = "\"...Fine. Get up.\""; Finish(true); }
            else PlayHit();
        }

        /// <summary>Counts a miss and shows why; too many and the minigame is failed.</summary>
        private void Miss(string why)
        {
            _misses++;
            BrotherLine = Pick(Bad);
            ShowFeedback(why, HudTheme.Red);
            if (_misses >= maxMisses) { ResultLine = "\"You'll pay for that.\""; Finish(false); }
            else PlayMiss();
        }

        private void ShowFeedback(string text, Color color)
        {
            _feedback = text;
            _feedbackColor = color;
            _phase = Phase.Feedback;
            _phaseUntil = Time.time + 0.45f;
        }

        // ---------------- drawing ----------------

        /// <summary>Size of the wheel on screen (before UI scaling).</summary>
        public float wheelSize = 210f;

        protected override float PanelHeight => wheelSize + 110f; // room for the wheel plus the "Space" hint below it

        /// <summary>The wheel and needle (or the empty ring between checks), GOOD / miss text, and the push-up and miss counters.</summary>
        protected override void DrawGame(Rect area)
        {
            float s = S;
            float size = wheelSize * s;
            Vector2 center = new Vector2(area.center.x, area.y + size * 0.5f + 4f * s);
            Rect wheelRect = new Rect(center.x - size / 2f, center.y - size / 2f, size, size);

            if (_phase == Phase.Spinning || _phase == Phase.Feedback)
            {
                if (_wheel != null) GUI.DrawTexture(wheelRect, _wheel);

                // needle: a thin glowing bar from the centre to the rim, rotated clockwise from the top
                Matrix4x4 old = GUI.matrix;
                GUIUtility.RotateAroundPivot(Mathf.Min(_needle, 360f), center);
                DrawRect(new Rect(center.x - 4f * s, center.y - size * 0.5f, 8f * s, size * 0.5f), new Color(1f, 0.33f, 0.28f, 0.3f));
                DrawRect(new Rect(center.x - 1.5f * s, center.y - size * 0.5f, 3f * s, size * 0.5f), HudTheme.Red);
                GUI.matrix = old;
            }
            else
            {
                // between checks: just the empty ring so you know one is coming
                if (_wheel == null) BuildWheel(true);
                GUI.DrawTexture(wheelRect, _wheel);
            }

            if (_phase == Phase.Feedback)
                BigLabel(new Rect(center.x - 120f * s, center.y - 22f * s, 240f * s, 44f * s), _feedback.ToUpperInvariant(), _feedbackColor, 34f);

            // counters either side of the wheel
            BigLabel(new Rect(area.x, center.y - 40f * s, area.width / 2f - size / 2f - 10f * s, 40f * s), $"{_reps}/{pushUpsToWin}", HudTheme.White, 40f);
            Label(new Rect(area.x, center.y + 2f * s, area.width / 2f - size / 2f - 10f * s, 26f * s), "PUSH-UPS", true);
            BigLabel(new Rect(center.x + size / 2f + 10f * s, center.y - 40f * s, area.xMax - center.x - size / 2f - 10f * s, 40f * s),
                $"{_misses}/{maxMisses}", _misses > 0 ? HudTheme.Red : HudTheme.White, 40f);
            Label(new Rect(center.x + size / 2f + 10f * s, center.y + 2f * s, area.xMax - center.x - size / 2f - 10f * s, 26f * s), "MISSES", true);

            Keys(area.yMax - 32f * s, "Space", "Push up");
        }

        /// <summary>Draws the ring with the zone baked in (once per check).</summary>
        private void BuildWheel(bool empty = false)
        {
            if (_wheel == null)
            {
                _wheel = new Texture2D(WheelRes, WheelRes, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            }

            var pixels = new Color32[WheelRes * WheelRes];
            float half = WheelRes * 0.5f;
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 ring = new Color32(255, 255, 255, 55);
            Color32 good = new Color32(255, 255, 255, 240);

            for (int y = 0; y < WheelRes; y++)
            for (int x = 0; x < WheelRes; x++)
            {
                float dx = x + 0.5f - half, dy = y + 0.5f - half; // texture y goes up
                float r = Mathf.Sqrt(dx * dx + dy * dy) / half;
                Color32 c = clear;
                if (r >= 0.80f && r <= 0.97f)
                {
                    c = ring;
                    if (!empty)
                    {
                        float angle = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg; // 0 = top, clockwise
                        if (angle < 0f) angle += 360f;
                        float into = angle - _zoneStart;
                        if (into >= 0f && into <= _zoneSize) c = good;
                    }
                }
                pixels[y * WheelRes + x] = c;
            }
            _wheel.SetPixels32(pixels);
            _wheel.Apply();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_wheel != null) Destroy(_wheel);
        }
    }
}
