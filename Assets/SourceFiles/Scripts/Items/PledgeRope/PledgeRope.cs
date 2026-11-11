using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// One tied Pledge Rope: a length of rope between two ends.
    ///   End A is always the player who tied it.
    ///   End B is a teammate, an object (a world item, the donkey...) or a fixed point in the world (a tree, a post).
    ///
    /// Who does what:
    ///   - The SERVER creates and removes ropes (ServerTie / ServerUntie), pulls rigidbody objects tied to a player,
    ///     makes a creak NPCs can hear while the rope is taut, and unties ropes whose end disappeared or got
    ///     yanked impossibly far (respawn, teleport).
    ///   - Each PLAYER's own game pulls only that player (PlayerRopeTool): walk past the slack and you drag your
    ///     teammate while they drag you back. Two players pulling opposite ways is a tug-of-war.
    ///   - EVERY game draws the rope (sagging when slack, straight when taut, lying on the ground when it touches it).
    ///
    /// The link object is spawned from Resources/PledgeRope/PledgeRopeLink (Tools > Donka Phi Pisa > Items > Pledge Rope).
    /// </summary>
    public class PledgeRope : NetworkBehaviour
    {
        public const string ItemId = "pledge_rope";
        public const string LinkResource = "PledgeRope/PledgeRopeLink";

        [Header("Rope")]
        [Tooltip("How long a rope is (m). If you tie it to something further away than this, it gets the distance + a little slack.")]
        public float defaultLength = 6f;
        [Tooltip("Gets untied if its ends end up this many times its length apart (a respawn or teleport).")]
        public float breakFactor = 2.5f;

        [Header("Look")]
        public Material ropeMaterial;
        public float width = 0.032f;
        [Range(8, 48)] public int segments = 24;
        public Color fallbackColor = new Color(0.63f, 0.5f, 0.33f);

        [Header("Pulling objects (server)")]
        [Tooltip("How hard a taut rope yanks a tied object toward the player (per metre of stretch).")]
        public float objectPull = 45f;
        [Tooltip("Slows the object along the rope so it doesn't bounce like a rubber band.")]
        public float objectDamping = 6f;

        [Header("Noise")]
        [Tooltip("A taut rope creaks: NPCs hear it this far away (m). 0 = silent.")]
        public float creakRange = 8f;

        // ---------------- synced state ----------------

        /// <summary>The player who tied it.</summary>
        [SyncVar] public NetworkIdentity endA;
        /// <summary>A teammate or an object, or null for a fixed point in the world.</summary>
        [SyncVar] public NetworkIdentity endB;
        /// <summary>endB == null: the world point it's tied to. Otherwise: the point on endB, in endB's local space.</summary>
        [SyncVar] public Vector3 anchor;
        [SyncVar] public bool endBWasSet; // tells "fixed point" apart from "the object it was tied to is gone"
        [SyncVar] public float length = 6f;

        /// <summary>Every tied rope in the game (on every client and the server).</summary>
        public static readonly List<PledgeRope> All = new List<PledgeRope>();

        private LineRenderer _line;
        private Vector3[] _points;
        private float _sag;          // current sag (smoothed), so the rope swings into shape instead of snapping
        private float _sagVelocity;
        private float _nextCreak;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        // =====================================================================
        // Ends (works on every game)
        // =====================================================================

        public enum EndKind { Point, Player, Object }

        public EndKind KindB => endB == null ? EndKind.Point : IsPlayer(endB) ? EndKind.Player : EndKind.Object;

        /// <summary>Is <paramref name="id"/> one of the ends?</summary>
        public bool Involves(NetworkIdentity id) => id != null && (endA == id || endB == id);

        /// <summary>The end that isn't <paramref name="me"/>.</summary>
        public NetworkIdentity Other(NetworkIdentity me) => endA == me ? endB : endA;

        /// <summary>Where end A attaches right now.</summary>
        public Vector3 PositionA => PlayerAttach(endA);

        /// <summary>Where end B attaches right now.</summary>
        public Vector3 PositionB
        {
            get
            {
                if (endB == null) return anchor;
                if (IsPlayer(endB)) return PlayerAttach(endB);
                return endB.transform.TransformPoint(anchor);
            }
        }

        /// <summary>Where the rope attaches on the end belonging to <paramref name="id"/>.</summary>
        public Vector3 PositionOf(NetworkIdentity id) => id == endA ? PositionA : PositionB;

        public static bool IsPlayer(NetworkIdentity id) =>
            id != null && id.GetComponentInChildren<FirstPersonController>(true) != null;

        /// <summary>A player's waist, or their hips while they're a ragdoll (dead, knocked down).</summary>
        public static Vector3 PlayerAttach(NetworkIdentity player)
        {
            if (player == null) return Vector3.zero;
            var ragdoll = player.GetComponentInChildren<DonkaPhiPisa.Characters.PlayerRagdoll>(true);
            if (ragdoll != null && ragdoll.Hips != null) return ragdoll.Hips.position;

            FirstPersonController fpc = player.GetComponentInChildren<FirstPersonController>(true);
            Transform body = fpc != null ? fpc.transform : player.transform;
            float height = fpc != null && fpc.TryGetComponent(out CharacterController cc) ? cc.height : 1.8f;
            return body.position + Vector3.up * (height * 0.55f);
        }

        /// <summary>
        /// For the player end <paramref name="me"/>: how much of the stretch they take (0..1).
        /// A fixed point or something they can't move = all of it (a tether); a teammate = half (you drag each other);
        /// a light object = almost none (it comes to you), a heavy one = more.
        /// </summary>
        public float ShareFor(NetworkIdentity me)
        {
            NetworkIdentity other = Other(me);
            if (other == null) return 1f;
            if (IsPlayer(other)) return 0.5f;
            if (!other.TryGetComponent(out Rigidbody body) || body.isKinematic) return 1f;
            float mass = other.TryGetComponent(out WorldItem item) && item.item != null ? item.item.weight : body.mass;
            return Mathf.Clamp(mass / (mass + 70f), 0.02f, 0.9f);
        }

        // =====================================================================
        // Drawing (every game)
        // =====================================================================

        private void Start()
        {
            if (!TryGetComponent(out _line)) _line = gameObject.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = segments + 1;
            _line.widthMultiplier = width;
            _line.numCapVertices = 2;
            _line.numCornerVertices = 2;
            _line.textureMode = LineTextureMode.Tile;
            _line.textureScale = new Vector2(1f / (width * 6f), 1f); // one twist of the rope texture every ~20 cm
            _line.generateLightingData = true;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (ropeMaterial != null) _line.sharedMaterial = ropeMaterial;
            else
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                var m = new Material(lit);
                m.SetColor("_BaseColor", fallbackColor);
                m.SetColor("_Color", fallbackColor);
                m.SetFloat("_Smoothness", 0.1f);
                _line.sharedMaterial = m;
            }
            _points = new Vector3[segments + 1];
        }

        private void LateUpdate()
        {
            if (_line == null || endA == null) { if (_line != null) _line.enabled = false; return; }
            _line.enabled = true;

            Vector3 a = PositionA, b = PositionB;
            float d = Vector3.Distance(a, b);

            // a parabola with the rope's length: slack rope sags (sag ≈ sqrt(3·d·slack/8)), a taut one is straight
            float slack = Mathf.Max(0f, length - d);
            float target = Mathf.Sqrt(3f * Mathf.Max(d, 0.3f) * slack / 8f);
            _sag = Mathf.SmoothDamp(_sag, target, ref _sagVelocity, 0.25f);

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * (_sag * 4f * t * (1f - t));
                // rope lying on the ground: don't let it sink through
                if (i > 0 && i < segments && GroundBelow(p, out float groundY)) p.y = Mathf.Max(p.y, groundY + width * 0.6f);
                _points[i] = p;
            }
            _line.SetPositions(_points);
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        private static bool GroundBelow(Vector3 p, out float y)
        {
            y = 0f;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.6f, Vector3.down, GroundHits, 3f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                // players and rigidbody props don't count as ground
                Collider c = GroundHits[i].collider;
                if (c is CharacterController || c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                if (GroundHits[i].distance < best) { best = GroundHits[i].distance; y = GroundHits[i].point.y; found = true; }
            }
            return found;
        }

        // =====================================================================
        // Server
        // =====================================================================

        private void FixedUpdate()
        {
            if (!isServer) return;

            // an end disappeared (left the game, the object was picked up or destroyed): the rope falls off
            if (endA == null || endBWasSet && endB == null) { ServerUntie(this, endA); return; }

            Vector3 a = PositionA, b = PositionB;
            float d = Vector3.Distance(a, b);
            if (d > length * breakFactor && d > length + 6f) { ServerUntie(this, endA); return; }

            float stretch = d - length;
            if (stretch <= 0f) return;

            // a player yanks a loose object toward them
            if (endB != null && !IsPlayer(endB) && endB.TryGetComponent(out Rigidbody body) && !body.isKinematic)
            {
                Vector3 dir = (a - b) / d;
                float along = Vector3.Dot(body.linearVelocity, dir);
                float scale = 70f / (70f + body.mass);
                body.AddForce(dir * (objectPull * stretch * scale - objectDamping * Mathf.Min(0f, along)), ForceMode.Acceleration);
                body.WakeUp();
            }

            // a taut rope creaks
            if (creakRange > 0f && stretch > 0.25f && Time.time >= _nextCreak)
            {
                _nextCreak = Time.time + 1.5f;
                NoiseEvents.ServerMake((a + b) * 0.5f, creakRange, endA.gameObject);
            }
        }

        /// <summary>
        /// Server: <paramref name="player"/> ties the rope they're holding to <paramref name="target"/>
        /// (a teammate or an object; null = the fixed world point <paramref name="point"/>).
        /// Takes one Pledge Rope from their selected slot. Returns the new rope, or null if it couldn't.
        /// </summary>
        [Server]
        public static PledgeRope ServerTie(PlayerInventory player, NetworkIdentity target, Vector3 point)
        {
            if (player == null) return null;
            NetworkIdentity me = player.GetComponentInParent<NetworkIdentity>();
            if (me == null || target == me) return null;
            if (player.SelectedItem == null || player.SelectedItem.itemId != ItemId) return null;

            GameObject prefab = Resources.Load<GameObject>(LinkResource);
            if (prefab == null)
            {
                Debug.LogError($"[PledgeRope] Missing Resources/{LinkResource}. Run Tools > Donka Phi Pisa > Items > Pledge Rope > Set Up Pledge Rope.");
                return null;
            }

            // don't trust the client: it has to be within arm's reach
            Vector3 attach = target == null ? point : IsPlayer(target) ? PlayerAttach(target) : point;
            if (Vector3.Distance(PlayerAttach(me), attach) > 4f) return null;
            if (!player.TryRemoveFromSlot(player.selectedSlot, 1)) return null;

            GameObject go = Instantiate(prefab);
            PledgeRope rope = go.GetComponent<PledgeRope>();
            rope.endA = me;
            rope.endB = target;
            rope.endBWasSet = target != null;
            rope.anchor = target == null ? point : IsPlayer(target) ? Vector3.zero : target.transform.InverseTransformPoint(point);
            rope.length = Mathf.Max(rope.defaultLength, Vector3.Distance(PlayerAttach(me), attach) + 0.5f);
            NetworkServer.Spawn(go);

            player.TargetShowMessage(target == null ? "Tied the rope" : IsPlayer(target) ? "Tied the rope to your teammate" : "Tied the rope");
            if (target != null && IsPlayer(target) && target.GetComponentInChildren<PlayerInventory>() is { } other)
                other.TargetShowMessage("You've been roped!");
            return rope;
        }

        /// <summary>
        /// Server: removes <paramref name="rope"/>. The rope goes back into <paramref name="giveTo"/>'s inventory
        /// (or falls at their feet if it's full, or where the rope was if nobody is left).
        /// </summary>
        [Server]
        public static void ServerUntie(PledgeRope rope, NetworkIdentity giveTo)
        {
            if (rope == null || !rope.isServer) return;
            Vector3 dropAt = giveTo != null ? PlayerAttach(giveTo) : rope.endB == null ? rope.anchor : rope.PositionB;
            NetworkServer.Destroy(rope.gameObject);

            ItemData item = ItemDatabase.Get(ItemId);
            if (item == null) return;
            PlayerInventory inventory = giveTo != null ? giveTo.GetComponentInChildren<PlayerInventory>() : null;
            if (inventory != null && inventory.TryAdd(item, 1) == 0)
            {
                inventory.TargetShowMessage("Untied the rope");
                return;
            }
            if (item.worldPrefab == null) return;
            GameObject dropped = Instantiate(item.worldPrefab, dropAt + Vector3.up * 0.2f, Quaternion.identity);
            if (dropped.TryGetComponent(out WorldItem worldItem)) { worldItem.item = item; worldItem.amount = 1; }
            NetworkServer.Spawn(dropped);
        }

        /// <summary>Server: <paramref name="player"/> unties the rope they're on that's closest to them. False if they aren't on one.</summary>
        [Server]
        public static bool ServerUntieNearest(NetworkIdentity player)
        {
            PledgeRope best = null;
            float bestD = float.MaxValue;
            Vector3 me = PlayerAttach(player);
            foreach (PledgeRope r in All)
            {
                if (!r.Involves(player)) continue;
                NetworkIdentity other = r.Other(player);
                float d = Vector3.Distance(me, other == null ? r.anchor : r.PositionOf(other));
                if (d < bestD) { bestD = d; best = r; }
            }
            if (best == null) return false;
            ServerUntie(best, player);
            return true;
        }

        // =====================================================================
        // Registering the link prefab with Mirror (so no scene needs setting up by hand)
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterPrefabs()
        {
            Register();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Register();

        private static void Register()
        {
            NetworkManager manager = NetworkManager.singleton != null ? NetworkManager.singleton : Object.FindFirstObjectByType<NetworkManager>();
            Add(manager, Resources.Load<GameObject>(LinkResource));
            ItemData item = ItemDatabase.Get(ItemId);
            if (item != null) Add(manager, item.worldPrefab);
        }

        private static void Add(NetworkManager manager, GameObject prefab)
        {
            if (prefab == null) return;
            if (manager != null && !manager.spawnPrefabs.Contains(prefab)) manager.spawnPrefabs.Add(prefab);
            // already connected: register directly
            if (NetworkClient.active && prefab.TryGetComponent(out NetworkIdentity id) && !NetworkClient.prefabs.ContainsKey(id.assetId))
                NetworkClient.RegisterPrefab(prefab);
        }
    }
}
