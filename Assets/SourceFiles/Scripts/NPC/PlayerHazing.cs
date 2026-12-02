using System;
using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.NPC.Minigames;
using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.NPC
{
    public enum HazeState : byte { None, Scared, Minigame }

    /// <summary>
    /// Everything the frat brother does TO a player. Lives on the "Robot" object.
    ///
    /// Server side: tells the NPC where players are, how fast they move (for hearing) and whether they're
    /// free to be hazed. The NPC calls ServerStartScare / ServerStartMinigame / ServerRelease.
    ///
    /// Local side (the victim only): freezes your controls, plays the jump scare (camera snaps to his face,
    /// sting sound, flash, shake), then either lets you go or switches to a third-person cutscene camera
    /// showing you and him, and runs the minigame. The result goes back to the server.
    /// </summary>
    [DefaultExecutionOrder(-100)] // move our cutscene cameras before Cinemachine reads them
    [AddComponentMenu("Donka Phi Pisa/Player Hazing")]
    public class PlayerHazing : NetworkBehaviour
    {
        /// <summary>Every player on the server. The NPC looks through this.</summary>
        public static readonly HashSet<PlayerHazing> ServerPlayers = new HashSet<PlayerHazing>();

        /// <summary>
        /// Server: fired when a minigame ends -> (player, minigame index, passed?).
        /// Failing also applies a consequence (see PlayerConsequence).
        /// </summary>
        public static event Action<PlayerHazing, int, bool> ServerMinigameFinished;
        /// <summary>Server: a frat brother jump-scared this player.</summary>
        public static event Action<PlayerHazing> ServerScared;

        [Header("Jump scare")]
        [Tooltip("How hard the camera shakes during the jump scare.")]
        public float scareShake = 0.12f;
        [Tooltip("Field of view while staring at his face (lower = more zoomed in).")]
        public float scareFov = 45f;
        [Tooltip("Volume of the jump scare sound (the same as the title screen's jumpscare).")]
        [Range(0f, 1f)] public float jumpScareVolume = 0.55f;
        [Tooltip("The last this-many seconds of the jump scare sound fade out, so it never ends abruptly (as on the title screen).")]
        public float jumpScareFadeOut = 0.8f;

        [Header("Minigame cutscene camera")]
        [Tooltip("How far to the side the third-person camera sits.")]
        public float cutsceneSideDistance = 3.4f;
        [Tooltip("Camera height above the ground.")]
        public float cutsceneHeight = 1.8f;
        [Tooltip("Seconds to swing from the jump scare view to the third-person view.")]
        public float cutsceneBlendTime = 0.8f;
        public float cutsceneFov = 50f;

        /// <summary>Synced so other systems (and the NPC) know you're busy.</summary>
        [SyncVar] public HazeState state;

        /// <summary>Synced: which minigame they're doing (HazingMinigames index), or -1. For the label others see over them.</summary>
        [SyncVar] public sbyte minigame = -1;

        public Vector3 EyePosition => transform.position + Vector3.up * 1.5f;

        /// <summary>Server: how fast this player is moving (m/s), worked out from position. Used for hearing.</summary>
        public float ServerSpeed { get; private set; }

        public bool IsAlive => _health == null || !_health.isDead;

        /// <summary>Debug ("Invisible" in the debug menu): the NPCs (frat brothers, Wendigo, Blackout) don't notice you.</summary>
        [SyncVar] public bool debugHidden;

        /// <summary>Local player: turn Invisible on/off (the NPCs run on the server, so it has to know).</summary>
        [Command]
        public void CmdSetDebugHidden(bool on)
        {
            if (Application.isEditor || Debug.isDebugBuild) debugHidden = on;
        }

        /// <summary>Server: every player the NPCs can notice. NPCs and their spawners look through this instead of
        /// ServerPlayers. Left out: debug-invisible players, and anyone in the exit van's safe zone (PledgeVan.InSafeZone).</summary>
        public static IEnumerable<PlayerHazing> NPCTargets
        {
            get
            {
                foreach (PlayerHazing p in ServerPlayers)
                    if (p != null && !p.debugHidden && !DonkaPhiPisa.Props.PledgeVan.InSafeZone(p.transform.position)) yield return p;
            }
        }

        /// <summary>Server: may the NPCs go after this player right now? (Not debug-invisible, not in the van's safe zone.)</summary>
        public bool NPCTargetable => !debugHidden && !DonkaPhiPisa.Props.PledgeVan.InSafeZone(transform.position);

        /// <summary>Local: the frat brother hazing us right now (for his sounds).</summary>
        public FratBrotherNPC Brother { get; private set; }

        /// <summary>Server: can the NPC start something on this player right now?</summary>
        public bool ServerCanBeHazed => state == HazeState.None && IsAlive && connectionToClient != null && NPCTargetable;

        // ---- server ----
        private FratBrotherNPC _hazer;
        private PlayerHealth _health;
        private Vector3 _lastPos;

        // ---- local ----
        private enum CamMode { None, Scare, Cutscene }
        private CamMode _mode;
        private FirstPersonController _fpc;
        private CinemachineBrain _brain;
        private CinemachineBlendDefinition _originalBlend;
        private bool _blendSaved;
        private CinemachineCamera _scareCam, _cutsceneCam;
        private Transform _npcTransform, _npcFace;
        private float _scareStart;
        private float _flash;
        private float _safetyReleaseAt = float.MaxValue;
        private Vector3 _cutsceneSide;
        private HazingMinigame _minigame;
        private AudioSource _audio;
        private AudioSource _scareAudio;
        private Texture2D _white;
        private static AudioClip _sting;

        private void Awake()
        {
            _fpc = GetComponent<FirstPersonController>();
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _health = (root != null ? root.transform : transform).GetComponentInChildren<PlayerHealth>(true);
        }

        public override void OnStartServer()
        {
            ServerPlayers.Add(this);
            _lastPos = transform.position;
        }

        public override void OnStopServer()
        {
            ServerPlayers.Remove(this);
        }

        private void Update()
        {
            if (isServer) TrackSpeed();
            if (isLocalPlayer && _mode != CamMode.None && Time.time > _safetyReleaseAt) LocalRelease(); // server never answered
            TaperScareSound();
        }

        /// <summary>
        /// Server: works out ServerSpeed from how far we moved this frame, smoothed (a respawn teleport counts as standing still).
        /// </summary>
        private void TrackSpeed()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 p = transform.position;
            float speed = new Vector3(p.x - _lastPos.x, 0f, p.z - _lastPos.z).magnitude / dt;
            if (speed > 20f) speed = 0f; // teleport (respawn), not running
            ServerSpeed = Mathf.Lerp(ServerSpeed, speed, 1f - Mathf.Exp(-8f * dt));
            _lastPos = p;
        }

        // =====================================================================
        // Server API (called by FratBrotherNPC)
        // =====================================================================

        [Server]
        public void ServerStartScare(FratBrotherNPC npc, float duration)
        {
            state = HazeState.Scared;
            minigame = -1;
            _hazer = npc;
            ServerScared?.Invoke(this);
            TargetJumpScare(npc.netIdentity, duration);
        }

        [Server]
        public void ServerStartMinigame(int index)
        {
            if (_hazer == null) { ServerRelease(); return; }
            state = HazeState.Minigame;
            minigame = (sbyte)index;
            TargetStartMinigame(_hazer.netIdentity, index);
        }

        /// <summary>Lets the player go (after a scare-and-run, a timeout, or a finished minigame).</summary>
        [Server]
        public void ServerRelease()
        {
            state = HazeState.None;
            minigame = -1;
            _hazer = null;
            FratBrotherDirector.ServerEncounterEnded(this); // their breather starts now
            TargetRelease();
        }

        /// <summary>
        /// Victim -> server: the minigame's result. Lets the player go, gives team rep for a pass or a punishment for a fail,
        /// and tells the brother how it went. Ignored if we're not in a minigame anymore.
        /// </summary>
        [Command]
        private void CmdMinigameFinished(int index, bool success)
        {
            if (state != HazeState.Minigame) return;
            FratBrotherNPC npc = _hazer;
            ServerRelease();

            // (the chug minigame reports how much you actually drank itself, see ChugMinigame)

            if (success) DonkaPhiPisa.Junk.TeamRep.ServerEarnStacking("Passed a hazing", "Passed {0} hazings", DonkaPhiPisa.Junk.JunkCatalog.HazingRep);
            ServerMinigameFinished?.Invoke(this, index, success);
            PlayerConsequence punishment = success ? null : HazingConsequences.ServerApplyFailure(this, npc != null ? npc.forceConsequence : null);
            if (npc != null) npc.ServerSayResult(success, punishment); // the brother's verdict, and the punishment's line
            if (npc != null) npc.ServerOnMinigameFinished(this, success);
        }

        // =====================================================================
        // Victim's client
        // =====================================================================

        /// <summary>Victim's client: freezes your controls and cuts the camera to his face with a flash and the scare sound.</summary>
        [TargetRpc]
        private void TargetJumpScare(NetworkIdentity npc, float duration)
        {
            if (!FindNpc(npc)) return;
            Lock(true);
            DonkaPhiPisa.Levels.RunFootage.OnJumpScare(this); // a snapshot of his face for the ending's tape

            // instant cut to his face
            SetBlend(new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f));
            _scareCam = CreateCamera("JumpScareCam (local)", scareFov, 1000);
            _mode = CamMode.Scare;
            _scareStart = Time.time;
            _flash = 1f;
            _safetyReleaseAt = Time.time + duration + 8f;
            UpdateScareCamera();

            PlayScareSound(Brother != null && Brother.jumpScareSound != null ? Brother.jumpScareSound : GetSting());
        }

        /// <summary>
        /// Victim's client: swings to the third-person cutscene camera and adds the minigame to this object; its result goes
        /// back with CmdMinigameFinished. An unknown index just counts as passed.
        /// </summary>
        [TargetRpc]
        private void TargetStartMinigame(NetworkIdentity npc, int index)
        {
            if (!FindNpc(npc)) return;
            Type type = HazingMinigames.Get(index);
            if (type == null)
            {
                Debug.LogWarning($"[PlayerHazing] No minigame #{index}; skipping.");
                CmdMinigameFinished(index, true);
                return;
            }

            Lock(true);

            // swing out to a third-person view of you and him
            SetBlend(new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, cutsceneBlendTime));
            _cutsceneSide = PickCutsceneSide();
            _cutsceneCam = CreateCamera("HazingCutsceneCam (local)", cutsceneFov, 1001);
            _mode = CamMode.Cutscene;
            _safetyReleaseAt = Time.time + 180f;
            UpdateCutsceneCamera();
            ShowOwnBody(true);

            if (_minigame != null) Destroy(_minigame);
            _minigame = (HazingMinigame)gameObject.AddComponent(type);
            _minigame.Begin(this, success => CmdMinigameFinished(index, success));
        }

        [TargetRpc]
        private void TargetRelease() => LocalRelease();

        private void LocalRelease() => LocalRelease(false);

        /// <summary>
        /// Victim's client: ends the minigame, blends back to first person and gives you your controls back.
        /// When destroying, the camera blend is put back right away instead of after the blend.
        /// </summary>
        private void LocalRelease(bool destroying)
        {
            if (_minigame != null) { Destroy(_minigame); _minigame = null; }

            // blend back to the first-person camera, then clean up
            SetBlend(new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.5f));
            RetireCamera(ref _scareCam, 0.7f);
            RetireCamera(ref _cutsceneCam, 0.7f);
            if (destroying) { if (_brain != null && _blendSaved) { _brain.DefaultBlend = _originalBlend; _blendSaved = false; } }
            else StartCoroutine(RestoreBlendAfter(0.7f));

            ShowOwnBody(false);
            Lock(false);
            _mode = CamMode.None;
            _safetyReleaseAt = float.MaxValue;
        }

        // ---------------- cameras ----------------

        private void LateUpdate()
        {
            if (!isLocalPlayer) return;
            if (_mode == CamMode.Scare) UpdateScareCamera();
            else if (_mode == CamMode.Cutscene) UpdateCutsceneCamera();
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 3f);
        }

        /// <summary>Keeps the jump scare camera at your eyes staring at his face, shaking hard at first and then settling.</summary>
        private void UpdateScareCamera()
        {
            if (_scareCam == null) return;
            Vector3 eye = HeadPosition();
            Vector3 face = _npcFace != null ? _npcFace.position : (_npcTransform != null ? _npcTransform.position + Vector3.up * 1.7f : eye + transform.forward);

            // shake hard at first, then settle
            float t = Time.time - _scareStart;
            float shake = scareShake * Mathf.Exp(-t * 2.5f);
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(t * 25f, 1f) - 0.5f, Mathf.PerlinNoise(t * 25f, 2f) - 0.5f, 0f) * 2f * shake;

            Quaternion look = Quaternion.LookRotation((face - eye).sqrMagnitude > 0.001f ? face - eye : transform.forward);
            _scareCam.transform.SetPositionAndRotation(eye + look * jitter, look * Quaternion.Euler(jitter.y * 40f, jitter.x * 40f, jitter.x * 25f));
        }

        /// <summary>Keeps the cutscene camera off to the side of you and him, looking at the middle with a slow drift.</summary>
        private void UpdateCutsceneCamera()
        {
            if (_cutsceneCam == null || _npcTransform == null) return;
            Vector3 me = transform.position;
            Vector3 him = _npcTransform.position;
            Vector3 mid = (me + him) * 0.5f;

            // slow drift so the shot feels alive
            float drift = Mathf.Sin(Time.time * 0.25f) * 0.4f;
            Vector3 along = Flat(him - me).normalized;
            Vector3 pos = mid + _cutsceneSide * cutsceneSideDistance + along * drift + Vector3.up * cutsceneHeight;
            Vector3 lookAt = mid + Vector3.up * 1.2f;
            _cutsceneCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
        }

        /// <summary>Left or right of the two of you, whichever side isn't inside a wall.</summary>
        private Vector3 PickCutsceneSide()
        {
            Vector3 me = transform.position, him = _npcTransform.position;
            Vector3 along = Flat(him - me);
            if (along.sqrMagnitude < 0.01f) along = transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
            Vector3 from = (me + him) * 0.5f + Vector3.up * cutsceneHeight;

            float right = Physics.Raycast(from, side, out RaycastHit hr, cutsceneSideDistance, ~0, QueryTriggerInteraction.Ignore) ? hr.distance : cutsceneSideDistance;
            float left = Physics.Raycast(from, -side, out RaycastHit hl, cutsceneSideDistance, ~0, QueryTriggerInteraction.Ignore) ? hl.distance : cutsceneSideDistance;
            return right >= left ? side : -side;
        }

        /// <summary>A local-only Cinemachine camera at your head; the high priority makes it take over from the first-person one.</summary>
        private CinemachineCamera CreateCamera(string camName, float fov, int priority)
        {
            GameObject go = new GameObject(camName);
            CinemachineCamera cam = go.AddComponent<CinemachineCamera>();
            cam.Lens = LensSettings.Default;
            cam.Lens.FieldOfView = fov;
            cam.Lens.NearClipPlane = 0.05f;
            cam.Priority = priority;
            go.transform.SetPositionAndRotation(HeadPosition(), transform.rotation);
            return cam;
        }

        private void RetireCamera(ref CinemachineCamera cam, float after)
        {
            if (cam == null) return;
            cam.Priority = -1000; // the brain blends away from it...
            Destroy(cam.gameObject, after); // ...then it's removed
            cam = null;
        }

        /// <summary>Changes how the main camera blends between cameras, saving the original the first time so it can be put back.</summary>
        private void SetBlend(CinemachineBlendDefinition blend)
        {
            if (_brain == null)
            {
                Camera main = Camera.main;
                if (main != null) _brain = main.GetComponent<CinemachineBrain>();
            }
            if (_brain == null) return;
            if (!_blendSaved) { _originalBlend = _brain.DefaultBlend; _blendSaved = true; }
            _brain.DefaultBlend = blend;
        }

        private IEnumerator RestoreBlendAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (_mode != CamMode.None || _brain == null || !_blendSaved) yield break;
            _brain.DefaultBlend = _originalBlend;
            _blendSaved = false;
        }

        private Vector3 HeadPosition()
        {
            if (_fpc != null && _fpc.CinemachineCameraTarget != null) return _fpc.CinemachineCameraTarget.transform.position;
            return EyePosition;
        }

        // ---------------- helpers ----------------

        /// <summary>Remembers which brother is hazing us (his body, his face, his sounds). False if he's gone.</summary>
        private bool FindNpc(NetworkIdentity npc)
        {
            if (npc == null) return false;
            _npcTransform = npc.transform;
            Brother = npc.GetComponent<FratBrotherNPC>();
            _npcFace = Brother != null ? Brother.face : null;
            return true;
        }

        private void Lock(bool locked)
        {
            if (_fpc != null) _fpc.InputLocked = locked;
        }

        /// <summary>Your own body is normally shadow-only so it doesn't block your first-person view; show it in the cutscene.</summary>
        private void ShowOwnBody(bool show)
        {
            if (_fpc == null || !_fpc.HideOwnBody) return;
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            Transform body = _fpc.BodyRoot != null ? _fpc.BodyRoot : (root != null ? root.transform : transform);
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = show ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // ---------------- sounds (jump scare, minigames) + flash ----------------

        /// <summary>Plays a sound right in the victim's ears (the jump scare sting, the minigame sounds).</summary>
        public void PlayLocal(AudioClip clip, float volume = 1f)
        {
            if (clip == null) return;
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f; // right in your ears
            }
            _audio.PlayOneShot(clip, volume);
        }

        /// <summary>
        /// The jump scare sound, right in the victim's ears, set up like the title screen's jumpscare: plays from the
        /// start at jumpScareVolume, and fades out over its last jumpScareFadeOut seconds.
        /// </summary>
        private void PlayScareSound(AudioClip clip)
        {
            if (clip == null) return;
            if (_scareAudio == null)
            {
                _scareAudio = gameObject.AddComponent<AudioSource>();
                _scareAudio.playOnAwake = false;
                _scareAudio.spatialBlend = 0f;
            }
            _scareAudio.clip = clip;
            _scareAudio.volume = jumpScareVolume;
            _scareAudio.Play();
        }

        // fades the jump scare sound over its last few moments, going by where the sound actually is
        private void TaperScareSound()
        {
            if (_scareAudio == null || _scareAudio.clip == null || !_scareAudio.isPlaying) return;
            float left = _scareAudio.clip.length - _scareAudio.time;
            float k = Mathf.Clamp01(left / Mathf.Max(0.01f, jumpScareFadeOut));
            _scareAudio.volume = jumpScareVolume * k * k;
        }

        /// <summary>Placeholder scream: a screeching dissonant saw sweep, a noise burst and a low thump. Swap for a real clip on the NPC.</summary>
        private static AudioClip GetSting()
        {
            if (_sting != null) return _sting;
            const int rate = 44100;
            const float length = 1.2f;
            int n = (int)(rate * length);
            float[] data = new float[n];
            float p1 = 0f, p2 = 0f;
            uint seed = 2463534242;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float env = t < 0.015f ? t / 0.015f : Mathf.Exp(-(t - 0.015f) * 2.8f);
                float f1 = Mathf.Lerp(2100f, 1300f, t / length);
                p1 += f1 / rate; p2 += f1 * 1.059f / rate; // a semitone apart = nasty
                float saw = (2f * (p1 - Mathf.Floor(p1)) - 1f) + (2f * (p2 - Mathf.Floor(p2)) - 1f);
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = (seed / (float)uint.MaxValue) * 2f - 1f;
                float thump = Mathf.Sin(2f * Mathf.PI * 50f * t) * Mathf.Exp(-t * 7f);
                float s = saw * 0.28f + noise * 0.4f * Mathf.Exp(-t * 9f) + thump * 0.7f;
                data[i] = Mathf.Clamp(s * env, -1f, 1f) * 0.9f;
            }
            _sting = AudioClip.Create("JumpScareSting (placeholder)", n, 1, rate, false);
            _sting.SetData(data, 0);
            return _sting;
        }

        // the white flash at the start of the jump scare (off with Reduce Flashing); over other players, the hazing label
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer) { DrawHazedLabel(); return; }
            if (!isLocalPlayer || _flash <= 0.001f) return;
            if (DonkaPhiPisa.UI.GameSettings.ReduceFlashing) return; // no white flash for photosensitive players
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            Color old = GUI.color;
            GUI.color = new Color(1f, 0.85f, 0.85f, _flash * 0.8f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _white);
            GUI.color = old;
        }

        // ---------------- the label other players see ----------------

        [Header("Label over a hazed player (what others see)")]
        [Tooltip("Show the label to players within this many metres who can see the victim.")]
        public float labelRange = 30f;

        private float _labelAlpha, _nextSightCheck;
        private bool _inSight;
        private Transform _labelHead;

        /// <summary>
        /// Other players: a small board over a hazed player's head, "HAZED" and what he's making them do ("ROCK PAPER
        /// SCISSORS"), so the frozen pledge makes sense. Only when you're close and can see them; smaller further off.
        /// </summary>
        private void DrawHazedLabel()
        {
            if (Event.current.type != EventType.Repaint) return;
            bool hazed = state != HazeState.None && IsAlive;
            Camera cam = Camera.main;
            Vector3 head = LabelPoint();
            float distance = cam != null ? Vector3.Distance(cam.transform.position, head) : float.MaxValue;

            // line of sight, checked a few times a second (not through walls)
            if (hazed && cam != null && Time.unscaledTime >= _nextSightCheck)
            {
                _nextSightCheck = Time.unscaledTime + 0.25f;
                _inSight = distance <= labelRange && NPCVision.Clear(cam.transform.position, head);
            }
            bool show = hazed && cam != null && _inSight;
            _labelAlpha = Mathf.MoveTowards(_labelAlpha, show ? 1f : 0f, Time.unscaledDeltaTime / (show ? 0.2f : 0.35f));
            if (_labelAlpha <= 0.01f || cam == null) return;

            Vector3 p = cam.WorldToScreenPoint(head);
            if (p.z <= 0.1f) return; // behind you

            string what = state == HazeState.Minigame ? HazingMinigames.Name(minigame) : null;
            float near = Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(3f, labelRange, distance)); // smaller further off
            float s = DonkaPhiPisa.UI.HudTheme.Scale * near;
            GUIStyle top = DonkaPhiPisa.UI.HudTheme.Heading(Mathf.Round(30f * near)); // (font sizes are scaled to the screen already)
            GUIStyle sub = DonkaPhiPisa.UI.HudTheme.Body(Mathf.Round(20f * near));
            float width = Mathf.Max(DonkaPhiPisa.UI.HudTheme.Width("HAZED", top), what != null ? DonkaPhiPisa.UI.HudTheme.Width(what, sub) : 0f) + 28f * s;
            float height = (what != null ? 66f : 42f) * s;
            var board = new Rect(p.x - width / 2f, Screen.height - p.y - height, width, height);

            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _labelAlpha);
            DonkaPhiPisa.UI.HudTheme.Wood(board, new Color(0.75f, 0.62f, 0.5f, 0.92f));
            DonkaPhiPisa.UI.HudTheme.Border(board, DonkaPhiPisa.UI.HudTheme.Outline, Mathf.Max(1.5f, 2f * s));
            DonkaPhiPisa.UI.HudTheme.Text(new Rect(board.x, board.y + 2f * s, board.width, 40f * s), "HAZED", top, DonkaPhiPisa.UI.HudTheme.Red);
            if (what != null)
                DonkaPhiPisa.UI.HudTheme.Text(new Rect(board.x, board.y + 36f * s, board.width, 26f * s), what, sub, DonkaPhiPisa.UI.HudTheme.White);
            GUI.color = old;
        }

        /// <summary>Just above their head (the model's head bone, so it fits every model and crouching), else 2 m up.</summary>
        private Vector3 LabelPoint()
        {
            if (_labelHead == null || !_labelHead.gameObject.activeInHierarchy)
            {
                Animator animator = GetComponent<Animator>();
                _labelHead = animator != null && animator.isHuman && animator.avatar != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            }
            return _labelHead != null ? _labelHead.position + Vector3.up * 0.45f : transform.position + Vector3.up * 2.1f;
        }

        private void OnDestroy()
        {
            if (isLocalPlayer && _mode != CamMode.None) LocalRelease(true);
            if (_white != null) Destroy(_white);
        }
    }
}
