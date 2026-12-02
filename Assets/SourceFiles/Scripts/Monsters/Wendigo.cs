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
    ///   - Retreating: if anyone shines a flashlight on it (within flashlightScareRange), it runs off until it's
    ///     retreatToDistance from them, then goes back to stalking, or wanders if its target is giveUpDistance away.
    ///   - Angry: if a player stares at it up close in the dark (within chaseIfSeenWithin, flashlight off), it chases them:
    ///     a fast burst for a couple of seconds, then slower, so a sprinting player can still get away.
    ///   - Attacking: catching them hits them (damagePerHit) and it stops for a moment, so they can run; it keeps
    ///     chasing and hitting until it gives up or they die. Then Cooldown: it leaves and won't stalk anyone for a while.
    /// "Looking at it" only counts with a clear view: walls, hills and tree trunks (TreeOcclusion) block it.
    /// Not done yet: an anger meter for being stared at too long.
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

        [Header("Senses")]
        [Tooltip("How far it can see a player in front of it (m).")]
        public float sightRange = 30f;
        [Tooltip("Half-angle of its view cone (degrees).")]
        public float sightAngle = 70f;
        [Tooltip("How far away it hears a sprinting / walking / crouching player (m). Standing still is silent.")]
        public float sprintNoiseRange = 25f, walkNoiseRange = 12f, crouchNoiseRange = 4f;
        [Tooltip("Seconds it remembers where a player was after losing them.")]
        public float memoryTime = 20f;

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
        [Tooltip("Someone has to keep the light / their eyes on it this long (s) before it reacts, so a quick sweep past doesn't count.")]
        public float noticeTime = 0.4f;
        [Tooltip("When scared off, it keeps running until it's at least this far from whoever scared it (m).")]
        public float retreatToDistance = 35f;
        [Tooltip("After running away: if its target is this far away (m), it gives up on them and wanders instead.")]
        public float giveUpDistance = 50f;
        [Tooltip("Count terrain tree trunks as blocking sight (most tree prefabs have no collider).")]
        public bool treesBlockSight = true;

        [Header("Chasing")]
        [Tooltip("If a player stares at it this close or closer without a flashlight on it, it chases them (m).")]
        public float chaseIfSeenWithin = 15f;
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

        [Header("Pauses")]
        [Tooltip("Chance (0..1) it stops to look around each time it reaches a wander point.")]
        [Range(0f, 1f)] public float wanderPauseChance = 0.6f;
        [Tooltip("How long a look-around stop lasts while wandering (s, random between x and y).")]
        public Vector2 wanderPause = new Vector2(1.5f, 4f);
        [Tooltip("How long it waits at each hiding spot while stalking, watching its target (s, random between x and y).")]
        public Vector2 stalkPause = new Vector2(1f, 3f);

        [Header("Debug (in game: press ` for the debug menu to switch these on/off)")]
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
        private PlayerHazing _flashSpotter; // has kept a flashlight on it for at least noticeTime -> run away
        private PlayerHazing _flasher;      // has a flashlight on it right now
        private float _flashedFor;
        private PlayerHazing _retreatFrom;
        private readonly Dictionary<PlayerHazing, PlayerFlashlight> _flashlights = new Dictionary<PlayerHazing, PlayerFlashlight>();
        private readonly Dictionary<PlayerHazing, Knowledge> _known = new Dictionary<PlayerHazing, Knowledge>();

        private Vector3 Eye => transform.position + Vector3.up * 1.8f;
        private Vector3 Head => transform.position + Vector3.up * 1.8f;
        private Vector3 Chest => transform.position + Vector3.up * 1.1f;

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
        }

        // =====================================================================
        // Server brain
        // =====================================================================

        private void Update()
        {
            UpdateDebugColor(); // every player's game (state is synced)
            if (!isServer || !_ready) return;

            // debug menu: Freeze (the host's checkbox, since the host runs the AI)
            if (DebugOptions.Get("wendigo.freeze", "Freeze it (host only)", false, "Wendigo", ignoreMaster: true))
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
                if (showDebug) debugInfo = DebugText();
            }
            if (Paused)
            {
                if (_scanning) Scan(Time.deltaTime); else FaceTarget(Time.deltaTime);
            }
            else
            {
                if (_agent.enabled) _agent.updateRotation = state != State.Lurking; // back to facing where it walks
                if (state == State.Lurking) FaceTarget(Time.deltaTime);
            }
        }

        private void Think()
        {
            UpdateSenses();

            switch (state)
            {
                case State.Starting:
                    if (Time.time >= _startAt) StartRoaming();
                    break;

                case State.Roaming:
                    if (_flashSpotter != null) { Retreat(_flashSpotter); break; }
                    if (PickTarget() || (Time.time - _roamingSince >= huntAfter && HuntSomeone())) { StartStalking(); break; }
                    if (Paused) break;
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

        private void UpdateSenses()
        {
            PlayerHazing looker = null, flasher = null;
            float closestSpotter = float.MaxValue, closestFlasher = float.MaxValue;

            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                Vector3 pos = p.transform.position;
                float d = Vector3.Distance(transform.position, pos);

                bool sees = d <= sightRange
                            && NPCVision.FlatAngle(transform.forward, pos - transform.position) <= sightAngle
                            && CanSee(Eye, p.EyePosition);
                bool hears = d <= NoiseRange(p.ServerSpeed);
                if (sees || hears) _known[p] = new Knowledge { position = pos, time = Time.time };

                bool canBeSpotted = state != State.Starting && state != State.Angry && state != State.Attacking &&
                                    state != State.Cooldown && state != State.Retreating;
                if (!canBeSpotted) continue;

                if (d <= flashlightScareRange && d < closestFlasher && ShiningOnMe(p))
                {
                    closestFlasher = d;
                    flasher = p;
                }
                else if (d <= chaseIfSeenWithin && d < closestSpotter && PlayerSeesMe(p))
                {
                    closestSpotter = d;
                    looker = p;
                }
            }

            // locked on: it always knows where its target is while stalking them
            if (alwaysKnowsTarget && _target != null && _target.IsAlive &&
                (state == State.Stalking || state == State.Lurking || state == State.Retreating))
                _known[_target] = new Knowledge { position = _target.transform.position, time = Time.time };

            // only counts once someone has kept the light / their eyes on it for noticeTime
            _flashedFor = flasher != null && flasher == _flasher ? _flashedFor + ThinkInterval : (flasher != null ? ThinkInterval : 0f);
            _flasher = flasher;
            _flashSpotter = _flasher != null && _flashedFor >= noticeTime ? _flasher : null;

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

        /// <summary>Is this player looking right at it with nothing in the way?</summary>
        private bool PlayerSeesMe(PlayerHazing p) => InView(p, playerViewAngle);

        /// <summary>Is this player's flashlight on (with battery) and pointed at it, with nothing in the way?</summary>
        private bool ShiningOnMe(PlayerHazing p)
        {
            if (!_flashlights.TryGetValue(p, out PlayerFlashlight light) || light == null)
            {
                light = p.GetComponent<PlayerFlashlight>();
                if (light == null) light = p.GetComponentInChildren<PlayerFlashlight>();
                _flashlights[p] = light;
            }
            if (light == null || !light.isOn || light.charge <= 0f) return false;
            return InView(p, flashlightBeamAngle); // the beam points where they look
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

        private bool KnowsWhere(PlayerHazing p, out Vector3 position)
        {
            position = default;
            if (p == null || !p.IsAlive || !_known.TryGetValue(p, out Knowledge k)) return false;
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
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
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
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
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
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive || p == _target) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (d < best) { best = d; closest = p; }
            }
            if (closest == null) return false;
            _target = closest;
            _known[closest] = new Knowledge { position = closest.transform.position, time = Time.time };
            StartStalking();
            return true;
        }

        private void StartRoaming()
        {
            _roamingSince = Time.time;
            SetState(State.Roaming);
            ClearPause();
            _agent.speed = wanderSpeed;
            RoamSomewhere();
        }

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
            SetState(State.Retreating);
            ClearPause();
            _agent.speed = retreatSpeed;
            RunFrom(scarer.transform.position);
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

        private void TickRetreat()
        {
            Vector3 from = _retreatFrom != null ? _retreatFrom.transform.position : transform.position;
            bool farEnough = Vector3.Distance(transform.position, from) >= retreatToDistance;

            if (farEnough || _stateTime > 20f)
            {
                // its target ran off far enough: forget them and wander. Otherwise back to stalking.
                if (_target == null || !_target.IsAlive ||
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

        private void StartChase(PlayerHazing player)
        {
            _target = player;
            SetState(State.Angry);
            ClearPause();
            _agent.speed = chaseBurstSpeed;
            _agent.stoppingDistance = 0f;
            _agent.SetDestination(player.transform.position);
        }

        private void TickChase()
        {
            if (_target == null || !_target.IsAlive) { StartCooldown(); return; }
            if (Paused) return; // recovering after a hit

            Vector3 pos = _target.transform.position;
            _known[_target] = new Knowledge { position = pos, time = Time.time }; // it's locked on, it always knows
            float d = Vector3.Distance(transform.position, pos);

            if (d <= catchDistance) { Hit(_target); return; }
            if (_stateTime >= giveUpChaseAfter || d > loseChaseDistance) { StartCooldown(); return; }
            _agent.speed = _stateTime < chaseBurstTime ? chaseBurstSpeed : chaseCruiseSpeed; // lunge, then slow down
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

            health.TakeDamage(damagePerHit);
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
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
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

        private static float NearestPlayerDistance(Vector3 point)
        {
            float best = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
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
            _pauseUntil = Time.time + Random.Range(range.x, range.y);
            _scanning = scan;
            _scanYaw = transform.eulerAngles.y + Random.Range(-120f, 120f);
            _agent.ResetPath();
            _agent.updateRotation = false;
        }

        private void ClearPause()
        {
            _pauseUntil = 0f;
            _justPaused = false;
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

        private void FaceTarget(float dt)
        {
            if (!KnowsWhere(_target, out Vector3 p)) return;
            Vector3 dir = p - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 180f * dt);
        }

        private string DebugText()
        {
            string target = KnowsWhere(_target, out Vector3 p)
                ? $"{_target.name} {Vector3.Distance(transform.position, p):0.0}m" : "none";
            string seen = _looker != null ? $"{_looker.name} ({_lookedAtFor:0.0}s)" : "-";
            string lit = _flasher != null ? $"{_flasher.name} ({_flashedFor:0.0}s)" : "-";
            string st = Paused ? $"{state}, paused" : state.ToString();
            return $"{st} ({_stateTime:0}s)\ntarget: {target}\nstared at by: {seen}\nflashlight on it: {lit}";
        }

        // ---------------- debug colours (placeholder body) ----------------

        private Material _debugMaterial;
        private State _shownState = (State)255;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"); // URP
        private static readonly int ColorId = Shader.PropertyToID("_Color");       // built-in shaders

        private void UpdateDebugColor()
        {
            if (!colorByState || !DebugOptions.Get("wendigo.colours", "Colour by state", true, "Wendigo"))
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
        }

        // ---------------- debug menu readouts (` key) ----------------

        public override void OnStartClient()
        {
            DebugOptions.AddInfo(this, "Wendigo", () => $"State: {StateLabel(state)}");
            DebugOptions.AddInfo(this, "Wendigo", TargetText);
            // register the checkboxes now so they're in the menu straight away
            DebugOptions.Get("wendigo.compass", "Compass HUD", true, "Wendigo");
            DebugOptions.Get("wendigo.label", "State label above it", true, "Wendigo");
            DebugOptions.Get("wendigo.colours", "Colour by state", true, "Wendigo");
            DebugOptions.Get("wendigo.freeze", "Freeze it (host only)", false, "Wendigo", ignoreMaster: true);
        }

        public override void OnStopClient() => DebugOptions.RemoveInfo(this);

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
            if (showDebug && DebugOptions.Get("wendigo.label", "State label above it", true, "Wendigo")) DrawLabel();
            if (showCompass && DebugOptions.Get("wendigo.compass", "Compass HUD", true, "Wendigo")) DrawCompass();
        }

        /// <summary>The same info as the Scene view label, floating over it in the Game view.</summary>
        private void DrawLabel()
        {
            Camera cam = Camera.main;
            if (cam == null || string.IsNullOrEmpty(debugInfo)) return;
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.6f);
            if (screen.z <= 0f) return; // behind you
            float s = HudTheme.Scale;
            var r = new Rect(screen.x - 160f * s, Screen.height - screen.y - 90f * s, 320f * s, 90f * s);
            HudTheme.Text(r, debugInfo, HudTheme.Body(17f, TextAnchor.LowerCenter), StateColor(state));
        }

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
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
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
