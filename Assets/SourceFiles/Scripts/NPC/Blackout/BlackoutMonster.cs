using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Health;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using DonkaPhiPisa.Flashlight;
using DonkaPhiPisa.UI;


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

        [Header("Movement")]
        [Tooltip("Monsters movement when nobody is drunk enough to hunt).")]
        public float roamSpeed = 1.2f;

        [Tooltip("Monsters radius when roaming around).")]
        public float roamRadius = 25f;

        [Tooltip("Monsters movement when hunting a drunk player).")]
        public float huntSpeed = 3f;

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

        [Header("Debug")]                                                       
        [Tooltip("Shows what the monster is doing.")] 
        public bool showDebug = true;                                             

        /// <summary>What the brain is doing, synced so the label works on every screen.</summary>
        [SyncVar] public string debugInfo; 

         private Renderer[] _renderers;
         private bool _visible = true;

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

        private const float ThinkInterval = 0.25f;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.enabled = false;
            _renderers = GetComponentsInChildren<Renderer>(true);
            SetVisible(false);
        }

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

        private void Update()
        {
            SetVisible(LocalDrunkLevel() >= buzzedLevel);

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

            PlayerHazing previous = _target;
            _target = FindDrunkestPlayer(out float level);

            string info;
            if (_target != null)
            {
                bool canGrab = level >=  grabLevel && Time.time >= _nextGrabAllowed;

                _agent.speed = huntSpeed;
                _agent.stoppingDistance = canGrab ? 0f : followDistance;
                _agent.SetDestination(_target.transform.position);

                if (canGrab && FlatDistance(_target.transform.position) <= grabRange)
                {
                    StartCoroutine(Grab(_target));
                    info = $"GRABBING {_target.name}";
                }
                else
                {
                    info = canGrab ? $"hunting {_target.name} ({level:0.00})"
                        : $"following {_target.name} ({level:0.00})";
                }
            }

            else
            {
                if (previous != null)
                {
                    _agent.ResetPath();
                }
                Roam();
                info = "roaming";
            }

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

            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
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
                    health.TakeDamage(grabDamage);
                }
                    
                if (health != null && !health.isDead && FindDropSpot(victim.transform.position, out Vector3 spot))
                {
                    Quaternion facing = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    health.ServerTeleport(spot, facing);
                }

                PlayerFlashlight flashlight = victim.GetComponent<PlayerFlashlight>();
                if (flashlight != null && Random.value < flashlightOffChance) flashlight.isOn = false;
            }
            _grabbing = false;
        }

        /// <summary>A random walkable spot 20-40 m away. Tries 15 times in case it lands in a wall or off the map. 
        /// If the monster can't find a new location, they just get hurt without moving location.</summary>
        [Server]
        private bool FindDropSpot(Vector3 from, out Vector3 spot)
        {
            for (int i = 0; i < 15; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float distance = Random.Range(minDragDistance, maxDragDistance);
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

        [TargetRpc]
        private void TargetBlackout(NetworkConnectionToClient target, float duration)
        {
            StartCoroutine(BlackoutScreen(duration));
        }

        private IEnumerator BlackoutScreen(float duration)
        {
            ScreenFader.FadeOut(0.4f, fadeInOnNextScene: false);
            yield return new WaitForSeconds(duration);
            ScreenFader.FadeIn(1.2f);
        }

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

        private void SetVisible (bool visible)
        {
            if (visible == _visible) return;
            _visible = visible;

            foreach (Renderer r in _renderers) {
                if (r != null) r.enabled = visible;

            }
        }

        private GUIStyle _debugStyle;

        private void OnGUI()
        {
            if (!showDebug || !Debug.isDebugBuild) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.9f);
            if (screen.z < 0f) return; // behind the camera

            _debugStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
            _debugStyle.normal.textColor = new Color(0.7f, 0.5f, 1f); // purple, so it's not confused with the frat brother's yellow
            GUI.Label(new Rect(screen.x - 150f, Screen.height - screen.y - 30f, 300f, 40f), "[Blackout] " + debugInfo, _debugStyle);
        }
    }
}