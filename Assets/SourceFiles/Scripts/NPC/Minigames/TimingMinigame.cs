using UnityEngine;

namespace DonkaPhiPisa.NPC.Minigames
{
    /// <summary>
    /// Minigame 0: a marker slides back and forth across a bar. Press SPACE while it's inside the green zone.
    /// Each hit speeds it up and shrinks the zone. Hit enough before you miss too many (or run out of time).
    /// </summary>
    public class TimingMinigame : HazingMinigame
    {
        public override string Title => "KEEP TIME, PLEDGE";
        public override string Instructions => "Press SPACE when the marker is inside the green zone.";

        public int hitsToWin = 5;
        public int maxMisses = 3;
        public float timeLimit = 25f;

        [Tooltip("Marker speed at the start, in bar-widths per second.")]
        public float startSpeed = 0.9f;
        public float speedUpPerHit = 0.2f;

        [Tooltip("Zone width at the start, as a fraction of the bar.")]
        public float startZone = 0.22f;
        public float zoneShrinkPerHit = 0.03f;
        public float minZone = 0.08f;

        private float _marker, _dir = 1f, _speed;
        private float _zoneCenter, _zoneWidth;
        private int _hits, _misses;
        private float _flashTime = -10f;
        private bool _flashGood;

        private static readonly string[] Good = { "Again!", "Lucky. Again.", "Don't get cocky.", "Faster, pledge!" };
        private static readonly string[] Bad = { "Pathetic.", "My grandma has better timing.", "Do it RIGHT.", "Are you even trying?" };

        protected override void OnBegin()
        {
            _speed = startSpeed;
            _zoneWidth = startZone;
            _marker = 0f;
            NewZone();
            BrotherLine = "Show me some rhythm, pledge.";
        }

        protected override void Tick(float dt)
        {
            _marker += _dir * _speed * dt;
            if (_marker > 1f) { _marker = 2f - _marker; _dir = -1f; }
            if (_marker < 0f) { _marker = -_marker; _dir = 1f; }

            if (SpacePressed())
            {
                bool hit = Mathf.Abs(_marker - _zoneCenter) <= _zoneWidth * 0.5f;
                _flashGood = hit;
                _flashTime = Time.time;
                if (hit)
                {
                    _hits++;
                    _speed += speedUpPerHit;
                    _zoneWidth = Mathf.Max(minZone, _zoneWidth - zoneShrinkPerHit);
                    NewZone();
                    BrotherLine = Pick(Good);
                }
                else
                {
                    _misses++;
                    BrotherLine = Pick(Bad);
                }
            }

            if (_hits >= hitsToWin) { ResultLine = "\"...Fine. You live.\""; Finish(true); }
            else if (_misses >= maxMisses) { ResultLine = "\"You'll pay for that one.\""; Finish(false); }
            else if (PlayTime >= timeLimit) { ResultLine = "\"Too slow.\""; Finish(false); }
        }

        private void NewZone()
        {
            // somewhere new, not right on top of the marker
            float half = _zoneWidth * 0.5f;
            for (int i = 0; i < 10; i++)
            {
                _zoneCenter = Random.Range(half + 0.03f, 1f - half - 0.03f);
                if (Mathf.Abs(_zoneCenter - _marker) > 0.25f) break;
            }
        }

        protected override void DrawGame(Rect area)
        {
            Rect bar = new Rect(area.x, area.y + 20f, area.width, 34f);
            DrawRect(bar, new Color(1f, 1f, 1f, 0.12f));
            DrawRect(new Rect(bar.x + bar.width * (_zoneCenter - _zoneWidth * 0.5f), bar.y, bar.width * _zoneWidth, bar.height),
                new Color(0.25f, 0.85f, 0.35f, 0.85f));

            // flash the bar outline on each press
            float f = Mathf.Clamp01(1f - (Time.time - _flashTime) / 0.3f);
            if (f > 0f) DrawRect(new Rect(bar.x, bar.y - 4f, bar.width, 3f), (_flashGood ? Color.green : Color.red) * new Color(1f, 1f, 1f, f));

            DrawRect(new Rect(bar.x + bar.width * _marker - 3f, bar.y - 8f, 6f, bar.height + 16f), Color.white);

            Label(new Rect(area.x, area.y + 70f, area.width, 24f), $"Hits {_hits}/{hitsToWin}      Misses {_misses}/{maxMisses}");
            Label(new Rect(area.x, area.y + 96f, area.width, 20f), $"{Mathf.Max(0f, timeLimit - PlayTime):0.0}s", true);
        }
    }
}
