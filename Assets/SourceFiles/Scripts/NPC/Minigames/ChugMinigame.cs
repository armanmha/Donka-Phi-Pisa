using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.NPC.Minigames
{
    /// <summary>
    /// Minigame 1: HOLD SPACE to chug the whole cup before time runs out.
    /// Chugging fills your gag meter (with random surges); let go to catch your breath. Max it out and you fail.
    /// How drunk you get depends on how much of the cup you actually drank, pass or fail: none = sober,
    /// half = half a drink, the whole cup = one full drink (a Fermented Donkey Juice). It counts toward
    /// alcohol poisoning the same way (PlayerConsumer.drinkCount).
    /// </summary>
    public class ChugMinigame : HazingMinigame
    {
        public override string Title => "CHUG! CHUG! CHUG!";
        public override string Instructions => "HOLD SPACE to chug. Let go before you gag!";

        public float timeLimit = 12f;
        [Tooltip("How much of the cup you drink per second while holding SPACE.")]
        public float chugRate = 0.2f;
        [Tooltip("How fast the gag meter fills while chugging.")]
        public float gagRise = 0.36f;
        [Tooltip("How fast the gag meter empties when you let go.")]
        public float gagRecover = 0.45f;

        [Header("Drunk effect (scaled by how much you drank)")]
        [Tooltip("The item a full cup counts as. Its intoxication and duration are used, so they stay in sync.")]
        public string oneDrinkItemId = "fermented_donkey_juice";
        [Tooltip("Used if that item can't be found: how drunk a full cup makes you.")]
        [Range(0f, 1f)] public float intoxication = 0.4f;
        [Tooltip("Used if that item can't be found: how long a full cup lasts (seconds, before the fade).")]
        public float effectDuration = 50f;

        /// <summary>How much of the cup you've drunk (0-1).</summary>
        public float Drunk01 => 1f - _drink;

        [Tooltip("Seconds between gulp sounds while chugging (random between x and y).")]
        public Vector2 gulpInterval = new Vector2(0.55f, 0.8f);

        private float _drink = 1f, _gag;
        private bool _holding;
        private float _nextGulp;

        private static readonly string[] Chant = { "CHUG! CHUG! CHUG!", "Don't you dare stop!", "Bottoms up, pledge!", "Every. Last. Drop." };
        private static readonly string[] Resting = { "Why'd you stop?!", "Weak.", "We're waiting...", "Keep. Going." };

        protected override void OnBegin() => BrotherLine = "The whole thing, pledge.";

        /// <summary>
        /// Holding SPACE drinks and fills the gag meter in waves; letting go drains it. Ends on a full gag, an empty cup or the clock.
        /// </summary>
        protected override void Tick(float dt)
        {
            bool holding = SpaceHeld();
            bool started = holding && !_holding;
            if (holding != _holding) BrotherLine = Pick(holding ? Chant : Resting);
            _holding = holding;

            if (holding)
            {
                // gulp right away, then keep gulping
                if (started || Time.time >= _nextGulp)
                {
                    PlaySound(Player.Brother != null ? Player.Brother.gulpSound : null);
                    _nextGulp = Time.time + Random.Range(gulpInterval.x, gulpInterval.y);
                }
                _drink -= chugRate * dt;
                // the gag reflex comes in waves, so watch the meter instead of counting
                float surge = 1f + 1.2f * Mathf.PerlinNoise(Time.time * 1.6f, 5.7f);
                _gag += gagRise * surge * dt;
            }
            else _gag -= gagRecover * dt;

            _drink = Mathf.Clamp01(_drink);
            _gag = Mathf.Clamp01(_gag);

            if (_gag >= 1f) { ResultLine = "You gagged. The brothers are NOT impressed."; Finish(false); }
            else if (_drink <= 0f) { ResultLine = "\"Now THAT'S a pledge.\""; Finish(true); }
            else if (PlayTime >= timeLimit) { ResultLine = "\"Too slow. Finish it anyway.\""; Finish(false); }
        }

        /// <summary>
        /// Makes you as drunk as the share of the cup you got down (one full drink for the whole cup) and tells the server.
        /// </summary>
        protected override void OnFinished(bool success)
        {
            // you get exactly as drunk as what you got down, pass or fail
            float drank = Drunk01;
            if (!success) ResultLine += $"  (You drank {Mathf.RoundToInt(drank * 100f)}% of it.)";
            if (drank <= 0.01f) return;

            float strength = intoxication, duration = effectDuration;
            ItemData oneDrink = ItemDatabase.Get(oneDrinkItemId);
            if (oneDrink != null && oneDrink.intoxication > 0f) { strength = oneDrink.intoxication; duration = oneDrink.effectDuration; }

            DrunkEffects effects = GetComponent<DrunkEffects>();
            if (effects != null) effects.AddDose(strength * drank, duration * drank);

            PlayerConsumer consumer = GetComponent<PlayerConsumer>();
            if (consumer != null) consumer.CmdChugged(drank); // counts toward alcohol poisoning
        }

        /// <summary>The timer, the cup bar and the gag meter, with the key hints at the bottom.</summary>
        protected override void DrawGame(Rect area)
        {
            float s = S;
            float labelW = 90f * s, barH = 22f * s;

            // time left, top right
            float left = Mathf.Max(0f, timeLimit - PlayTime);
            BigLabel(new Rect(area.xMax - 120f * s, area.y - 4f * s, 120f * s, 40f * s), $"{left:0.0}s", left < 3f ? HudTheme.Red : HudTheme.White, 34f);

            // the cup (beer-coloured) and the gag meter (green to red)
            BigLabel(new Rect(area.x, area.y + 36f * s, labelW, 30f * s), "CUP", HudTheme.Yellow, 26f);
            DrawBar(new Rect(area.x + labelW, area.y + 41f * s, area.width - labelW, barH), _drink, HudTheme.Yellow);

            Color gagColor = Color.Lerp(HudTheme.Green, HudTheme.Red, _gag);
            BigLabel(new Rect(area.x, area.y + 80f * s, labelW, 30f * s), "GAG", gagColor, 26f);
            DrawBar(new Rect(area.x + labelW, area.y + 85f * s, area.width - labelW, barH), _gag, gagColor);

            Label(new Rect(area.x, area.y + 124f * s, area.width, 30f * s), _holding ? "*glug glug glug*" : "(catching your breath)");

            Keys(area.yMax - 32f * s, "Hold Space", "Chug", "Let go", "Breathe");
        }
    }
}
