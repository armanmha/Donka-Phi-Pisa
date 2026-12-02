using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// A full-screen black fade that survives scene changes: <see cref="FadeOut"/> goes to black, and if asked it
    /// fades back in by itself once the next scene has loaded (e.g. the frat house -> the forest).
    /// Local to each player's screen. Created on first use.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        private static ScreenFader _instance;
        private float _alpha, _target, _speed = 1f;
        private bool _fadeInOnLoad;
        private float _fadeInTime = 1.5f, _fadeInDelay = 0.6f;

        /// <summary>
        /// While this returns true the screen is held black, whatever else is fading (e.g. a map is still putting the
        /// player in place; VanWakeUp). Set to null when not needed.
        /// </summary>
        public static System.Func<bool> HoldBlackWhile;

        /// <summary>True while the screen is being held black by <see cref="HoldBlackWhile"/>.</summary>
        public static bool Holding { get; private set; }

        /// <summary>Makes sure the fader exists (so a hold can show even before anything has faded).</summary>
        public static void Ensure() => Get();

        /// <summary>0 = clear, 1 = black.</summary>
        public static float Alpha => _instance != null ? _instance._alpha : 0f;

        /// <summary>The fader, made the first time it's needed (kept across scene loads and listening for new scenes).</summary>
        private static ScreenFader Get()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("Screen Fader");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ScreenFader>();
            SceneManager.sceneLoaded += _instance.OnSceneLoaded;
            return _instance;
        }

        /// <summary>Fade to black over <paramref name="seconds"/>; stays black. Fades back in after the next scene loads if asked.</summary>
        public static void FadeOut(float seconds, bool fadeInOnNextScene = true, float fadeInSeconds = 1.5f)
        {
            ScreenFader f = Get();
            f._target = 1f;
            f._speed = 1f / Mathf.Max(0.01f, seconds);
            f._fadeInOnLoad = fadeInOnNextScene;
            f._fadeInTime = fadeInSeconds;
        }

        /// <summary>Fade from wherever it is back to clear.</summary>
        public static void FadeIn(float seconds)
        {
            ScreenFader f = Get();
            f._target = 0f;
            f._speed = 1f / Mathf.Max(0.01f, seconds);
        }

        /// <summary>After a FadeOut that asked for it: holds black while the new scene settles, then fades back in.</summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!_fadeInOnLoad || mode != LoadSceneMode.Single) return;
            _fadeInOnLoad = false;
            _alpha = 1f; // stay black while the new level settles in (players spawning)
            StartCoroutine(FadeInLater());
        }

        private IEnumerator FadeInLater()
        {
            yield return new WaitForSecondsRealtime(_fadeInDelay);
            FadeIn(_fadeInTime);
        }

        private void Update()
        {
            Holding = HoldBlackWhile != null && HoldBlackWhile();
            if (Holding) { _alpha = 1f; return; }
            _alpha = Mathf.MoveTowards(_alpha, _target, _speed * Time.unscaledDeltaTime);
        }

        private void OnGUI()
        {
            if (_alpha <= 0.001f) return;
            GUI.depth = -10000; // on top of every other HUD
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, _alpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                _instance = null;
            }
        }
    }
}
