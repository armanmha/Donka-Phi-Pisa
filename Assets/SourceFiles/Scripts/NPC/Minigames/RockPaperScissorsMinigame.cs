using DonkaPhiPisa.UI;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.NPC.Minigames
{
    /// <summary>
    /// Minigame 2: ROCK PAPER SCISSORS against the frat brother.
    /// "Rock... paper... scissors... SHOOT!" Pick with 1 / 2 / 3 before SHOOT (you can change your mind until then).
    /// No pick in time = you lose. A draw means you go again until someone wins.
    /// Win = passed (no consequence). Lose = failed (consequence, via PlayerHazing.ServerMinigameFinished).
    /// </summary>
    public class RockPaperScissorsMinigame : HazingMinigame
    {
        public override string Title => "ROCK, PAPER, SCISSORS";
        public override string Instructions => "Pick with 1 (Rock), 2 (Paper) or 3 (Scissors) before SHOOT.\nDraw = go again. Lose = you pay.";

        [Tooltip("Seconds for 'rock... paper... scissors...' before SHOOT.")]
        public float countdownTime = 4.9f;
        [Tooltip("Seconds both hands stay on screen after SHOOT.")]
        public float revealTime = 1.4f;

        private enum Hand { None = -1, Rock = 0, Paper = 1, Scissors = 2 }
        private static readonly string[] HandNames = { "ROCK", "PAPER", "SCISSORS" };

        private enum Phase { Countdown, Reveal }
        private Phase _phase;
        private float _phaseStart;
        private Hand _mine = Hand.None, _his = Hand.None;
        private int _round, _draws;

        private static readonly string[] Taunts = { "I always win this.", "Don't think too hard.", "Choose wisely, pledge.", "Again." };
        private static readonly string[] DrawLines = { "Lucky. Again.", "Copycat. Again!", "Nobody leaves till somebody loses.", "AGAIN." };

        protected override void OnBegin()
        {
            BrotherLine = "Best of one. Lose and you're mine.";
            StartRound();
        }

        /// <summary>A fresh "rock... paper... scissors..." countdown with no hands picked (and a taunt after the first round).</summary>
        private void StartRound()
        {
            _round++;
            _phase = Phase.Countdown;
            _phaseStart = Time.time;
            _mine = Hand.None;
            _his = Hand.None;
            if (_round > 1) BrotherLine = Pick(Taunts);
        }

        /// <summary>Reads your pick until SHOOT, then after the reveal: a draw goes again, otherwise it's passed or failed.</summary>
        protected override void Tick(float dt)
        {
            float t = Time.time - _phaseStart;
            switch (_phase)
            {
                case Phase.Countdown:
                    Hand picked = ReadPick();
                    if (picked != Hand.None) _mine = picked; // can change your mind until SHOOT
                    if (t >= countdownTime) Shoot();
                    break;

                case Phase.Reveal:
                    if (t < revealTime) break;
                    int result = Result();
                    if (result == 0) { _draws++; BrotherLine = Pick(DrawLines); StartRound(); }
                    else if (result > 0) { ResultLine = "\"...Get out of my sight.\""; Finish(true); }
                    else { ResultLine = _mine == Hand.None ? "\"Too scared to even pick?\"" : "\"Told you. You're mine.\""; Finish(false); }
                    break;
            }
        }

        private void Shoot()
        {
            _his = (Hand)Random.Range(0, 3); // honest: he doesn't cheat... yet
            _phase = Phase.Reveal;
            _phaseStart = Time.time;
        }

        /// <summary>+1 you win, 0 draw, -1 you lose (not picking = lose).</summary>
        private int Result()
        {
            if (_mine == Hand.None) return -1;
            if (_mine == _his) return 0;
            return ((int)_mine - (int)_his + 3) % 3 == 1 ? 1 : -1; // paper>rock, scissors>paper, rock>scissors
        }

        /// <summary>The hand picked with 1 / 2 / 3 this frame, or None (also None while typing in the text chat).</summary>
        private static Hand ReadPick()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            if (k == null || Keybinds.Blocked) return Hand.None; // typing in the text chat
            if (k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame) return Hand.Rock;
            if (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame) return Hand.Paper;
            if (k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame) return Hand.Scissors;
#else
            if (Input.GetKeyDown(KeyCode.Alpha1)) return Hand.Rock;
            if (Input.GetKeyDown(KeyCode.Alpha2)) return Hand.Paper;
            if (Input.GetKeyDown(KeyCode.Alpha3)) return Hand.Scissors;
#endif
            return Hand.None;
        }

        // ---------------- drawing ----------------

        /// <summary>The chant or SHOOT!, the three hand cards (yours green, his marked red) and who won.</summary>
        protected override void DrawGame(Rect area)
        {
            float s = S;
            float t = Time.time - _phaseStart;

            // the chant, then SHOOT!
            string header;
            Color headerColor = HudTheme.Yellow;
            if (_phase == Phase.Countdown)
            {
                int step = Mathf.Clamp(Mathf.FloorToInt(t / countdownTime * 3f), 0, 2);
                header = new[] { "ROCK...", "PAPER...", "SCISSORS..." }[step];
            }
            else { header = "SHOOT!"; headerColor = HudTheme.Red; }
            BigLabel(new Rect(area.x, area.y - 6f * s, area.width, 44f * s), header, headerColor, 40f);
            if (_draws > 0) Label(new Rect(area.x, area.y - 2f * s, 130f * s, 30f * s), $"Draws: {_draws}", true);

            // three cards: yours lights up green, his gets a red bar on top once revealed
            float box = 160f * s, gap = 18f * s, cardH = 78f * s;
            float x0 = area.center.x - (box * 3f + gap * 2f) / 2f;
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(x0 + i * (box + gap), area.y + 48f * s, box, cardH);
                bool mine = (int)_mine == i;
                bool his = _phase == Phase.Reveal && (int)_his == i;

                HudTheme.Slot(r, mine);
                if (mine) HudTheme.RoundedOutline(r, HudTheme.Green);
                if (his) HudTheme.Rounded(new Rect(r.x + 8f * s, r.y - 7f * s, r.width - 16f * s, 6f * s), HudTheme.Red);
                BigLabel(new Rect(r.x, r.y + 6f * s, r.width, 38f * s), HandNames[i], mine ? HudTheme.Green : HudTheme.White, 30f);
                Label(new Rect(r.x, r.y + 44f * s, r.width, 26f * s), $"[{i + 1}]", true);
            }

            // what you picked / how it went
            float y = area.y + 48f * s + cardH + 14f * s;
            if (_phase == Phase.Countdown)
            {
                if (_mine == Hand.None) BigLabel(new Rect(area.x, y, area.width, 34f * s), "PICK NOW!", HudTheme.Orange, 28f);
                else Label(new Rect(area.x, y, area.width, 34f * s), $"You: {HandNames[(int)_mine]}");
            }
            else
            {
                string you = _mine == Hand.None ? "nothing" : HandNames[(int)_mine];
                int r = Result();
                string verdict = r > 0 ? "YOU WIN" : r < 0 ? "YOU LOSE" : "DRAW";
                Color verdictColor = r > 0 ? HudTheme.Green : r < 0 ? HudTheme.Red : HudTheme.Yellow;
                Label(new Rect(area.x, y - 2f * s, area.width, 30f * s), $"You: {you}   vs   Him: {HandNames[(int)_his]}", true);
                BigLabel(new Rect(area.x, y + 22f * s, area.width, 36f * s), verdict, verdictColor, 32f);
            }
        }
    }
}
