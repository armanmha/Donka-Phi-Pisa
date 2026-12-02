using System;
using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The "camcorder" of this player's run: small snapshots of their own screen, taken quietly during the night so the
    /// ending can play back what really happened (the found tape when the team dies, polaroids when it wins).
    /// Taken: every ~40 s, when the Rake is close, when a frat brother jump-scares them, the moment they die and the
    /// couple of seconds before it. Only this player's screen, nothing is sent over the network. Kept small (480x270,
    /// on the GPU, at most 12), spread over the whole night. Cleared when the next game starts.
    /// </summary>
    public static class RunFootage
    {
        public class Frame
        {
            public RenderTexture texture;
            public float time;   // Time.unscaledTime it was taken
            public string place; // "FOREST 1", "CAMP"...
            public string kind;  // "night", "rake", "scare", "last" (just before dying), "death"
        }

        public const int Width = 480, Height = 270, MaxFrames = 12;
        private const float PeriodicEvery = 40f, RecentEvery = 2.5f, RakeRange = 22f, RakeCooldown = 45f;

        public static readonly List<Frame> Frames = new List<Frame>();

        private static Frame _recent; // the rolling "a moment ago" snapshot (promoted when the player dies)
        private static float _runStart, _nextPeriodic, _nextRecent, _nextRakeCheck, _rakeQuietUntil;
        private static bool _wasConnected, _wasDead;
        private static string _photoScene;
        private static float _photoAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Frames.Clear();
            _recent = null;
            _wasConnected = _wasDead = false;
        }

        /// <summary>Upside-down snapshots? Toggle this (EndingAssets) — it depends on the graphics API.</summary>
        private static bool Flip
        {
            get
            {
                EndingAssets a = EndingAssets.Instance;
                bool flip = SystemInfo.graphicsUVStartsAtTop;
                return a != null && a.invertFootageFlip ? !flip : flip;
            }
        }

        /// <summary>The fake camcorder clock for a moment of the run: the night of Nov 8 2004, five minutes per minute.</summary>
        public static DateTime ClockAt(float time) =>
            new DateTime(2004, 11, 8, 23, 52, 10).AddSeconds(Mathf.Max(0f, time - _runStart) * 5f);

        public static string PlaceName(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return "THE WOODS";
            if (scene.StartsWith("Forest")) return "FOREST " + scene.Substring(6);
            if (scene.StartsWith("FratHouse")) return "THE FRAT HOUSE";
            return scene.ToUpperInvariant();
        }

        /// <summary>Called every frame by RunEnding (on every game, host or not).</summary>
        public static void Tick(MonoBehaviour host)
        {
            bool connected = NetworkClient.active && NetworkClient.isConnected;
            if (connected && !_wasConnected) Clear(); // a new game: a fresh tape
            _wasConnected = connected;
            if (!connected || RunEnding.Showing) return;

            PlayerHealth local = LocalPlayer();
            if (local == null) return;
            float now = Time.unscaledTime;
            if (Frames.Count == 0 && _recent == null)
            {
                _runStart = now;
                _nextPeriodic = now + 8f;
                _nextRecent = now + RecentEvery;
            }

            // everyone's pledge photo (for the ending): a few seconds into every map, and every couple of minutes
            string scene = SceneManager.GetActiveScene().path; // a new map = a new path
            if (scene != _photoScene) { _photoScene = scene; _photoAt = now + 6f; }
            if (now >= _photoAt) { _photoAt = now + 120f; RunPortraits.Refresh(); }

            bool dead = local.isDead;
            if (dead && !_wasDead)
            {
                // the couple of seconds before, and the moment itself
                if (_recent != null) { _recent.kind = "last"; Add(_recent); _recent = null; }
                host.StartCoroutine(Capture("death", 0.35f));
            }
            _wasDead = dead;
            if (dead) return;

            if (now >= _nextRecent)
            {
                _nextRecent = now + RecentEvery;
                host.StartCoroutine(Capture(null, 0f));
            }
            if (now >= _nextPeriodic)
            {
                _nextPeriodic = now + PeriodicEvery;
                host.StartCoroutine(Capture("night", 0f));
            }
            if (now >= _nextRakeCheck)
            {
                _nextRakeCheck = now + 0.5f;
                if (now >= _rakeQuietUntil && RakeNear(local.transform.position))
                {
                    _rakeQuietUntil = now + RakeCooldown;
                    host.StartCoroutine(Capture("rake", 0.2f));
                }
            }
        }

        /// <summary>A frat brother just jump-scared this player (PlayerHazing): a snapshot once he's in their face.</summary>
        public static void OnJumpScare(MonoBehaviour host)
        {
            if (host != null && NetworkClient.active) host.StartCoroutine(Capture("scare", 0.45f));
        }

        /// <summary>A snapshot right now (for previews with nothing on the tape yet).</summary>
        public static IEnumerator CaptureNow(string kind) => Capture(kind, 0f);

        public static void Clear()
        {
            foreach (Frame f in Frames) Release(f);
            Frames.Clear();
            RunPortraits.Clear();
            _photoScene = null;
            Release(_recent);
            _recent = null;
            _wasDead = false;
        }

        // ---------------- taking them ----------------

        private static IEnumerator Capture(string kind, float delay)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            if (RunEnding.Showing || DonkaPhiPisa.UI.PauseMenu.IsOpen) yield break; // never the pause menu on tape

            int w = Screen.width, h = Screen.height;
            if (w <= 0 || h <= 0) yield break;
            RenderTexture full = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(full);

            bool rolling = kind == null;
            Frame frame = rolling ? _recent : null;
            if (frame == null) frame = new Frame();
            if (frame.texture == null)
            {
                frame.texture = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32) { name = "RunFootage", filterMode = FilterMode.Bilinear };
                frame.texture.Create();
            }
            if (Flip) Graphics.Blit(full, frame.texture, new Vector2(1f, -1f), new Vector2(0f, 1f));
            else Graphics.Blit(full, frame.texture);
            RenderTexture.ReleaseTemporary(full);

            frame.time = Time.unscaledTime;
            frame.place = PlaceName(SceneManager.GetActiveScene().name);
            frame.kind = kind ?? "night";
            if (rolling) _recent = frame;
            else Add(frame);
        }

        private static void Add(Frame frame)
        {
            Frames.Add(frame);
            Frames.Sort((a, b) => a.time.CompareTo(b.time));
            // too many: drop the one closest in time to the one before it (keeps the tape spread over the night),
            // never the deaths
            while (Frames.Count > MaxFrames)
            {
                int drop = -1;
                float best = float.MaxValue;
                for (int i = 1; i < Frames.Count; i++)
                {
                    if (Frames[i].kind == "death" || Frames[i].kind == "last") continue;
                    float gap = Frames[i].time - Frames[i - 1].time;
                    if (gap < best) { best = gap; drop = i; }
                }
                if (drop < 0) drop = 0;
                Release(Frames[drop]);
                Frames.RemoveAt(drop);
            }
        }

        private static void Release(Frame f)
        {
            if (f?.texture == null) return;
            f.texture.Release();
            UnityEngine.Object.Destroy(f.texture);
            f.texture = null;
        }

        private static PlayerHealth LocalPlayer()
        {
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers)
                if (p != null && p.isLocalPlayer) return p;
            return null;
        }

        private static bool RakeNear(Vector3 at)
        {
            foreach (DonkaPhiPisa.Monsters.Wendigo w in UnityEngine.Object.FindObjectsByType<DonkaPhiPisa.Monsters.Wendigo>(FindObjectsSortMode.None))
                if (w != null && (w.transform.position - at).sqrMagnitude < RakeRange * RakeRange) return true;
            return false;
        }

        /// <summary>Up to `count` frames spread over the night, always ending with the last ones if they died.</summary>
        public static List<Frame> Pick(int count)
        {
            var all = new List<Frame>();
            foreach (Frame f in Frames) if (f.texture != null) all.Add(f);
            if (all.Count <= count) return all;
            var picked = new List<Frame>();
            for (int i = 0; i < count; i++)
                picked.Add(all[Mathf.RoundToInt(i * (all.Count - 1) / (float)(count - 1))]);
            return picked;
        }
    }
}
