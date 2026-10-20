using System;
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
    /// The UI is OnGUI placeholder like the rest of the HUD.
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
        private GUIStyle _title, _body, _quote, _big, _small;
        private Texture2D _white;

        public void Begin(PlayerHazing player, Action<bool> onDone)
        {
            Player = player;
            _onDone = onDone;
            _startTime = Time.time;
            OnBegin();
        }

        protected virtual void OnBegin() { }
        protected abstract void Tick(float dt);
        protected abstract void DrawGame(Rect area);
        protected virtual void OnFinished(bool success) { }

        protected void Finish(bool success)
        {
            if (Finished) return;
            Finished = true;
            Passed = success;
            _finishTime = Time.time;
            OnFinished(success);
        }

        private void Update()
        {
            if (Playing) Tick(Time.deltaTime);

            if (Finished && _onDone != null && Time.time - _finishTime >= resultTime)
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

        private void OnGUI()
        {
            EnsureStyles();
            const float w = 560f, h = 230f;
            Rect panel = new Rect((Screen.width - w) / 2f, Screen.height - h - 110f, w, h);
            DrawRect(panel, new Color(0f, 0f, 0f, 0.7f));

            GUI.Label(new Rect(panel.x, panel.y + 10f, w, 30f), Title, _title);
            if (!string.IsNullOrEmpty(BrotherLine))
                GUI.Label(new Rect(panel.x, panel.y + 42f, w, 24f), $"\"{BrotherLine}\"", _quote);

            Rect area = new Rect(panel.x + 30f, panel.y + 74f, w - 60f, h - 90f);

            if (Finished)
            {
                GUI.Label(new Rect(area.x, area.y + 10f, area.width, 50f), Passed ? "PASSED" : "FAILED", _big);
                if (!string.IsNullOrEmpty(ResultLine))
                    GUI.Label(new Rect(area.x, area.y + 70f, area.width, 24f), ResultLine, _body);
            }
            else if (!Playing)
            {
                GUI.Label(new Rect(area.x, area.y + 10f, area.width, 50f), Instructions, _body);
                float left = introTime - (Time.time - _startTime);
                GUI.Label(new Rect(area.x, area.y + 70f, area.width, 30f), $"Get ready... {Mathf.CeilToInt(left)}", _body);
            }
            else DrawGame(area);
        }

        protected void Label(Rect r, string text, bool small = false) => GUI.Label(r, text, small ? _small : _body);

        protected void DrawRect(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        protected void DrawBar(Rect r, float fill01, Color fill)
        {
            DrawRect(r, new Color(1f, 1f, 1f, 0.12f));
            DrawRect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fill01), r.height), fill);
        }

        private void EnsureStyles()
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 22, fontStyle = FontStyle.Bold };
            _title.normal.textColor = new Color(1f, 0.85f, 0.4f);
            _quote = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Italic };
            _quote.normal.textColor = new Color(1f, 0.55f, 0.55f);
            _body = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, wordWrap = true };
            _body.normal.textColor = Color.white;
            _small = new GUIStyle(_body) { fontSize = 13 };
            _small.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
            _big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 40, fontStyle = FontStyle.Bold };
            _big.normal.textColor = Color.white;
        }

        protected virtual void OnDestroy()
        {
            if (_white != null) Destroy(_white);
        }

        protected static string Pick(string[] lines) => lines[UnityEngine.Random.Range(0, lines.Length)];
    }
}
