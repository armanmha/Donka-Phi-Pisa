using DonkaPhiPisa.Consumables;
using UnityEngine;

namespace DonkaPhiPisa.NPC.Minigames
{
    /// <summary>
    /// Minigame 1: HOLD SPACE to chug the whole cup before time runs out.
    /// Chugging fills your gag meter (with random surges); let go to catch your breath. Max it out and you fail.
    /// Pass or fail, you get drunk (DrunkEffects) because you drank it either way.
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

        [Header("Drunk effect (pass or fail)")]
        [Range(0f, 1f)] public float intoxication = 0.7f;
        public float effectDuration = 80f;

        private float _drink = 1f, _gag;
        private bool _holding;

        private static readonly string[] Chant = { "CHUG! CHUG! CHUG!", "Don't you dare stop!", "Bottoms up, pledge!", "Every. Last. Drop." };
        private static readonly string[] Resting = { "Why'd you stop?!", "Weak.", "We're waiting...", "Keep. Going." };

        protected override void OnBegin() => BrotherLine = "The whole thing, pledge.";

        protected override void Tick(float dt)
        {
            bool holding = SpaceHeld();
            if (holding != _holding) BrotherLine = Pick(holding ? Chant : Resting);
            _holding = holding;

            if (holding)
            {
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

        protected override void OnFinished(bool success)
        {
            // you drank it, pass or fail
            DrunkEffects effects = GetComponent<DrunkEffects>();
            if (effects != null) effects.AddDose(intoxication, effectDuration);
        }

        protected override void DrawGame(Rect area)
        {
            Label(new Rect(area.x, area.y, 80f, 24f), "Cup", true);
            DrawBar(new Rect(area.x + 70f, area.y + 4f, area.width - 70f, 18f), _drink, new Color(0.95f, 0.25f, 0.25f));

            Label(new Rect(area.x, area.y + 34f, 80f, 24f), "Gag", true);
            Color gagColor = Color.Lerp(new Color(0.4f, 0.9f, 0.4f), new Color(1f, 0.2f, 0.1f), _gag);
            DrawBar(new Rect(area.x + 70f, area.y + 38f, area.width - 70f, 18f), _gag, gagColor);

            Label(new Rect(area.x, area.y + 72f, area.width, 24f), _holding ? "*glug glug glug*" : "(breathing)");
            Label(new Rect(area.x, area.y + 98f, area.width, 20f), $"{Mathf.Max(0f, timeLimit - PlayTime):0.0}s", true);
        }
    }
}
