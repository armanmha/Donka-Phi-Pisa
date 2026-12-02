using UnityEngine;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// TESTING ONLY: the Rake sound test scene (Tools > Donka Phi Pisa > Monsters > Open Rake Sound Test Scene).
    /// Press Play, then use the panel on the left: play the screech (animation and sound together, or each alone), the
    /// short flashlight flinch, the lurk sound and the other animations, and tune the screech with the sliders (length,
    /// skipping the dead noise at the start of the file, fades, delay, volume, pitch). The panel shows the numbers to
    /// copy into the game. Not used anywhere in the game itself.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Monsters/Rake Sound Preview (testing)")]
    public class RakeSoundPreview : MonoBehaviour
    {
        public Animator animator;
        public Transform cameraToMove;
        public AudioClip screechClip, lurkClip;

        [Header("Screech")]
        [Tooltip("How long the whole screech lasts (s): animation and sound. In the game: RakeAnimation.ScreechSeconds.")]
        public float screechSeconds = RakeAnimation.ScreechSeconds;
        [Tooltip("Seconds after the animation starts that the sound starts.")]
        public float screechSoundDelay = 0f;
        [Tooltip("Skip this many seconds at the start of the sound file (dead noise).")]
        public float screechSoundStart = 0f;
        public float screechFadeIn = 0.25f, screechFadeOut = 1f;
        [Range(0f, 1f)] public float screechVolume = 1f;
        public float screechPitch = 1f;
        [Header("Lurk")]
        [Range(0f, 1f)] public float lurkVolume = 0.8f;
        [Tooltip("The flashlight flinch: a short screech that breaks off into running (s). In the game: the Wendigo's Light Flinch Time.")]
        public float flinchSeconds = 0.9f;

        private AudioSource _screechSource, _lurkSource;
        private readonly FadedClip _screech = new FadedClip(), _lurk = new FadedClip();
        private float _lurkMin = 4f, _lurkMax = 7f, _lurkFade = 0.8f, _lurkAutoNext = -1f;
        private bool _lurkAuto;
        private string _lurkInfo = "";
        private float _soundAt = -1f, _soundLength, _endAt = -1f, _nextRepeat;
        private bool _repeat, _staring, _searching, _breakOff;
        private float _moveSpeed;
        private float _camYaw = 180f, _camDistance = 5f, _camHeight = 1.5f;
        private float _screechClipLength;
        private Vector2 _scroll;

        private void Awake()
        {
            _screechSource = MakeSource();
            _lurkSource = MakeSource();
            if (animator != null && animator.runtimeAnimatorController != null)
                foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips)
                    if (c != null && c.name == "Rake_Screech") _screechClipLength = c.length;
        }

        private AudioSource MakeSource()
        {
            AudioSource s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f; // heard as-is, to judge the sound itself
            return s;
        }

        /// <summary>
        /// Starts the screech sound after its delay, runs the fades, plays the auto lurk and the repeat, ends a screech
        /// (cutting to running for a flinch), feeds the animator the panel's settings and moves the camera.
        /// </summary>
        private void Update()
        {
            if (_soundAt >= 0f && Time.time >= _soundAt)
            {
                _soundAt = -1f;
                _screech.Play(_screechSource, screechClip, screechVolume, screechPitch, screechSoundStart, _soundLength,
                    Mathf.Min(screechFadeIn, _soundLength * 0.3f), Mathf.Min(screechFadeOut, _soundLength * 0.5f));
            }
            _screech.Tick();
            _lurk.Tick();
            if (_lurkAuto && Time.time >= _lurkAutoNext && !_lurk.Playing) PlayLurk(true);

            if (_endAt >= 0f && Time.time >= _endAt)
            {
                _endAt = -1f;
                if (animator != null) animator.speed = 1f;
                if (_breakOff)
                {
                    _screech.FadeOutNow(0.35f);
                    PlayState(RakeAnimation.LocomotionState);
                }
            }
            if (_repeat && Time.time >= _nextRepeat) { _nextRepeat = Time.time + screechSeconds + 2f; Screech(screechSeconds, true, true, false); }

            if (animator != null)
            {
                animator.SetFloat(RakeAnimation.SpeedParam, _moveSpeed);
                animator.SetFloat(RakeAnimation.LocoSpeedParam, 1f);
                animator.SetBool(RakeAnimation.StaringParam, _staring);
                animator.SetBool(RakeAnimation.SearchingParam, _searching);
            }

            if (cameraToMove != null)
            {
                Vector3 look = transform.position + Vector3.up * 1.2f;
                Vector3 offset = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.forward * _camDistance;
                cameraToMove.position = transform.position + offset + Vector3.up * _camHeight;
                cameraToMove.LookAt(look);
            }
        }

        /// <summary>Screech for <paramref name="seconds"/>; breakOff = the short flashlight flinch (cuts to running).</summary>
        private void Screech(float seconds, bool animation, bool sound, bool breakOff)
        {
            _breakOff = breakOff;
            if (animation && animator != null)
            {
                // the controller plays the clip in RakeAnimation.ScreechSeconds; stretch that to this screech's length
                // (a flinch plays at game speed and just gets cut short)
                animator.speed = breakOff ? 1f : RakeAnimation.ScreechSeconds / Mathf.Max(0.2f, seconds);
                animator.CrossFadeInFixedTime(Animator.StringToHash("Base Layer." + RakeAnimation.ScreechState), 0.12f, 0);
                _endAt = Time.time + seconds;
            }
            if (!sound) return;
            _soundLength = Mathf.Max(0.2f, seconds - screechSoundDelay);
            _soundAt = Time.time + Mathf.Max(0f, screechSoundDelay);
            if (!animation && breakOff) _endAt = Time.time + seconds;
        }

        /// <summary>Plays a random piece of the lurk file; <paramref name="auto"/> also schedules the next one 8-16 s after.</summary>
        private void PlayLurk(bool auto)
        {
            if (lurkClip == null) return;
            float length = Mathf.Min(Random.Range(_lurkMin, _lurkMax), lurkClip.length);
            float start = Random.Range(0f, Mathf.Max(0f, lurkClip.length - length));
            float fade = Mathf.Min(_lurkFade, length * 0.4f);
            _lurk.Play(_lurkSource, lurkClip, lurkVolume, Random.Range(0.92f, 1.06f), start, length, fade, fade);
            _lurkInfo = $"Playing {start:0.0}-{start + length:0.0} s of the file";
            _lurkAutoNext = Time.time + length + (auto ? Random.Range(8f, 16f) : 0f);
        }

        private void PlayState(string state)
        {
            if (animator == null) return;
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(Animator.StringToHash("Base Layer." + state), 0.12f, 0);
        }

        /// <summary>The test panel on the left: buttons, sliders, camera controls, and the numbers to copy into the game.</summary>
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 380, Screen.height - 20), GUI.skin.box);
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("<b>RAKE SOUND TEST</b>", new GUIStyle(GUI.skin.label) { richText = true, fontSize = 16 });
            GUILayout.Label($"Screech sound: {(screechClip != null ? $"{screechClip.name} ({screechClip.length:0.0} s long)" : "MISSING (put RakeScreech in Rake/Sounds)")}");
            GUILayout.Label($"Lurk sound: {(lurkClip != null ? $"{lurkClip.name} ({lurkClip.length:0.0} s long)" : "MISSING (put RakeLurk in Rake/Sounds)")}");
            GUILayout.Label($"Screech animation, natural length: {_screechClipLength:0.00} s");

            GUILayout.Space(6);
            if (GUILayout.Button("SCREECH  (animation + sound)", GUILayout.Height(36))) Screech(screechSeconds, true, true, false);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Animation only")) Screech(screechSeconds, true, false, false);
            if (GUILayout.Button("Sound only")) Screech(screechSeconds, false, true, false);
            if (GUILayout.Button("Stop")) { _screech.Stop(); _soundAt = -1f; _endAt = -1f; PlayState(RakeAnimation.LocomotionState); }
            GUILayout.EndHorizontal();
            if (GUILayout.Button($"Flashlight flinch ({flinchSeconds:0.0} s, breaks off into running)")) Screech(flinchSeconds, true, true, true);
            _repeat = GUILayout.Toggle(_repeat, " Repeat the screech");

            GUILayout.Space(6);
            Slider($"Screech length: {screechSeconds:0.0} s (animation + sound)", ref screechSeconds, 1f, 10f);
            Slider($"Skip start of sound file: {screechSoundStart:0.00} s (dead noise)", ref screechSoundStart, 0f, 5f);
            Slider($"Fade in: {screechFadeIn:0.00} s", ref screechFadeIn, 0f, 2f);
            Slider($"Fade out: {screechFadeOut:0.00} s", ref screechFadeOut, 0f, 3f);
            Slider($"Sound delay after animation starts: {screechSoundDelay:0.00} s", ref screechSoundDelay, 0f, 2f);
            Slider($"Screech volume: {screechVolume:0.00}", ref screechVolume, 0f, 1f);
            Slider($"Screech pitch: {screechPitch:0.00}", ref screechPitch, 0.5f, 1.5f);

            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Lurk (random piece)", GUILayout.Height(28))) PlayLurk(false);
            if (GUILayout.Button("Stop", GUILayout.Height(28))) { _lurk.Stop(); _lurkAuto = false; }
            GUILayout.EndHorizontal();
            bool auto = GUILayout.Toggle(_lurkAuto, " Act like being stalked (a piece every 8-16 s)");
            if (auto && !_lurkAuto) _lurkAutoNext = Time.time;
            _lurkAuto = auto;
            if (_lurkInfo.Length > 0) GUILayout.Label(_lurkInfo);
            Slider($"Lurk volume: {lurkVolume:0.00}", ref lurkVolume, 0f, 1f);
            Slider($"Piece length, shortest: {_lurkMin:0.0} s", ref _lurkMin, 1f, 15f);
            Slider($"Piece length, longest: {_lurkMax:0.0} s", ref _lurkMax, 1f, 15f);
            if (_lurkMax < _lurkMin) _lurkMax = _lurkMin;
            Slider($"Lurk fade in/out: {_lurkFade:0.0} s", ref _lurkFade, 0f, 3f);

            GUILayout.Space(10);
            GUILayout.Label("Other animations");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Attack 1")) PlayState(RakeAnimation.Attack1State);
            if (GUILayout.Button("Attack 2")) PlayState(RakeAnimation.Attack2State);
            if (GUILayout.Button("Get up")) PlayState(RakeAnimation.GetUpState);
            GUILayout.EndHorizontal();
            _staring = GUILayout.Toggle(_staring, " Stare (first encounter pose)");
            _searching = GUILayout.Toggle(_searching, " Search (looking around)");
            Slider($"Walk/run blend speed: {_moveSpeed:0.0} m/s (0 idle, 2 walk, 6 run)", ref _moveSpeed, 0f, 9f);

            GUILayout.Space(10);
            GUILayout.Label("Camera (angle, distance, height)");
            _camYaw = GUILayout.HorizontalSlider(_camYaw, 0f, 360f);
            _camDistance = GUILayout.HorizontalSlider(_camDistance, 1.5f, 15f);
            _camHeight = GUILayout.HorizontalSlider(_camHeight, 0.2f, 4f);

            GUILayout.Space(10);
            GUILayout.Label($"<b>Numbers to send:</b>\nlength {screechSeconds:0.0}, skip start {screechSoundStart:0.00}, " +
                            $"fade in {screechFadeIn:0.00}, fade out {screechFadeOut:0.00}, delay {screechSoundDelay:0.00}, " +
                            $"volume {screechVolume:0.00}, pitch {screechPitch:0.00}, lurk volume {lurkVolume:0.00}, lurk pieces {_lurkMin:0.0}-{_lurkMax:0.0} s, lurk fade {_lurkFade:0.0}",
                new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true });
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static void Slider(string label, ref float value, float min, float max)
        {
            GUILayout.Label(label);
            value = GUILayout.HorizontalSlider(value, min, max);
        }
    }
}
