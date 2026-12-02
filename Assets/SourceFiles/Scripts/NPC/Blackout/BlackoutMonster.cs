using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Health;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using DonkaPhiPisa.Flashlight;
using DonkaPhiPisa.UI;
using DonkaPhiPisa.Inventory;
using System.Collections.Generic;


namespace DonkaPhiPisa.NPC
{
    /// <summary> The Blackout: a monster only drunk players can see. It exists on the server for everyone
    /// but each computer decides whether to draw it from its own player's drunk level. </summary>

    [RequireComponent(typeof(NavMeshAgent))]
    [AddComponentMenu("Donka Phi Pisa/The Blackout")]
    public class BlackoutMonster : NetworkBehaviour
    {
        [Header("Drunk stages")]
        [Tooltip("You start seeing it from your drunk level (0 = sober, 1 = wasted)")]
        [Range(0f, 1f)] public float buzzedLevel = 0.15f;

        [Tooltip("Monster starts to follow you if you are this drunk level or higher")]
        [Range(0f, 1f)] public float grabLevel = 0.4f;

        [Tooltip("From this drunk level you're too wasted to stare the monster down.")]
        [Range(0f, 1f)] public float wastedLevel = 0.7f;


        [Header("Movement")]
        [Tooltip("Monsters movement when nobody is drunk enough to hunt).")]
        public float roamSpeed = 1.2f;

        [Tooltip("Monsters radius when roaming around).")]
        public float roamRadius = 25f;

        [Tooltip("Monsters movement when hunting a drunk player).")]
        public float huntSpeed = 3f;

        [Header("Look")]
        [Tooltip("Seconds to fade in or out of a state, where the monster is banished")]
        public float fadeTime = 0.6f;

        [Tooltip("The model's animator")]
        public Animator animator;

        [Header("Sounds")]
        [Tooltip("Looping drone that comes from the monster")]
        public AudioClip droneClip;

        [Range(0f, 1f)] public float droneVolume = 0.6f;
        [Tooltip("How far away you can hear the drone")]
        public float droneRange = 25f;


        [Tooltip("Looping hearbeat that gets louder as it gets closer")]
        public AudioClip heartbeatClip;

        [Range(0f, 1f)] public float heartbeatVolume = 0.8f;
        [Tooltip("The heartbeat starts this close (metres).")]
        public float heartbeatRange = 12f;

        [Tooltip("Played to the victim when the monster grabs them.")]
        public AudioClip grabClip;

        [Tooltip("Played where it was when it's stared away.")]
        public AudioClip banishClip;

        [Header("Grab")]

        [Tooltip("It keeps monster far away and just watches for players under 0.4 level.")]
        public float followDistance = 8f;

        [Tooltip("How close it has to get to grab you (metres) and the damage that the grab has.")]
        public float grabRange = 1.6f;
        public int grabDamage = 20;

        [Tooltip("You wake up between these distances from where you were grabbed.")]
        public float minDragDistance = 20f;
        public float maxDragDistance = 40f;

        [Range(0f, 1f)] public float flashlightOffChance = 0.5f;
        [Tooltip("How long the victim's screen stays black (seconds).")]

        public float blackoutTime = 2.5f;
        [Tooltip("Seconds before it can grab anyone again.")]

        public float grabCooldown = 15f;

        [Header("Wasted attack")]
        [Tooltip("Damage from first hit on a wasted player, the second hit kills")]
        public int wastedDamage = 60;

        [Tooltip("How fast the monster charges at a wasted player")]
        public float chargeSpeed = 4.5f;

        [Tooltip("Seconds between attacks")]
        public float attackCooldown = 6f;

        
        [Header("Stare-down")]
        [Tooltip("Seconds of looking straight at the monster banish it")]
        public float stareTime = 2f;

        [Tooltip("How far away a stare can be")]
        public float stareRange = 25f;

        [Tooltip("How close you have to be to the middle of the screen")]
        public float stareAngle = 12f;

        [Tooltip("How long the monster stays gone")]
        public float banishTime = 20f;

        [Tooltip("How far away the monster reappears after beign banished")]
        public float banishDistance = 35f;


        [Header("Debug")]                                                       
        [Tooltip("Shows what the monster is doing.")] 
        public bool showDebug = true;                                             

        /// <summary>What the brain is doing, synced so the label works on every screen.</summary>
        [SyncVar] public string debugInfo; 

        /// <summary>True while it's been stared away: hidden on every screen and doing nothing.</summary>
        [SyncVar] public bool banished;


         private Renderer[] _renderers;
         private Color[] _baseColors;
         private MaterialPropertyBlock _block;
         private float _alpha;
         private float _appliedAlpha = -1f;
         private AudioSource _drone;
         private AudioSource _heartbeat;

         private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); 

         private NetworkIdentity _localPlayer;
         private DrunkEffects _localDrunk;
         private PlayerHealth _localHealth;


        private NavMeshAgent _agent;
        private bool _ready;
        private float _nextThink;
        private float _nextRoam;
        private PlayerHazing _target;

        private bool _grabbing;
        private float _nextGrabAllowed;

        private float _nextAttackAllowed;
        private readonly Dictionary<PlayerHazing, int> _wastedHits = new Dictionary<PlayerHazing, int>();
        private readonly List <PlayerHazing> _forget = new List<PlayerHazing>();

        private float _stareProgress;

        private float _banishedUntil;

        private const float ThinkInterval = 0.25f;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private Vector3 _lastPosition;
        private float _speed;

        /// <summary>Every game: switches the NavMeshAgent off (the server turns it on), starts it invisible, makes its sound loops.</summary>
        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            _lastPosition = transform.position;
            _agent = GetComponent<NavMeshAgent>();
            _agent.enabled = false;
            _renderers = GetComponentsInChildren<Renderer>(true);
            
            _block = new MaterialPropertyBlock();
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                Material m = _renderers[i].sharedMaterial;
                _baseColors[i] = m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
            }
            ApplyAlpha(0f);

            _drone = MakeLoop(droneClip, spatial: true);
            _heartbeat = MakeLoop(heartbeatClip, spatial: false);
        }

        /// <summary>Server: makes sure there's a NavMesh and puts it on walkable ground; without either it never becomes ready.</summary>
        public override void OnStartServer()
        {
            if (!RuntimeNavMesh.Ensure())
            {
                Debug.LogError("Couldn't build a NavMesh so it can't move", this);
                return;
            }
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                Debug.LogError("Move into the scene", this);
                return;
            }
            _agent.enabled = true;
            _agent.Warp(hit.position);
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
            _ready = true;
        }

        /// <summary>
        /// Every game: fades it in or out by your own drunk level, sets its sounds and animation. Server: runs Think a
        /// few times a second (unless frozen from the debug menu).
        /// </summary>
        private void Update()
        {
            UpdateFade(!banished && LocalDrunkLevel() >= buzzedLevel);
            UpdateSounds();
            UpdateAnimation();

            if (isServer && _ready && DonkaPhiPisa.UI.NPCFreeze.Hold(_agent, Frozen || DonkaPhiPisa.UI.NPCFreeze.All, ref _frozen)) return; // debug: frozen
            if (isServer && _ready && Time.time >= _nextThink)
            {
                _nextThink = Time.time + ThinkInterval;
                Think();
            }
        }

        //Function controls the brain of the monster
        private void Think()
        {
            if(_grabbing) return;
            
            ForgetRecovered();

            if (banished) {
                if (Time.time < _banishedUntil)
                {
                debugInfo = $"banished ({_banishedUntil - Time.time:0}s)";
                return;
                }
                banished = false;
            }

            if (UpdateStare())
            {
                return;
            }

            bool inLight = InFlashlightBeam();


            PlayerHazing previous = _target;
            _target = FindDrunkestPlayer(out float level);

            string info;
            if (_target != null)
            {
                if (level >= wastedLevel) {
                    //wasted = no following or grabbing, charges straight into attack
                    bool canAttack = Time.time >= _nextAttackAllowed && !inLight;
                    _agent.speed = chargeSpeed;
                    _agent.stoppingDistance = 0f;
                    _agent.isStopped = inLight;
                    _agent.SetDestination(_target.transform.position);

                    if (canAttack && FlatDistance(_target.transform.position) <= grabRange)
                    {
                        StartCoroutine(Attack(_target));
                        info = $"ATTACKING {_target.name}";
                    }
                    else if (inLight)
                    {
                        info = $"hesitating in the light ({_target.name})";
                    }
                    else
                    {
                        info = $"charging {_target.name} ({level:0.00})";
                    }
                }
                else
                {
                    bool canGrab = level >= grabLevel && Time.time >= _nextGrabAllowed && !inLight;

                    _agent.speed = huntSpeed;
                    _agent.stoppingDistance = canGrab ? 0f : followDistance;
                    _agent.isStopped = inLight;
                    _agent.SetDestination(_target.transform.position);

                    if (canGrab && FlatDistance(_target.transform.position) <= grabRange)
                    {
                        StartCoroutine(Grab(_target));
                        info = $"GRABBING {_target.name}";
                    }
                    else if (inLight)
                    {
                        info = $"hesitating in the light ({_target.name})";
                    }
                    else
                    {
                        info = canGrab ? $"hunting {_target.name} ({level:0.00})"
                            : $"following {_target.name} ({level:0.00})";
                    }
                }
            }

            else
            {
                _agent.isStopped = false;
                if (previous != null)
                {
                    _agent.ResetPath();
                }
                Roam();
                info = "roaming";
            }

            if (_stareProgress > 0f) info += $" [stare{_stareProgress:0.0}/{stareTime:0}]";

            if (info != debugInfo)
            {
                debugInfo = info;
            }
        }

        //Function makes the monster target player who is the most drunk (sober players not included)
        private PlayerHazing FindDrunkestPlayer(out float bestLevel)
        {
            PlayerHazing best = null;
            bestLevel = 0f;

            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (p == null || !p.IsAlive)
                {
                    continue;
                }
                
                PlayerConsumer consumer = p.GetComponent<PlayerConsumer>();
                if (consumer == null)
                {
                    continue;
                }
                float level = consumer.drunkLevel;

                if (level < buzzedLevel)
                {
                    continue;
                }
                if (level > bestLevel)
                {
                    bestLevel = level;
                    best = p;
                }

            }
            return best;
        }

        //Monster wanders around if no players around is drunk
        private void Roam()
        {
            _agent.stoppingDistance = 0f;
            _agent.speed = roamSpeed;
            if (Time.time < _nextRoam && _agent.hasPath)
            {
                return;
            }

            _nextRoam = Time.time + Random.Range(6f, 12f);
            Vector2 r = Random.insideUnitCircle * roamRadius;
            Vector3 guess = transform.position + new Vector3(r.x, 0f, r.y);

            if (NavMesh.SamplePosition(guess, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                _agent.SetDestination(hit.position);
            }
        }

        //<summmary> Screen go black, then hurt the player, drag them far away <summary>
        [Server]
        private IEnumerator Grab(PlayerHazing victim)
        {
            _grabbing = true;
            _agent.ResetPath();
            _nextGrabAllowed = Time.time + grabCooldown;

            //victims screen goes black
            TargetBlackout(victim.connectionToClient, blackoutTime);
            yield return new WaitForSeconds(0.5f);

            //while the screen is black
            if (victim != null && victim.IsAlive)
            {
                PlayerHealth health = victim.GetComponent<PlayerHealth>();
                if (health != null) {
                    health.TakeDamage(grabDamage, "blackout");
                }

                if (health != null && !health.isDead && FindDropSpot(victim.transform.position, minDragDistance, maxDragDistance, out Vector3 spot))
                {
                    Quaternion facing = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    health.ServerTeleport(spot, facing);
                }

                PlayerFlashlight flashlight = victim.GetComponent<PlayerFlashlight>();
                if (flashlight != null && Random.value < flashlightOffChance) flashlight.isOn = false;
            }
            _grabbing = false;
        }

        /// <summary> wasted player: first hit does lot of damage, second hit kills. </summary>
        [Server]
        private IEnumerator Attack(PlayerHazing victim)
        {
            _grabbing = true;
            _agent.ResetPath();
            _nextAttackAllowed = Time.time + attackCooldown;

            TargetAttacked(victim.connectionToClient);
            yield return new WaitForSeconds(0.3f);

            if (victim != null && victim.IsAlive)
            {
                PlayerHealth health = victim.GetComponent<PlayerHealth>();
                if (health != null)
                {
                    _wastedHits.TryGetValue(victim, out int hits);
                    hits++;
                    
                    if (hits >= 2)
                    {
                        health.TakeDamage(health.health, "blackout");
                        _wastedHits.Remove(victim);
                    }

                    else
                    {
                        _wastedHits[victim] = hits;
                        health.TakeDamage(wastedDamage, "blackout");
                        PlayerInventory inventory = victim.GetComponent<PlayerInventory>();
                        if (inventory != null)
                        {
                            inventory.TargetShowMessage("Sober up before you get killed");
                        }
                    }
                }
            }

            yield return new WaitForSeconds(0.5f);
            _grabbing = false;
        }

        /// <summary> Players who sobered up or died start from zero hits <summary>
        [Server]
        private void ForgetRecovered()
        {
            _forget.Clear();
            foreach (KeyValuePair<PlayerHazing, int> pair in _wastedHits)
            {
                PlayerHazing p = pair.Key;
                if (p == null || !p.IsAlive || DrunkLevelOf(p) < wastedLevel)
                {
                    _forget.Add(p);
                }
            }

            foreach (PlayerHazing p in _forget)
            {
                _wastedHits.Remove(p);
            }
        }

        private static float DrunkLevelOf(PlayerHazing p)
        {
        PlayerConsumer consumer = p.GetComponent<PlayerConsumer>();
        return consumer != null ? consumer.drunkLevel : 0f;
        }

        /// <summary>A random walkable spot 20-40 m away. Tries 15 times in case it lands in a wall or off the map. 
        /// If the monster can't find a new location, they just get hurt without moving location.</summary>
        [Server]
        private bool FindDropSpot(Vector3 from, float minDistance, float maxDistance, out Vector3 spot)
        {
            for (int i = 0; i < 15; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float distance = Random.Range(minDistance, maxDistance);

                Vector3 guess = from + new Vector3(dir.x, 0f, dir.y) * distance;

                if (NavMesh.SamplePosition(guess, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                {
                    spot = hit.position;
                    return true;
                }
            }
            spot = from;
            return false;
        }

        /// <summary> distance takes height into consideration so a player standing on something could still be considered close</summary>
    
        private float FlatDistance(Vector3 point)
        {
            Vector3 d = point - transform.position;
            d.y = 0f;
            return  d.magnitude;
        }

        private Vector3 Body => transform.position + Vector3.up * 1.3f;

        /// <summary>
        /// Server: fills the stare meter while any player stares at it (drains twice as fast otherwise) and banishes it
        /// once full. True if it was just banished.
        /// </summary>
        [Server]
        private bool UpdateStare()
        {
            bool staring = false;
            foreach (PlayerHazing p in PlayerHazing.NPCTargets)
            {
                if (IsStaringAtMe(p))
                {
                    staring = true;
                    break;
                }
            }

            if (staring)
            {
                _stareProgress += ThinkInterval;
            }
            else
            {
                _stareProgress = Mathf.Max(0f, _stareProgress - ThinkInterval * 2f);
            }

            if (_stareProgress >= stareTime)
            {
                Banish();
                return true;
            }
            return false;
        }


        /// <summary>Can this player see it, are they looking right at it, and is nothing in the way?</summary>
        [Server]
        private bool IsStaringAtMe(PlayerHazing p)
        {
            if (p == null || !p.IsAlive)
            {
                return false;
            }

            PlayerConsumer consumer = p.GetComponent<PlayerConsumer>();
            if (consumer == null)
            {
                return false;
            }

            float level = consumer.drunkLevel;
            if ((level < buzzedLevel) || level >= wastedLevel)
            {
                return false;
            }

            Vector3 eye = p.EyePosition;
            Vector3 toMe = Body - eye;
            if (toMe.magnitude > stareRange)
            {
                return false;
            }

            if (Vector3.Angle(LookDirection(p), toMe) > stareAngle) {
                return false;
            }

            return NPCVision.Clear(eye, Body);
        }


        /// <summary> flashlight syncs with how the player is looking </summary>
        private static Vector3 LookDirection(PlayerHazing p)
        {
            PlayerFlashlight flashlight = p.GetComponent<PlayerFlashlight>();
            return flashlight != null ? flashlight.Aim * Vector3.forward : p.transform.forward;
        }
        /// <summary>True if switched-on flashlight is pointing at it.</summary>
        [Server]
        private bool InFlashlightBeam()
        {
            foreach (PlayerFlashlight f in PlayerFlashlight.ServerFlashlights)
            {
                if (f == null || !f.isOn || f.IsDead) 
                {
                    continue;
                }

                Vector3 eye = f.Eyes != null ? f.Eyes.position : f.transform.position + Vector3.up * 1.5f;
                Vector3 toMe = Body - eye;
                if (toMe.magnitude > f.range) 
                {
                    continue;               
                }                    
                if (Vector3.Angle(f.Aim * Vector3.forward, toMe) > f.spotAngle * 0.5f)
                {
                    continue;
                }
                if (NPCVision.Clear(eye, Body))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Server: stared down. Drops its target, tells everyone (RpcBanished), and moves it far off for banishTime.</summary>
        private void Banish()
        {
            _stareProgress = 0f;
            banished = true;
            _banishedUntil = Time.time + banishTime;
            _target = null;

            _agent.isStopped = false;
            _agent.ResetPath();

            RpcBanished();
            if (FindDropSpot(transform.position, banishDistance, banishDistance + 15f, out Vector3 spot))
            {
                _agent.Warp(spot);
            }
            debugInfo = "BANISHED";
        }

        [TargetRpc]
        private void TargetBlackout(NetworkConnectionToClient target, float duration)
        {
            StartCoroutine(BlackoutScreen(duration));
        }

        /// <summary>The grabbed player's game: the grab sound, then black for <paramref name="duration"/> seconds and fades back.</summary>
        private IEnumerator BlackoutScreen(float duration)
        {
            if (grabClip != null)
            {
                AudioSource.PlayClipAtPoint(grabClip, ListenerPosition());
            }
            ScreenFader.FadeOut(0.4f, fadeInOnNextScene: false);
            yield return new WaitForSeconds(duration);
            ScreenFader.FadeIn(1.2f);
        }

        /// <summary>Victims screen after being attacked </summary>
        [TargetRpc]
        private void TargetAttacked(NetworkConnectionToClient target)
        {
            if (grabClip != null)
            {
                AudioSource.PlayClipAtPoint(grabClip, ListenerPosition());
            }
            StartCoroutine(HitBlink());

        }
        
        private IEnumerator HitBlink()
        {
            ScreenFader.FadeOut(0.08f, fadeInOnNextScene: false);
            yield return new WaitForSeconds(0.15f);
            ScreenFader.FadeIn(0.5f);
        }
    
        /// <summary>Your own drunk level on this game (0 if there's no local player or you're dead): decides whether you see it.</summary>
        private float LocalDrunkLevel()
        {
            NetworkIdentity local = NetworkClient.localPlayer;
            if (local == null)
            {
                return 0f;
            }

            if (local != _localPlayer)
            {
                _localPlayer = local;
                _localDrunk = local.GetComponentInChildren<DrunkEffects>(true); 
                _localHealth = local.GetComponentInChildren<PlayerHealth>(true); 
            }

            if (_localDrunk == null)
            {
                return 0f;
            }
            if (_localHealth != null && _localHealth.isDead)
            {
                return 0f;
            }
            return _localDrunk.Level;
        }

        private void UpdateFade(bool show)
        {
            float target = show ? 1f : 0f;
            _alpha = Mathf.MoveTowards(_alpha, target, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            ApplyAlpha(_alpha);
        }

        /// <summary>Sets how see-through its renderers are (hidden entirely at 0), only when the value changes.</summary>
        private void ApplyAlpha(float alpha)
        {
            if (Mathf.Approximately(alpha, _appliedAlpha))
            {
                return;
            }
            _appliedAlpha = alpha;

            bool drawn = alpha > 0.001f;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null)
                {
                    continue;
                }

                r.enabled = drawn;
                if (!drawn)
                {
                    continue;
                }

                Color c = _baseColors[i];
                c.a *= alpha;
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, c);
                r.SetPropertyBlock(_block);
            }
        }

        /// <summary> Audiosource starts silent. UpdateSounds sets the volume in every frame </summary>
        private AudioSource MakeLoop(AudioClip clip, bool spatial)
        {
            if (clip == null)
            {
                return null;
            }

            AudioSource s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            s.spatialBlend = spatial ? 1f : 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 2f;
            s.maxDistance = droneRange;
            s.Play();
            return s;
        }

        /// <summary>The drone fades with how visible it is to you; the heartbeat also gets louder the closer it is.</summary>
        private void UpdateSounds()
        {
            if (_drone != null)
            {
                _drone.volume = droneVolume * _alpha;
            }

            if (_heartbeat != null)
            {
                float closeness = 0f;
                if (_localPlayer != null)
                {
                    float distance = Vector3.Distance(_localPlayer.transform.position, transform.position);
                    closeness = 1f - Mathf.Clamp01(distance / heartbeatRange);
                }
                _heartbeat.volume = heartbeatVolume * closeness * _alpha;
            }
        }

        /// <summary> walk/run from how fast its moving </summary>
        private void UpdateAnimation()
        {
            Vector3 p = transform.position;
            float dt = Time.deltaTime;
            float v = dt > 0f ? new Vector2(p.x - _lastPosition.x, p.z - _lastPosition.z).magnitude / dt : 0f;
            _lastPosition = p;
            if (v > 15f)
            {
                v = 0f;
            }
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));

            if (animator != null)
            {
                animator.SetFloat(SpeedId, _speed);
            }
        }

        private Vector3 ListenerPosition()
        {
            Camera cam = Camera.main;
            return cam != null ? cam.transform.position : transform.position;
        }

        /// <summary> only players that can see it can hear it </summary>
        [ClientRpc]
        private void RpcBanished()
        {
            if (banishClip != null && _alpha > 0.0f)
            {
                AudioSource.PlayClipAtPoint(banishClip, transform.position);
            }
        }


        /// <summary>Every Blackout in this game right now (server and clients).</summary>
        public static readonly System.Collections.Generic.List<BlackoutMonster> Active = new System.Collections.Generic.List<BlackoutMonster>();

        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        private void OnDisable() => Active.Remove(this);

        private const string LabelKey = "blackout.label", LabelText = "Show Blackout", DebugGroup = "NPCs/Blackout";

        /// <summary>A waypoint over it (what it's doing, distance), pinned to the screen edge when it's off screen.
        /// Off unless "Show Blackout" is ticked in the debug menu (` key).</summary>
        private static bool ShowLabel => DonkaPhiPisa.UI.DebugOptions.Get(LabelKey, LabelText, false, DebugGroup);

        private const string FreezeKey = "blackout.freeze", FreezeText = "Freeze Blackout (host only)";
        private static bool Frozen => DonkaPhiPisa.UI.DebugOptions.Get(FreezeKey, FreezeText, false, DebugGroup, ignoreMaster: true);
        private bool _frozen;

        /// <summary>The checkbox is in the debug menu from the start, greyed out until it has spawned.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterDebugOption()
        {
            Active.Clear();
            DonkaPhiPisa.UI.DebugOptions.SetAvailability(LabelKey, LabelText, false, DebugGroup, () => Active.Count > 0, "not spawned yet");
            DonkaPhiPisa.UI.DebugOptions.SetAvailability(FreezeKey, FreezeText, false, DebugGroup, () => Active.Count > 0, "not spawned yet",
                ignoreMaster: true);
        }

        private void OnGUI()
        {
            if (!showDebug || !Debug.isDebugBuild || !ShowLabel) return;
            DonkaPhiPisa.UI.DebugWaypoint.Draw(transform.position + Vector3.up * 2.9f,
                "Blackout" + (string.IsNullOrEmpty(debugInfo) ? "" : "\n" + debugInfo), new Color(0.7f, 0.5f, 1f));
        }
    }
}