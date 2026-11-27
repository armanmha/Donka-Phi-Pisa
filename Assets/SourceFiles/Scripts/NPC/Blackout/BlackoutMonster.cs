using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Health;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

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

        [Header("Movement")]
        [Tooltip("Monsters movement when nobody is drunk enough to hunt).")]
        public float roamSpeed = 1.2f;

        [Tooltip("Monsters radius when roaming around).")]
        public float roamRadius = 25f;

        [Tooltip("Monsters movement when hunting a drunk player).")]
        public float huntSpeed = 3f;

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
            PlayerHazing previous = _target;
            _target = FindDrunkestPlayer(out float level);

            string info;
            if (_target != null)
            {
                _agent.speed = huntSpeed;
                _agent.SetDestination(_target.transform.position);
                info = $"hunting {_target.name} ({level:0.00})";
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