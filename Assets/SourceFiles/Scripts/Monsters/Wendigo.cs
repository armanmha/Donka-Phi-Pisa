using System.Collections.Generic;
using DonkaPhiPisa.Flashlight;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// The Wendigo: a Bracken-style stalker (Lethal Company). Built like FratBrotherNPC.
    ///
    /// SERVER runs all the AI; everyone else just sees it move (NetworkTransform).
    ///   - Roaming: wanders (fairly quickly) between random walkable points, now and then stopping to look around,
    ///     until it sees or hears a player, or decides to hunt someone (huntAfter).
    ///   - Stalking: picks that player and creeps closer, only moving to spots they can't see (behind them,
    ///     behind trees), getting a bit closer each time. Once close, it waits behind them.
    ///   - Retreating: flashlights fill a light meter (closer, more of its body lit, more lights = faster). Once full
    ///     (lightToScare s of one close beam; lightToBreakChase s while it's chasing) it flinches, screeching, then runs
    ///     off until it's retreatToDistance from them, then goes back to stalking, or wanders if its target is
    ///     giveUpDistance away. Each time it's driven off it takes longer to scare (it gets used to the light), until it
    ///     hasn't been scared for lightToleranceReset s.
    ///   - Angry: if a player stares at it up close in the dark (within chaseIfSeenWithin, flashlight off), it chases them:
    ///     a fast burst for a couple of seconds, then slower, so a sprinting player can still get away.
    ///   - Attacking: catching them hits them (damagePerHit) and it stops for a moment, so they can run; it keeps
    ///     chasing and hitting until it gives up or they die. Then Cooldown: it leaves and won't stalk anyone for a while.
    /// "Looking at it" only counts with a clear view: walls, hills and tree trunks (TreeOcclusion) block it.
    /// It also hears voice chat (yelling carries further), and loud noises (NoiseEvents: fireworks, thrown cans, TP
    /// rolls) pull it off whoever it was after to search where the noise was. It leaves alone anyone being jump scared
    /// or hazed by a frat brother, and anyone already inside the Pledge Van that came to pick the team up.
    /// In the game it wears the Rake's body: Resources/Monsters/Rake (RakeAnimation plays its clips, RakeSpawner puts
    /// one on each forest map). Not done yet: an anger meter for being stared at too long.
    ///
    /// Setup: an object with a NetworkIdentity, a NetworkTransform (Server To Client), a NavMeshAgent and this.
    /// A capsule is fine for now. Place it in a forest scene (no baking needed: RuntimeNavMesh builds one).
    /// For testing: right-click this component in Play mode (as host) for "Debug:" options.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [AddComponentMenu("Donka Phi Pisa/Monsters/Wendigo")]
    public class Wendigo : NetworkBehaviour
    {
        public enum State : byte { Starting, Roaming, Stalking, Lurking, Retreating, Angry, Attacking, Cooldown }

        [Header("Moving")]
        [Tooltip("Wandering around (players walk at 3, sprint at 7).")]
        public float wanderSpeed = 4.5f;
        public float stalkSpeed = 3.5f;
        public float retreatSpeed = 7f;
        [Tooltip("How far from where it is it picks wander points (m).")]
        public float roamRadius = 30f;
        [Tooltip("Seconds after the level loads before it starts doing anything.")]
        public float startDelay = 5f;
        [Tooltip("Height of its eyes above its feet (m). Set from the model's height by the Rake builder.")]
        public float eyeHeight = 1.8f;
        [Tooltip("Height of its chest above its feet (m): what players have to look / shine at.")]
        public float chestHeight = 1.1f;

        [Header("Senses")]
        [Tooltip("How far it can see a player in front of it (m).")]
        public float sightRange = 30f;
        [Tooltip("Half-angle of its view cone (degrees).")]
        public float sightAngle = 70f;
        [Tooltip("How far away it hears a sprinting / walking / crouching player (m). Standing still is silent.")]
        public float sprintNoiseRange = 25f, walkNoiseRange = 12f, crouchNoiseRange = 4f;
        [Tooltip("Seconds it remembers where a player was after losing them.")]
        public float memoryTime = 20f;
        [Tooltip("Hears players talking on voice chat from this far at a normal volume, and from Yell Range when they yell (m). 0 = deaf to voices.")]
        public float talkHearRange = 10f, yellHearRange = 25f;

        [Header("Noises (fireworks, thrown cans, TP rolls...)")]
        [Tooltip("Goes to check out loud noises (NoiseEvents) it's within this many times their range of, forgetting who it was after.")]
        public float noiseLureMultiplier = 1.5f;
        [Tooltip("How long it searches around a noise before going back to hunting on its own (s).")]
        public float investigateTime = 14f;
        public float investigateSpeed = 6f;

        [Header("Hunting")]
        [Tooltip("Seconds of wandering before it goes after someone on its own (even if it hasn't seen or heard them).")]
        public float huntAfter = 8f;
        [Tooltip("Only goes after players within this distance when hunting on its own (m).")]
        public float huntRange = 150f;
        [Tooltip("Once it's stalking someone, it always knows where they are (like the Bracken). Off = it has to keep seeing/hearing them.")]
        public bool alwaysKnowsTarget = true;

        [Header("Stalking")]
        [Tooltip("It only starts stalking players within this distance, and if the player it's stalking gets this far " +
                 "away, it gives up on them and goes back to wandering (m).")]
        public float stalkRange = 50f;
        [Tooltip("While stalking someone, switch to another player who comes this much closer to it than its target (m).")]
        public float switchTargetMargin = 3f;
        [Tooltip("Closest it creeps to its target before waiting behind them (m).")]
        public float stalkMinDistance = 5f;
        [Tooltip("How far back it stays when it first starts stalking (m).")]
        public float stalkMaxDistance = 20f;
        [Tooltip("Seconds between picking a new, closer spot while stalking.")]
        public float repositionEvery = 4f;

        [Header("Flashlights and being looked at")]
        [Tooltip("Anyone shining a lit flashlight on it within this distance scares it off (m).")]
        public float flashlightScareRange = 25f;
        [Tooltip("How close to the middle of a player's view (= the beam) it has to be to count as lit up (degrees).")]
        public float flashlightBeamAngle = 22f;
        [Tooltip("How close to the centre of a player's view it has to be to count as stared at (degrees).")]
        public float playerViewAngle = 18f;
        [Tooltip("Someone has to keep their eyes on it this long (s) before it reacts, so a quick glance doesn't count.")]
        public float noticeTime = 0.4f;
        [Tooltip("Seconds of one close, centred flashlight beam it takes before it flinches and backs off (while wandering / stalking). " +
                 "A far beam, a beam on only part of it, or a dying battery counts for less; two lights count double.")]
        public float lightToScare = 0.6f;
        [Tooltip("The same, while it's chasing someone: you have to turn and hold the light on it to break the chase.")]
        public float lightToBreakChase = 1.6f;
        [Tooltip("How fast the light meter drains when nothing's on it (seconds of light lost per second).")]
        public float lightMeterDrain = 0.5f;
        [Tooltip("Each time the light drives it off, it takes this much longer next time (0.5 = +50%), up to Light Tolerance Max times as long.")]
        public float lightToleranceGain = 0.5f;
        public float lightToleranceMax = 3f;
        [Tooltip("After this long (s) without being driven off by light, it's back to its normal tolerance.")]
        public float lightToleranceReset = 60f;
        [Tooltip("When the light gets to it, it stands and screeches this long (s) before running off.")]
        public float lightFlinchTime = 0.3f;
        [Tooltip("When scared off, it keeps running until it's at least this far from whoever scared it (m).")]
        public float retreatToDistance = 35f;
        [Tooltip("After running away: if its target is this far away (m), it gives up on them and wanders instead.")]
        public float giveUpDistance = 50f;
        [Tooltip("Count terrain tree trunks as blocking sight (most tree prefabs have no collider).")]
        public bool treesBlockSight = true;

        [Header("Chasing")]
        [Tooltip("If a player stares at it this close or closer without a flashlight on it, it chases them (m).")]
        public float chaseIfSeenWithin = 15f;
        [Tooltip("Before a chase it stands still this long (s), facing them: the Rake screeches here. A warning to run. 0 = straight away.")]
        public float chaseWindup = 0f;
        [Tooltip("Speed for the first part of a chase: the lunge. Players sprint at 7.")]
        public float chaseBurstSpeed = 9.5f;
        [Tooltip("How long the lunge lasts (s) before it slows down.")]
        public float chaseBurstTime = 2.5f;
        [Tooltip("Speed for the rest of the chase. Below sprint speed so a sprinting player can get away.")]
        public float chaseCruiseSpeed = 5f;
        [Tooltip("This close to the player = it can hit them (m).")]
        public float catchDistance = 1.5f;
        [Tooltip("Health taken per hit (players have 100).")]
        public int damagePerHit = 35;
        [Tooltip("After a hit it stops for this long (s) before chasing again, giving the player a head start.")]
        public float hitRecovery = 1f;
        [Tooltip("Gives up the chase after this many seconds, or if the player gets this far away (m).")]
        public float giveUpChaseAfter = 15f, loseChaseDistance = 35f;
        [Header("Cooldown (after a chase or a kill)")]
        [Tooltip("Seconds before it stalks anyone again.")]
        public float cooldownLength = 12f;
        [Tooltip("During cooldown it keeps away from every player within this distance (m), so nobody runs into it.")]
        public float cooldownAvoidRadius = 35f;
        [Tooltip("How fast it moves away from players during cooldown.")]
        public float cooldownFleeSpeed = 6f;

        [Header("First encounter (RakeSpawner starts it once per run)")]
        [Tooltip("It notices being seen by the player it's showing itself to from this far (m)...")]
        public float debutNoticeRange = 40f;
        [Tooltip("...when it's this close to the middle of their view (degrees), or their flashlight is on it...")]
        public float debutViewAngle = 25f;
        [Tooltip("...for this long (s).")]
        public float debutNoticeTime = 0.3f;
        [Tooltip("Once seen, it stares back this long (s) before bolting into the woods.")]
        public float debutStareBack = 1.0f;
        [Tooltip("If they never turn around, it slips away after this long (s).")]
        public float debutTimeout = 30f;
        [Tooltip("If they walk up this close without looking at it, it bolts (m).")]
        public float debutTooClose = 6f;
        [Tooltip("After the first encounter it won't go hunting on its own for this long (s); it still stalks anyone it sees or hears.")]
        public float debutQuietTime = 40f;

        [Header("Pauses")]
        [Tooltip("Chance (0..1) it stops to look around each time it reaches a wander point.")]
        [Range(0f, 1f)] public float wanderPauseChance = 0.6f;
        [Tooltip("How long a look-around stop lasts while wandering (s, random between x and y).")]
        public Vector2 wanderPause = new Vector2(1.5f, 4f);
        [Tooltip("How long it waits at each hiding spot while stalking, watching its target (s, random between x and y).")]
        public Vector2 stalkPause = new Vector2(1f, 3f);

        [Header("Debug: switched on/off in game from the debug menu (` key). These fields aren't used any more.")]
        public bool showDebug = true;
        [Tooltip("Tint the placeholder body by state (blue wandering, yellow stalking, orange waiting behind you, " +
                 "pink running away, red chasing, grey cooldown). Turn off once it has a real model.")]
        public bool colorByState = true;
        [Tooltip("Debug compass in the top-right of every player's screen: the dot shows which way the Wendigo is " +
                 "(up = the way you're facing) and the circle's colour shows its state.")]
        public bool showCompass = true;

        [SyncVar] public State state;
        /// <summary>netId of the player it's stalking or chasing (0 = nobody). For the debug menu.</summary>
        [SyncVar] public uint targetNetId;
        [SyncVar, HideInInspector] public string debugInfo;
        /// <summary>Goes up by one every time it hits someone (the model plays its attack: RakeAnimation).</summary>
        [SyncVar, HideInInspector] public int hitCount;
        /// <summary>NetworkTime until which it's stopped to look around (the model plays its search animation).</summary>
        [SyncVar, HideInInspector] public double searchingUntil;
        /// <summary>Goes up by one every time a flashlight drives it off (the model flinches and screeches: RakeAnimation).</summary>
        [SyncVar, HideInInspector] public int lightScareCount;
        /// <summary>netId of the player it's showing itself to in its first encounter (0 = not doing that). It stands
        /// tall and stares (RakeAnimation), and that player hears it lurking.</summary>
        [SyncVar, HideInInspector] public uint debutNetId;

        private struct Knowledge { public Vector3 position; public float time; }

        private NavMeshAgent _agent;
        private bool _ready;
        private float _stateTime, _nextThink, _startAt, _nextReposition, _roamingSince;
        private float _pauseUntil, _scanYaw;
        private bool _scanning, _justPaused;
        private bool Paused => Time.time < _pauseUntil;
        private bool _frozen;
        private const float ThinkInterval = 0.2f;

        private PlayerHazing _target;
        private PlayerHazing _spotter;     // stared at it (no flashlight) up close for at least noticeTime -> chase
        private PlayerHazing _looker;      // staring at it right now
        private float _lookedAtFor;
        private PlayerHazing _flashSpotter; // filled its light meter this think -> flinch and back off
        private PlayerHazing _flasher;      // lighting it up most right now
        private float _lightMeter;          // seconds of (full-strength) light it's taken
        private float _lightTolerance = 1f; // grows each time it's driven off, so it gets bolder
        private float _lastLightScare = -100f;
        private PlayerHazing _retreatFrom;
        private readonly Dictionary<PlayerHazing, PlayerFlashlight> _flashlights = new Dictionary<PlayerHazing, PlayerFlashlight>();
        private readonly Dictionary<PlayerHazing, Knowledge> _known = new Dictionary<PlayerHazing, Knowledge>();

        private Vector3 Eye => transform.position + Vector3.up * eyeHeight;
        private Vector3 Head => transform.position + Vector3.up * eyeHeight;
        private Vector3 Chest => transform.position + Vector3.up * chestHeight;

        private float _investigateUntil;
        private bool Investigating => Time.time < _investigateUntil;

        // first encounter
        private PlayerHazing _debutPlayer;
        private float _debutSeenFor, _debutEndAt, _quietUntil;
        private bool _debutSeen;

        /// <summary>
        /// Can it go after this player? Not if they're dead, stuck in a frat brother's jump scare / hazing minigame
        /// (they can't move), or already inside the Pledge Van that came to pick the team up.
        /// </summary>
        private bool Targetable(PlayerHazing p)
        {
            if (p == null || !p.IsAlive || p.state != HazeState.None || p.debugHidden) return false;
            foreach (DonkaPhiPisa.Props.PledgeVan van in _vans)
                if (van != null && van.arrived && van.InZone(p.transform.position + Vector3.up * 0.9f)) return false;
            return true;
        }

        private DonkaPhiPisa.Props.PledgeVan[] _vans = new DonkaPhiPisa.Props.PledgeVan[0];
        private float _nextVanLookup;

        private void RefreshVans()
        {
            if (Time.time < _nextVanLookup) return;
            _nextVanLookup = Time.time + 2f;
            _vans = FindObjectsByType<DonkaPhiPisa.Props.PledgeVan>(FindObjectsSortMode.None);
        }

        /// <summary>Every game: switches the NavMeshAgent off (the server turns it on) and adds its monster footsteps.</summary>
        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.enabled = false; // only the server walks it around
            // its footsteps, on every game: soft creeping when it stalks, stomps when it chases or flees
            if (!TryGetComponent(out Sound.WalkerFootsteps steps)) steps = gameObject.AddComponent<Sound.WalkerFootsteps>();
            steps.monster = true;
            steps.stride = 1.1f;
            steps.runSpeed = chaseCruiseSpeed;
            steps.volume = 1f;
            steps.hearRange = 35f;
        }

        /// <summary>
        /// Server: makes sure there's a NavMesh, puts it on walkable ground, starts it rising (Starting) and listens for
        /// noises. If there's no NavMesh or ground nearby it never becomes ready and does nothing.
        /// </summary>
        public override void OnStartServer()
        {
            if (!RuntimeNavMesh.Ensure())
            {
                Debug.LogError("[Wendigo] Couldn't build a NavMesh, so it can't move. Does the level have colliders?", this);
                return;
            }
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas) &&
                !NavMesh.SamplePosition(transform.position, out hit, 100f, NavMesh.AllAreas))
            {
                Debug.LogError("[Wendigo] No walkable ground within 100 m. Move it onto the map.", this);
                return;
            }

            _agent.enabled = true;
            _agent.Warp(hit.position);
            _agent.angularSpeed = 540f;
            _agent.acceleration = 20f;
            _agent.stoppingDistance = 0.3f;
            _agent.autoBraking = true;

            _startAt = Time.time + startDelay;
            SetState(State.Starting);
            _ready = true;
            NoiseEvents.ServerHeard -= OnNoise;
            NoiseEvents.ServerHeard += OnNoise;
        }

        public override void OnStopServer() => NoiseEvents.ServerHeard -= OnNoise;

        /// <summary>
        /// Server: a loud noise somewhere (a firework, a thrown can, a TP roll, the rope...). If it's close enough to
        /// hear, it drops whoever it was after and goes to search around the noise. Fireworks from the van shop are
        /// sold as "pulls monsters away": this is what makes that true.
        /// </summary>
        private void OnNoise(Vector3 position, float range, GameObject maker)
        {
            if (!_ready || this == null) return;
            if (state == State.Starting || state == State.Angry || state == State.Attacking ||
                state == State.Retreating || state == State.Cooldown) return;
            if (Vector3.Distance(transform.position, position) > range * noiseLureMultiplier) return;
            if (!NavMesh.SamplePosition(position, out NavMeshHit hit, 6f, NavMesh.AllAreas)) return;

            _target = null;
            _known.Clear();
            StartRoaming();
            _investigateUntil = Time.time + investigateTime;
            _agent.speed = investigateSpeed;
            _agent.SetDestination(hit.position);
        }

        /// <summary>Every player's game: play this piece of the lurk sound now (RakeAnimation listens). start/length in s.</summary>
        public event System.Action<float, float, float> OnLurk;

        /// <summary>Server (RakeAnimation on the host): everyone hears the same lurk piece at the same moment.</summary>
        [Server]
        public void ServerLurk(float start, float length, float pitch) => RpcLurk(start, length, pitch);

        [ClientRpc]
        private void RpcLurk(float start, float length, float pitch) => OnLurk?.Invoke(start, length, pitch);

        /// <summary>
        /// Server: moves it straight to a spot (out of everyone's sight, picked by RakeSpawner) and starts it wandering
        /// there. Used when it has drifted far from every player.
        /// </summary>
        [Server]
        public void ServerWarpTo(Vector3 position)
        {
            if (!_ready || !_agent.enabled) return;
            _agent.Warp(position);
            _target = null;
            _known.Clear();
            _investigateUntil = 0f;
            StartRoaming();
        }

        // ---------------- first encounter ----------------

        /// <summary>
        /// Server (RakeSpawner, once per run): it has just come out behind a player who's off on their own. It stands
        /// there, tall and still, watching them; they hear it lurking (RakeAnimation). If they turn and see it, it stares
        /// back for a moment, then bolts into the woods. If they never look, it slips away after debutTimeout. Either
        /// way it then keeps away (cooldown) and doesn't go hunting on its own for debutQuietTime.
        /// Nothing else it does (chasing, the light meter) happens during this.
        /// </summary>
        [Server]
        public void ServerBeginDebut(PlayerHazing player)
        {
            if (!_ready || player == null) return;
            _debutPlayer = player;
            debutNetId = player.netId;
            _debutSeen = false;
            _debutSeenFor = 0f;
            _debutEndAt = Time.time + Mathf.Max(startDelay, 0f) + debutTimeout; // it rises out of the ground first
            _target = player;
            _known[player] = new Knowledge { position = player.transform.position, time = Time.time };
            if (_agent.isOnNavMesh) _agent.ResetPath();
            Debug.Log($"[Rake] First encounter: showing itself to {player.name}.");
        }

        /// <summary>
        /// Server, every think during the first encounter: waits until the player has seen it long enough (then stares
        /// back a moment), and ends it when time's up, they walk right up to it, or they can't be targeted any more.
        /// </summary>
        private void TickDebut()
        {
            PlayerHazing p = _debutPlayer;
            if (!Targetable(p)) { EndDebut(); return; } // died, got hazed, ...
            if (Time.time < _startAt) return;           // still rising out of the ground

            _known[p] = new Knowledge { position = p.transform.position, time = Time.time }; // to keep facing them
            float d = Vector3.Distance(transform.position, p.transform.position);

            if (!_debutSeen)
            {
                bool seen = d <= debutNoticeRange && (InView(p, debutViewAngle) || LightFrom(p) > 0f);
                _debutSeenFor = seen ? _debutSeenFor + ThinkInterval : 0f;
                if (_debutSeenFor >= debutNoticeTime)
                {
                    _debutSeen = true;
                    _debutEndAt = Time.time + debutStareBack; // stares back, then goes
                    Debug.Log($"[Rake] {p.name} saw it.");
                }
                else if (d <= debutTooClose) { EndDebut(); return; } // walked right up to it: it bolts
            }
            if (Time.time >= _debutEndAt) EndDebut();
        }

        private void EndDebut()
        {
            _debutPlayer = null;
            debutNetId = 0;
            _quietUntil = Time.time + debutQuietTime;
            StartCooldown(); // runs off, away from everyone, then wanders
        }

        // =====================================================================
        // Server brain
        // =====================================================================

        /// <summary>
        /// Every game: the debug colour. Server: handles the debug Freeze, syncs who it's hunting, runs Think a few
        /// times a second, and turns it to face its target while it stands still.
        /// </summary>
        private void Update()
        {
            UpdateDebugColor(); // every player's game (state is synced)
            if (!isServer || !_ready) return;

            // debug menu: Freeze (the host's checkbox, since the host runs the AI)
            if (Frozen || NPCFreeze.All)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                _frozen = true;
                return;
            }
            if (_frozen)
            {
                _frozen = false;
                if (_agent.isOnNavMesh) _agent.isStopped = false;
            }

            bool hunting = state == State.Stalking || state == State.Lurking || state == State.Angry || state == State.Retreating;
            uint id = hunting && _target != null ? _target.netId : 0u;
            if (targetNetId != id) targetNetId = id;

            _stateTime += Time.deltaTime;
            if (Time.time >= _nextThink)
            {
                _nextThink = Time.time + ThinkInterval;
                Think();
                debugInfo = DebugText();
            }
            if (Paused)
            {
                if (_scanning) Scan(Time.deltaTime); else FaceTarget(Time.deltaTime);
            }
            else
            {
                bool watching = state == State.Lurking || _debutPlayer != null; // turns to watch them, standing still
                if (_agent.enabled) _agent.updateRotation = !watching; // back to facing where it walks
                if (watching) FaceTarget(Time.deltaTime);
            }
        }

        /// <summary>
        /// Server, every ThinkInterval: updates what it sees and hears, then runs the current state (roam, stalk, lurk,
        /// chase, retreat, cooldown), switching states as players spot it, light it up or get away.
        /// </summary>
        private void Think()
        {
            RefreshVans();
            UpdateSenses();
            if (_debutPlayer != null) { TickDebut(); return; } // showing itself to someone for the first time

            switch (state)
            {
                case State.Starting:
                    if (Time.time >= _startAt) StartRoaming();
                    break;

                case State.Roaming:
                    if (_flashSpotter != null) { Retreat(_flashSpotter); break; }
                    // checking out a noise: only someone it actually sees or hears there pulls it off the search
                    if (PickTarget() || (!Investigating && Time.time >= _quietUntil && Time.time - _roamingSince >= huntAfter && HuntSomeone()))
                    {
                        _investigateUntil = 0f;
                        StartStalking();
                        break;
                    }
                    if (Paused) break;
                    if (Investigating)
                    {
                        // got to where the noise was: look around there until the search runs out
                        if (Arrived()) StartPause(wanderPause, true);
                        break;
                    }
                    _agent.speed = wanderSpeed;
                    if (Arrived() || _stateTime > 15f)
                    {
                        // sometimes stop and look around before heading off again
                        if (!_justPaused && Random.value < wanderPauseChance) { StartPause(wanderPause, true); _justPaused = true; }
                        else { _justPaused = false; RoamSomewhere(); }
                    }
                    break;

                case State.Stalking:
                case State.Lurking:
                    if (_flashSpotter != null) { Retreat(_flashSpotter); break; } // a light on it: run
                    if (_spotter != null) { StartChase(_spotter); break; }        // stared at up close in the dark: chase
                    if (!KnowsWhere(_target, out Vector3 targetPos)) { _target = null; StartRoaming(); break; }

                    float d = Vector3.Distance(transform.position, targetPos);
                    if (d >= stalkRange) { Forget(_target); StartRoaming(); break; } // they got away
                    if (SwitchToCloserPlayer(d)) break;
                    if (d <= stalkMinDistance + 0.5f)
                    {
                        // close enough: wait behind them (the attack goes here later)
                        if (state != State.Lurking) { _agent.ResetPath(); SetState(State.Lurking); }
                    }
                    else if (Paused) { }
                    else if (state == State.Stalking && Arrived() && !_justPaused)
                    {
                        // reached a hiding spot: wait there a moment, watching them, before creeping closer
                        StartPause(stalkPause, false);
                        _justPaused = true;
                    }
                    else if (state == State.Lurking || Arrived() || Time.time >= _nextReposition)
                    {
                        _justPaused = false;
                        CreepCloser(targetPos, d);
                    }
                    break;

                case State.Retreating:
                    TickRetreat();
                    break;

                case State.Angry:
                    if (_flashSpotter != null) { Retreat(_flashSpotter); break; } // held a light on it long enough: chase broken
                    TickChase();
                    break;

                case State.Attacking:
                    break; // not used: hits happen during the chase (Hit())

                case State.Cooldown:
                    TickCooldown();
                    break;
            }
        }

        // ---------------- senses ----------------

        /// <summary>
        /// Server: remembers where it last saw or heard (footsteps, voice chat) each player, updates the light meter, and
        /// sets _spotter once the nearest player staring at it in the dark has done so for noticeTime.
        /// </summary>
        private void UpdateSenses()
        {
            PlayerHazing looker = null;
            float closestSpotter = float.MaxValue;

            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (!Targetable(p)) continue;
                Vector3 pos = p.transform.position;
                float d = Vector3.Distance(transform.position, pos);

                bool sees = d <= sightRange
                            && NPCVision.FlatAngle(transform.forward, pos - transform.position) <= sightAngle
                            && CanSee(Eye, p.EyePosition);
                bool hears = d <= NoiseRange(p.ServerSpeed) || d <= VoiceRange(p);
                if (sees || hears) _known[p] = new Knowledge { position = pos, time = Time.time };

                bool canBeSpotted = state != State.Starting && state != State.Angry && state != State.Attacking &&
                                    state != State.Cooldown && state != State.Retreating;
                if (!canBeSpotted) continue;

                // someone with a light on it isn't "staring at it in the dark"
                if (d <= chaseIfSeenWithin && d < closestSpotter && LightFrom(p) <= 0f && PlayerSeesMe(p))
                {
                    closestSpotter = d;
                    looker = p;
                }
            }

            // locked on: it always knows where its target is while stalking them
            if (alwaysKnowsTarget && Targetable(_target) &&
                (state == State.Stalking || state == State.Lurking || state == State.Retreating))
                _known[_target] = new Knowledge { position = _target.transform.position, time = Time.time };

            UpdateLightMeter();

            _lookedAtFor = looker != null && looker == _looker ? _lookedAtFor + ThinkInterval : (looker != null ? ThinkInterval : 0f);
            _looker = looker;
            _spotter = _looker != null && _lookedAtFor >= noticeTime ? _looker : null;
        }

        private float NoiseRange(float speed)
        {
            if (speed >= 4f) return sprintNoiseRange;   // sprinting
            if (speed >= 1.4f) return walkNoiseRange;   // walking
            if (speed >= 0.3f) return crouchNoiseRange; // crouch-walking
            return 0f;                                  // standing still = silent
        }

        /// <summary>How far away it can hear this player on voice chat right now (0 = they're quiet). Like the frat brother.</summary>
        private float VoiceRange(PlayerHazing p)
        {
            if (talkHearRange <= 0f) return 0f;
            if (!_voices.TryGetValue(p, out DonkaPhiPisa.Voice.PlayerVoice voice))
            {
                voice = p.GetComponentInParent<DonkaPhiPisa.Voice.PlayerVoice>();
                if (voice == null) voice = p.GetComponentInChildren<DonkaPhiPisa.Voice.PlayerVoice>();
                _voices[p] = voice;
            }
            if (voice == null || !voice.ServerIsTalking) return 0f;
            return Mathf.Lerp(talkHearRange, yellHearRange, voice.ServerLoudness);
        }

        private readonly Dictionary<PlayerHazing, DonkaPhiPisa.Voice.PlayerVoice> _voices =
            new Dictionary<PlayerHazing, DonkaPhiPisa.Voice.PlayerVoice>();

        /// <summary>Is this player looking right at it with nothing in the way?</summary>
        private bool PlayerSeesMe(PlayerHazing p) => InView(p, playerViewAngle);

        // ---------------- the light meter ----------------

        /// <summary>
        /// Server, every think: fills the light meter from every flashlight on it (closer, more of its body in the beam
        /// and more lights = faster), drains it slowly when nothing's on it, and once it's full sets _flashSpotter to
        /// whoever lit it most, which makes it flinch and back off. Full takes lightToScare seconds of one close,
        /// centred beam (lightToBreakChase while chasing), times its tolerance, which grows each time it's driven off.
        /// </summary>
        private void UpdateLightMeter()
        {
            _flashSpotter = null;

            // it gets used to the light, then forgets it again
            if (_lightTolerance > 1f && Time.time - _lastLightScare > lightToleranceReset) _lightTolerance = 1f;

            bool lightWorks = state != State.Starting && state != State.Retreating && state != State.Cooldown;
            float lit = 0f, best = 0f;
            PlayerHazing brightest = null;
            if (lightWorks)
            {
                foreach (PlayerHazing p in PlayerHazing.NPCTargets)
                {
                    if (p == null || !p.IsAlive) continue;
                    float amount = LightFrom(p);
                    lit += amount;
                    if (amount > best) { best = amount; brightest = p; }
                }
            }

            if (lit > 0f) _lightMeter += lit * ThinkInterval;
            else _lightMeter = Mathf.Max(0f, _lightMeter - ThinkInterval * lightMeterDrain);
            _flasher = brightest; // for the debug text

            float needed = (state == State.Angry ? lightToBreakChase : lightToScare) * _lightTolerance;
            if (brightest != null && _lightMeter >= needed)
            {
                _flashSpotter = brightest;
                _lightMeter = 0f;
                _lastLightScare = Time.time;
                _lightTolerance = Mathf.Min(lightToleranceMax, _lightTolerance * (1f + lightToleranceGain));
            }
        }

        /// <summary>
        /// How strongly this player's flashlight is on it right now (0 = not at all, 1 = a centred beam from close by).
        /// Uses where the beam really points (up/down too) and its real cone, checks its head, chest and legs separately
        /// (the more of it is lit, the more it counts) and fades with distance. Walls, hills and tree trunks block it.
        /// </summary>
        private float LightFrom(PlayerHazing p)
        {
            if (!_flashlights.TryGetValue(p, out PlayerFlashlight light) || light == null)
            {
                light = p.GetComponent<PlayerFlashlight>();
                if (light == null) light = p.GetComponentInChildren<PlayerFlashlight>();
                _flashlights[p] = light;
            }
            if (light == null || !light.isOn || light.IsDead || light.charge <= 0f) return 0f;

            Vector3 eye = light.Eyes != null ? light.Eyes.position : p.EyePosition;
            float distance = Vector3.Distance(eye, Chest);
            if (distance > Mathf.Min(flashlightScareRange, light.range)) return 0f;

            Vector3 aim = light.Aim * Vector3.forward;
            float halfCone = Mathf.Max(flashlightBeamAngle, light.spotAngle * 0.5f);
            Vector3 legs = transform.position + Vector3.up * (chestHeight * 0.4f);
            int litParts = 0;
            if (Vector3.Angle(aim, Head - eye) <= halfCone && CanSee(eye, Head)) litParts++;
            if (Vector3.Angle(aim, Chest - eye) <= halfCone && CanSee(eye, Chest)) litParts++;
            if (Vector3.Angle(aim, legs - eye) <= halfCone && CanSee(eye, legs)) litParts++;
            if (litParts == 0) return 0f;

            float coverage = litParts / 3f;
            float closeness = Mathf.Lerp(1f, 0.35f, distance / flashlightScareRange); // far beams are weak
            float battery = light.charge < 0.15f ? 0.5f : 1f;                        // a dying, flickering battery
            return coverage * closeness * battery;
        }

        private bool InView(PlayerHazing p, float angle)
        {
            Vector3 eye = p.EyePosition;
            if (NPCVision.FlatAngle(p.transform.forward, Chest - eye) > angle) return false;
            return CanSee(eye, Head) || CanSee(eye, Chest);
        }

        /// <summary>Nothing solid in the way: level colliders (walls, rocks, hills) and, optionally, tree trunks.</summary>
        private bool CanSee(Vector3 from, Vector3 to) =>
            NPCVision.Clear(from, to) && !(treesBlockSight && TreeOcclusion.Blocks(from, to));

        /// <summary>Where it last saw or heard this player, if they're still targetable and that was within memoryTime.</summary>
        private bool KnowsWhere(PlayerHazing p, out Vector3 position)
        {
            position = default;
            if (!Targetable(p) || !_known.TryGetValue(p, out Knowledge k)) return false;
            if (Time.time - k.time > memoryTime) return false;
            position = k.position;
            return true;
        }

        /// <summary>Keeps its current target if it still knows where they are, else the closest player it knows about.</summary>
        private bool PickTarget()
        {
            if (KnowsWhere(_target, out _)) return true;
            _target = null;
            float best = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (!KnowsWhere(p, out Vector3 pos)) continue;
                float d = Vector3.Distance(transform.position, pos);
                if (d < stalkRange && d < best) { best = d; _target = p; }
            }
            return _target != null;
        }

        /// <summary>Picks the closest living player within huntRange to go after, without having seen or heard them.</summary>
        private bool HuntSomeone()
        {
            PlayerHazing best = null;
            float bestD = Mathf.Min(huntRange, stalkRange); // don't go after someone it'd give up on straight away
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (!Targetable(p)) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (d <= bestD) { bestD = d; best = p; }
            }
            if (best == null) return false;
            _target = best;
            _known[best] = new Knowledge { position = best.transform.position, time = Time.time };
            return true;
        }

        // ---------------- actions ----------------

        /// <summary>Drops a player completely (no target, no memory of where they were), so it doesn't pick them straight back up.</summary>
        private void Forget(PlayerHazing p)
        {
            if (p != null) _known.Remove(p);
            if (_target == p) _target = null;
        }

        /// <summary>While stalking: if another player is clearly closer than its target (and within stalkRange), stalk them instead.</summary>
        private bool SwitchToCloserPlayer(float targetDistance)
        {
            PlayerHazing closest = null;
            float best = Mathf.Min(stalkRange, targetDistance - switchTargetMargin);
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (!Targetable(p) || p == _target) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (d < best) { best = d; closest = p; }
            }
            if (closest == null) return false;
            _target = closest;
            _known[closest] = new Knowledge { position = closest.transform.position, time = Time.time };
            StartStalking();
            return true;
        }

        /// <summary>Goes back to wandering at wanderSpeed, heading for a random spot nearby.</summary>
        private void StartRoaming()
        {
            _roamingSince = Time.time;
            SetState(State.Roaming);
            ClearPause();
            _agent.speed = wanderSpeed;
            RoamSomewhere();
        }

        /// <summary>
        /// Walks to a random walkable spot within roamRadius, optionally one at least <paramref name="avoidPlayersWithin"/> m
        /// from every player. Keeps its old path if 10 tries find nothing.
        /// </summary>
        private void RoamSomewhere(float avoidPlayersWithin = 0f)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 r = Random.insideUnitCircle * roamRadius;
                Vector3 p = transform.position + new Vector3(r.x, 0f, r.y);
                if (avoidPlayersWithin > 0f && NearestPlayerDistance(p) < avoidPlayersWithin) continue;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                {
                    _agent.SetDestination(hit.position);
                    _stateTime = 0f;
                    return;
                }
            }
        }

        private void StartStalking()
        {
            SetState(State.Stalking);
            ClearPause();
            _agent.speed = stalkSpeed;
            _nextReposition = 0f; // pick a spot straight away
        }

        /// <summary>Moves to a spot the target can't see, a bit closer than now.</summary>
        private void CreepCloser(Vector3 targetPos, float currentDistance)
        {
            if (state != State.Stalking) SetState(State.Stalking);
            _agent.speed = stalkSpeed;
            _nextReposition = Time.time + repositionEvery;

            float max = Mathf.Clamp(currentDistance * 0.75f, stalkMinDistance + 1f, stalkMaxDistance);
            if (HidingSpotFinder.TryFind(transform.position, targetPos, stalkMinDistance, max, null, 0f, out Vector3 spot) ||
                HidingSpotFinder.TryFind(transform.position, targetPos, stalkMinDistance, max, null, 0f, out spot, 28, true))
            {
                _agent.SetDestination(spot);
                return;
            }
            // nowhere hidden: a point behind them
            Vector3 back = -_target.transform.forward;
            back.y = 0f;
            Vector3 behind = targetPos + back.normalized * stalkMinDistance;
            if (NavMesh.SamplePosition(behind, out NavMeshHit hit, 3f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
        }

        /// <summary>
        /// Server: a firework burst near it (FireworkLauncher): the flash and bang send it running, like a flashlight
        /// does, away from whoever fired (or from the burst, if nobody did). Whatever it was doing, even mid-attack.
        /// </summary>
        [Server]
        public void ServerScare(Vector3 burst, PlayerHazing shooter)
        {
            if (!_ready || state == State.Starting) return;
            if (shooter != null) { Retreat(shooter); return; }
            _retreatFrom = null;
            SetState(State.Retreating);
            ClearPause();
            _agent.speed = retreatSpeed;
            RunFrom(burst);
        }

        /// <summary>Scared off: run until it's at least retreatToDistance from whoever scared it.</summary>
        private void Retreat(PlayerHazing scarer)
        {
            _retreatFrom = scarer;
            _investigateUntil = 0f;
            SetState(State.Retreating);
            ClearPause();
            _agent.speed = retreatSpeed;
            _agent.stoppingDistance = 0.3f; // a chase sets it to 0
            lightScareCount++;              // every game: it flinches and screeches (RakeAnimation)
            // stands there screeching in the light for a moment, so you can see it worked, then runs (TickRetreat)
            if (lightFlinchTime > 0f) StartPause(new Vector2(lightFlinchTime, lightFlinchTime), false);
            else RunFrom(scarer.transform.position);
        }

        /// <summary>Picks somewhere retreatToDistance..+10 m from that point, hidden if possible, away from it otherwise.</summary>
        private void RunFrom(Vector3 from)
        {
            float min = retreatToDistance + 1f, max = retreatToDistance + 10f;
            if (HidingSpotFinder.TryFind(transform.position, from, min, max, from, min, out Vector3 spot) ||
                HidingSpotFinder.TryFind(transform.position, from, min, max, from, min, out spot, 28, true))
            {
                _agent.SetDestination(spot);
                return;
            }
            Vector3 away = transform.position - from;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = transform.forward;
            foreach (float angle in new[] { 0f, 35f, -35f, 70f, -70f })
            {
                Vector3 p = from + Quaternion.Euler(0f, angle, 0f) * away.normalized * max;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 6f, NavMesh.AllAreas)) { _agent.SetDestination(hit.position); return; }
            }
        }

        /// <summary>
        /// Retreating: once it's far enough from whoever scared it (or after 20 s), goes back to stalking its target, or
        /// forgets them and wanders if they're past giveUpDistance. Keeps running if they followed.
        /// </summary>
        private void TickRetreat()
        {
            if (Paused) return; // still flinching in the light
            Vector3 from = _retreatFrom != null ? _retreatFrom.transform.position : transform.position;
            bool farEnough = Vector3.Distance(transform.position, from) >= retreatToDistance;

            if (farEnough || _stateTime > 20f)
            {
                // its target ran off far enough: forget them and wander. Otherwise back to stalking.
                if (!Targetable(_target) ||
                    Vector3.Distance(transform.position, _target.transform.position) >= giveUpDistance)
                {
                    Forget(_target);
                    StartRoaming();
                }
                else StartStalking();
                return;
            }
            if (Arrived()) RunFrom(from); // got there but they followed: keep going
        }

        // ---------------- chasing ----------------

        /// <summary>Gets Angry at this player: stands and screeches at them for chaseWindup (if set), then charges.</summary>
        private void StartChase(PlayerHazing player)
        {
            _target = player;
            _known[player] = new Knowledge { position = player.transform.position, time = Time.time }; // to face them
            _investigateUntil = 0f;
            SetState(State.Angry);
            ClearPause();
            _agent.speed = chaseBurstSpeed;
            _agent.stoppingDistance = 0f;
            if (chaseWindup > 0f) StartPause(new Vector2(chaseWindup, chaseWindup), false); // screech first, facing them
            else _agent.SetDestination(player.transform.position);
        }

        /// <summary>
        /// Chasing: runs at the target (a fast lunge, then cruising speed) and hits them when close enough. Gives up into
        /// cooldown when they can't be targeted, get too far away, or the chase runs too long.
        /// </summary>
        private void TickChase()
        {
            if (!Targetable(_target)) { StartCooldown(); return; } // dead, being hazed, or safe in the van
            if (Paused) return; // screeching before the lunge, or recovering after a hit

            Vector3 pos = _target.transform.position;
            _known[_target] = new Knowledge { position = pos, time = Time.time }; // it's locked on, it always knows
            float d = Vector3.Distance(transform.position, pos);

            if (d <= catchDistance) { Hit(_target); return; }
            if (_stateTime >= giveUpChaseAfter + chaseWindup || d > loseChaseDistance) { StartCooldown(); return; }
            _agent.speed = _stateTime < chaseWindup + chaseBurstTime ? chaseBurstSpeed : chaseCruiseSpeed; // lunge, then slow down
            _agent.SetDestination(pos);
        }

        /// <summary>Hits the player, then stands still for hitRecovery (watching them) before chasing again.</summary>
        private void Hit(PlayerHazing player)
        {
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null) health = player.GetComponentInParent<PlayerHealth>();
            if (health == null) health = player.GetComponentInChildren<PlayerHealth>();
            if (health == null)
            {
                Debug.LogWarning("[Wendigo] Caught a player with no PlayerHealth.", player);
                StartCooldown();
                return;
            }

            health.TakeDamage(damagePerHit, "rake");
            hitCount++; // every game plays the attack (RakeAnimation)
            if (health.isDead) { StartCooldown(); return; } // that was the last hit

            StartPause(new Vector2(hitRecovery, hitRecovery), false); // stays Angry, faces them while it recovers
        }

        /// <summary>After a chase or a kill: walk away and keep away from everyone for cooldownLength seconds.</summary>
        private void StartCooldown()
        {
            _target = null;
            _known.Clear();
            SetState(State.Cooldown);
            ClearPause();
            _agent.stoppingDistance = 0.3f;
            _nextCooldownMove = 0f;
            TickCooldown();
        }

        private float _nextCooldownMove;

        /// <summary>Cooldown: keep away from every nearby player; once none are close, wander (avoiding them).</summary>
        private void TickCooldown()
        {
            if (_stateTime >= cooldownLength) { StartRoaming(); return; }

            // push away from everyone nearby, closer players pushing harder
            Vector3 push = Vector3.zero;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive) continue;
                Vector3 away = transform.position - p.transform.position;
                away.y = 0f;
                float d = away.magnitude;
                if (d > cooldownAvoidRadius || d < 0.01f) continue;
                push += away / (d * d);
            }

            if (push.sqrMagnitude > 0f)
            {
                _agent.speed = cooldownFleeSpeed;
                if (Time.time < _nextCooldownMove && !Arrived()) return;
                _nextCooldownMove = Time.time + 1f;

                // straight away if possible, otherwise angled off to the side (around trees/cliffs)
                Vector3 dir = push.normalized;
                foreach (float angle in new[] { 0f, 35f, -35f, 70f, -70f, 105f, -105f })
                {
                    Vector3 p = transform.position + Quaternion.Euler(0f, angle, 0f) * dir * 15f;
                    if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas) &&
                        NearestPlayerDistance(hit.position) > NearestPlayerDistance(transform.position))
                    {
                        _agent.SetDestination(hit.position);
                        return;
                    }
                }
                return;
            }

            // nobody close: wander, but not towards anyone
            _agent.speed = wanderSpeed;
            if (Arrived()) RoamSomewhere(cooldownAvoidRadius);
        }

        /// <summary>How far the nearest living player is from <paramref name="point"/> (float.MaxValue if nobody's alive).</summary>
        private static float NearestPlayerDistance(Vector3 point)
        {
            float best = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive) continue;
                best = Mathf.Min(best, Vector3.Distance(point, p.transform.position));
            }
            return best;
        }

        // ---------------- helpers ----------------

        private void SetState(State next)
        {
            state = next;
            _stateTime = 0f;
            // faces where it walks, except while lurking (then it turns to watch its target)
            if (_agent.enabled) _agent.updateRotation = next != State.Lurking;
        }

        /// <summary>Stand still for a random time in range. scan = look around; otherwise watch its target.</summary>
        private void StartPause(Vector2 range, bool scan)
        {
            float seconds = Random.Range(range.x, range.y);
            _pauseUntil = Time.time + seconds;
            _scanning = scan;
            searchingUntil = scan ? NetworkTime.time + seconds : 0;
            _scanYaw = transform.eulerAngles.y + Random.Range(-120f, 120f);
            _agent.ResetPath();
            _agent.updateRotation = false;
        }

        private void ClearPause()
        {
            _pauseUntil = 0f;
            _justPaused = false;
            if (searchingUntil != 0) searchingUntil = 0;
        }

        /// <summary>Looking around: turns slowly to a random direction, then another.</summary>
        private void Scan(float dt)
        {
            Quaternion want = Quaternion.Euler(0f, _scanYaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 90f * dt);
            if (Quaternion.Angle(transform.rotation, want) < 2f) _scanYaw = transform.eulerAngles.y + Random.Range(-120f, 120f);
        }

        private bool Arrived() =>
            _agent.isOnNavMesh && !_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.2f;

        /// <summary>Turns it on the spot towards where it thinks its target is.</summary>
        private void FaceTarget(float dt)
        {
            if (!KnowsWhere(_target, out Vector3 p)) return;
            Vector3 dir = p - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 180f * dt);
        }

        /// <summary>The debug text (synced as debugInfo): its state, target, who's staring at it, and the light meter.</summary>
        private string DebugText()
        {
            string target = KnowsWhere(_target, out Vector3 p)
                ? $"{_target.name} {Vector3.Distance(transform.position, p):0.0}m" : "none";
            string seen = _looker != null ? $"{_looker.name} ({_lookedAtFor:0.0}s)" : "-";
            float needed = (state == State.Angry ? lightToBreakChase : lightToScare) * _lightTolerance;
            string lit = $"{_lightMeter:0.0}/{needed:0.0}s" + (_flasher != null ? $" ({_flasher.name})" : "");
            string st = Paused ? $"{state}, paused" : state.ToString();
            return $"{st} ({_stateTime:0}s)\ntarget: {target}\nstared at by: {seen}\nflashlight on it: {lit}";
        }

        // ---------------- debug colours (placeholder body) ----------------

        private Material _debugMaterial;
        private State _shownState = (State)255;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"); // URP
        private static readonly int ColorId = Shader.PropertyToID("_Color");       // built-in shaders

        /// <summary>
        /// Every game, with the debug menu's "Colour by state" on: swaps its materials for one unlit colour showing its
        /// state (only when the state changes). Off: puts the real materials back.
        /// </summary>
        private void UpdateDebugColor()
        {
            if (!ShowColours)
            {
                RestoreMaterials();
                return;
            }
            if (state == _shownState) return;
            _shownState = state;

            // an UNLIT material, so the colour shows even in the dark forest (a lit one goes nearly black at night)
            if (_debugMaterial == null)
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                if (unlit == null) unlit = Shader.Find("Unlit/Color");
                if (unlit == null) return;
                _debugMaterial = new Material(unlit) { name = "Wendigo Debug Colour" };
                foreach (Renderer r in GetComponentsInChildren<Renderer>())
                {
                    _originalMaterials[r] = r.sharedMaterials;
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = _debugMaterial;
                    r.sharedMaterials = mats;
                }
            }

            Color c = StateColor(state);
            if (_debugMaterial.HasProperty(BaseColor)) _debugMaterial.SetColor(BaseColor, c);
            if (_debugMaterial.HasProperty(ColorId)) _debugMaterial.SetColor(ColorId, c);
        }

        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();

        /// <summary>Debug colours switched off: put the real materials back.</summary>
        private void RestoreMaterials()
        {
            if (_debugMaterial == null) return;
            foreach (KeyValuePair<Renderer, Material[]> pair in _originalMaterials)
                if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            _originalMaterials.Clear();
            Destroy(_debugMaterial);
            _debugMaterial = null;
            _shownState = (State)255;
        }

        private void OnDestroy()
        {
            if (_debugMaterial != null) Destroy(_debugMaterial);
            DebugOptions.RemoveInfo(this);
            Active.Remove(this);
            NoiseEvents.ServerHeard -= OnNoise;
        }

        // ---------------- debug menu readouts (` key) ----------------

        /// <summary>Every Wendigo in this game right now (server and clients).</summary>
        public static readonly List<Wendigo> Active = new List<Wendigo>();

        private const string DebugGroup = "NPCs/Wendigo";
        private static bool ShowCompass => DebugOptions.Get("wendigo.compass", "Compass HUD", false, DebugGroup);
        private static bool ShowLabel => DebugOptions.Get("wendigo.label", "State label above it", false, DebugGroup);
        private static bool ShowColours => DebugOptions.Get("wendigo.colours", "Colour by state", false, DebugGroup);
        private static bool Frozen => DebugOptions.Get("wendigo.freeze", "Freeze it (host only)", false, DebugGroup, ignoreMaster: true);

        /// <summary>
        /// The checkboxes are in the debug menu from the start, greyed out until it has spawned (on the forest maps
        /// RakeSpawner brings it out once the van has driven off: 30 s after that, and never before 45 s into the map).
        /// All off by default, so a normal playtest looks like the real game.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterDebugOptions()
        {
            Active.Clear();
            System.Func<bool> spawned = () => Active.Count > 0;
            const string waiting = "not spawned yet";
            DebugOptions.SetAvailability("wendigo.compass", "Compass HUD", false, DebugGroup, spawned, waiting);
            DebugOptions.SetAvailability("wendigo.label", "State label above it", false, DebugGroup, spawned, waiting);
            DebugOptions.SetAvailability("wendigo.colours", "Colour by state", false, DebugGroup, spawned, waiting);
            DebugOptions.SetAvailability("wendigo.freeze", "Freeze it (host only)", false, DebugGroup, spawned, waiting, ignoreMaster: true);
            // Freeze always starts off: it used to be remembered between runs, so once ticked it stayed on for good
            // (the Wendigo stood still from the moment it spawned, first encounter and all)
            DebugOptions.Set("wendigo.freeze", "Freeze it (host only)", false, DebugGroup);
        }

        public override void OnStartClient()
        {
            if (!Active.Contains(this)) Active.Add(this);
            DebugOptions.AddInfo(this, DebugGroup, () => $"State: {StateLabel(state)}");
            DebugOptions.AddInfo(this, DebugGroup, TargetText);
        }

        public override void OnStopClient()
        {
            Active.Remove(this);
            DebugOptions.RemoveInfo(this);
        }

        /// <summary>The debug menu's "Target:" line: who it's hunting (from the synced targetNetId) and how far away they are.</summary>
        private string TargetText()
        {
            if (targetNetId == 0 || !NetworkClient.spawned.TryGetValue(targetNetId, out NetworkIdentity who) || who == null)
                return "Target: none";
            PlayerHazing body = who.GetComponentInChildren<PlayerHazing>();
            Vector3 at = body != null ? body.transform.position : who.transform.position;
            return $"Target: {PlayerLabel(who)}  ({Vector3.Distance(transform.position, at):0} m away)";
        }

        /// <summary>"you", or "Player N" numbered by join order (like the spectator screen).</summary>
        private static string PlayerLabel(NetworkIdentity who)
        {
            if (who == NetworkClient.localPlayer) return "you";
            var players = new List<NetworkIdentity>();
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers)
                if (p != null && p.netIdentity != null) players.Add(p.netIdentity);
            players.Sort((a, b) => a.netId.CompareTo(b.netId));
            int index = players.IndexOf(who);
            return index >= 0 ? $"Player {index + 1}" : "a player";
        }

        private static Color StateColor(State s)
        {
            switch (s)
            {
                case State.Roaming: return new Color(0.2f, 0.45f, 1f);     // blue
                case State.Stalking: return new Color(1f, 0.9f, 0.15f);    // yellow
                case State.Lurking: return new Color(1f, 0.55f, 0.1f);     // orange (close, waiting behind you)
                case State.Retreating: return new Color(1f, 0.4f, 0.8f);   // pink
                case State.Angry:
                case State.Attacking: return new Color(1f, 0.1f, 0.1f);    // red
                case State.Cooldown: return new Color(0.45f, 0.45f, 0.45f);// grey
                default: return Color.white;                               // starting
            }
        }

        // ---------------- debug compass (every player's own screen) ----------------

        private Transform _localBody;
        private NetworkIdentity _localBodyOwner;

        private void OnGUI()
        {
            if (PauseMenu.IsOpen) return;
            if (ShowLabel) DrawLabel();
            if (ShowCompass) DrawCompass();
        }

        /// <summary>The same info as the Scene view label, floating over it in the Game view.</summary>
        private void DrawLabel()
        {
            string text = "Wendigo: " + StateLabel(state) + (string.IsNullOrEmpty(debugInfo) ? "" : "\n" + debugInfo);
            DebugWaypoint.Draw(transform.position + Vector3.up * 2.6f, text, StateColor(state)); // pinned to the edge when off screen
        }

        /// <summary>
        /// The debug compass in the top right of your screen: a dot in the Wendigo's direction relative to where you're
        /// looking, in its state colour, with its distance and state underneath.
        /// </summary>
        private void DrawCompass()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return;

            // the player's root object stays where it spawned; "Robot" (PlayerHazing) is the part that moves
            if (_localBody == null || _localBodyOwner != me)
            {
                _localBodyOwner = me;
                PlayerHazing body = me.GetComponentInChildren<PlayerHazing>();
                _localBody = body != null ? body.transform : me.transform;
            }
            Transform player = _localBody;
            Transform view = Camera.main != null ? Camera.main.transform : player; // where you're actually looking

            Vector3 toMe = transform.position - player.position;
            float distance = toMe.magnitude;
            Vector3 flatTo = new Vector3(toMe.x, 0f, toMe.z);
            Vector3 facing = new Vector3(view.forward.x, 0f, view.forward.z);
            float angle = flatTo.sqrMagnitude > 0.0001f && facing.sqrMagnitude > 0.0001f
                ? Vector3.SignedAngle(facing, flatTo, Vector3.up) : 0f; // 0 = straight ahead, + = to your right

            float s = HudTheme.Scale;
            float size = 140f * s;
            var circle = new Rect(Screen.width - size - 30f * s, 30f * s, size, size);
            Vector2 centre = circle.center;
            Color colour = StateColor(state);

            // the circle: filled with the state colour, outlined
            HudTheme.Disc(circle, new Color(colour.r, colour.g, colour.b, 0.35f));
            HudTheme.Ring(circle, HudTheme.White);

            // "ahead" tick at the top, and you in the middle
            float tick = 7f * s;
            HudTheme.Disc(new Rect(centre.x - tick / 2f, circle.y + 6f * s, tick, tick), HudTheme.White);
            float you = 10f * s;
            HudTheme.Disc(new Rect(centre.x - you / 2f, centre.y - you / 2f, you, you), HudTheme.White);

            // the Wendigo: a dot on the circle in its direction
            float rad = angle * Mathf.Deg2Rad;
            Vector2 at = centre + new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad)) * (size * 0.36f);
            float dot = 22f * s;
            var dotRect = new Rect(at.x - dot / 2f, at.y - dot / 2f, dot, dot);
            HudTheme.Disc(HudTheme.Grow(dotRect, 2f * s), Color.black);
            HudTheme.Disc(dotRect, colour);

            // distance and state underneath
            float y = circle.yMax + 6f * s;
            HudTheme.Text(new Rect(circle.x - 40f * s, y, size + 80f * s, 26f * s),
                $"Wendigo  {distance:0} m", HudTheme.Body(22f), HudTheme.White);
            HudTheme.Text(new Rect(circle.x - 40f * s, y + 24f * s, size + 80f * s, 26f * s),
                StateLabel(state) + (Paused ? " (paused)" : ""), HudTheme.Body(20f), colour);
        }

        private static string StateLabel(State s)
        {
            switch (s)
            {
                case State.Roaming: return "Wandering";
                case State.Stalking: return "Stalking";
                case State.Lurking: return "Right behind you";
                case State.Retreating: return "Running away";
                case State.Angry:
                case State.Attacking: return "Chasing";
                case State.Cooldown: return "Cooldown";
                default: return "Starting";
            }
        }

        // ---------------- debug (right-click the component in Play mode, as host) ----------------

        [ContextMenu("Debug: Stalk Nearest Player")]
        private void DebugStalkNearest()
        {
            if (!isServer || !_ready) return;
            float best = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (d < best) { best = d; _target = p; }
            }
            if (_target == null) return;
            _known[_target] = new Knowledge { position = _target.transform.position, time = Time.time };
            StartStalking();
        }

        [ContextMenu("Debug: Chase Nearest Player")]
        private void DebugChaseNearest()
        {
            if (!isServer || !_ready) return;
            DebugStalkNearest();
            if (_target != null) StartChase(_target);
        }

        [ContextMenu("Debug: Roam")]
        private void DebugRoam()
        {
            if (!isServer || !_ready) return;
            _target = null;
            StartRoaming();
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!showDebug || string.IsNullOrEmpty(debugInfo)) return;
            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.6f, debugInfo);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.3f);
            Gizmos.DrawWireSphere(transform.position, stalkMinDistance);
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.2f);
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = new Color(1f, 0f, 0f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, chaseIfSeenWithin);
        }
#endif
    }
}
