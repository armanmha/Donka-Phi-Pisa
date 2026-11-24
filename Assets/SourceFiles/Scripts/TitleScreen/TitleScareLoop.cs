using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.UI;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The title screen's idle scares. While nobody picks anything in the menu, it slowly goes wrong:
    ///   - a frat bro walks across the distance, right to left, until the house hides him;
    ///   - the house lights start failing like old wiring: small dips, then brownouts, then dropouts that sputter back;
    ///   - the music warbles like a stretched tape;
    ///   - in a dropout he's suddenly standing in the forest on the left; he stares, then walks off the left of the view;
    ///   - a final cut to black, and he's right in your face with a sting. Black, back to calm, repeat.
    /// Only actually using the menu (pressing an item, opening a screen, going back) resets it; moving the mouse or
    /// arrowing through the options doesn't.
    ///
    /// The lights are built to unsettle, not to strobe: big flashes never come faster than about 3 a second.
    /// Set up by Tools > Donka Phi Pisa > Title Screen > Set Up Scare Loop. All times are seconds since the menu was last used.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Title Scare Loop")]
    public class TitleScareLoop : MonoBehaviour
    {
        [Header("When (seconds since the menu was last used)")]
        [Tooltip("He starts walking across the distance, right to left, behind the house.")]
        public float walkStartAt = 3f;
        [Tooltip("The lights start to dip now and then.")]
        public float flickerStart = 8f;
        [Tooltip("The music starts to warble.")]
        public float warbleStart = 18f;
        [Tooltip("The lights start dying: both groups at once, going out and sputtering back.")]
        public float dyingAt = 38f;
        [Tooltip("He's standing at his spot in the forest on the left by this time (he walks in from the left beforehand)...")]
        public float leftSightingAt = 42f;
        [Tooltip("...looks at the camera this many seconds, then walks off deeper into the forest, fading away.")]
        public float leftSightingFor = 3f;
        [Tooltip("The final cut: static, the screen fixes itself, then the jumpscare, black, and back to calm, all done by about 60 s.")]
        public float jumpscareAt = 52f;

        [Header("The figure")]
        [Tooltip("The frat bro. Hidden while calm.")]
        public Transform figure;
        [Tooltip("Where his walk starts (off the right side of the view) and ends (hidden behind the house).")]
        public Transform walkStart, walkEnd;
        [Tooltip("Where he walks into the forest from (off the left side of the view).")]
        public Transform leftEntry;
        [Tooltip("Where he stands in the forest on the left, looking at the camera.")]
        public Transform leftSpot;
        [Tooltip("Where he walks off to, deeper into the forest, fading out as he goes.")]
        public Transform leftExit;
        [Tooltip("How long he takes to fade away as he walks off into the forest (seconds).")]
        public float forestFadeTime = 4f;
        [Tooltip("Read only: when he sets off from Forest Entry to reach his spot by Left Sighting At. " +
                 "His trip behind the house (Walk Start At + Walk Seconds) should be over before this.")]
        public float forestWalkStartsAt;
        [Tooltip("Where he is for the jumpscare: right in front of the camera.")]
        public Transform jumpscareSpot;
        [Tooltip("Walking speed in metres per second (a normal walk is about 1.3).")]
        public float walkSpeed = 1.1f;
        [Tooltip("How far along his path behind the house he notices the camera (0 = right at the start, 1 = never). " +
                 "He's walking, turns his head to look at the camera, then runs the rest of the way.")]
        [Range(0f, 1f)] public float noticeAt = 0.4f;
        [Tooltip("How long he looks at the camera (still walking, a bit slower) before he bolts (seconds).")]
        public float lookFor = 0.8f;
        [Tooltip("How far his head turns towards the camera (0 = not at all, 1 = straight at it).")]
        [Range(0f, 1f)] public float lookAmount = 0.9f;
        [Tooltip("Running speed in metres per second (a jog is about 3, a sprint 5+).")]
        public float runSpeed = 3.5f;
        [Tooltip("Read only: how long his trip behind the house takes with the current markers and speed (seconds).")]
        public float walkSeconds;
        public AnimationClip walkClip;
        [Tooltip("The run animation (Characters/Animations/Run.fbx).")]
        public AnimationClip runClip;
        public AnimationClip idleClip;

        // how fast each animation's legs move on their own, so his speed across the ground matches his steps
        private const float WalkClipSpeed = 1.3f;
        private const float RunClipSpeed = 3.5f;
        [Tooltip("Pure black, unlit: makes him a dark shape.")]
        public Material silhouetteMaterial;
        [Tooltip("Show him as a black silhouette while he walks (off = his real colours).")]
        public bool silhouetteWalking = true;
        [Tooltip("Show him as a black silhouette in the forest (off = his real colours).")]
        public bool silhouetteInForest = true;
        [Tooltip("Lights his face for the jumpscare only.")]
        public Light jumpscareLight;
        [Tooltip("How bright his face is in the jumpscare. Low = mostly shadow, which is scarier than a lit face.")]
        public float jumpscareBrightness = 0.6f;
        [Tooltip("Where the jumpscare light sits, relative to the camera: right, up, forward (metres). " +
                 "Below the face (negative up) gives the flashlight-under-the-chin look.")]
        public Vector3 jumpscareLightOffset = new Vector3(0f, -0.55f, 0.45f);

        [System.Serializable]
        public class FlickerGroup
        {
            public string name = "Group";
            [Tooltip("These lights always change together, exactly in step.")]
            public Light[] lights = new Light[0];
        }

        [Header("Lights")]
        [Tooltip("Each group glitches as one, and the groups take turns. Lights that aren't in a group never change. " +
                 "Empty = worked out by name: the ΔΦΠ letter lights, and the porch light with the side and steps lights. The campfire's light is never in a group: it only goes out with the fire.")]
        public FlickerGroup[] flickerGroups = new FlickerGroup[0];

        [Header("The campfire")]
        [Tooltip("The campfire dies out this long into the loop, just before the jumpscare.")]
        public float campfireOutAt = 48f;
        [Tooltip("Only used if the flames aren't particles: seconds for the light to fade. (With particles the light simply follows the flames out.)")]
        public float campfireFadeTime = 1f;
        [Tooltip("The fire's flames (the \"CampfireFlames\" object if left empty).")]
        public GameObject campfireFlames;
        [Tooltip("The fire's light (the \"FireLight\" object if left empty).")]
        public Light campfireLight;

        [Header("The scene")]
        [Tooltip("The menu music (the \"Title Ambience\" object if left empty).")]
        public AudioSource music;
        [Tooltip("A full-screen black image for the cut after the jumpscare.")]
        public Graphic blackout;
        [Tooltip("The camera, jolted by the jumpscare (\"TitleCamera\" if left empty).")]
        public Transform shakeCamera;

        [Header("The jumpscare")]
        [Tooltip("Only once per game launch: after it's been seen, the loop ends with a cut back to calm instead. " +
                 "(Each press of Play in the editor counts as a new launch.)")]
        public bool jumpscareOncePerSession = true;
        [Tooltip("After the static clears, everything is back to normal for this long, as if it reset... then he's there.")]
        public float falseCalmFor = 2.5f;
        [Tooltip("How far back he lunges from (metres).")]
        public float lungeDistance = 0.6f;
        [Tooltip("How long the lunge takes (seconds). Shorter = more violent.")]
        public float lungeTime = 0.12f;
        [Tooltip("How far the camera zooms in on the hit (degrees of field of view).")]
        public float zoomPunch = 12f;
        [Tooltip("How long the tape static lasts at the final cut, before the screen 'fixes itself' (seconds).")]
        public float staticTime = 1.2f;

        [Header("Sound")]
        [Tooltip("The jumpscare sound. Empty = the jumpscare is silent.")]
        public AudioClip sting;
        [Range(0f, 1f)] public float stingVolume = 1f;

        [Header("Feel")]
        [Tooltip("How much the music's pitch wobbles by the jumpscare (0.08 = 8%).")]
        [Range(0f, 0.3f)] public float maxWarble = 0.08f;
        [Tooltip("How far the music's pitch sags by the jumpscare.")]
        [Range(0f, 0.3f)] public float maxPitchSag = 0.1f;
        [Tooltip("The least time it stays black after the jumpscare. It also waits for the jumpscare sound to finish.")]
        public float blackAfterJumpscare = 1.2f;
        [Tooltip("Seconds for the menu and its music to fade back in after the black.")]
        public float fadeBackTime = 1.5f;

        public float IdleTime => _idle;

        // the lights in the scene that make up the default groups (when Flicker Groups is left empty)
        private static readonly string[] LetterLightPrefix = { "dpp_letters" };
        private static readonly string[] PorchLightNames = { "PorchLight", "SideLight", "SideLightLeft", "StepsLight" };

        // flashes that big never come faster than this (photosensitivity guidance: no more than 3 a second)
        private const float MaxFlashRate = 3f;

        private enum Figure { Hidden, Walking, Forest, Jumpscare }
        private enum Glitch { None, Dip, Brownout, Dropout }

        /// <summary>Lights that glitch together, and what they're doing right now.</summary>
        private class LightGroup
        {
            public string name;
            public readonly List<Light> lights = new List<Light>();
            public readonly List<float> baseIntensity = new List<float>();
            public readonly List<bool> throbs = new List<bool>();
            public float weight;      // how much light the group gives (the porch group is the "main" lights)
            public float factor = 1f;
            public float seed;

            public Glitch glitch;
            public float start, length;
            public float depth;       // Dip: how far it dips
            public int count;         // Dip: how many dips
            public float level;       // Brownout: how low it sags
            public float outFor;      // Dropout: how long it's fully out before it sputters back
            public float rate;        // sputter speed (flashes per second, capped at MaxFlashRate)

            public bool Busy(float now) => glitch != Glitch.None && now < start + length;
        }

        private float _idle;
        private bool _used;                 // the menu was used since last frame
        private bool _scaring;              // the jumpscare is playing: nothing cancels it
        private Figure _figureState = Figure.Hidden;
        private bool _walkDone, _forestDone;
        private float _walkDistance;        // metres walked so far

        private float _forceLight = -1f;    // >= 0: every flickering light x this (the jumpscare's blackout)
        private float _blackoutAlpha;
        private float _nextTurn;            // when the next group of lights takes its turn to glitch

        private readonly List<LightGroup> _groups = new List<LightGroup>();
        private LightGroup _main;           // the group with the most light (the porch): its dropouts are "the dark"
        private Renderer[] _figureRenderers = new Renderer[0];
        private Material[][] _figureMaterials = new Material[0][];
        private Animator _animator;
        private PlayableGraph _graph;
        private AnimationClip _playing;
        private float _musicVolume = 1f;
        private Vector3 _cameraPosition;
        private Camera _camera;
        private float _cameraFov = 60f;
        private AudioSource _stingSource;

        private void OnEnable() => TitleMenu.Used += OnMenuUsed;

        private void OnDisable()
        {
            TitleMenu.Used -= OnMenuUsed;
            if (_graph.IsValid()) _graph.Destroy();
        }

        private void OnMenuUsed() => _used = true;

        private void OnDestroy()
        {
            EndFade();
            if (_noise != null) Destroy(_noise);
            CamcorderOverlay.Frozen = false;
        }

        private void Start()
        {
            if (music == null) music = FindNamed<AudioSource>("Title Ambience");
            if (shakeCamera == null) shakeCamera = FindNamed<Transform>("TitleCamera");
            if (music != null) _musicVolume = music.volume;
            if (shakeCamera != null)
            {
                _cameraPosition = shakeCamera.localPosition;
                _camera = shakeCamera.GetComponent<Camera>();
                if (_camera != null) _cameraFov = _camera.fieldOfView;
            }
            SetUpStatic();

            // the campfire first, so its light is kept out of the flicker groups (it's a fire, not a house light)
            if (campfireFlames == null) campfireFlames = GameObject.Find("CampfireFlames");
            if (campfireLight == null) campfireLight = FindNamed<Light>("FireLight");
            BuildLightGroups();
            SetUpCampfire();

            if (figure != null)
            {
                _animator = figure.GetComponent<Animator>();
                if (_animator != null) _animator.runtimeAnimatorController = null; // the clips are played directly
                if (_animator != null && _animator.GetComponent<ScareFigureEvents>() == null)
                    _animator.gameObject.AddComponent<ScareFigureEvents>(); // swallows the walk/run footstep events
                _figureRenderers = figure.GetComponentsInChildren<Renderer>(true);
                _figureMaterials = new Material[_figureRenderers.Length][];
                for (int i = 0; i < _figureRenderers.Length; i++)
                {
                    _figureMaterials[i] = _figureRenderers[i].sharedMaterials;
                    _figureRenderers[i].shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            _stingSource = gameObject.AddComponent<AudioSource>();
            _stingSource.playOnAwake = false;
            _stingSource.spatialBlend = 0f;

            Calm();
        }

        private void Update()
        {
            if (_scaring) { _used = false; return; }

            if (_used)
            {
                _used = false;
                Calm();
                return;
            }

            _idle += Time.deltaTime;
            if (_idle >= jumpscareAt) { StartCoroutine(Jumpscare()); return; }

            UpdateFigure();
            UpdateLights();
            UpdateMusic();
            UpdateCampfire();
        }

        // after LightThrob has set this frame's intensity, so the glitches ride on top of its throb
        private void LateUpdate()
        {
            if (!_scaring) TurnHead();

            foreach (LightGroup group in _groups)
            {
                float factor = _forceLight >= 0f ? _forceLight : group.factor;
                for (int i = 0; i < group.lights.Count; i++)
                {
                    Light l = group.lights[i];
                    if (l == null) continue;
                    l.intensity = (group.throbs[i] ? l.intensity : group.baseIntensity[i]) * factor;
                }
            }

            // the campfire's light fades as the fire dies, on top of whatever its group is doing
            if (campfireLight != null)
                campfireLight.intensity = (_fireLightInGroup ? campfireLight.intensity : _fireLightBase) * _fireLevel;

            if (blackout != null)
            {
                Color c = blackout.color;
                c.a = _blackoutAlpha;
                blackout.color = c;
                blackout.enabled = _blackoutAlpha > 0.001f;
            }
        }

        // ---------------------------------------------------------------- the figure

        private void UpdateFigure()
        {
            if (figure == null) return;

            // the walk: right to left behind the house, until the house hides him
            if (!_walkDone && _idle >= walkStartAt && walkStart != null && walkEnd != null)
            {
                if (_figureState != Figure.Walking)
                {
                    Show(Figure.Walking, walkStart, silhouetteWalking);
                    _walkDistance = 0f;
                    _staredFor = 0f;
                }
                if (TripBehindHouse() || _idle >= ForestStart)
                {
                    _walkDone = true;
                    Hide();
                }
                return;
            }

            if (!_forestDone && _idle >= ForestStart && leftSpot != null) UpdateForest();
        }

        // he sets off from the forest entry early enough to be at his spot by leftSightingAt
        private float ForestStart =>
            leftEntry != null && leftSpot != null && walkSpeed > 0.01f
                ? leftSightingAt - Vector3.Distance(leftEntry.position, leftSpot.position) / walkSpeed
                : leftSightingAt;

        private enum ForestPhase { WalkingIn, Watching, Leaving }
        private ForestPhase _forestPhase;
        private float _forestSince;

        /// <summary>
        /// The forest sighting: he walks in from off the left, stops at his spot and turns to look at the camera,
        /// then walks off deeper into the forest, fading away as he goes. He's never seen popping in or out.
        /// </summary>
        private void UpdateForest()
        {
            if (_figureState != Figure.Forest)
            {
                if (leftEntry != null)
                {
                    Show(Figure.Forest, leftEntry, silhouetteInForest);
                    _forestPhase = ForestPhase.WalkingIn;
                }
                else
                {
                    // no entry marker: he can only appear in place, so wait for a dark moment to hide it
                    bool dark = _main == null || _main.factor < 0.3f || GameSettings.ReduceFlashing;
                    if (!dark)
                    {
                        if (_main != null && !_main.Busy(Time.time)) StartDropout(_main, Time.time, 1.6f);
                        return;
                    }
                    Show(Figure.Forest, leftSpot, silhouetteInForest);
                    _forestPhase = ForestPhase.Watching;
                    _forestSince = _idle;
                }
                _walkDistance = 0f;
            }

            switch (_forestPhase)
            {
                case ForestPhase.WalkingIn:
                    if (StepAlong(leftEntry, leftSpot, walkSpeed, walkClip, WalkClipSpeed))
                    {
                        _forestPhase = ForestPhase.Watching;
                        _forestSince = _idle;
                    }
                    break;

                case ForestPhase.Watching:
                    // stops and turns to face the camera
                    Play(idleClip, 1f);
                    if (shakeCamera != null)
                    {
                        Vector3 look = shakeCamera.position - figure.position;
                        look.y = 0f;
                        if (look.sqrMagnitude > 0.0001f)
                            figure.rotation = Quaternion.Slerp(figure.rotation, Quaternion.LookRotation(look), 1f - Mathf.Exp(-5f * Time.deltaTime));
                    }
                    if (_idle >= _forestSince + leftSightingFor)
                    {
                        _forestPhase = ForestPhase.Leaving;
                        _forestSince = _idle;
                        _walkDistance = 0f;
                        BeginFade();
                    }
                    break;

                case ForestPhase.Leaving:
                    // off into the trees, fading into the dark
                    bool arrived = leftExit == null || StepAlong(leftSpot, leftExit, walkSpeed, walkClip, WalkClipSpeed);
                    float alpha = 1f - Mathf.Clamp01((_idle - _forestSince) / Mathf.Max(0.1f, forestFadeTime));
                    SetFade(alpha * alpha);
                    if (alpha <= 0f || arrived)
                    {
                        _forestDone = true;
                        Hide();
                    }
                    break;
            }
        }

        // ---------------------------------------------------------------- fading him out

        private Material[][] _fadeMaterials;

        // swaps whatever he's wearing for see-through copies of it, so he can fade
        private void BeginFade()
        {
            EndFade();
            _fadeMaterials = new Material[_figureRenderers.Length][];
            for (int i = 0; i < _figureRenderers.Length; i++)
            {
                if (_figureRenderers[i] == null) continue;
                Material[] current = _figureRenderers[i].sharedMaterials;
                var copies = new Material[current.Length];
                for (int m = 0; m < current.Length; m++) copies[m] = current[m] != null ? Transparent(current[m]) : null;
                _fadeMaterials[i] = copies;
                _figureRenderers[i].sharedMaterials = copies;
            }
        }

        private void SetFade(float alpha)
        {
            if (_fadeMaterials == null) return;
            foreach (Material[] copies in _fadeMaterials)
            {
                if (copies == null) continue;
                foreach (Material m in copies)
                {
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    Color c = m.GetColor("_BaseColor");
                    c.a = alpha;
                    m.SetColor("_BaseColor", c);
                }
            }
        }

        private void EndFade()
        {
            if (_fadeMaterials == null) return;
            foreach (Material[] copies in _fadeMaterials)
                if (copies != null)
                    foreach (Material m in copies)
                        if (m != null) Destroy(m);
            _fadeMaterials = null;
        }

        // a copy of a URP material switched to alpha-blended transparent
        private static Material Transparent(Material source)
        {
            var m = new Material(source);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }
        private float _staredFor;

        // ---------------------------------------------------------------- the campfire

        private ParticleSystem[] _fireParticles = new ParticleSystem[0];
        private float _fireLightBase;
        private bool _fireLightInGroup;
        private bool _fireOut;
        private float _fireLevel = 1f; // the fire light x this

        private void SetUpCampfire()
        {
            if (campfireFlames == null) campfireFlames = GameObject.Find("CampfireFlames");
            if (campfireLight == null) campfireLight = FindNamed<Light>("FireLight");
            if (campfireFlames != null) _fireParticles = campfireFlames.GetComponentsInChildren<ParticleSystem>(true);
            if (campfireLight != null)
            {
                _fireLightBase = campfireLight.intensity;
                foreach (LightGroup g in _groups) if (g.lights.Contains(campfireLight)) _fireLightInGroup = true;
            }
        }

        private int _flamesAtStop;     // how many flames there were when the fire stopped burning

        // the fire dies just before the jumpscare: the flames stop and burn off, and the light goes with them
        private void UpdateCampfire()
        {
            if (_idle < campfireOutAt) { _fireLevel = 1f; return; }

            if (!_fireOut)
            {
                _fireOut = true;
                _flamesAtStop = Flames();
                foreach (ParticleSystem ps in _fireParticles)
                    if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting); // the last flames burn off
                if (_fireParticles.Length == 0 && campfireFlames != null) campfireFlames.SetActive(false); // not particles: just put it out
            }

            // the light tracks the flames that are left, and is out the moment the last one is
            float target = 0f;
            if (_flamesAtStop > 0)
            {
                int left = Flames();
                target = left > 0 ? Mathf.Clamp01(left / (float)_flamesAtStop) : 0f;
            }
            else if (_fireParticles.Length > 0)
                target = 1f - Mathf.Clamp01((_idle - campfireOutAt) / Mathf.Max(0.1f, campfireFadeTime)); // no count to go by
            _fireLevel = Mathf.Min(_fireLevel, Mathf.Lerp(_fireLevel, target, 1f - Mathf.Exp(-12f * Time.deltaTime)));
            if (target <= 0f) _fireLevel = 0f;
        }

        private int Flames()
        {
            int count = 0;
            foreach (ParticleSystem ps in _fireParticles) if (ps != null) count += ps.particleCount;
            return count;
        }

        private void RelightCampfire()
        {
            _fireOut = false;
            _fireLevel = 1f;
            if (campfireFlames != null && !campfireFlames.activeSelf) campfireFlames.SetActive(true);
            foreach (ParticleSystem ps in _fireParticles)
                if (ps != null) ps.Play(true);
        }

        private float _headLook;       // 0..1 how much his head is turned towards the camera
        private float _headLookTarget;

        /// <summary>
        /// Walks in from the right; partway along he turns his head and looks straight at the camera, like he's
        /// noticed he's being filmed, then bolts the rest of the way behind the house. True once he's there.
        /// </summary>
        private bool TripBehindHouse()
        {
            float length = Vector3.Distance(walkStart.position, walkEnd.position);
            float noticeDistance = length * noticeAt;

            // walking, until he notices
            if (_walkDistance < noticeDistance)
            {
                _headLookTarget = 0f;
                StepAlong(walkStart, walkEnd, walkSpeed, walkClip, WalkClipSpeed);
                return false;
            }

            // still walking (a little slower), head turned to look at us
            if (_staredFor < lookFor && noticeAt < 1f)
            {
                _staredFor += Time.deltaTime;
                _headLookTarget = lookAmount;
                StepAlong(walkStart, walkEnd, walkSpeed * 0.6f, walkClip, WalkClipSpeed);
                return false;
            }

            // and he bolts, eyes back front
            _headLookTarget = 0f;
            bool run = runClip != null;
            return StepAlong(walkStart, walkEnd, run ? runSpeed : walkSpeed, run ? runClip : walkClip, run ? RunClipSpeed : WalkClipSpeed);
        }

        // turns his neck and head towards the camera, on top of the walk animation (after it has posed him)
        private void TurnHead()
        {
            _headLook = Mathf.MoveTowards(_headLook, _headLookTarget, Time.deltaTime / 0.25f);
            if (_headLook <= 0.001f || _animator == null || !_animator.isHuman || shakeCamera == null || !figure.gameObject.activeSelf) return;

            Transform neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
            Transform head = _animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;

            Vector3 toCamera = shakeCamera.position - head.position;
            toCamera.y = 0f;
            Vector3 facing = figure.forward;
            facing.y = 0f;
            float angle = Mathf.Clamp(Vector3.SignedAngle(facing, toCamera, Vector3.up), -85f, 85f) * Mathf.SmoothStep(0f, 1f, _headLook);

            // the neck takes some of the turn, the head the rest
            if (neck != null) neck.rotation = Quaternion.AngleAxis(angle * 0.4f, Vector3.up) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(angle * (neck != null ? 0.6f : 1f), Vector3.up) * head.rotation;
        }

        // moves him along from one marker towards the other at a speed, legs in step; true once he's there
        private bool StepAlong(Transform from, Transform to, float speed, AnimationClip clip, float clipSpeed)
        {
            Play(clip, speed / clipSpeed);
            float length = Vector3.Distance(from.position, to.position);
            _walkDistance += speed * Time.deltaTime;
            float t = length > 0.01f ? Mathf.Clamp01(_walkDistance / length) : 1f;
            Vector3 heading = to.position - from.position;
            heading.y = 0f;
            figure.position = Vector3.Lerp(from.position, to.position, t);
            if (heading.sqrMagnitude > 0.0001f)
                figure.rotation = Quaternion.Slerp(figure.rotation, Quaternion.LookRotation(heading), 1f - Mathf.Exp(-10f * Time.deltaTime));
            return t >= 1f;
        }

        private void Show(Figure state, Transform spot, bool silhouette)
        {
            _figureState = state;
            figure.SetPositionAndRotation(spot.position, spot.rotation);
            for (int i = 0; i < _figureRenderers.Length; i++)
            {
                if (_figureRenderers[i] == null) continue;
                if (silhouette && silhouetteMaterial != null)
                {
                    var black = new Material[_figureMaterials[i].Length];
                    for (int m = 0; m < black.Length; m++) black[m] = silhouetteMaterial;
                    _figureRenderers[i].sharedMaterials = black;
                }
                else _figureRenderers[i].sharedMaterials = _figureMaterials[i];
            }
            figure.gameObject.SetActive(true);
        }

        private void Hide()
        {
            EndFade();
            _figureState = Figure.Hidden;
            _headLook = _headLookTarget = 0f;
            if (figure != null) figure.gameObject.SetActive(false);
        }

        private void Play(AnimationClip clip, float speed)
        {
            if (_animator == null || clip == null) return;
            if (_playing != clip || !_graph.IsValid())
            {
                if (_graph.IsValid()) _graph.Destroy();
                AnimationClipPlayable playable = AnimationPlayableUtilities.PlayClip(_animator, clip, out _graph);
                playable.SetSpeed(speed);
                _playing = clip;
            }
        }

        // ---------------------------------------------------------------- the lights

        private void BuildLightGroups()
        {
            var groups = new List<FlickerGroup>();
            if (flickerGroups != null && flickerGroups.Length > 0) groups.AddRange(flickerGroups);
            else
            {
                // worked out by name: the letters, and the porch light with the lights that go with it
                var letters = new List<Light>();
                var porch = new List<Light>();
                foreach (Light l in FindObjectsByType<Light>())
                {
                    if (l == jumpscareLight) continue;
                    foreach (string prefix in LetterLightPrefix) if (l.name.StartsWith(prefix)) letters.Add(l);
                    if (System.Array.IndexOf(PorchLightNames, l.name) >= 0) porch.Add(l);
                }
                if (letters.Count > 0) groups.Add(new FlickerGroup { name = "ΔΦΠ letters", lights = letters.ToArray() });
                if (porch.Count > 0) groups.Add(new FlickerGroup { name = "Porch", lights = porch.ToArray() });
            }

            foreach (FlickerGroup fg in groups)
            {
                if (fg == null || fg.lights == null) continue;
                var group = new LightGroup { name = fg.name, seed = Random.value * 100f };
                foreach (Light l in fg.lights)
                {
                    if (l == null || l == campfireLight) continue; // the campfire only goes out with the fire
                    group.lights.Add(l);
                    group.baseIntensity.Add(l.intensity);
                    group.throbs.Add(l.TryGetComponent(out LightThrob throb) && throb.enabled);
                    group.weight += l.intensity;
                }
                if (group.lights.Count == 0) continue;
                _groups.Add(group);
                if (_main == null || group.weight > _main.weight) _main = group;
            }
        }

        /// <summary>
        /// Failing old wiring, taking turns. Early: now and then one group dips a little. Middle: deeper dips and
        /// brownouts (sags dim, hangs, sputters back). Dying: both groups at once, with dropouts (out for a second or
        /// two, then struggling back on). Between glitches the lights slowly lose strength.
        /// With Reduce Flashing on there's no sputtering or full dropouts, only slow dims.
        /// </summary>
        private void UpdateLights()
        {
            float now = Time.time;
            float build = Ramp(flickerStart, dyingAt);       // 0..1 from the first dip to the lights dying
            float dying = Ramp(dyingAt, jumpscareAt);        // 0..1 through the dying stage
            bool isDying = _idle >= dyingAt;

            if (build > 0f && now >= _nextTurn && _groups.Count > 0)
            {
                int busy = 0;
                foreach (LightGroup g in _groups) if (g.Busy(now)) busy++;
                int allowed = isDying ? _groups.Count : 1; // one group at a time until they're dying together
                if (busy < allowed)
                {
                    LightGroup g = PickQuietGroup(now);
                    if (g != null) StartGlitch(g, now, build, isDying, dying);
                }

                // the gaps between glitches shrink as it builds
                float minGap = isDying ? Mathf.Lerp(1f, 0.4f, dying) : Mathf.Lerp(4.5f, 1.5f, build);
                float maxGap = isDying ? Mathf.Lerp(2.5f, 1f, dying) : Mathf.Lerp(8f, 3.5f, build);
                _nextTurn = now + Random.Range(minGap, maxGap);
            }

            // resting strength: slowly weaker as it goes on, with a faint uneven hum
            float rest = Mathf.Lerp(1f, 0.85f, build) * Mathf.Lerp(1f, 0.7f, dying);
            foreach (LightGroup g in _groups)
            {
                float hum = (Mathf.PerlinNoise(now * 1.3f, g.seed) - 0.5f) * 0.08f * build;
                float level = g.Busy(now) ? GlitchLevel(g, now) : 1f;
                if (!g.Busy(now)) g.glitch = Glitch.None;
                g.factor = level * (rest + hum);
            }
        }

        private void StartGlitch(LightGroup g, float now, float build, bool isDying, float dying)
        {
            float r = Random.value;
            if (!isDying && build < 0.35f)
                StartDip(g, now, Random.Range(0.2f, 0.4f), Random.value < 0.3f ? 2 : 1);              // a small dip or two
            else if (!isDying)
            {
                if (r < 0.55f) StartDip(g, now, Random.Range(0.3f, 0.6f), Random.Range(1, 4));      // deeper dips
                else StartBrownout(g, now, Random.Range(0.3f, 0.55f), Random.Range(1.8f, 3.2f));    // sag, hang, sputter back
            }
            else
            {
                if (r < 0.4f) StartBrownout(g, now, Random.Range(0.12f, 0.3f), Random.Range(2.5f, 4.5f));
                else StartDropout(g, now, Mathf.Lerp(0.7f, 2.5f, dying) * Random.Range(0.7f, 1.2f));
            }
        }

        private static void StartDip(LightGroup g, float now, float depth, int count)
        {
            g.glitch = Glitch.Dip;
            g.start = now;
            g.depth = depth;
            g.count = count;
            g.length = count / Mathf.Min(MaxFlashRate, 2.5f);
        }

        private static void StartBrownout(LightGroup g, float now, float level, float length)
        {
            g.glitch = Glitch.Brownout;
            g.start = now;
            g.level = level;
            g.length = length;
            g.rate = Random.Range(1.5f, MaxFlashRate);
        }

        private static void StartDropout(LightGroup g, float now, float outFor)
        {
            g.glitch = Glitch.Dropout;
            g.start = now;
            g.outFor = outFor;
            g.length = outFor + Random.Range(0.8f, 1.6f);
            g.rate = Random.Range(1.5f, 2.5f);
        }

        // how bright a group is (0..1) partway through its glitch
        private static float GlitchLevel(LightGroup g, float now)
        {
            float t = now - g.start;
            bool gentle = GameSettings.ReduceFlashing;
            switch (g.glitch)
            {
                case Glitch.Dip:
                {
                    // each dip drops quickly and recovers a little slower, like the bulb catching itself
                    float each = g.length / Mathf.Max(1, g.count);
                    float local = (t % each) / each;
                    float shape = local < 0.3f ? local / 0.3f : 1f - (local - 0.3f) / 0.7f;
                    return 1f - g.depth * (gentle ? 0.6f : 1f) * Mathf.SmoothStep(0f, 1f, shape);
                }
                case Glitch.Brownout:
                {
                    float sag = g.length * 0.3f, hang = g.length * 0.35f, back = g.length - sag - hang;
                    if (t < sag) return Mathf.Lerp(1f, g.level, Mathf.SmoothStep(0f, 1f, t / sag));
                    if (t < sag + hang) return g.level;
                    float r = (t - sag - hang) / back;
                    if (gentle) return Mathf.Lerp(g.level, 1f, Mathf.SmoothStep(0f, 1f, r));
                    // sputters back: catching and slipping a few times, at most ~3 a second
                    bool caught = Mathf.Sin((t - sag - hang) * g.rate * Mathf.PI * 2f) > -0.2f;
                    return caught ? Mathf.Lerp(g.level, 1f, r) : g.level;
                }
                case Glitch.Dropout:
                {
                    float low = gentle ? 0.25f : 0.02f;
                    if (t < g.outFor)
                    {
                        // a quick fade out rather than a hard cut, then dark
                        return Mathf.Lerp(1f, low, Mathf.Clamp01(t / 0.12f));
                    }
                    float r = (t - g.outFor) / Mathf.Max(0.01f, g.length - g.outFor);
                    if (gentle) return Mathf.Lerp(low, 1f, Mathf.SmoothStep(0f, 1f, r));
                    bool on = Mathf.Sin((t - g.outFor) * g.rate * Mathf.PI * 2f) > 0f;
                    return on ? Mathf.Lerp(0.35f, 1f, r) : low;
                }
                default:
                    return 1f;
            }
        }

        // a random group that isn't glitching right now
        private LightGroup PickQuietGroup(float now)
        {
            int start = Random.Range(0, _groups.Count);
            for (int i = 0; i < _groups.Count; i++)
            {
                LightGroup g = _groups[(start + i) % _groups.Count];
                if (!g.Busy(now)) return g;
            }
            return null;
        }

        private void UpdateMusic()
        {
            if (music == null) return;
            float t = Ramp(warbleStart, jumpscareAt);
            float wobble = Mathf.Sin(Time.time * 2.3f) * 0.6f + Mathf.Sin(Time.time * 5.1f) * 0.4f;
            music.pitch = 1f - maxPitchSag * t * t + maxWarble * t * wobble;

            // the odd tape dropout, more often near the end
            bool dropout = t > 0f && Mathf.PerlinNoise(Time.time * 1.7f, 9.3f) < 0.18f * t;
            music.volume = _musicVolume * (dropout ? 0.35f : 1f);
        }

        // ---------------------------------------------------------------- the jumpscare

        /// <summary>True once the jumpscare has been seen; it doesn't happen again until the game is restarted.</summary>
        public static bool SeenThisSession { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession() => SeenThisSession = false; // each launch (and each Play in the editor) is fresh

        private IEnumerator Jumpscare()
        {
            _scaring = true;
            bool hit = !(jumpscareOncePerSession && SeenThisSession);

            // the final cut: the tape goes, static over a dark, silent scene, the timestamp stuck
            _forceLight = 0f;
            Hide();
            if (music != null) music.Stop(); // the menu music stops dead
            CamcorderOverlay.Frozen = true;
            for (float t = 0f; t < staticTime; t += Time.deltaTime)
            {
                float fadeOut = Mathf.Clamp01((staticTime - t) / 0.15f); // clears quickly at the end
                ShowStatic(Random.Range(0.7f, 0.95f) * fadeOut);
                yield return null;
            }
            ShowStatic(0f);
            CamcorderOverlay.Frozen = false;

            if (!hit)
            {
                // already seen it this session: the tape fixes itself and that's the end of it
                Calm();
                _scaring = false;
                yield break;
            }

            // the tape fixes itself: everything back to normal, the music starting over, as if the menu had reset...
            _forceLight = 1f;
            RelightCampfire();
            if (music != null)
            {
                music.pitch = 1f;
                music.volume = _musicVolume;
                music.Play();
            }
            yield return new WaitForSeconds(falseCalmFor);

            // ...and he's right there, lunging at the lens
            SeenThisSession = true;
            CamcorderOverlay.Frozen = true;
            if (music != null) music.volume = 0f;
            Vector3 lungeFrom = Vector3.zero, lungeTo = Vector3.zero;
            if (figure != null && jumpscareSpot != null)
            {
                Show(Figure.Jumpscare, jumpscareSpot, silhouette: false);
                Play(idleClip, 1f);
                FaceCamera(figure);
                lungeTo = jumpscareSpot.position;
                Vector3 back = -figure.forward;
                lungeFrom = lungeTo + back * lungeDistance;
                figure.position = lungeFrom;
            }
            if (jumpscareLight != null)
            {
                jumpscareLight.intensity = jumpscareBrightness;
                jumpscareLight.range = 1.6f;
                if (shakeCamera != null) jumpscareLight.transform.position = shakeCamera.TransformPoint(jumpscareLightOffset);
                jumpscareLight.enabled = true;
            }
            _forceLight = 0.4f;
            float stingEnds = Time.time;
            if (sting != null)
            {
                _stingSource.PlayOneShot(sting, stingVolume);
                stingEnds = Time.time + sting.length;
            }

            float hold = 0.75f;
            for (float t = 0f; t < hold; t += Time.deltaTime)
            {
                // the lunge: fast, easing to a stop right in front of the lens
                if (figure != null && jumpscareSpot != null)
                {
                    float k = Mathf.Clamp01(t / Mathf.Max(0.01f, lungeTime));
                    figure.position = Vector3.LerpUnclamped(lungeFrom, lungeTo, 1f - (1f - k) * (1f - k));
                }

                // the zoom punch: snaps in, then eases back out
                if (_camera != null)
                {
                    float punch = t < 0.08f ? t / 0.08f : Mathf.Clamp01(1f - (t - 0.08f) / 0.5f);
                    _camera.fieldOfView = _cameraFov - zoomPunch * punch;
                }

                if (shakeCamera != null)
                    shakeCamera.localPosition = _cameraPosition + Random.insideUnitSphere * (0.06f * (1f - t / hold));
                yield return null;
            }

            // cut to black
            if (_camera != null) _camera.fieldOfView = _cameraFov;
            if (shakeCamera != null) shakeCamera.localPosition = _cameraPosition;
            _blackoutAlpha = 1f;
            if (jumpscareLight != null) jumpscareLight.enabled = false;
            Hide();

            // stay black while the jumpscare sound plays out (at least Black After Jumpscare)
            float blackUntil = Mathf.Max(Time.time + blackAfterJumpscare, stingEnds);
            while (Time.time < blackUntil) yield return null;

            // back to calm: the menu and its music fade back in together
            Calm();
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.1f, fadeBackTime))
            {
                _blackoutAlpha = 1f - t;
                if (music != null) music.volume = _musicVolume * t;
                yield return null;
            }
            _blackoutAlpha = 0f;
            if (music != null) music.volume = _musicVolume;
            _scaring = false;
        }

        // ---------------------------------------------------------------- the tape static

        private RawImage _static;
        private Texture2D _noise;
        private Color32[] _noisePixels;

        private void SetUpStatic()
        {
            if (blackout == null) return;
            const int width = 160, height = 90; // low-res on purpose: chunky VHS noise
            _noise = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            _noisePixels = new Color32[width * height];

            var go = new GameObject("Tape Static", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(blackout.transform.parent, false);
            go.transform.SetSiblingIndex(blackout.transform.GetSiblingIndex()); // under the blackout
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _static = go.GetComponent<RawImage>();
            _static.texture = _noise;
            _static.raycastTarget = false;
            _static.enabled = false;
        }

        // fresh noise every frame, with a few bright tracking bands rolling through
        private void ShowStatic(float alpha)
        {
            if (_static == null) return;
            _static.enabled = alpha > 0.001f;
            if (!_static.enabled) return;

            int width = _noise.width, height = _noise.height;
            int bandA = Random.Range(0, height), bandB = Random.Range(0, height);
            for (int y = 0; y < height; y++)
            {
                bool band = Mathf.Abs(y - bandA) < 3 || Mathf.Abs(y - bandB) < 2;
                for (int x = 0; x < width; x++)
                {
                    byte v = (byte)Random.Range(band ? 150 : 0, 256);
                    _noisePixels[y * width + x] = new Color32(v, v, v, 255);
                }
            }
            _noise.SetPixels32(_noisePixels);
            _noise.Apply(false);
            _static.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            _static.color = new Color(1f, 1f, 1f, alpha);
        }

        // ---------------------------------------------------------------- helpers

        private void Calm()
        {
            _idle = 0f;
            _walkDone = _forestDone = false;
            _forceLight = -1f;
            _blackoutAlpha = 0f;
            _nextTurn = 0f;
            foreach (LightGroup g in _groups)
            {
                g.factor = 1f;
                g.glitch = Glitch.None;
            }
            Hide();
            RelightCampfire();
            if (jumpscareLight != null) jumpscareLight.enabled = false;
            if (_stingSource != null) _stingSource.Stop(); // the jumpscare sound doesn't carry on into the calm
            if (music != null)
            {
                music.pitch = 1f;
                music.volume = _musicVolume;
                if (!music.isPlaying) music.Play(); // starts over if it was stopped (after the static)
            }
            if (shakeCamera != null) shakeCamera.localPosition = _cameraPosition;
            if (_camera != null) _camera.fieldOfView = _cameraFov;
            ShowStatic(0f);
            CamcorderOverlay.Frozen = false;
        }

        private void FaceCamera(Transform t)
        {
            if (shakeCamera == null) return;
            Vector3 look = shakeCamera.position - t.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.0001f) t.rotation = Quaternion.LookRotation(look);
        }

        // 0 before 'from', rising to 1 at 'to'
        private float Ramp(float from, float to) => Mathf.Clamp01((_idle - from) / Mathf.Max(0.01f, to - from));

        private static T FindNamed<T>(string objectName) where T : Component
        {
            GameObject go = GameObject.Find(objectName);
            return go != null ? go.GetComponent<T>() : null;
        }


        private void OnValidate()
        {
            forestWalkStartsAt = Mathf.Round(ForestStart * 10f) / 10f;
            if (walkStart == null || walkEnd == null || walkSpeed <= 0.01f) { walkSeconds = 0f; return; }
            float length = Vector3.Distance(walkStart.position, walkEnd.position);
            float run = runClip != null && runSpeed > 0.01f ? runSpeed : walkSpeed;
            float looking = noticeAt < 1f ? lookFor : 0f;
            float seconds = length * noticeAt / walkSpeed + looking + (length * (1f - noticeAt) - walkSpeed * 0.6f * looking) / run;
            walkSeconds = Mathf.Round(seconds * 10f) / 10f;
        }

        private void OnDrawGizmos()
        {
            OnValidate(); // keeps Walk Seconds current while the markers are dragged around
            if (walkStart != null && walkEnd != null)
            {
                Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.9f);
                Gizmos.DrawWireCube(walkStart.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
                Gizmos.DrawWireCube(walkEnd.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
                Gizmos.DrawLine(walkStart.position + Vector3.up * 0.1f, walkEnd.position + Vector3.up * 0.1f);

                // where he stops and stares at the camera before running
                Gizmos.color = Color.white;
                Vector3 notice = Vector3.Lerp(walkStart.position, walkEnd.position, noticeAt);
                Gizmos.DrawWireCube(notice + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
            }
            if (leftSpot != null)
            {
                Gizmos.color = new Color(1f, 0.5f, 0f, 0.9f);
                Gizmos.DrawWireCube(leftSpot.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
                if (leftEntry != null)
                {
                    Gizmos.DrawWireCube(leftEntry.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
                    Gizmos.DrawLine(leftEntry.position + Vector3.up * 0.1f, leftSpot.position + Vector3.up * 0.1f);
                }
                if (leftExit != null)
                {
                    Gizmos.DrawWireCube(leftExit.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
                    Gizmos.DrawLine(leftSpot.position + Vector3.up * 0.1f, leftExit.position + Vector3.up * 0.1f);
                }
            }
            if (jumpscareSpot != null)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireCube(jumpscareSpot.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.3f));
            }
        }
    }
}
