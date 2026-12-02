using System.Collections.Generic;
using DonkaPhiPisa.NPC.Minigames;
using DonkaPhiPisa.Voice;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// The frat brother: a "passive" monster. He never hurts you directly; he stalks, hides and hazes.
    ///
    /// SERVER runs all the AI; everyone else just sees him move (NetworkTransform).
    ///   - Sees players in front of him (view cone + line of sight) and hears them (sprinting is loud, crouching is quiet).
    ///   - Hides: moves between spots no player can see, creeping closer to his target each time.
    ///   - If a player looks right at him, he runs off and hides somewhere else.
    ///   - When he's close and you're NOT looking: he rushes you and jump scares you, then either
    ///       1) runs away, or
    ///       2) hazes you: a third-person cutscene + a minigame (see Minigames/HazingMinigame.cs).
    ///   - Then he disappears for a while before stalking again.
    /// Failing a minigame fires PlayerHazing.ServerMinigameFinished and applies a consequence (see PlayerConsequence).
    /// The brothers play fair as a group (FratBrotherDirector): a breather for whoever was just scared, a gap between
    /// scares across the team, and they spread out over the pledges instead of all going for one.
    ///
    /// For testing: right-click this component in Play mode (as host) for "Debug:" options.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [AddComponentMenu("Donka Phi Pisa/Frat Brother NPC")]
    public class FratBrotherNPC : NetworkBehaviour
    {
        public enum State : byte { Starting, Hiding, Lurking, Ambushing, JumpScaring, Hazing, Fleeing, Watching }

        [Header("References")]
        [Tooltip("A point at his face. The jump scare camera stares at this.")]
        public Transform face;
        [Tooltip("The jump scare sound (the title screen's jumpscare, TitleScreen/Audio/jumpscare). Empty = a placeholder scream.")]
        public AudioClip jumpScareSound;

        [Header("Hazing sounds (only the pledge being hazed hears them)")]
        [Tooltip("Him talking when he introduces a minigame.")]
        public AudioClip minigameIntroSound;
        [Tooltip("A good rep / hit in a minigame.")]
        public AudioClip hitSound;
        [Tooltip("A missed rep / hit in a minigame.")]
        public AudioClip missSound;
        [Tooltip("Minigame passed.")]
        public AudioClip passSound;
        [Tooltip("Minigame failed.")]
        public AudioClip failSound;
        [Tooltip("The strike being written on the pledge card after a fail.")]
        public AudioClip strikeWriteSound;
        [Tooltip("A gulp, repeated while the pledge chugs.")]
        public AudioClip gulpSound;

        [Header("Movement")]
        public float sneakSpeed = 2.2f;
        public float runSpeed = 6.5f;
        [Tooltip("Speed while closing in on someone who is still far away (further than Stalk Max Distance). 0 = sneak speed the whole way.")]
        public float travelSpeed = 0f;

        [Header("Seeing")]
        public float sightRange = 22f;
        [Tooltip("Half-angle of his view cone, in degrees.")]
        public float sightAngle = 70f;
        public float eyeHeight = 1.7f;

        [Header("Hearing (how far away he hears each)")]
        public float sprintNoiseRange = 18f;
        public float walkNoiseRange = 9f;
        public float crouchNoiseRange = 3f;
        [Tooltip("Hears you talking (voice chat) from this far at a normal volume...")]
        public float talkNoiseRange = 10f;
        [Tooltip("...and from this far when you yell.")]
        public float yellNoiseRange = 24f;
        [Tooltip("Within this distance he always knows where you are, even if you're silent and out of sight (breathing, footsteps on twigs).")]
        public float closeSenseRange = 6f;
        [Tooltip("How long he remembers where a player was, in seconds.")]
        public float memoryTime = 25f;

        [Header("Being seen")]
        [Tooltip("How far away a player can spot him.")]
        public float spottedRange = 25f;
        [Tooltip("Half-angle of a player's 'looking at it' cone, in degrees.")]
        public float playerViewAngle = 35f;
        [Tooltip("Seconds of being looked at before he bolts.")]
        public float spottedTime = 0.35f;
        [Tooltip("After being spotted, no ambush for this long.")]
        public float spottedCooldown = 8f;

        [Header("Stalking")]
        [Tooltip("Closest he hides to his target.")]
        public float stalkMinDistance = 5f;
        [Tooltip("Furthest he hides from his target.")]
        public float stalkMaxDistance = 16f;
        [Tooltip("How long he waits in a hiding spot (random between x and y).")]
        public Vector2 lurkTime = new Vector2(3f, 7f);
        [Tooltip("How far he wanders when he doesn't know where anyone is.")]
        public float roamRadius = 25f;
        [Tooltip("How far away he runs to hide after a scare or being spotted.")]
        public float fleeDistance = 20f;
        [Tooltip("If he hasn't seen or heard anyone for this long, he gets a rough idea where someone is (he knows these woods). 0 = off.")]
        public float trackingHintAfter = 20f;
        [Tooltip("How rough that idea is, in metres.")]
        public float trackingHintError = 18f;
        [Tooltip("After a player gets away (he lost track of them), he gets no hints about THEM for this many seconds. " +
                 "He can still stumble onto them by seeing or hearing them. Escaping should buy a breather.")]
        public float escapeGrace = 50f;

        [Header("Ambush + jump scare")]
        [Tooltip("He starts rushing you from this close (only if you're not looking).")]
        public float ambushStartDistance = 7f;
        [Tooltip("Once this close he doesn't stop even if you turn around.")]
        public float ambushCommitDistance = 4f;
        [Tooltip("Jump scare triggers at this distance.")]
        public float scareDistance = 1.6f;
        [Tooltip("He pops up this far in front of your face.")]
        public float scareFrontDistance = 1.1f;
        public float jumpScareDuration = 1.3f;
        [Tooltip("Seconds between jump scares (random between x and y).")]
        public Vector2 scareCooldown = new Vector2(25f, 45f);
        [Tooltip("No scares for this long after the game starts.")]
        public float startDelay = 10f;

        [Header("Bumping into him")]
        [Tooltip("Walk/run into him (closer than this) and it's an instant jump scare + minigame, cooldown or not.")]
        public float bumpDistance = 1.1f;
        [Tooltip("After a scare/minigame ends, bumping into him again does nothing for this long.")]
        public float bumpGrace = 3f;

        [Header("Hazing")]
        [Tooltip("Chance a jump scare turns into a minigame instead of him running off.")]
        [Range(0f, 1f)] public float hazeChance = 0.5f;
        [Tooltip("Which minigames he can pick (same order as HazingMinigames.All: 0 = Push-ups, 1 = Chug, 2 = Rock Paper Scissors). Missing = allowed.")]
        public bool[] minigameEnabled = { true, true, true };
        [Tooltip("Force one consequence when you fail a minigame, by id (e.g. \"pantsed\"). Leave empty to pick randomly among the player's consequences.")]
        public string forceConsequence = "";
        [Tooltip("How far he stands from you during a minigame.")]
        public float hazeStandDistance = 2.2f;
        [Tooltip("Gives up on a minigame after this many seconds (e.g. the player disconnected).")]
        public float hazeTimeout = 90f;
        [Tooltip("Some consequences (e.g. being handed a drink) make him stand there watching you until you're done. He gives up after this many seconds.")]
        public float watchTimeout = 120f;

        [Header("Scripted (tutorial)")]
        [Tooltip("Doesn't roam, stalk or ambush on his own. He stands where he starts and only acts when a " +
                 "FratBrotherIntroTrigger calls him; afterwards he walks to Rest Spot (or back to where he started).")]
        public bool scriptedOnly;
        [Tooltip("Scripted: when called, pop up right behind the player first (for a brother waiting far away, e.g. the " +
                 "basement). Off = he's already in the room and goes for them from where he stands.")]
        public bool appearBehindPlayer = true;
        [Tooltip("Scripted: where he walks to and stays after a minigame (e.g. a corner of the room). Empty = where he started.")]
        public Transform restSpot;

        [Header("Debug")]
        [Tooltip("TESTING: he always knows where everyone is, starts right away, and scares again after ~6 s. Turn off for real play.")]
        public bool testMode;
        [Tooltip("Shows his state above his head (development builds / editor only).")]
        public bool showDebug = true;

        /// <summary>Synced so clients can show it (debug label now, animations later).</summary>
        [SyncVar] public State state;

        /// <summary>What he says (each is a folder of takes in Resources/Sounds/Voice/FratBro).</summary>
        public enum Line : byte { JumpScare, Lurk, Spotted, Bump, Dazed, Win, Lose, StartPushUps, StartChug, StartRPS, PunishDrink, PunishPants, PunishSlap, Gotcha }

        /// <summary>Debug: why he isn't attacking right now (synced so the label works for clients too).</summary>
        [SyncVar, HideInInspector] public string debugInfo;
        private string _lastWhyNot = "";

        private struct Knowledge { public Vector3 position; public float time; }

        private NavMeshAgent _agent;
        private bool _ready;

        [Header("Fireworks")]
        [Tooltip("Seconds he's knocked dazed when a firework rocket hits him (or bursts right by him). Then he runs off.")]
        public float stunSeconds = 4f;
        /// <summary>Dazed by a firework: stood still, stars round his head (synced so everyone sees it).</summary>
        [SyncVar] public bool dazed;
        private float _dazedUntil;
        private Vector3 _dazedBy;
        private DazedStars _stars;
        private float _stateTime, _nextThink, _lurkUntil, _cooldownUntil;
        private const float ThinkInterval = 0.2f;

        private PlayerHazing _target;
        private PlayerHazing _spotter;
        private float _spottedFor;
        private readonly Dictionary<PlayerHazing, Knowledge> _known = new Dictionary<PlayerHazing, Knowledge>();
        private readonly Dictionary<PlayerHazing, float> _escapedUntil = new Dictionary<PlayerHazing, float>(); // players who got away
        private readonly List<PlayerHazing> _forget = new List<PlayerHazing>();

        private int _forcedOutcome = -2; // debug: -2 = random, -1 = scare and run, 0+ = that minigame

        private Vector3 Eye => transform.position + Vector3.up * eyeHeight;
        private Vector3 Head => transform.position + Vector3.up * 1.7f;
        private Vector3 Chest => transform.position + Vector3.up * 1.1f;

        /// <summary>Every game: switches the NavMeshAgent off (the server turns it on) and adds his footsteps.</summary>
        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.enabled = false; // only the server walks him around
            if (face == null) face = transform;
            // his footsteps, on every game (quiet when he sneaks, loud when he runs at you)
            if (!TryGetComponent(out Sound.WalkerFootsteps steps)) steps = gameObject.AddComponent<Sound.WalkerFootsteps>();
            steps.runSpeed = runSpeed;
        }

        /// <summary>
        /// Server: makes sure there's a NavMesh, puts him on the nearest walkable ground, remembers that as home, and
        /// sends him off to hide (or to stand at home in scripted mode). No NavMesh or ground: he never becomes ready.
        /// </summary>
        public override void OnStartServer()
        {
            if (!RuntimeNavMesh.Ensure())
            {
                Debug.LogError("[FratBrother] Couldn't build a NavMesh, so he can't move. Does the level have colliders?", this);
                return;
            }
            // if he was placed off the map or in the air, put him on the nearest walkable ground instead of giving up
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas) &&
                !NavMesh.SamplePosition(transform.position, out hit, 100f, NavMesh.AllAreas))
            {
                Debug.LogError("[FratBrother] No walkable ground within 100 m of him. Move him onto the map.", this);
                return;
            }
            if (Vector3.Distance(hit.position, transform.position) > 2f)
                Debug.LogWarning($"[FratBrother] He was off the walkable area, so he was moved {Vector3.Distance(hit.position, transform.position):0} m onto it. Move him in the scene to fix this.", this);

            _agent.enabled = true;
            _agent.Warp(hit.position);
            _agent.speed = sneakSpeed;
            _agent.angularSpeed = 540f;
            _agent.acceleration = 20f;
            _agent.stoppingDistance = 0.3f;
            _agent.autoBraking = true;

            _cooldownUntil = Time.time + (testMode ? 2f : startDelay);
            _lastSensed = Time.time - trackingHintAfter + 3f; // first hint a few seconds in
            _ready = true;
            _home = hit.position;
            _homeRotation = transform.rotation;
            if (scriptedOnly) GoHome(); else GoHide();
        }

        // =====================================================================
        // Server brain
        // =====================================================================

        /// <summary>
        /// Every game: shows the dazed stars. Server: handles the debug Freeze and being dazed (then fleeing), runs Think
        /// a few times a second, and turns him to face whoever he's busy with.
        /// </summary>
        private void Update()
        {
            if (_stars == null) _stars = DazedStars.On(transform, 2.05f);
            _stars.show = dazed;
            if (!isServer || !_ready) return;
            if (DonkaPhiPisa.UI.NPCFreeze.Hold(_agent, Frozen || DonkaPhiPisa.UI.NPCFreeze.All, ref _frozen)) return; // debug: frozen

            _stateTime += Time.deltaTime;
            if (dazed)
            {
                if (Time.time < _dazedUntil) return; // seeing stars: no thinking, no walking
                dazed = false;
                if (_agent.isOnNavMesh) _agent.isStopped = false;
                Flee(_dazedBy); // and off he goes, away from whoever shot him
                return;
            }
            if (Time.time >= _nextThink)
            {
                _nextThink = Time.time + ThinkInterval;
                Think();
                UpdateDebugInfo();
            }
            Face(Time.deltaTime);
        }

        private void UpdateDebugInfo()
        {
            if (!showDebug) return;
            string target = _target != null ? $"{Vector3.Distance(transform.position, _target.transform.position):0.0}m" : "none";
            string info = $"target: {target}" + (string.IsNullOrEmpty(_lastWhyNot) || state == State.Ambushing ? "" : $"\nnot attacking: {_lastWhyNot}");
            if (info != debugInfo) debugInfo = info;
        }

        /// <summary>
        /// Server, every ThinkInterval: updates his senses and target, then runs the current state (hide, lurk, ambush,
        /// jump scare, haze, flee, watch). In scripted mode he only walks to his spot until a trigger calls him.
        /// </summary>
        private void Think()
        {
            UpdateSenses();
            if (scriptedOnly && !IsBusy)
            {
                // standing around until a trigger calls him; once he reaches his spot, turn to face the room
                if (state == State.Fleeing && Arrived())
                {
                    SetState(State.Lurking);
                    transform.rotation = restSpot != null ? Flat(restSpot.rotation) : _homeRotation;
                }
                return;
            }
            if (CheckBumped()) return;
            RefreshTarget();

            switch (state)
            {
                case State.Hiding:
                    if (CheckSpotted() || TryStartAmbush()) return;
                    if (Arrived()) StartLurking();
                    else if (_stateTime > 15f) GoHide(); // stuck, try somewhere else
                    break;

                case State.Lurking:
                    if (CheckSpotted() || TryStartAmbush()) return;
                    // done waiting (shorter when he's ready to strike and knows where you are)
                    if (Time.time >= _lurkUntil || (ReadyToStrike && _stateTime > 1.5f)) GoHide();
                    break;

                case State.Ambushing:
                    TickAmbush();
                    break;

                case State.JumpScaring:
                    if (_target == null) { Flee(transform.position); return; }
                    if (_stateTime >= jumpScareDuration) FinishJumpScare();
                    break;

                case State.Hazing:
                    if (_target == null || _target.state != HazeState.Minigame || _stateTime > hazeTimeout)
                    {
                        if (_target != null && _target.state != HazeState.None) _target.ServerRelease();
                        Flee(_target != null ? _target.transform.position : transform.position);
                    }
                    break;

                case State.Fleeing:
                    if (Arrived() || _stateTime > 12f) StartLurking();
                    break;

                case State.Watching:
                {
                    // stands over you until your consequence is done (e.g. you finished the drink), then leaves
                    PlayerConsequences c = _target != null ? _target.GetComponent<PlayerConsequences>() : null;
                    if (_target == null || !_target.IsAlive || c == null || !c.HoldsHazer || _stateTime > watchTimeout)
                    {
                        _cooldownUntil = Time.time + RollCooldown();
                        Flee(_target != null ? _target.transform.position : transform.position);
                    }
                    break;
                }
            }
        }

        // ---------------- senses ----------------

        /// <summary>
        /// Server: remembers where he saw or heard (footsteps, voice chat, right up close) each living player, and finds
        /// the nearest free player looking at him, counting up how long he's been spotted.
        /// </summary>
        private void UpdateSenses()
        {
            _spotter = null;
            float closestSpotter = float.MaxValue;
            bool busy = IsBusy;

            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive) continue;
                Vector3 pos = p.transform.position;
                float d = Vector3.Distance(transform.position, pos);

                bool sees = d <= sightRange
                            && NPCVision.FlatAngle(transform.forward, pos - transform.position) <= sightAngle
                            && NPCVision.Clear(Eye, p.EyePosition);
                bool hears = d <= NoiseRange(p.ServerSpeed) || d <= VoiceRange(p) || d <= closeSenseRange || testMode;
                if (sees || hears) _known[p] = new Knowledge { position = pos, time = Time.time };

                if (!busy && p.state == HazeState.None && d < closestSpotter && PlayerSeesMe(p, d))
                {
                    closestSpotter = d;
                    _spotter = p;
                }
            }

            _spottedFor = _spotter != null ? _spottedFor + ThinkInterval : 0f;
        }

        private float NoiseRange(float speed)
        {
            if (speed >= 4f) return sprintNoiseRange;   // sprinting
            if (speed >= 1.4f) return walkNoiseRange;   // walking
            if (speed >= 0.3f) return crouchNoiseRange; // crouch-walking
            return 0f;                                  // standing still = silent
        }

        private readonly Dictionary<PlayerHazing, PlayerVoice> _voices = new Dictionary<PlayerHazing, PlayerVoice>();

        /// <summary>How far away he can hear this player talking right now (0 if they're quiet).</summary>
        private float VoiceRange(PlayerHazing p)
        {
            if (!_voices.TryGetValue(p, out PlayerVoice voice) || voice == null)
            {
                voice = p.GetComponent<PlayerVoice>();
                _voices[p] = voice;
            }
            if (voice == null || !voice.ServerIsTalking) return 0f;
            return Mathf.Lerp(talkNoiseRange, yellNoiseRange, voice.ServerLoudness);
        }

        /// <summary>Is this player looking at me with nothing in the way?</summary>
        private bool PlayerSeesMe(PlayerHazing p, float distance)
        {
            if (distance > spottedRange) return false;
            Vector3 eye = p.EyePosition;
            if (NPCVision.FlatAngle(p.transform.forward, Chest - eye) > playerViewAngle) return false;
            return NPCVision.Clear(eye, Head) || NPCVision.Clear(eye, Chest);
        }

        /// <summary>Follow whoever he most recently saw or heard (sticks with the current target a bit).</summary>
        private float _lastSensed;

        /// <summary>Quiet players don't get to hide from him forever: after a while he gets a rough hint.</summary>
        private void MaybeGiveTrackingHint()
        {
            if (trackingHintAfter <= 0f || _known.Count > 0) { _lastSensed = Time.time; return; }
            if (Time.time - _lastSensed < trackingHintAfter) return;
            _lastSensed = Time.time;

            var candidates = new List<PlayerHazing>();
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
                if (p != null && p.IsAlive && p.state == HazeState.None &&
                    !(_escapedUntil.TryGetValue(p, out float until) && Time.time < until)) candidates.Add(p);
            if (candidates.Count == 0) return;

            // players off on their own get picked more: sticking together is safer
            PlayerHazing pick = candidates[0];
            float total = 0f;
            var weights = new float[candidates.Count];
            for (int i = 0; i < candidates.Count; i++)
            {
                float alone = 60f;
                foreach (PlayerHazing other in candidates)
                    if (other != candidates[i]) alone = Mathf.Min(alone, Vector3.Distance(other.transform.position, candidates[i].transform.position));
                weights[i] = (1f + alone / 10f) // with a teammate: ~1, 30 m from anyone: ~4
                             * FratBrotherDirector.PickWeight(candidates[i], this); // fewer if others are on them / just got scared
                total += weights[i];
            }
            float roll = Random.value * total;
            for (int i = 0; i < candidates.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0f) { pick = candidates[i]; break; }
            }
            Vector2 off = Random.insideUnitCircle * trackingHintError;
            // pretend we heard them a few seconds ago, so he hides nearby but can't ambush until he really senses them
            _known[pick] = new Knowledge { position = pick.transform.position + new Vector3(off.x, 0f, off.y), time = Time.time - 3f };
        }

        /// <summary>
        /// Server: maybe gives him a tracking hint, forgets players he hasn't sensed for memoryTime (giving them a breather),
        /// then targets whoever he sensed most recently, favouring his current target. Kept as is while he's busy or ambushing.
        /// </summary>
        private void RefreshTarget()
        {
            MaybeGiveTrackingHint();
            _forget.Clear();
            foreach (KeyValuePair<PlayerHazing, Knowledge> kv in _known)
                if (kv.Key == null || Time.time - kv.Value.time > memoryTime) _forget.Add(kv.Key);
            foreach (PlayerHazing p in _forget)
            {
                _known.Remove(p);
                if (p != null) _escapedUntil[p] = Time.time + escapeGrace; // they got away: a breather before hints find them
            }

            if (state == State.Ambushing || IsBusy) return;

            PlayerHazing best = null;
            float bestScore = float.MinValue;
            foreach (KeyValuePair<PlayerHazing, Knowledge> kv in _known)
            {
                if (!kv.Key.IsAlive || kv.Key.state != HazeState.None || !kv.Key.NPCTargetable) continue; // incl. the van's safe zone
                // most recently sensed, sticking with his current target a bit, but leaving pledges other brothers
                // are already after (or who were just scared) to someone else when there's a choice
                float score = kv.Value.time + (kv.Key == _target ? 3f : 0f) - FratBrotherDirector.TargetPenalty(kv.Key, this);
                if (score > bestScore) { bestScore = score; best = kv.Key; }
            }
            _target = best;
        }

        private bool KnowsWhere(PlayerHazing p, float maxAge, out Vector3 position)
        {
            position = default;
            if (p == null || !_known.TryGetValue(p, out Knowledge k) || Time.time - k.time > maxAge) return false;
            position = k.position;
            return true;
        }

        // ---------------- hiding / fleeing ----------------

        /// <summary>
        /// Heads for a hiding spot: closer to his target each time once his cooldown's over, keeping his distance before that,
        /// or anywhere nearby if he knows of nobody. Sneaks behind the target or stays put if there's no cover.
        /// </summary>
        private void GoHide()
        {
            Vector3 center;
            float min, max;
            if (KnowsWhere(_target, memoryTime, out Vector3 targetPos))
            {
                center = targetPos;
                float current = Vector3.Distance(transform.position, targetPos);
                if (ReadyToStrike)
                {
                    // creep closer each time
                    max = Mathf.Clamp(current * 0.75f, stalkMinDistance + 2f, stalkMaxDistance);
                    min = stalkMinDistance;
                }
                else
                {
                    // still on cooldown: keep a distance
                    min = stalkMaxDistance * 0.7f;
                    max = stalkMaxDistance * 1.3f;
                }
            }
            else
            {
                center = transform.position;
                min = 4f;
                max = roamRadius;
            }

            bool closingIn = ReadyToStrike;

            SetState(State.Hiding);
            // far away: jog to catch up; within stalking range: sneak
            bool far = _target != null && Vector3.Distance(transform.position, center) > stalkMaxDistance + 4f;
            _agent.speed = far && travelSpeed > 0f ? travelSpeed : sneakSpeed;
            // properly hidden if possible; when closing in, anywhere you're not looking is good enough
            if (HidingSpotFinder.TryFind(transform.position, center, min, max, null, 0f, out Vector3 spot) ||
                (closingIn && HidingSpotFinder.TryFind(transform.position, center, min, max, null, 0f, out spot, 28, true)))
            {
                _agent.SetDestination(spot);
                return;
            }
            if (closingIn && SneakBehind(_target)) return;
            StartLurking(); // nowhere better, stay put for now
        }

        /// <summary>No cover anywhere: walk to a point behind the target, just outside ambush range.</summary>
        private bool SneakBehind(PlayerHazing target)
        {
            Vector3 back = -target.transform.forward;
            back.y = 0f;
            Vector3 p = target.transform.position + back.normalized * Mathf.Max(2f, ambushStartDistance - 1.5f);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) return false;
            _agent.SetDestination(hit.position);
            _lastWhyNot = "no cover, sneaking up behind";
            return true;
        }

        private Vector3 _home;
        private Quaternion _homeRotation;

        /// <summary>Scripted mode, at the start: stand where he was placed until a trigger calls him.</summary>
        private void GoHome()
        {
            SetState(State.Lurking);
            _target = null;
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _agent.Warp(_home);
            transform.rotation = _homeRotation;
        }

        /// <summary>Scripted mode, after a minigame: walk (no vanishing) to his rest spot, or back where he started.</summary>
        private void WalkToRest()
        {
            _target = null;
            _bumpAllowedAt = Time.time + bumpGrace;
            SetState(State.Fleeing); // walking; Think turns him to face the room when he gets there
            _agent.speed = sneakSpeed;
            Vector3 to = restSpot != null ? restSpot.position : _home;
            if (NavMesh.SamplePosition(to, out NavMeshHit hit, 2f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
            else SetState(State.Lurking);
        }

        /// <summary>Server, scripted mode: walk (no scare, no minigame) to <paramref name="spot"/> and stay there.
        /// Used by the stair bouncer stepping aside.</summary>
        [Server]
        public void ServerWalkTo(Transform spot)
        {
            if (!_ready || IsBusy) return;
            if (spot != null) restSpot = spot;
            WalkToRest();
        }

        private static Quaternion Flat(Quaternion q)
        {
            Vector3 f = q * Vector3.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.001f ? Quaternion.LookRotation(f) : Quaternion.identity;
        }

        /// <summary>
        /// Server: hit by a firework rocket (FireworkLauncher). He's dazed for stunSeconds (stood still, stars round his
        /// head), letting go of anyone he was hazing, then runs away from <paramref name="from"/>.
        /// </summary>
        [Server]
        public void ServerStun(Vector3 from)
        {
            if (!_ready) return;
            ServerSay(Line.Dazed, priority: 3); // MY EYES
            if ((state == State.Hazing || state == State.JumpScaring) && _target != null && _target.state != HazeState.None)
                _target.ServerRelease();
            dazed = true;
            _dazedUntil = Time.time + stunSeconds;
            _dazedBy = from;
            if (_agent.isOnNavMesh)
            {
                _agent.ResetPath();
                _agent.isStopped = true;
            }
        }

        /// <summary>
        /// Runs off to a hiding spot away from <paramref name="threat"/> (or straight away from it) and starts a cooldown.
        /// In scripted mode he walks back to his rest spot instead.
        /// </summary>
        private void Flee(Vector3 threat)
        {
            if (scriptedOnly) { WalkToRest(); return; } // done with this pledge: off to his corner
            _bumpAllowedAt = Time.time + bumpGrace;
            SetState(State.Fleeing);
            _spottedFor = 0f;
            _cooldownUntil = Mathf.Max(_cooldownUntil, Time.time + (testMode ? 2f : spottedCooldown));
            _agent.speed = runSpeed;

            if (HidingSpotFinder.TryFind(transform.position, transform.position, fleeDistance * 0.5f, fleeDistance * 1.5f,
                    threat, fleeDistance * 0.8f, out Vector3 spot))
            {
                _agent.SetDestination(spot);
                return;
            }

            // nowhere hidden: just run directly away
            Vector3 away = transform.position - threat;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            Vector3 p = transform.position + away.normalized * fleeDistance;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 6f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
        }

        private bool CheckSpotted()
        {
            if (_spotter == null || _spottedFor < spottedTime) return false;
            ServerSay(Line.Spotted); // later, pledge
            Flee(_spotter.transform.position);
            return true;
        }

        private float _nextWhisper;

        /// <summary>Stops where he is and waits a random lurkTime, sometimes whispering a line (not in scripted mode).</summary>
        private void StartLurking()
        {
            // now and then, a whisper from wherever he's hiding (quiet, and only carries a short way)
            if (!scriptedOnly && Time.time >= _nextWhisper && Random.value < 0.3f)
            {
                _nextWhisper = Time.time + Random.Range(20f, 40f);
                ServerSay(Line.Lurk, priority: 0, volume: 0.55f, range: 12f);
            }
            SetState(State.Lurking);
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _lurkUntil = Time.time + Random.Range(lurkTime.x, lurkTime.y);
        }

        private float _bumpAllowedAt;

        /// <summary>A player walked right into him: no sneaking needed, straight to a jump scare and a minigame.</summary>
        private bool CheckBumped()
        {
            if (IsBusy || Time.time < _bumpAllowedAt) return false;

            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.ServerCanBeHazed) continue;
                Vector3 d = p.transform.position - transform.position;
                d.y = 0f;
                if (d.magnitude > bumpDistance) continue;

                if (!scriptedOnly && FratBrotherDirector.InBreather(p))
                {
                    // they were just scared: he's had his fun with them for now, so he backs off
                    ServerSay(Line.Spotted);
                    Flee(p.transform.position);
                    return true;
                }

                int minigame = PickMinigame();
                _target = p;
                _forcedOutcome = minigame >= 0 ? minigame : -1; // no minigames enabled -> just scare
                StartJumpScare(Line.Bump); // watch it, instead of a boo
                return true;
            }
            return false;
        }

        // ---------------- ambush + jump scare ----------------

        /// <summary>
        /// Starts running at his target if he's off cooldown, sensed them just now, is close enough and they aren't looking.
        /// Otherwise false, with the reason in _lastWhyNot for the debug label.
        /// </summary>
        private bool TryStartAmbush()
        {
            if (_target == null) { _lastWhyNot = "doesn't know where anyone is"; return false; }
            if (Time.time < _cooldownUntil) { _lastWhyNot = $"cooldown {_cooldownUntil - Time.time:0}s"; return false; }
            if (!_target.ServerCanBeHazed) { _lastWhyNot = "target busy/dead"; return false; }
            if (!FratBrotherDirector.MayStrike(_target, this, out string fair)) { _lastWhyNot = fair; return false; }
            if (!KnowsWhere(_target, 1.5f, out _)) { _lastWhyNot = "lost track (can't see/hear you)"; return false; }

            float d = Vector3.Distance(transform.position, _target.transform.position);
            if (d > ambushStartDistance) { _lastWhyNot = $"too far ({d:0.0}m > {ambushStartDistance}m)"; return false; }
            if (PlayerSeesMe(_target, d)) { _lastWhyNot = "you're looking at him"; return false; }
            _lastWhyNot = "";

            SetState(State.Ambushing);
            _agent.speed = runSpeed;
            _agent.SetDestination(_target.transform.position);
            return true;
        }

        /// <summary>
        /// Ambushing: chases the target and jump scares them once close. If they turn and see him before he's committed he
        /// runs; after 6 s, or if they can't be hazed, he goes back to hiding.
        /// </summary>
        private void TickAmbush()
        {
            if (_target == null || !_target.ServerCanBeHazed) { GoHide(); return; }

            float d = Vector3.Distance(transform.position, _target.transform.position);
            if (d <= scareDistance) { StartJumpScare(); return; }
            if (_spotter == _target && d > ambushCommitDistance) { Flee(_target.transform.position); return; } // you turned around in time
            if (_stateTime > 6f) { GoHide(); return; }

            _agent.SetDestination(_target.transform.position);
        }

        /// <summary>Server: yells the line, pops up right in front of the target's face if there's room, and starts their jump scare.</summary>
        private void StartJumpScare(Line line = Line.JumpScare)
        {
            ServerSay(line, priority: 3, range: 40f); // loud, and it carries
            SetState(State.JumpScaring);
            _agent.ResetPath();
            _agent.velocity = Vector3.zero;

            // pop up right in front of their face (if there's room; otherwise the camera whips round to him)
            Vector3 forward = _target.transform.forward;
            forward.y = 0f;
            Vector3 front = _target.transform.position + forward.normalized * scareFrontDistance;
            if (NavMesh.SamplePosition(front, out NavMeshHit hit, 0.8f, NavMesh.AllAreas) &&
                NPCVision.Clear(_target.EyePosition, hit.position + Vector3.up * 1.2f))
                _agent.Warp(hit.position);

            FaceInstant(_target.transform.position);
            FratBrotherDirector.ServerEncounterStarted(_target);
            _target.ServerStartScare(this, jumpScareDuration);
        }

        /// <summary>
        /// The jump scare's over: either hazes the player (steps back, says GOTCHA and the minigame's line, starts the
        /// minigame) or lets them go and runs off. A forced outcome (debug, scripted) always wins over the coin flip.
        /// </summary>
        private void FinishJumpScare()
        {
            int minigame = _forcedOutcome >= 0 ? _forcedOutcome : PickMinigame();
            bool haze = _forcedOutcome >= 0 || (_forcedOutcome == -2 && minigame >= 0 && Random.value < hazeChance);
            _forcedOutcome = -2;

            if (haze && minigame >= 0 && _target.connectionToClient != null)
            {
                SetState(State.Hazing);
                // step back so the cutscene camera can frame you both
                Vector3 away = transform.position - _target.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = transform.forward;
                Vector3 stand = _target.transform.position + away.normalized * hazeStandDistance;
                if (NavMesh.SamplePosition(stand, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                {
                    _agent.speed = sneakSpeed;
                    _agent.SetDestination(hit.position);
                }
                // he grabs you: GOTCHA, then what you're doing for him (once the gotcha's said)
                // (each outranks the one before, so the boo's tail or the gotcha's breather can't swallow it)
                ServerSay(Line.Gotcha, priority: 4, range: 40f);
                ServerSay(minigame == 1 ? Line.StartChug : minigame == 2 ? Line.StartRPS : Line.StartPushUps, priority: 5, delay: 1.45f);
                _target.ServerStartMinigame(minigame);
            }
            else
            {
                // scare and run
                Vector3 threat = _target.transform.position;
                _target.ServerRelease();
                _cooldownUntil = Time.time + RollCooldown();
                Flee(threat);
            }
        }

        /// <summary>Called by PlayerHazing when the victim finishes (or fails) the minigame.</summary>
        [Server]
        public void ServerOnMinigameFinished(PlayerHazing player, bool success)
        {
            if (player != _target || state != State.Hazing) return;

            // some consequences keep him around (he watches you drink); he leaves once it's done (see State.Watching)
            PlayerConsequences consequences = player.GetComponent<PlayerConsequences>();
            if (consequences != null && consequences.HoldsHazer)
            {
                SetState(State.Watching);
                return;
            }

            _cooldownUntil = Time.time + RollCooldown();
            Flee(player.transform.position);
        }

        /// <summary>
        /// Server, from PlayerHazing: how the minigame went. A grudging fine-get-out-of-here if you passed; a taunt if you
        /// didn't, then the line for whatever punishment you got (a moment later, so they don't talk over each other).
        /// </summary>
        [Server]
        public void ServerSayResult(bool success, PlayerConsequence punishment)
        {
            if (success) { ServerSay(Line.Win, priority: 2); return; }
            ServerSay(Line.Lose, priority: 2);
            Line? punish = punishment is PlayerForcedDrink ? Line.PunishDrink
                : punishment is PlayerPants ? Line.PunishPants
                : punishment is PlayerSlap ? Line.PunishSlap : (Line?)null;
            if (punish.HasValue) ServerSay(punish.Value, priority: 3, delay: 1.5f);
        }

        /// <summary>Server: everyone hears him say a line (a random take), from his head.</summary>
        [Server]
        public void ServerSay(Line line, int priority = 1, float volume = 1f, float range = 0f, float delay = 0f)
        {
            if (NetworkServer.active) RpcSay((byte)line, (byte)priority, volume, range, delay);
        }

        /// <summary>Every game: plays a take of the line from his head (the Voice/FratBro clips), after the delay.</summary>
        [ClientRpc]
        private void RpcSay(byte line, byte priority, float volume, float range, float delay)
        {
            try
            {
                DonkaPhiPisa.Sound.VoiceLines voice = DonkaPhiPisa.Sound.VoiceLines.On(gameObject);
                if (voice == null) return;
                voice.headHeight = 1.7f; // the brothers are tall
                voice.SayLater("Voice/FratBro/" + (Line)line, delay, priority, volume, range);
            }
            catch (System.Exception e) { Debug.LogException(e); } // never let a sound break the RPC (Mirror would drop the connection)
        }

        private float RollCooldown() => testMode ? Random.Range(5f, 8f) : Random.Range(scareCooldown.x, scareCooldown.y);

        private int PickMinigame()
        {
            var options = new List<int>();
            for (int i = 0; i < HazingMinigames.Count; i++)
                if (minigameEnabled == null || i >= minigameEnabled.Length || minigameEnabled[i]) options.Add(i);
            return options.Count == 0 ? -1 : options[Random.Range(0, options.Count)];
        }

        // ---------------- helpers ----------------

        /// <summary>Tied up with a player (scaring, hazing, or watching them), so not looking for anyone else.</summary>
        /// <summary>Scaring, hazing or watching someone drink: leave him be.</summary>
        public bool ServerBusy => IsBusy;

        /// <summary>
        /// Server: puts him somewhere else on the map (FratBrotherSpawner moves a brother who drifted far from everyone
        /// closer, where nobody can see). He goes straight back to hiding from there.
        /// </summary>
        [Server]
        public void ServerTeleport(Vector3 position)
        {
            if (!_ready || IsBusy || !NavMesh.SamplePosition(position, out NavMeshHit hit, 3f, NavMesh.AllAreas)) return;
            _agent.Warp(hit.position);
            _known.Clear();
            GoHide();
        }

        private bool IsBusy => state == State.JumpScaring || state == State.Hazing || state == State.Watching;

        /// <summary>Server: the pledge he's after right now (null if nobody). FratBrotherDirector spreads the brothers out with it.</summary>
        public PlayerHazing ServerTarget => _target;

        /// <summary>Server: rushing, scaring, hazing or watching his target: nobody else should start on them.</summary>
        public bool ServerEngaged => state == State.Ambushing || IsBusy;

        /// <summary>Off his own cooldown, has a target, and the team rules (FratBrotherDirector) let him go for them.</summary>
        private bool ReadyToStrike =>
            _target != null && Time.time >= _cooldownUntil && FratBrotherDirector.MayStrike(_target, this, out _);

        private void SetState(State next)
        {
            state = next;
            _stateTime = 0f;
            // he turns himself to face you while scaring/hazing/peeking; otherwise faces where he walks
            if (_agent.enabled) _agent.updateRotation = next != State.JumpScaring && next != State.Hazing && next != State.Watching && next != State.Lurking;
        }

        private bool Arrived() =>
            _agent.isOnNavMesh && !_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.2f;

        /// <summary>Turns him to face the player he's busy with (fast), or slowly to peek at his target while lurking.</summary>
        private void Face(float dt)
        {
            Vector3 look;
            float speed;
            if (IsBusy && _target != null) { look = _target.transform.position; speed = 720f; }
            else if (state == State.Lurking && KnowsWhere(_target, memoryTime, out Vector3 p)) { look = p; speed = 120f; } // peeking at you
            else return;

            Vector3 dir = look - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), speed * dt);
        }

        private void FaceInstant(Vector3 look)
        {
            Vector3 dir = look - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir);
        }

        /// <summary>
        /// Server: make him jump scare this player right now, then do <paramref name="outcome"/>
        /// (-1 = run off, 0+ = that minigame, -2 = his usual coin flip). Used by scripted moments like the tutorial intro.
        /// Returns false if he can't right now (not ready, already busy, or the player is busy).
        /// </summary>
        [Server]
        public bool ServerForceEncounter(PlayerHazing player, int outcome)
        {
            if (!_ready || player == null || !player.ServerCanBeHazed) return false;
            if (IsBusy) return false;
            if (scriptedOnly && appearBehindPlayer)
            {
                // he's waiting somewhere else: appear right behind the player (StartJumpScare then puts him in their face)
                Vector3 back = -player.transform.forward;
                back.y = 0f;
                Vector3 behind = player.transform.position + (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.back) * 1.5f;
                if (NavMesh.SamplePosition(behind, out NavMeshHit near, 2f, NavMesh.AllAreas) ||
                    NavMesh.SamplePosition(player.transform.position, out near, 3f, NavMesh.AllAreas))
                    _agent.Warp(near.position);
            }
            _target = player;
            _forcedOutcome = outcome;
            StartJumpScare();
            return true;
        }

        // ---------------- debug ----------------

        [ContextMenu("Debug: Jump Scare Nearest Player (then run)")]
        private void DebugScareRun() => DebugForce(-1);

        [ContextMenu("Debug: Haze Nearest Player (Push-ups minigame)")]
        private void DebugHazeTiming() => DebugForce(0);

        [ContextMenu("Debug: Haze Nearest Player (Chug minigame)")]
        private void DebugHazeChug() => DebugForce(1);

        [ContextMenu("Debug: Haze Nearest Player (Rock Paper Scissors)")]
        private void DebugHazeRps() => DebugForce(2);

        /// <summary>The debug context menu items: jump scare the nearest free player now, then do <paramref name="outcome"/>.</summary>
        private void DebugForce(int outcome)
        {
            if (!isServer || !_ready) { Debug.LogWarning("[FratBrother] Enter Play mode as host first."); return; }
            PlayerHazing nearest = null;
            float best = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.ServerCanBeHazed) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (d < best) { best = d; nearest = p; }
            }
            if (nearest == null) { Debug.LogWarning("[FratBrother] No player free to haze."); return; }

            _target = nearest;
            _forcedOutcome = outcome;
            StartJumpScare();
        }

        /// <summary>Every frat brother in this game right now (server and clients).</summary>
        public static readonly List<FratBrotherNPC> Active = new List<FratBrotherNPC>();

        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        private void OnDisable() => Active.Remove(this);

        private const string LabelsKey = "fratbros.labels", LabelsText = "Show frat bros", DebugGroup = "NPCs/Frat Brothers";

        /// <summary>A waypoint over every brother (state, what he's doing, distance), pinned to the screen edge when he's
        /// off screen. Off unless "Show frat bros" is ticked in the debug menu (` key).</summary>
        private static bool ShowLabels => DonkaPhiPisa.UI.DebugOptions.Get(LabelsKey, LabelsText, false, DebugGroup);

        private const string FreezeKey = "fratbros.freeze", FreezeText = "Freeze frat bros (host only)";
        private static bool Frozen => DonkaPhiPisa.UI.DebugOptions.Get(FreezeKey, FreezeText, false, DebugGroup, ignoreMaster: true);
        private bool _frozen;

        /// <summary>Puts the checkbox in the debug menu from the start, greyed out until a brother has spawned
        /// (on the forest maps they come out 25-40 s in: Frat Brother Spawning > First Delay).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterDebugOption()
        {
            Active.Clear();
            DonkaPhiPisa.UI.DebugOptions.SetAvailability(LabelsKey, LabelsText, false, DebugGroup,
                () => Active.Count > 0, "none spawned yet");
            DonkaPhiPisa.UI.DebugOptions.SetAvailability(FreezeKey, FreezeText, false, DebugGroup,
                () => Active.Count > 0, "none spawned yet", ignoreMaster: true);
        }

        private void OnGUI()
        {
            if (!showDebug || !Debug.isDebugBuild || !ShowLabels) return;
            string text = "Frat Bro: " + (testMode ? "[TEST] " : "") + state + (string.IsNullOrEmpty(debugInfo) ? "" : "\n" + debugInfo);
            DonkaPhiPisa.UI.DebugWaypoint.Draw(transform.position + Vector3.up * 2.3f, text, Color.yellow);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 1f, 0f, 0.3f);
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = new Color(1f, 0f, 0f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, ambushStartDistance);
            Vector3 left = Quaternion.Euler(0f, -sightAngle, 0f) * transform.forward;
            Vector3 right = Quaternion.Euler(0f, sightAngle, 0f) * transform.forward;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(Eye, Eye + left * sightRange);
            Gizmos.DrawLine(Eye, Eye + right * sightRange);
        }
    }
}
