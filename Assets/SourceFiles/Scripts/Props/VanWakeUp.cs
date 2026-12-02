using System;
using System.Collections.Generic;
using DonkaPhiPisa.Levels;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// The start of a map the Pledge Van drops the team off at: you come to in the back of the van.
    /// The screen stays black while the map gets ready (the van is parked at the spawn and you're put inside it), then
    /// your eyes open: the lids part a little, blink shut, and open properly. Only then does the side door roll open
    /// and the shop get announced (<see cref="AfterWaking"/>). So nobody sees the spawn before the van is there.
    ///
    /// Only on maps with ExitPoints (where the van runs), and only while you're actually in a game. Gives up waiting
    /// after a few seconds, so a broken map never leaves you staring at black. Creates itself; no scene setup.
    /// </summary>
    public class VanWakeUp : MonoBehaviour
    {
        private const float GiveUpSeconds = 12f, WakeSeconds = 2.2f;

        private static VanWakeUp _instance;
        private static readonly List<Action> Waiting = new List<Action>();

        /// <summary>This game's player has been sat in the van (PledgeVan sets it).</summary>
        public static bool Seated { get; set; }

        /// <summary>True from when the map loads until your eyes are open.</summary>
        public static bool Asleep => _instance != null && _instance._vanMap && _instance._wokeAt < 0f && NetworkClient.active;

        private bool _vanMap;
        private float _connectedAt = -1f, _wokeAt = -1f;
        private static Texture2D _lidTop, _lidBottom;

        /// <summary>Makes the one Van Wake Up object (kept across scenes) at start-up and tells the screen fader to stay black
        /// while it waits.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Van Wake Up");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VanWakeUp>();
            SceneManager.sceneLoaded += _instance.OnSceneLoaded;
            _instance.OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            ScreenFader.Ensure();
            ScreenFader.HoldBlackWhile = () => _instance != null && _instance.HoldBlack();
        }

        private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        /// <summary>A new map: works out if the van drops the team off here (the Camp, or any ExitPoints) and starts asleep
        /// again.</summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            _vanMap = scene.name == PledgeVanSpawner.CampScene; // the Camp's van drops the team off too
            foreach (ExitPoint p in FindObjectsByType<ExitPoint>(FindObjectsSortMode.None))
                if (p.gameObject.scene == scene && p.isActiveAndEnabled) { _vanMap = true; break; }
            Seated = false;
            _connectedAt = -1f;
            _wokeAt = -1f;
            Waiting.Clear();
        }

        /// <summary>Runs <paramref name="action"/> once your eyes are open (straight away if they already are).</summary>
        public static void AfterWaking(Action action)
        {
            if (action == null) return;
            if (!Asleep) action();
            else Waiting.Add(action);
        }

        /// <summary>Black until you're in the van (or it's clear you won't be).</summary>
        private bool HoldBlack()
        {
            if (!_vanMap || _wokeAt >= 0f || !NetworkClient.active) return false;
            if (_connectedAt < 0f) _connectedAt = Time.unscaledTime;
            return !Ready();
        }

        /// <summary>True once you've been sat in the van, it's been too long to keep waiting, or the drop-off is already over.</summary>
        private bool Ready()
        {
            if (Seated) return true;
            if (Time.unscaledTime - _connectedAt > GiveUpSeconds) return true;
            // joined partway through, after the drop-off: nothing to wait for
            PledgeVan van = FindAnyObjectByType<PledgeVan>();
            return van != null && van.phase != PledgeVan.Phase.DropOff;
        }

        /// <summary>The moment it's ready: wakes you up, lifts the black and runs everything that was waiting for it.</summary>
        private void Update()
        {
            if (!_vanMap || _wokeAt >= 0f || !NetworkClient.active) return;
            if (_connectedAt < 0f || !Ready()) return;
            // ready: the eyes take over from the black
            _wokeAt = Time.unscaledTime;
            ScreenFader.FadeIn(0.01f);
            var run = new List<Action>(Waiting);
            Waiting.Clear();
            foreach (Action a in run) a();
        }

        /// <summary>The waking up: eyelids that crack open, blink and open, over a darkened screen that clears.</summary>
        private void OnGUI()
        {
            if (_wokeAt < 0f) return;
            float t = Time.unscaledTime - _wokeAt;
            if (t >= WakeSeconds) return;
            GUI.depth = -10000;
            float open = Openness(t);
            float w = Screen.width, h = Screen.height;
            if (_lidTop == null) _lidTop = MakeLid(blackAtTop: true); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            if (_lidBottom == null) _lidBottom = MakeLid(blackAtTop: false); // == null, not ??=: Unity objects destroyed since (a new game) must be remade

            // the room swims a little dark until you're properly awake
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, (1f - open) * 0.55f + 0.25f * (1f - t / WakeSeconds));
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);

            // upper and lower lids, with soft edges, meeting in the middle when shut (and right off screen when open)
            float soft = h * 0.18f, gap = (h * 0.5f + soft) * open;
            float topEdge = h * 0.5f - gap, bottomEdge = h * 0.5f + gap;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, w, Mathf.Max(0f, topEdge - soft * 0.5f)), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, bottomEdge + soft * 0.5f, w, Mathf.Max(0f, h - bottomEdge - soft * 0.5f)), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, topEdge - soft * 0.5f, w, soft), _lidTop);       // black fading down
            GUI.DrawTexture(new Rect(0, bottomEdge - soft * 0.5f, w, soft), _lidBottom); // black fading up
            GUI.color = old;
        }

        /// <summary>How open your eyes are (0 shut, 1 wide) over the wake-up: open a crack, blink, then open.</summary>
        private static float Openness(float t)
        {
            float Ease(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));
            if (t < 0.55f) return 0.35f * Ease(t / 0.55f);                       // a crack of light
            if (t < 0.8f) return 0.35f * (1f - Ease((t - 0.55f) / 0.25f));        // a heavy blink
            return Ease((t - 0.8f) / (WakeSeconds - 0.8f - 0.2f));                // and properly open
        }

        /// <summary>A lid's soft edge: black on one side fading to clear on the other.</summary>
        private static Texture2D MakeLid(bool blackAtTop)
        {
            var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float k = y / 63f; // row 0 is the bottom of the texture (drawn at the bottom of the rect)
                float a = Mathf.SmoothStep(0f, 1f, blackAtTop ? k : 1f - k);
                tex.SetPixel(0, y, new Color(0f, 0f, 0f, a));
            }
            tex.Apply();
            return tex;
        }
    }
}
