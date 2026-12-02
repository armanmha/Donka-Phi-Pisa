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

        /// <summary>Short names for the label other players see over a hazed pledge (same order as All).</summary>
        private static readonly string[] Names = { "PUSH-UPS", "CHUGGING", "ROCK PAPER SCISSORS" };

        /// <summary>The minigame's short name, or null if there isn't one.</summary>
        public static string Name(int index) => index >= 0 && index < Names.Length ? Names[index] : null;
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

        /// <summary>Starts the intro countdown. Called by PlayerHazing right after adding the minigame; onDone gets the result.</summary>
        public void Begin(PlayerHazing player, Action<bool> onDone)
        {
            Player = player;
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

        /// <summary>Ends the game once (later calls do nothing): plays the pass/fail sound and shows the PASSED / FAILED screen.</summary>
        protected void Finish(bool success)
        {
            if (Finished) return;
            Finished = true;
            Passed = success;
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

        // runs the game while playing, then hands the result back once the PASSED / FAILED screen has been up long enough
        private void Update()
        {
            if (Playing) Tick(Time.deltaTime);

            // the strike card comes later, from PlayerStrikes, after the consequence
            if (Finished && _onDone != null && Time.time - _finishTime >= resultTime)
            {
                Action<bool> done = _onDone;
                _onDone = null;
                done(Passed);
            }
        }

        // ---------------- input ----------------

        /// <summary>SPACE went down this frame (false while chat or another menu has the keys).</summary>
        protected static bool SpacePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return !DonkaPhiPisa.UI.Keybinds.Blocked && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }

        /// <summary>SPACE is held right now (false while chat or another menu has the keys).</summary>
        protected static bool SpaceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return !DonkaPhiPisa.UI.Keybinds.Blocked && Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
            return Input.GetKey(KeyCode.Space);
#endif
        }

        // ---------------- UI ----------------

        /// <summary>Screen scale (1 at 1080p): multiply sizes by this in DrawGame.</summary>
        protected static float S => HudTheme.Scale;

        // the brother's command and line up top, then the panel: instructions + countdown, the game, or PASSED / FAILED
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            float s = S;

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
