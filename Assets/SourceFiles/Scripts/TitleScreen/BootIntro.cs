using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// Lives in the Boot scene (the first scene the game launches on). Plays the VHS tape intro while the title screen
    /// loads behind it, then shows the title screen and fades it in from black.
    ///
    ///  - Once per launch for free: nothing ever loads the Boot scene again (leaving a game goes back to the title).
    ///  - The title screen is held back until the intro ends, so its music, scare loop and menu never overlap it.
    ///  - Space or a click skips one part of the tape at a time (see <see cref="partStarts"/>): the VCR, the blue PLAY
    ///    screen and static, "FRIENDSLOP Presents", then the title. Skipping during the title ends the intro.
    ///  - In the editor, Tools > Donka Phi Pisa > Boot Intro > Play Intro In Editor turns it
    ///    off for you only (it's saved on your machine, not in git), and the Boot scene goes straight to the title.
    ///
    /// Built by Tools > Donka Phi Pisa > Boot Intro > Build Boot Scene.
    /// </summary>
    public class BootIntro : MonoBehaviour
    {
        /// <summary>EditorPrefs key for the "Play Intro In Editor" menu toggle.</summary>
        public const string PlayInEditorPref = "DonkaPhiPisa.BootIntro.PlayInEditor";

        [Tooltip("Scene loaded behind the intro.")]
        public string nextScene = "Assets/Scenes/TitleScreen.unity";

        public VideoPlayer video;
        [Tooltip("Plays the video's sound, so the Master Volume setting applies to it.")]
        public AudioSource videoAudio;
        [Tooltip("The Boot camera's listener. Switched off just before the title screen (which has its own) appears.")]
        public AudioListener listener;

        [Tooltip("Seconds the title screen takes to fade in from black.")]
        public float fadeInTime = 1.5f;
        [Tooltip("Frames to stay black after the title screen appears, so its first-frame stutters happen in the dark.")]
        public int settleFrames = 3;
        [Tooltip("Give up waiting for the video to get ready after this many seconds (broken file, missing codec...).")]
        public float prepareTimeout = 10f;

        [Tooltip("Where each part of the tape starts, in seconds (the black gaps between them). Space or a click jumps to the next one.")]
        public float[] partStarts = { 0f, 13.45f, 19.62f, 23.22f };

        private bool _videoDone;
        private float _nextSkipAllowed;

        /// <summary>
        /// Plays the tape (or skips it), finishes loading the title screen, swaps to it under a black cover, then fades
        /// that out. This object survives the scene change just for the fade, then destroys itself.
        /// </summary>
        private IEnumerator Start()
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.None;

            AsyncOperation load;
            if (ShouldPlay())
            {
                yield return PlayVideo(); // starts the background load once the video is running
                load = _load;
            }
            else
            {
                load = SceneManager.LoadSceneAsync(nextScene);
                load.allowSceneActivation = false;
            }

            // from here on the screen is black: keep it black on top of everything while we swap scenes
            Image black = MakeBlackScreen();
            DontDestroyOnLoad(gameObject); // this object carries the fade across into the title screen

            Application.backgroundLoadingPriority = ThreadPriority.High; // video's done, load as fast as possible
            while (load.progress < 0.9f) yield return null;              // 0.9 = loaded, waiting for activation

            if (video != null) video.Stop();
            if (listener != null) listener.enabled = false; // the title screen brings its own
            load.allowSceneActivation = true;
            while (!load.isDone) yield return null;
            Application.backgroundLoadingPriority = ThreadPriority.Normal;
            if (_screen != null) _screen.Release();

            for (int i = 0; i < settleFrames; i++) yield return null;

            Cursor.visible = true;
            for (float t = 0f; t < fadeInTime; t += Time.unscaledDeltaTime)
            {
                black.color = new Color(0f, 0f, 0f, 1f - t / fadeInTime);
                yield return null;
            }
            Destroy(gameObject);
        }

        private AsyncOperation _load;
        private RenderTexture _screen;

        /// <summary>
        /// Gets the video ready and plays it, starts loading the title screen behind it, and handles skips until it ends.
        /// A video error or a prepare timeout just ends it early.
        /// </summary>
        private IEnumerator PlayVideo()
        {
            ShowVideoOnScreen();
            video.playOnAwake = false;
            video.isLooping = false;
            if (videoAudio != null)
            {
                video.audioOutputMode = VideoAudioOutputMode.AudioSource;
                video.controlledAudioTrackCount = 1;
                video.EnableAudioTrack(0, true);
                video.SetTargetAudioSource(0, videoAudio);
            }
            video.loopPointReached += _ => _videoDone = true;
            video.errorReceived += (_, message) =>
            {
                Debug.LogWarning($"[Boot Intro] Video error, skipping it: {message}");
                _videoDone = true;
            };

            // get the first frames decoded before starting, so it doesn't stutter or flash garbage
            video.Prepare();
            for (float t = 0f; !video.isPrepared && !_videoDone && t < prepareTimeout; t += Time.unscaledDeltaTime)
                yield return null;

            if (video.isPrepared && !_videoDone)
            {
                video.Play();
                yield return null; // let playback get going before the loading starts sharing the frame time
            }

            // load the title screen behind the video; low priority keeps the video smooth while it loads
            Application.backgroundLoadingPriority = ThreadPriority.Low;
            _load = SceneManager.LoadSceneAsync(nextScene);
            _load.allowSceneActivation = false;

            float safety = (float)video.length + 5f; // in case the end-of-video event never comes
            for (float t = 0f; !_videoDone && t < safety; t += Time.unscaledDeltaTime)
            {
                if (SkipPressed()) SkipPart();
                yield return null;
            }
        }

        /// <summary>Space, Enter, or a click (not held: one press, one part).</summary>
        private bool SkipPressed()
        {
            if (Time.unscaledTime < _nextSkipAllowed) return false;
#if ENABLE_INPUT_SYSTEM
            bool pressed = (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
                           || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
#else
            bool pressed = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0);
#endif
            if (pressed) _nextSkipAllowed = Time.unscaledTime + 0.25f; // a quick double press doesn't skip two parts
            return pressed;
        }

        /// <summary>Jumps to the start of the next part of the tape, or ends the intro if this is the last part.</summary>
        private void SkipPart()
        {
            if (video == null || !video.isPlaying || partStarts == null) { _videoDone = true; return; }
            double now = video.time;
            foreach (float start in partStarts)
                if (start > now + 0.15)
                {
                    video.time = start;
                    return;
                }
            _videoDone = true; // the last part: on to the title screen
        }

        /// <summary>False if no video is assigned, or (in the editor) the Play Intro In Editor toggle is off.</summary>
        private bool ShouldPlay()
        {
            if (video == null || video.clip == null)
            {
                Debug.LogWarning("[Boot Intro] No video assigned, going straight to the title screen.");
                return false;
            }
#if UNITY_EDITOR
            if (!UnityEditor.EditorPrefs.GetBool(PlayInEditorPref, true))
            {
                Debug.Log("[Boot Intro] Skipped (Tools > Donka Phi Pisa > Boot Intro > Play Intro In Editor is off).");
                return false;
            }
#endif
            return true;
        }

        /// <summary>
        /// Draws the video into a texture shown on a full-screen UI image. (The video player's "camera plane" mode
        /// plays the sound but shows nothing under URP.) The image keeps the video's shape: black bars on screens
        /// that aren't 16:9, instead of stretching.
        /// </summary>
        private void ShowVideoOnScreen()
        {
            _screen = new RenderTexture((int)video.clip.width, (int)video.clip.height, 0, RenderTextureFormat.ARGB32);
            _screen.Create();
            video.renderMode = VideoRenderMode.RenderTexture;
            video.targetTexture = _screen;

            var canvasObject = new GameObject("Video Screen");
            canvasObject.transform.SetParent(video.transform, false); // goes away with the Boot scene
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var imageObject = new GameObject("Video");
            imageObject.transform.SetParent(canvasObject.transform, false);
            var image = imageObject.AddComponent<RawImage>();
            image.texture = _screen;
            image.raycastTarget = false;
            var fitter = imageObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = (float)video.clip.width / video.clip.height;
        }

        /// <summary>A black full-screen cover drawn over everything, including the title screen's own canvases.</summary>
        private Image MakeBlackScreen()
        {
            var canvasObject = new GameObject("Black Screen");
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            canvasObject.AddComponent<GraphicRaycaster>(); // swallows clicks until the fade is done

            var imageObject = new GameObject("Black");
            imageObject.transform.SetParent(canvasObject.transform, false);
            var rect = imageObject.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = imageObject.AddComponent<Image>();
            image.color = Color.black;
            return image;
        }
    }
}
