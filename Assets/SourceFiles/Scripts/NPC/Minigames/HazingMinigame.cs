using System;
using DonkaPhiPisa.UI;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.NPC.Minigames
{
    /// <summary>
    /// The list of hazing minigames. The server picks one by its index here and sends the index to the victim.
    /// TO ADD A MINIGAME: make a class that extends HazingMinigame and add it to the end of this list.
    /// (Don't reorder: the index is what goes over the network and what FratBrotherNPC.minigameEnabled refers to.)
    /// </summary>
    public static class HazingMinigames
    {
        public static readonly Type[] All =
        {
            typeof(TimingMinigame), // 0
            typeof(ChugMinigame),   // 1
            typeof(RockPaperScissorsMinigame), // 2
        };

        public static int Count => All.Length;
        public static Type Get(int index) => index >= 0 && index < All.Length ? All[index] : null;
    }

    /// <summary>
    /// Base for every hazing minigame. Runs on the victim's client only, added to the Robot by PlayerHazing.
    /// Flow: intro (title + instructions) -> play -> PASSED / FAILED -> result sent to the server.
    /// Override Tick() for the game logic and DrawGame() for the UI, and call Finish(success) when it's over.
    /// The UI is styled by HudTheme like the rest of the HUD; sizes in DrawGame are pixels at 1080p times S.
    /// </summary>
    public abstract class HazingMinigame : MonoBehaviour
    {
        public abstract string Title { get; }
        public abstract string Instructions { get; }

        [Tooltip("Seconds of 'get ready' before it starts.")]
        public float introTime = 2f;
        [Tooltip("Seconds the PASSED/FAILED screen stays up.")]
        public float resultTime = 1.8f;

        protected PlayerHazing Player { get; private set; }
        protected bool Finished { get; private set; }
        protected bool Passed { get; private set; }
        protected bool Playing => !Finished && Time.time - _startTime >= introTime;
        /// <summary>Seconds since the intro ended.</summary>
        protected float PlayTime => Mathf.Max(0f, Time.time - _startTime - introTime);

        /// <summary>What the frat brother is yelling right now (shown in quotes).</summary>
        protected string BrotherLine;
        protected string ResultLine;

        private Action<bool> _onDone;
        private float _startTime, _finishTime;

        // the strike-card cutscene after a failed minigame (PlayerStrikes)
        private const float CardTime = 3.3f;
        private const float StrikeWriteAt = 0.6f; // seconds into the card cutscene when the new X starts being drawn
        private PlayerStrikes _strikes;
        private int _strikesBefore;
        private bool _strikeWritten;
        private bool StrikeCutscene => Finished && !Passed && _strikes != null;

        public void Begin(PlayerHazing player, Action<bool> onDone)
        {
            Player = player;
            _strikes = player.GetComponent<PlayerStrikes>();
            _onDone = onDone;
            _startTime = Time.time;
            PlaySound(player.Brother != null ? player.Brother.minigameIntroSound : null);
            OnBegin();
        }

        protected virtual void OnBegin() { }
        protected abstract void Tick(float dt);
        protected abstract void DrawGame(Rect area);

        /// <summary>Height of the play panel (before UI scaling). Override for a minigame that needs more room.</summary>
        protected virtual float PanelHeight => 260f;
        protected virtual void OnFinished(bool success) { }

        protected void Finish(bool success)
        {
            if (Finished) return;
            Finished = true;
            Passed = success;
            if (_strikes != null) _strikesBefore = _strikes.strikes; // the server adds the new strike after the cutscene
            _finishTime = Time.time;
            FratBrotherNPC brother = Player != null ? Player.Brother : null;
            if (brother != null) PlaySound(success ? brother.passSound : brother.failSound);
            OnFinished(success);
        }

        // ---------------- sounds ----------------

        /// <summary>Plays the frat brother's "got it" sound. Call on a good rep / hit.</summary>
        protected void PlayHit() { if (Player != null && Player.Brother != null) PlaySound(Player.Brother.hitSound); }

        /// <summary>Plays the frat brother's "missed" sound. Call on a missed rep / hit.</summary>
        protected void PlayMiss() { if (Player != null && Player.Brother != null) PlaySound(Player.Brother.missSound); }

        protected void PlaySound(AudioClip clip)
        {
            if (Player != null) Player.PlayLocal(clip);
        }

        private void Update()
        {
            if (Playing) Tick(Time.deltaTime);

            // the pencil scratch as the new strike gets written on the card
            if (StrikeCutscene && !_strikeWritten && Time.time - _finishTime >= resultTime + StrikeWriteAt)
            {
                _strikeWritten = true;
                if (Player.Brother != null) PlaySound(Player.Brother.strikeWriteSound);
            }

            float hold = resultTime + (StrikeCutscene ? CardTime : 0f);
            if (Finished && _onDone != null && Time.time - _finishTime >= hold)
            {
                Action<bool> done = _onDone;
                _onDone = null;
                done(Passed);
            }
        }

        // ---------------- input ----------------

        protected static bool SpacePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }

        protected static bool SpaceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
            return Input.GetKey(KeyCode.Space);
#endif
        }

        // ---------------- UI ----------------

        /// <summary>Screen scale (1 at 1080p): multiply sizes by this in DrawGame.</summary>
        protected static float S => HudTheme.Scale;

        private void OnGUI()
        {
            float s = S;

            // after FAILED: the pledge card slides up and gets a strike
            if (StrikeCutscene && Time.time - _finishTime >= resultTime)
            {
                DrawStrikeCutscene(Time.time - _finishTime - resultTime);
                return;
            }

            // his command, big and glowing, with what he's yelling underneath
            float top = Screen.height * 0.13f;
            HudTheme.Text(new Rect(0, top, Screen.width, 72f * s), Title, HudTheme.Heading(58f), HudTheme.Orange, 0.18f);
            if (!string.IsNullOrEmpty(BrotherLine))
                HudTheme.Text(new Rect(0, top + 72f * s, Screen.width, 36f * s), $"\u201C{BrotherLine}\u201D",
                    HudTheme.Body(26f), new Color(1f, 0.78f, 0.72f), 0.1f);

            // the play area: a soft dark panel in the lower middle, above the hotbar
            float w = 640f * s, h = PanelHeight * s;
            Rect panel = new Rect((Screen.width - w) / 2f, Screen.height - h - 140f * s, w, h);
            HudTheme.Panel(panel);
            Rect area = HudTheme.Inset(panel, 22f * s);

            if (Finished)
            {
                HudTheme.Text(new Rect(area.x, area.y + 18f * s, area.width, 110f * s), Passed ? "PASSED" : "FAILED",
                    HudTheme.Heading(104f), Passed ? HudTheme.Green : HudTheme.Red, 0.22f);
                if (!string.IsNullOrEmpty(ResultLine))
                    HudTheme.Text(new Rect(area.x, area.y + 140f * s, area.width, 36f * s), ResultLine, HudTheme.Body(24f), HudTheme.White);
            }
            else if (!Playing)
            {
                GUIStyle body = HudTheme.Body(24f);
                body.wordWrap = true;
                HudTheme.Text(new Rect(area.x, area.y + 6f * s, area.width, 70f * s), Instructions, body, HudTheme.White);
                body.wordWrap = false;

                float left = introTime - (Time.time - _startTime);
                HudTheme.Text(new Rect(area.x, area.y + 86f * s, area.width, 90f * s), Mathf.CeilToInt(left).ToString(),
                    HudTheme.Heading(86f), HudTheme.Yellow, 0.2f);
                HudTheme.Text(new Rect(area.x, area.y + 170f * s, area.width, 30f * s), "GET READY", HudTheme.Heading(22f), HudTheme.WhiteDim);
            }
            else DrawGame(area);
        }

        private void DrawStrikeCutscene(float t)
        {
            float s = S;
            int max = _strikes.maxStrikes;
            int after = _strikesBefore + 1;
            bool dropped = after >= max;
            bool lastStrike = _strikesBefore >= max - 1 || (after == max - 1 && t >= 1.3f);

            // slide up from below, hold, slide back down
            float inT = Mathf.SmoothStep(0f, 1f, t / 0.4f);
            float outT = Mathf.SmoothStep(0f, 1f, (t - (CardTime - 0.4f)) / 0.4f);
            float width = 560f * s;
            Vector2 centre = new Vector2(Screen.width / 2f, Mathf.Lerp(Screen.height + 220f * s, Screen.height * 0.55f, inT));
            centre.y = Mathf.Lerp(centre.y, Screen.height + 220f * s, outT);

            float newX = Mathf.Clamp01((t - StrikeWriteAt) / 0.6f);
            float stamp = dropped ? Mathf.Clamp01((t - 1.3f) / 0.5f) : 0f;
            PlayerStrikes.DrawCard(centre, width, -4f, max, _strikesBefore, newX, _strikes.PledgeNumber, lastStrike, stamp);

            // the verdict above the card
            if (t >= 1.0f && t < CardTime - 0.3f)
            {
                string caption = dropped ? "YOU'RE DROPPED" : after == max - 1 ? "LAST STRIKE" : $"STRIKE {after} OF {max}";
                Color color = dropped || after == max - 1 ? HudTheme.Red : HudTheme.Orange;
                BigLabel(new Rect(0, Screen.height * 0.16f, Screen.width, 80f * s), caption, color, 64f);
            }
        }

        /// <summary>Normal (or small, dimmer) text, centred in r.</summary>
        protected void Label(Rect r, string text, bool small = false) =>
            HudTheme.Text(r, text, HudTheme.Body(small ? 18f : 24f), small ? HudTheme.WhiteDim : HudTheme.White);

        /// <summary>Big bold glowing text, centred in r.</summary>
        protected void BigLabel(Rect r, string text, Color color, float size = 40f) =>
            HudTheme.Text(r, text, HudTheme.Heading(size), color, 0.18f);

        /// <summary>A row of key hints centred at y, e.g. Keys(y, "Space", "Push up").</summary>
        protected void Keys(float y, params string[] pairs) =>
            HudTheme.Prompts(Screen.width / 2f, y, 30f, TextAnchor.MiddleCenter, pairs);

        protected void DrawRect(Rect r, Color c) => HudTheme.Fill(r, c);

        protected void DrawBar(Rect r, float fill01, Color fill) => HudTheme.Bar(r, fill01, fill);

        protected virtual void OnDestroy() { }

        protected static string Pick(string[] lines) => lines[UnityEngine.Random.Range(0, lines.Length)];
    }
}
