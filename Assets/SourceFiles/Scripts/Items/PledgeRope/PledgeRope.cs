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
    ///   - The rope WRAPS around walls, corners and trees instead of going through them: the server adds a bend where
    ///     it catches on something and takes it away once the way is clear again (see Wrapping). Every game also works out
    ///     the wrapping itself, every frame, for the rope it draws and the pull on its own player, so the rope bends onto
    ///     a corner the moment it touches it instead of a network trip later. The server's bends are synced: they pull
    ///     objects, and start the rope off for players who join late. The rope's length is measured along the bends,
    ///     and each end is pulled toward its nearest bend, not straight at the other end.
    ///
    /// The link object is spawned from Resources/PledgeRope/PledgeRopeLink (Tools > Donka Phi Pisa > Items > Pledge Rope).
    /// </summary>
    /// <summary>
    /// One place the rope bends around something. On a thing that stays put (a wall, a tree): <see cref="point"/> is in
    /// the world and <see cref="netId"/> is 0. On something networked that moves (the donkey, a chair, a door):
    /// <see cref="netId"/> is that object and <see cref="point"/> is on it, in its own local space, so the bend moves with it.
    /// </summary>
    public struct RopeBend
    {
        public uint netId;
        public Vector3 point;
    }

    public class PledgeRope : NetworkBehaviour
    {
        public const string ItemId = "pledge_rope";
        public const string LinkResource = "PledgeRope/PledgeRopeLink";

        [Header("Rope")]
        [Tooltip("How long a rope is (m). If you tie it to something further away than this, it gets the distance + a little slack.")]
        public float defaultLength = 6f;
        [Tooltip("Gets untied if its ends end up this many times its length apart (a respawn or teleport).")]
        public float breakFactor = 2.5f;

        [Header("Wrapping around things")]
        [Tooltip("How far from a corner the rope bends (m). A bit more than the rope's thickness, so it doesn't clip.")]
        public float wrapOffset = 0.03f;
        [Tooltip("A bend comes off once a sphere this thick (m) fits between its neighbours. Smaller than Wrap Offset, so it doesn't flicker on and off.")]
        public float unwrapRadius = 0.02f;
        [Tooltip("At most this many bends (a rope wound round and round a tree stops wrapping after this).")]
        [Range(1, 32)] public int maxBends = 16;
        [Tooltip("How fast a bend slides up or down a trunk, post or corner to where the pulled rope wants to sit (m/s). It slips off the top of anything too short.")]
        public float slideSpeed = 6f;
        [Tooltip("Once the rope goes round something it hugs it, the way a real rope grips a post: this much of its slack is taken up (0 = hangs as loose as ever, 1 = tight).")]
        [Range(0f, 1f)] public float wrappedTension = 0.75f;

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

        [Header("Hanging rope (thrown and caught)")]
        [Tooltip("How quickly a swing dies down on its own (per second). Lower = it keeps swinging longer.")]
        public float swingDamping = 1.6f;
        [Tooltip("How quickly it dies down while nobody's on it.")]
        public float idleDamping = 1.2f;
        [Tooltip("How much of its speed it keeps when it swings into a wall (0 = stops dead, 1 = bounces right back).")]
        [Range(0f, 1f)] public float wallBounce = 0.1f;
        [Tooltip("How much a climber running into it sets it swinging (0 = not at all, 1 = all of their speed).")]
        [Range(0f, 1f)] public float grabMomentum = 0.25f;
        [Tooltip("Fastest a grab can set it swinging (m/s).")]
        public float maxGrabSwing = 1.2f;

        [Header("Debug")]
        [Tooltip("Draws the rope's bends in the Scene view (yellow = a bend, cyan = the straight pieces) and lists them in the Inspector's debug text.")]
        public bool showBends;
        [Tooltip("Read only: this game's bends right now (height in brackets).")]
        [TextArea(2, 8)] public string bendsDebug;

        [Header("Noise")]
        [Tooltip("A taut rope creaks: NPCs hear it this far away (m). 0 = silent.")]
        public float creakRange = 8f;

        [Header("Hauling in (hold left-click on your rope)")]
        [Tooltip("How fast a player hauls the rope in or lets it out (m/s).")]
        public float reelSpeed = 1.2f;
        [Tooltip("It can't be hauled in shorter than this (m).")]
        public float minLength = 1.5f;
        [Tooltip("Once nobody's hauling it, it slides back out to the length it was tied with this fast (m/s).")]
        public float returnSpeed = 3f;

        // ---------------- synced state ----------------

        /// <summary>The player who tied it.</summary>
        [SyncVar] public NetworkIdentity endA;
        /// <summary>A teammate or an object, or null for a fixed point in the world.</summary>
        [SyncVar] public NetworkIdentity endB;
        /// <summary>endB == null: the world point it's tied to. Otherwise: the point on endB, in endB's local space.</summary>
        [SyncVar] public Vector3 anchor;
        [SyncVar] public bool endBWasSet; // tells "fixed point" apart from "the object it was tied to is gone"
        [SyncVar] public float length = 6f;
        /// <summary>A thrown rope that caught on a ledge or over a beam: fixed at the top (end B, a world point) and hanging down to
        /// <see cref="anchorA"/> at the bottom, tied to nobody. Anyone can climb it.</summary>
        [SyncVar] public bool hanging;
        /// <summary>hanging: the bottom end, lying on the ground where it was thrown from.</summary>
        [SyncVar] public Vector3 anchorA;
        /// <summary>Thrown with G (still flying to its coil, or hanging): the coil is the rope, so it's never given back twice.</summary>
        [SyncVar] public bool thrown;
        /// <summary>hanging: how much rope hangs down from the edge it goes over (the rest lies on the ground).</summary>
        [SyncVar] public float hangLength;
        /// <summary>hanging: who's climbing it (one at a time), or null.</summary>
        [SyncVar] public NetworkIdentity climber;
        /// <summary>Who's hauling it in (or letting it out) right now, or null. They brace: the rope doesn't drag them.</summary>
        [SyncVar] public NetworkIdentity reeler;
        /// <summary>1 = hauling in (shorter); 0 = not. When nobody's hauling, it slides back out to the length it was tied with.</summary>
        [SyncVar] public sbyte reelDirection;
        private float _fullLength; // server: the length it was tied with (it can be let back out to this)

        /// <summary>How far above a climber's feet their hands are on the rope (m).</summary>
        public const float ClimbHandHeight = 1.35f;
        /// <summary>Where the rope bends around things, in order from end A to end B (the server decides). Use <see cref="BendAt"/> for where one is now.</summary>
        public readonly SyncList<RopeBend> bends = new SyncList<RopeBend>();

        // a client's own bends, worked out every frame from what it sees (the server and host use the synced ones)
        private readonly List<RopeBend> _localBends = new List<RopeBend>();

        /// <summary>The bends this game goes by: the synced ones on the server/host, its own on a client.</summary>
        public IList<RopeBend> View => isServer || hanging ? (IList<RopeBend>)bends : _localBends; // a hanging rope's bends don't move: everyone uses the synced ones

        public override void OnStartClient()
        {
            // a client starts from the server's bends (joined while the rope was already wrapped round things)
            if (isServer) return;
            _localBends.Clear();
            foreach (RopeBend b in bends) _localBends.Add(b);
        }

        /// <summary>Every tied rope in the game (on every client and the server).</summary>
        public static readonly List<PledgeRope> All = new List<PledgeRope>();

        private LineRenderer _line;
        private readonly List<Vector3> _draw = new List<Vector3>();
        private float _slack;          // slack (smoothed), so the rope swings into shape instead of snapping
        private float _slackVelocity;
        private float _nextCreak;
        private Vector3 _prevA, _prevB; // server: where the ends were last tick, to find the corner the rope caught on
        private bool _hasPrev;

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
        public Vector3 PositionA => hanging ? HangEnd : PlayerAttach(endA);

        /// <summary>Can players climb it? A hanging rope (thrown up and caught at the top).</summary>
        public bool Climbable => hanging;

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

        /// <summary>Where bend <paramref name="i"/> is right now (bends on moving things move with them).</summary>
        public Vector3 BendAt(int i)
        {
            RopeBend b = View[i];
            if (b.netId == 0) return b.point;
            return TryFind(b.netId, out NetworkIdentity owner) ? owner.transform.TransformPoint(b.point) : b.point;
        }

        private static bool TryFind(uint netId, out NetworkIdentity id)
        {
            id = null;
            if (NetworkServer.active && NetworkServer.spawned.TryGetValue(netId, out id) && id != null) return true;
            return NetworkClient.spawned.TryGetValue(netId, out id) && id != null;
        }

        /// <summary>The next point along the rope from <paramref name="me"/>'s end: the nearest bend, or the other end. A pull goes this way.</summary>
        public Vector3 NeighborOf(NetworkIdentity me)
        {
            int n = View.Count;
            if (me == endA) return n > 0 ? BendAt(0) : PositionB;
            return n > 0 ? BendAt(n - 1) : PositionA;
        }

        /// <summary>How long the rope is between its ends right now, measured along its bends.</summary>
        public float PathLength(Vector3 a, Vector3 b)
        {
            float total = 0f;
            Vector3 last = a;
            for (int i = 0; i < View.Count; i++) { Vector3 p = BendAt(i); total += Vector3.Distance(last, p); last = p; }
            return total + Vector3.Distance(last, b);
        }

        /// <summary>How far past its length the rope is stretched right now (negative = slack).</summary>
        public float Stretch => PathLength(PositionA, PositionB) - length;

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

        /// <summary>Sets up the LineRenderer that draws the rope; without a rope material it makes a plain lit one in the fallback colour.</summary>
        private void Start()
        {
            if (!TryGetComponent(out _line)) _line = gameObject.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.widthMultiplier = width;
            _line.numCapVertices = 2;
            _line.numCornerVertices = 5; // rounded where it bends round a corner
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
        }

        /// <summary>
        /// Every game, every frame: draws the rope. A hanging rope swings and flops as a chain; a tied one wraps round
        /// corners, sags with its slack and lies on whatever is under it.
        /// </summary>
        private void LateUpdate()
        {
            if (_line == null || (!hanging && endA == null)) { if (_line != null) _line.enabled = false; return; }
            _line.enabled = true;
            if (hanging) { SimulateHang(Time.deltaTime); DrawHanging(); return; }

            Vector3 a = PositionA, b = PositionB;
            _lastFreeA = a;
            _hasLastFreeA = true;
            Wrap(a, b); // every frame, from what this game sees, so it bends onto a corner the moment it touches it
            float total = PathLength(a, b);
            _slack = Mathf.SmoothDamp(_slack, HangingSlack(Mathf.Max(0f, length - total), View.Count), ref _slackVelocity, 0.25f);

            // each straight stretch between bends sags with its share of the slack:
            // a parabola as long as that piece of rope (sag ≈ sqrt(3·d·slack/8)); a taut rope is straight
            _draw.Clear();
            int bendCount = View.Count;
            int pieces = bendCount + 1;
            Vector3 from = a;
            for (int k = 0; k < pieces; k++)
            {
                Vector3 to = k < bendCount ? BendAt(k) : b;
                float d = Vector3.Distance(from, to);
                float slack = total > 0.001f ? _slack * d / total : 0f;
                float sag = Mathf.Sqrt(3f * Mathf.Max(d, 0.3f) * slack / 8f);
                int steps = Mathf.Clamp(Mathf.RoundToInt(d / 0.25f), 2, segments);
                for (int i = 0; i < steps; i++)
                {
                    float t = i / (float)steps;
                    Vector3 straight = Vector3.Lerp(from, to, t);
                    float drop = sag * 4f * t * (1f - t);
                    Vector3 p = straight + Vector3.down * drop;
                    // slack rope lies on whatever is under it (the floor, a table, a rock) instead of sinking through:
                    // look down from the straight line, which is always above it, as far as the rope hangs
                    if (i > 0 && drop > 0.001f && SurfaceBelow(straight, drop + width, out float surfaceY))
                        p.y = Mathf.Max(p.y, surfaceY + width * 0.6f);
                    _draw.Add(p);
                }
                from = to;
            }
            _draw.Add(b);
            _line.positionCount = _draw.Count;
            for (int i = 0; i < _draw.Count; i++) _line.SetPosition(i, _draw[i]);
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        /// <summary>The highest solid surface up to <paramref name="depth"/> below <paramref name="from"/>.</summary>
        private bool SurfaceBelow(Vector3 from, float depth, out float y)
        {
            y = 0f;
            int n = Physics.RaycastNonAlloc(from + Vector3.up * 0.05f, Vector3.down, GroundHits, depth + 0.05f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (!IsSurface(GroundHits[i].collider)) continue;
                if (GroundHits[i].distance < best) { best = GroundHits[i].distance; y = GroundHits[i].point.y; found = true; }
            }
            return found;
        }

        /// <summary>Something the rope can lie on: anything solid except players (it would sit on their heads) and loose items.</summary>
        private bool IsSurface(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            NetworkIdentity id = c.GetComponentInParent<NetworkIdentity>();
            if (id != null && (IsPlayer(id) || id.GetComponent<WorldItem>() != null)) return false;
            return id != null || c.attachedRigidbody == null || c.attachedRigidbody.isKinematic;
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>
        /// Server only: unties the rope when an end disappears or is yanked impossibly far, hauls it in or lets it back out,
        /// pulls a loose object on the end toward the player, and makes a taut rope creak for NPCs to hear.
        /// </summary>
        private void FixedUpdate()
        {
            if (!isServer) return;

            // an end disappeared (left the game, the object was picked up or destroyed): the rope falls off
            if (!hanging && endA == null) { ServerUntie(this, null); return; }
            if (endBWasSet && endB == null) { ServerUntie(this, endA, giveBack: !thrown); return; } // a thrown coil picked up mid-air is already the rope

            Vector3 a = PositionA, b = PositionB;
            float d = Vector3.Distance(a, b);
            if (!hanging && d > length * breakFactor && d > length + 6f) { ServerUntie(this, endA); return; }

            if (hanging) return; // nobody's tied to it: nothing to pull

            // someone hauling it in hand over hand (or letting it out): the rope gets shorter, so the other end comes to them
            if (reeler != null && !Involves(reeler)) { reeler = null; reelDirection = 0; }
            if (reeler != null && reelDirection != 0)
            {
                if (_fullLength <= 0f) _fullLength = Mathf.Max(length, defaultLength);
                float next = length - reelDirection * reelSpeed * Time.fixedDeltaTime;
                length = Mathf.Clamp(next, Mathf.Min(minLength, length), Mathf.Max(_fullLength, length));
            }
            // let go: it slides back out to the length it was tied with
            else if (_fullLength > 0f && length < _fullLength)
                length = Mathf.MoveTowards(length, _fullLength, returnSpeed * Time.fixedDeltaTime);

            float stretch = PathLength(a, b) - length;
            if (stretch <= 0f) return;

            // a player yanks a loose object toward them (toward the nearest bend, if the rope goes round something)
            Vector3 towardA = (bends.Count > 0 ? BendAt(bends.Count - 1) : a) - b; // on the server View is the synced bends
            if (endB != null && !IsPlayer(endB) && endB.TryGetComponent(out Rigidbody body) && !body.isKinematic && towardA.sqrMagnitude > 0.0001f)
            {
                Vector3 dir = towardA.normalized;
                float along = Vector3.Dot(body.linearVelocity, dir);
                float scale = 70f / (70f + body.mass);
                body.AddForce(dir * (objectPull * stretch * scale - objectDamping * Mathf.Min(0f, along)), ForceMode.Acceleration);
                body.WakeUp();
            }

            // a taut rope creaks
            if (creakRange > 0f && stretch > 0.25f && Time.time >= _nextCreak)
            {
                _nextCreak = Time.time + 1.5f;
                NoiseEvents.ServerMake((a + b) * 0.5f, creakRange, endA != null ? endA.gameObject : null);
            }
        }

        // =====================================================================
        // Wrapping
        // =====================================================================
        //
        // Runs every frame on every game (on its own bends, see View).
        // The rope is a chain of straight pieces: end A, the bends, end B. Each frame:
        //  1. Unwrap: a bend whose two neighbours can see each other again (a thin sphere fits between them) comes off,
        //     and so does one on an object that's gone.
        //  2. Wrap: a piece that now goes through something gets a new bend.
        //     - An end moved and dragged the rope onto a corner: go back to where the ends were last tick (when that piece
        //       was clear) and search in between for the moment it first touched. That line grazes the corner, so the
        //       bend goes just outside it.
        //     - Something moved into the rope (the donkey walked through it), or there's no clear moment to go back to:
        //       the bend goes around that object, on the side the rope passes it (or the side it's moving toward).
        // Everything solid counts except players, loose items and what the rope is tied to. A bend on something networked
        // (the donkey, a chair, a door) is stored on that object, so it moves with it.

        private static readonly RaycastHit[] WrapHits = new RaycastHit[16];
        private readonly List<Vector3> _now = new List<Vector3>();
        private readonly List<Vector3> _was = new List<Vector3>();

        /// <summary>Updates this game's bends (<see cref="View"/>) for the ends at <paramref name="a"/> and <paramref name="b"/>.</summary>
        private void Wrap(Vector3 a, Vector3 b)
        {
            IList<RopeBend> bends = View;
            if (!_hasPrev) { _prevA = a; _prevB = b; _hasPrev = true; }

            // 1. unwrap, from either end inward
            for (int i = bends.Count - 1; i >= 0; i--)
            {
                if (bends[i].netId != 0 && !TryFind(bends[i].netId, out _)) { bends.RemoveAt(i); continue; }
                Vector3 before = i == 0 ? a : BendAt(i - 1);
                Vector3 after = i == bends.Count - 1 ? b : BendAt(i + 1);
                if (!Blocked(before, after, unwrapRadius, out _)) bends.RemoveAt(i);
            }

            // 2. wrap: the path now and last tick (only the two ends are tracked moving; bends are where they are now)
            _now.Clear(); _was.Clear();
            _now.Add(a); _was.Add(_prevA);
            for (int i = 0; i < bends.Count; i++) { Vector3 p = BendAt(i); _now.Add(p); _was.Add(p); }
            _now.Add(b); _was.Add(_prevB);

            int added = 0;
            for (int k = 0; k < _now.Count - 1 && bends.Count < maxBends && added < 8; k++)
            {
                if (!Blocked(_now[k], _now[k + 1], 0f, out RaycastHit block)) continue;

                Vector3 bend;
                Vector3 p0 = _now[k], q0 = _now[k + 1];
                if (!Blocked(_was[k], _was[k + 1], 0f, out _) &&
                    CornerFromMotion(k, out Vector3 corner, out Vector3 caughtP, out Vector3 caughtQ, out RaycastHit cornerHit))
                {
                    bend = corner; p0 = caughtP; q0 = caughtQ; block = cornerHit;
                }
                else if (!AroundObstacle(_now[k], _now[k + 1], block, out bend)) continue;

                // insert it (path index k+1 = bends index k) and keep checking the two new pieces
                bends.Insert(k, MakeBend(bend, block.collider));
                _now.Insert(k + 1, bend);
                _was.Insert(k + 1, bend);
                // the moving end carries on from the moment it caught, so a second corner in the same tick is found too
                _was[k] = p0; _was[k + 2] = q0;
                k--; // re-check the piece that now ends at the new bend
                added++;
            }

            Slide(bends, a, b);
            Merge(bends, a, b);
            _prevA = a; _prevB = b;

            if (showBends)
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(isServer ? "server/host" : "client").Append(", ").Append(bends.Count).Append(" bend(s)\n");
                Vector3 last = a;
                for (int i = 0; i < bends.Count; i++)
                {
                    Vector3 p = BendAt(i);
                    sb.Append(i).Append(": ").Append(p.ToString("F2")).Append(bends[i].netId != 0 ? " (on object)" : "").Append('\n');
                    Debug.DrawLine(last, p, Color.cyan);
                    Debug.DrawRay(p, Vector3.up * 0.15f, Color.yellow);
                    last = p;
                }
                Debug.DrawLine(last, b, Color.cyan);
                bendsDebug = sb.ToString();
            }
        }

        /// <summary>
        /// Two bends on the same corner (one above the other on a wall's edge or a trunk) would make the rope run straight
        /// up or down that edge between them, which a real rope never does. Keep just one of them, whichever lets both
        /// pieces of rope stay clear; the rope then goes straight from it, and Slide puts it at the right height.
        /// </summary>
        private void Merge(IList<RopeBend> list, Vector3 a, Vector3 b)
        {
            for (int i = 0; i < list.Count - 1; i++)
            {
                Vector3 p = BendAt(i), q = BendAt(i + 1);
                if (Flat(q - p) > 0.15f) continue; // not the same edge

                Vector3 before = i == 0 ? a : BendAt(i - 1);
                Vector3 after = i + 1 == list.Count - 1 ? b : BendAt(i + 2);

                // keep the lower-numbered one if the rope can go straight from it to what's after the other...
                if (!Blocked(p, after, 0f, out _)) { list.RemoveAt(i + 1); i--; continue; }
                // ...or the other one, if the rope can come straight to it
                if (!Blocked(before, q, 0f, out _)) { list.RemoveAt(i); i--; continue; }
                // otherwise both are really needed (the rope goes round the edge and over the top): leave them
            }
        }

        /// <summary>
        /// A rope round a tree trunk, a post or a wall corner isn't stuck at the height it first caught: pulled tight, it
        /// slides along it to where a straight rope between its neighbours would cross (higher if one end is up a slope,
        /// lower if someone crouches or lies down). It stops where it would run into something, and if that height is
        /// above the top of the thing, it slips off (the next unwrap takes the bend away).
        /// </summary>
        private void Slide(IList<RopeBend> list, Vector3 a, Vector3 b)
        {
            // a slack rope hangs: the whole rope sags like one long curve (sag ≈ sqrt(3·length·slack/8) in the middle),
            // so a bend partway along it sits that much lower than a tight rope would, down to the floor if it's very slack
            float pathLength = PathLength(a, b);
            float slack = HangingSlack(Mathf.Max(0f, length - pathLength), list.Count);
            float sagMiddle = Mathf.Sqrt(3f * Mathf.Max(pathLength, 0.3f) * slack / 8f);
            float walked = 0f;
            Vector3 previous = a;

            for (int i = 0; i < list.Count; i++)
            {
                Vector3 before = i == 0 ? a : BendAt(i - 1);
                Vector3 after = i == list.Count - 1 ? b : BendAt(i + 1);
                Vector3 here = BendAt(i);
                walked += Vector3.Distance(previous, here);
                previous = here;

                // the height a tight rope would have here, going by how far along it this bend is (on the ground plan)...
                float toBefore = Flat(here - before), toAfter = Flat(after - here);
                if (toBefore + toAfter < 0.05f) continue;
                float wantY = Mathf.Lerp(before.y, after.y, toBefore / (toBefore + toAfter));
                // ...minus how far the slack rope hangs down at this point along it
                float t = pathLength > 0.01f ? Mathf.Clamp01(walked / pathLength) : 0.5f;
                wantY -= sagMiddle * 4f * t * (1f - t);
                Vector3 target = new Vector3(here.x, wantY, here.z);
                Vector3 step = Vector3.MoveTowards(here, target, slideSpeed * Time.deltaTime);
                if ((step - here).sqrMagnitude < 1e-6f) continue;

                // as far toward it as it can go without hitting anything
                bool beforeClear = !Blocked(before, here, 0f, out _), afterClear = !Blocked(here, after, 0f, out _);
                if (!CanSlide(here, step, before, after, beforeClear, afterClear))
                {
                    float lo = 0f, hi = 1f;
                    for (int it = 0; it < 5; it++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        if (CanSlide(here, Vector3.Lerp(here, step, mid), before, after, beforeClear, afterClear)) lo = mid; else hi = mid;
                    }
                    if (lo <= 0f) continue;
                    step = Vector3.Lerp(here, step, lo);
                }
                RopeBend bend = list[i];
                bend.point = bend.netId != 0 && TryFind(bend.netId, out NetworkIdentity owner) ? owner.transform.InverseTransformPoint(step) : step;
                list[i] = bend;
            }
        }

        /// <summary>
        /// Can a bend slide from <paramref name="from"/> to <paramref name="to"/>? Nothing in the way of the slide itself
        /// (the ground, a branch, a ledge), and neither of its pieces of rope ends up going through something it didn't
        /// already. (A bend sits right against the corner it wraps, so "is anything touching it" would always say yes.)
        /// </summary>
        private bool CanSlide(Vector3 from, Vector3 to, Vector3 before, Vector3 after, bool beforeClear, bool afterClear)
        {
            if (Blocked(from, to, 0f, out _)) return false;
            if (beforeClear && Blocked(before, to, 0f, out _)) return false;
            if (afterClear && Blocked(to, after, 0f, out _)) return false;
            return true;
        }

        /// <summary>How much of the rope's slack hangs down: less once it's wrapped round something (see Wrapped Tension).</summary>
        private float HangingSlack(float slack, int bendCount) => bendCount > 0 ? slack * (1f - wrappedTension) : slack;

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>The rope was dragged onto something: find the corner it first caught on between last tick and now.</summary>
        private bool CornerFromMotion(int k, out Vector3 bend, out Vector3 p0, out Vector3 q0, out RaycastHit hit)
        {
            float lo = 0f, hi = 1f;
            for (int it = 0; it < 10; it++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Blocked(Vector3.Lerp(_was[k], _now[k], mid), Vector3.Lerp(_was[k + 1], _now[k + 1], mid), 0f, out _)) hi = mid;
                else lo = mid;
            }
            p0 = Vector3.Lerp(_was[k], _now[k], hi);
            q0 = Vector3.Lerp(_was[k + 1], _now[k + 1], hi);
            bend = default;
            if (!Blocked(p0, q0, 0f, out hit)) return false;

            // just outside the corner, on the side the clear line passed
            Vector3 clearP = Vector3.Lerp(_was[k], _now[k], lo), clearQ = Vector3.Lerp(_was[k + 1], _now[k + 1], lo);
            Vector3 outward = ClosestOnSegment(clearP, clearQ, hit.point) - hit.point;
            if (outward.sqrMagnitude < 1e-8f) outward = hit.normal;
            bend = hit.point + outward.normalized * wrapOffset;
            return true;
        }

        /// <summary>
        /// Something is in the way with no clear moment to search back to (it moved into the rope): bend around it,
        /// on the side the rope passes it, or the side it's moving toward. False if that doesn't give a clear path.
        /// </summary>
        private bool AroundObstacle(Vector3 p, Vector3 q, RaycastHit hit, out Vector3 bend)
        {
            bend = default;
            Collider c = hit.collider;
            Vector3 dir = (q - p).normalized;
            float len = Vector3.Distance(p, q);

            // where the rope goes into it and comes out of it; push out from its middle, sideways to the rope
            Vector3 exit = c.Raycast(new Ray(q, -dir), out RaycastHit back, len) ? back.point : hit.point;
            Vector3 middle = (hit.point + exit) * 0.5f;
            Vector3 side = Vector3.ProjectOnPlane(middle - c.bounds.center, dir);
            if (side.sqrMagnitude < 0.0004f)
            {
                // straight through its middle: the side it's moving toward, else sideways and level
                Vector3 velocity = MovingVelocity(c);
                side = Vector3.ProjectOnPlane(velocity, dir);
                if (side.sqrMagnitude < 0.0004f) side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 0.0004f) side = Vector3.Cross(dir, Vector3.right);
            }
            side.Normalize();

            // its surface on that side, from well outside it
            float reach = c.bounds.extents.magnitude * 2f + 1f;
            Vector3 outside = middle + side * reach;
            bend = c.Raycast(new Ray(outside, -side), out RaycastHit surface, reach)
                ? surface.point + side * wrapOffset
                : middle + side * (c.bounds.extents.magnitude + wrapOffset);

            // only if nothing else is in the way. Still touching this same object is fine: the next pass adds a second
            // bend for its other corner (a box pushed into the rope ends up with one at each corner)
            return BlockedOnlyBy(p, bend, c) && BlockedOnlyBy(bend, q, c);
        }

        private bool BlockedOnlyBy(Vector3 from, Vector3 to, Collider allowed) =>
            !Blocked(from, to, 0f, out RaycastHit h) || h.collider == allowed;

        private static Vector3 MovingVelocity(Collider c)
        {
            if (c.attachedRigidbody != null) return c.attachedRigidbody.linearVelocity;
            if (c is CharacterController cc) return cc.velocity;
            return Vector3.zero;
        }

        /// <summary>A bend at <paramref name="world"/> on <paramref name="on"/>: stored on the object if it's networked (it may move).</summary>
        private static RopeBend MakeBend(Vector3 world, Collider on)
        {
            NetworkIdentity id = on != null ? on.GetComponentInParent<NetworkIdentity>() : null;
            return id != null
                ? new RopeBend { netId = id.netId, point = id.transform.InverseTransformPoint(world) }
                : new RopeBend { netId = 0, point = world };
        }

        /// <summary>Is the straight line from <paramref name="from"/> to <paramref name="to"/> blocked? (radius 0 = a thin line)</summary>
        private bool Blocked(Vector3 from, Vector3 to, float radius, out RaycastHit hit)
        {
            hit = default;
            Vector3 delta = to - from;
            float len = delta.magnitude;
            if (len < 0.02f) return false;
            Vector3 dir = delta / len;
            int n = radius > 0f
                ? Physics.SphereCastNonAlloc(from, radius, dir, WrapHits, len, ~0, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(from, dir, WrapHits, len, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = WrapHits[i];
                if (h.distance <= 0f) continue; // started inside it (an end pressed against a wall): not in the way
                if (!IsObstacle(h.collider)) continue;
                if (h.distance < best) { best = h.distance; hit = h; found = true; }
            }
            return found;
        }

        /// <summary>What the rope wraps around: anything solid, except players, loose items and what it's tied to.</summary>
        private bool IsObstacle(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            if (endB != null && c.transform.IsChildOf(endB.transform)) return false;
            NetworkIdentity id = c.GetComponentInParent<NetworkIdentity>();
            if (id != null)
                return !IsPlayer(id) && id.GetComponent<WorldItem>() == null && id != netIdentity; // the donkey, chairs, doors...
            return c.attachedRigidbody == null || c.attachedRigidbody.isKinematic;   // loose physics junk doesn't hold a rope
        }

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return a + ab * t;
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
        public static void ServerUntie(PledgeRope rope, NetworkIdentity giveTo, bool giveBack = true)
        {
            if (rope == null || !rope.isServer) return;
            Vector3 dropAt = giveTo != null ? PlayerAttach(giveTo) : rope.endB == null ? rope.anchor : rope.PositionB;
            // a thrown rope still flying to its coil: the coil IS the rope, so only the line goes (the coil stays a pickup)
            bool coilStillThere = rope.thrown && rope.endB != null && rope.endB.GetComponent<WorldItem>() != null;
            NetworkServer.Destroy(rope.gameObject);
            if (!giveBack || coilStillThere) return;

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
            // not tied to anything: a hanging rope whose top or bottom is right next to them (take a climbing rope back down)
            if (best == null)
                foreach (PledgeRope r in All)
                {
                    if (!r.hanging) continue;
                    float d = Mathf.Min(Vector3.Distance(me, r.PositionA), Vector3.Distance(me, r.PositionB));
                    if (d < 2.2f && d < bestD) { bestD = d; best = r; }
                }
            if (best == null) return false;
            ServerUntie(best, player);
            return true;
        }

        /// <summary>
        /// Server: a thrown rope caught. It's now fixed at <paramref name="top"/> (on a ledge, or the beam it went over)
        /// and hangs down from the edge it goes over, tied to nobody, for anyone to climb. Whatever's left of its length
        /// dangles (and piles up on the ground if it's longer than the drop). <paramref name="overBeam"/>: it caught
        /// by going over something (it hangs straight from there).
        /// </summary>
        [Server]
        public void ServerLatch(Vector3 top, Vector3 bottom, bool overBeam)
        {
            Vector3 thrower = PositionA;
            // keep only the bends from the top down to the edge it goes over; below that it hangs free
            if (overBeam) bends.Clear();
            else
            {
                int edge = -1;
                for (int i = bends.Count - 1; i >= 0; i--)
                {
                    Vector3 here = BendAt(i), below = i > 0 ? BendAt(i - 1) : thrower;
                    Vector3 down = below - here;
                    if (down.sqrMagnitude > 0.0001f && down.normalized.y < -0.5f) { edge = i; break; }
                }
                if (edge < 0) bends.Clear();
                else for (int i = edge - 1; i >= 0; i--) bends.RemoveAt(i);
            }

            hanging = true;
            anchorA = bottom;
            endA = null;
            endB = null;
            endBWasSet = false;
            anchor = top;
            _hasPrev = false;

            // the rope that isn't lying over the ledge hangs down
            float over = 0f;
            Vector3 last = bends.Count > 0 ? BendAt(0) : top;
            for (int i = 1; i < bends.Count; i++) { over += Vector3.Distance(last, BendAt(i)); last = BendAt(i); }
            if (bends.Count > 0) over += Vector3.Distance(last, top);
            hangLength = Mathf.Clamp(length - over, 0.5f, 12f);
            _hangInit = false;
        }

        /// <summary>Server: <paramref name="player"/> starts hauling the rope in (1), letting it out (-1), or stops (0).</summary>
        [Server]
        public void ServerReel(NetworkIdentity player, int direction)
        {
            if (player == null || !Involves(player)) return;
            if (direction == 0) { if (reeler == player) { reeler = null; reelDirection = 0; } return; }
            reeler = player;
            reelDirection = (sbyte)Mathf.Clamp(direction, -1, 1);
        }

        /// <summary>Server: <paramref name="player"/> grabs (<paramref name="on"/>) or lets go of this rope. One climber at a time.</summary>
        [Server]
        public void ServerSetClimber(NetworkIdentity player, bool on)
        {
            if (!hanging || player == null) return;
            if (on && (climber == null || climber == player)) climber = player;
            else if (!on && climber == player) climber = null;
        }

        // =====================================================================
        // Hanging and swinging (every game)
        // =====================================================================
        //
        // The part below the edge is a pendulum: a weight on a line from the edge (the pivot), with gravity, a little
        // air drag and walls it bounces off. With nobody on it, the weight is the rope itself (halfway down). The player
        // climbing it moves their own copy (their hands are the weight, so it swings with them); everyone else draws the
        // rope through that climber's hands, wherever their body is.

        private Vector3 _bob, _bobVelocity;
        private bool _hangInit;
        private float _freeLength;   // how much of it actually hangs: as far as the ground below the edge (the rest lies on the floor)
        private Vector3 _lastFreeA;  // where end A was the last frame before it caught (the thrower), so it falls from there
        private bool _hasLastFreeA;
        private bool _localClimbing;
        private float _localClimbDistance;
        private Vector3 _push;
        private float _slam;

        /// <summary>hanging: the point it hangs from (the edge it goes over, or the beam).</summary>
        public Vector3 HangPivot => View.Count > 0 ? BendAt(0) : PositionB;

        /// <summary>hanging: which way it hangs from the pivot right now.</summary>
        public Vector3 HangDirection
        {
            get
            {
                Vector3 d = _bob - HangPivot;
                return _hangInit && d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.down;
            }
        }

        /// <summary>hanging: how much of it hangs in the air (down to the ground below the edge; the rest lies on the floor).</summary>
        public float FreeLength => _freeLength > 0f ? _freeLength : hangLength;

        /// <summary>hanging: the bottom of the part that hangs (on the ground, if the rope reaches it).</summary>
        public Vector3 HangEnd => HangPivot + HangDirection * FreeLength;

        /// <summary>The local climber's hands (the swinging weight) while they're on it.</summary>
        public Vector3 LocalHands => _bob;

        /// <summary>How fast it's swinging (m/s at the weight).</summary>
        public float SwingSpeed => _bobVelocity.magnitude;

        /// <summary>Local player grabbed it with their hands at <paramref name="hands"/>, moving at <paramref name="velocity"/> (a running grab swings it).</summary>
        public void LocalClimbBegin(Vector3 hands, Vector3 velocity)
        {
            Vector3 pivot = HangPivot;
            _localClimbing = true;
            _localClimbDistance = Mathf.Clamp(Vector3.Distance(pivot, hands), 0.3f, Mathf.Max(0.3f, hangLength));
            Vector3 dir = hands - pivot;
            _bob = pivot + (dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.down) * _localClimbDistance;
            // running into it gives it a nudge, not your whole speed
            _bobVelocity = Vector3.ClampMagnitude(velocity * grabMomentum, maxGrabSwing);
            _hangInit = true;
        }

        /// <summary>Extra slowing of the swing while the climber holds still (they steady it with their body).</summary>
        public float LocalSteadying { get; set; }

        public void LocalClimbEnd() { _localClimbing = false; LocalSteadying = 0f; }

        /// <summary>How far below the pivot the local climber's hands are (m). Climbing up makes it smaller.</summary>
        public float LocalClimbDistance
        {
            get => _localClimbDistance;
            set => _localClimbDistance = Mathf.Clamp(value, 0.2f, Mathf.Max(0.3f, hangLength));
        }

        /// <summary>Push the swing this frame (an acceleration, m/s²): the climber swinging their legs.</summary>
        public void LocalClimbPush(Vector3 acceleration) => _push += acceleration;

        /// <summary>A sudden shove to the swing (m/s): a pull on the rope.</summary>
        public void LocalClimbKick(Vector3 velocityChange) => _bobVelocity += velocityChange;

        /// <summary>How hard it last hit a wall (m/s), then forgets it.</summary>
        public float TakeSlam() { float s = _slam; _slam = 0f; return s; }

        private static Vector3 ClimberHands(NetworkIdentity player)
        {
            var fpc = player.GetComponentInChildren<FirstPersonController>(true);
            Transform body = fpc != null ? fpc.transform : player.transform;
            return body.position + Vector3.up * ClimbHandHeight;
        }

        private static Vector3 FlatDir(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero;
        }

        /// <summary>
        /// The swing of a hanging rope: a pendulum from the edge that the climber hangs on, bouncing off walls (and
        /// remembering how hard for <see cref="TakeSlam"/>). If someone else is climbing, it just follows their hands.
        /// </summary>
        private void SimulateHang(float dt)
        {
            Vector3 pivot = HangPivot;

            // it can only hang as far as the ground under the edge; any more rope than that lies on the floor
            Vector3 sideways = FlatDir(_hangInit ? _bob - pivot : _lastFreeA - pivot);
            Vector3 probe = pivot + sideways * 0.1f; // just off the edge, so it doesn't find the top of the ledge itself
            _freeLength = SurfaceBelow(probe, hangLength + 0.5f, out float groundY)
                ? Mathf.Clamp(probe.y - groundY - 0.05f, 0.3f, hangLength)
                : hangLength;

            // someone else is climbing it: it goes through their hands
            if (climber != null && !_localClimbing)
            {
                Vector3 hands = ClimberHands(climber);
                _bobVelocity = _hangInit ? (hands - _bob) / Mathf.Max(dt, 0.0001f) : Vector3.zero;
                _bob = hands;
                _hangInit = true;
                return;
            }

            float lengthNow = _localClimbing ? _localClimbDistance : Mathf.Max(0.3f, _freeLength * 0.5f); // with nobody on it, its weight is halfway down
            if (!_hangInit)
            {
                // it just caught: it starts where the rope already was (angled down toward whoever threw it) and swings
                // down from there under gravity, instead of jumping to hanging straight down
                Vector3 start = Vector3.down;
                if (_hasLastFreeA)
                {
                    Vector3 toThrower = _lastFreeA - pivot;
                    if (toThrower.sqrMagnitude > 0.01f) start = toThrower.normalized;
                }
                _bob = pivot + start * lengthNow;
                _bobVelocity = Vector3.zero;
                _hangInit = true;
            }
            float damping = _localClimbing ? swingDamping + LocalSteadying : idleDamping;

            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.01f), 1, 8);
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                _bobVelocity += (Physics.gravity + _push) * h;
                _bobVelocity *= Mathf.Clamp01(1f - damping * h);
                Vector3 next = _bob + _bobVelocity * h;

                // on its line: the length stays, and any speed along the line goes
                Vector3 dir = next - pivot;
                dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.down;
                next = pivot + dir * lengthNow;
                _bobVelocity -= Vector3.Dot(_bobVelocity, dir) * dir;

                // swung into a wall: stop at it and bounce off a little
                if (Blocked(pivot, next, 0f, out RaycastHit wall))
                {
                    Vector3 outside = wall.point + wall.normal * 0.15f;
                    Vector3 d2 = outside - pivot;
                    next = pivot + (d2.sqrMagnitude > 1e-6f ? d2.normalized : dir) * lengthNow;
                    float into = -Vector3.Dot(_bobVelocity, wall.normal);
                    if (into > 0f)
                    {
                        _slam = Mathf.Max(_slam, into);
                        _bobVelocity += wall.normal * into * (1f + wallBounce);
                    }
                }
                _bob = next;
            }
            _push = Vector3.zero;
        }

        // What you see of a hanging rope is a chain of short links (about 25 cm each) hanging from the edge: gravity,
        // a little drag, links that keep their length, the floor (the end piles up and slides to a stop) and walls (it
        // drapes against them). It bends and flops like rope instead of moving as one stiff line, and goes through
        // the climber's hands when someone's on it. The swing that moves the climber is the pendulum above; the chain
        // is only how it looks, so every game can run its own.
        private Vector3[] _chain, _chainPrev;
        private bool _chainInit;

        /// <summary>Draws a hanging rope: straight from where it's tied over the edge bends, then the floppy chain hanging down.</summary>
        private void DrawHanging()
        {
            _draw.Clear();
            // over the ledge: from where it's tied, through the edge bends (fixed, straight)
            _draw.Add(PositionB);
            for (int i = View.Count - 1; i >= 0; i--) _draw.Add(BendAt(i));

            StepChain(Time.deltaTime);
            // [0] is where the free part hangs from: the edge (already added), or the climber's hands (below the edge)
            if (_chainHeld) _draw.Add(_chain[0]);
            for (int i = 1; i < _chain.Length; i++) _draw.Add(_chain[i]);

            _line.positionCount = _draw.Count;
            for (int i = 0; i < _draw.Count; i++) _line.SetPosition(i, _draw[i]);
        }

        private float _chainClock;
        private const float ChainStep = 1f / 60f;

        /// <summary>Lays out the chain when the rope first catches (or its link count changes), then runs it in fixed 1/60 s ticks.</summary>
        private void StepChain(float dt)
        {
            Vector3 pivot = HangPivot;
            int links = Mathf.Clamp(Mathf.RoundToInt(hangLength / 0.25f), 8, 48);

            if (!_chainInit || _chain == null || _chain.Length != links + 1)
            {
                // it just caught: lay it out the way the rope already was (from the edge toward whoever threw it),
                // then let it fall from there
                Vector3 dir = Vector3.down;
                if (_hasLastFreeA && (_lastFreeA - pivot).sqrMagnitude > 0.01f) dir = (_lastFreeA - pivot).normalized;
                float l0 = hangLength / links;
                _chain = new Vector3[links + 1];
                _chainPrev = new Vector3[links + 1];
                for (int i = 0; i <= links; i++) _chain[i] = _chainPrev[i] = pivot + dir * (l0 * i);
                _chainInit = true;
                _chainClock = 0f;
            }

            // a steady step, whatever the frame rate (an uneven step makes this kind of rope jitter and gain energy)
            _chainClock = Mathf.Min(_chainClock + dt, ChainStep * 4f);
            while (_chainClock >= ChainStep)
            {
                _chainClock -= ChainStep;
                ChainTick(pivot, links);
            }
        }

        private bool _chainHeld;

        /// <summary>
        /// One step of the hanging chain (looks only): hangs from the edge or the climber's hands, falls with a little drag,
        /// keeps its links the same length, rests against walls and lies on the floor.
        /// </summary>
        private void ChainTick(Vector3 pivot, int links)
        {
            // what the free part hangs from: the edge, or the climber's hands (the rope between the edge and their hands
            // is pulled straight). The free part always has the same number of links; while someone climbs they get
            // longer or shorter with the rope left below their hands, so nothing jumps from link to link.
            bool held = _localClimbing || climber != null;
            Vector3 hands = _localClimbing ? _bob : climber != null ? ClimberHands(climber) : pivot;
            if (held != _chainHeld)
            {
                // just grabbed or let go: start from rest, so it doesn't whip
                for (int i = 0; i <= links; i++) _chainPrev[i] = _chain[i];
                _chainHeld = held;
            }
            Vector3 root = held ? hands : pivot;
            float above = held ? Mathf.Min(Vector3.Distance(pivot, hands), hangLength - 0.5f) : 0f;
            float link = Mathf.Max(0.02f, (hangLength - above) / links);
            _chain[0] = _chainPrev[0] = root;

            // move: keep going the way it was going (minus air drag), and fall
            float keep = 1f - 3f * ChainStep;
            Vector3 fall = Physics.gravity * (ChainStep * ChainStep);
            for (int i = 1; i <= links; i++)
            {
                Vector3 velocity = (_chain[i] - _chainPrev[i]) * keep;
                _chainPrev[i] = _chain[i];
                _chain[i] += velocity + fall;
            }

            // links keep their length (the top one doesn't move)
            for (int iteration = 0; iteration < 12; iteration++)
            {
                _chain[0] = root;
                for (int i = 0; i < links; i++)
                {
                    Vector3 delta = _chain[i + 1] - _chain[i];
                    float d = delta.magnitude;
                    if (d < 1e-5f) continue;
                    Vector3 fix = delta * ((d - link) / d);
                    if (i == 0) _chain[i + 1] -= fix;
                    else { _chain[i] += fix * 0.5f; _chain[i + 1] -= fix * 0.5f; }
                }
            }

            float maxStep = 6f * ChainStep; // never faster than 6 m/s: it can't fling itself around
            for (int i = 1; i <= links; i++)
            {
                // walls: it rests against them, no bouncing
                if (Blocked(_chain[i - 1], _chain[i], 0f, out RaycastHit wall))
                {
                    _chain[i] = wall.point + wall.normal * width;
                    _chainPrev[i] = _chain[i];
                }

                // the floor: it lies on it, stops falling, and friction slows it sliding along
                Vector3 p = _chain[i];
                if (SurfaceBelow(p + Vector3.up * 0.6f, 0.6f + width + 0.05f, out float groundY))
                {
                    float floor = groundY + width * 0.6f;
                    if (p.y < floor)
                    {
                        p.y = floor;
                        _chain[i] = p;
                        Vector3 prev = _chainPrev[i];
                        _chainPrev[i] = new Vector3(Mathf.Lerp(prev.x, p.x, 0.25f), p.y, Mathf.Lerp(prev.z, p.z, 0.25f));
                    }
                }

                Vector3 v = Vector3.ClampMagnitude(_chain[i] - _chainPrev[i], maxStep);
                _chainPrev[i] = _chain[i] - v;
            }
        }

        /// <summary>Adds a straight run of rope (after the point already added), lying on the ground where it reaches it.</summary>
        private void AddStraight(Vector3 from, Vector3 to)
        {
            float d = Vector3.Distance(from, to);
            int steps = Mathf.Clamp(Mathf.RoundToInt(d / 0.25f), 1, segments);
            float topY = Mathf.Max(from.y, to.y) + 0.05f;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)steps);
                // too long for the drop: the end piles up on the floor instead of going through it
                Vector3 above = new Vector3(p.x, topY, p.z);
                if (SurfaceBelow(above, topY - p.y + width, out float groundY)) p.y = Mathf.Max(p.y, groundY + width * 0.6f);
                _draw.Add(p);
            }
        }

        // =====================================================================
        // Along the rope (for climbing): distance s runs from end A (the bottom of a hanging rope) to end B (the top)
        // =====================================================================

        /// <summary>The point <paramref name="s"/> metres along the rope from end A.</summary>
        public Vector3 PointAlong(float s)
        {
            Vector3 last = PositionA;
            int n = View.Count;
            for (int i = 0; i <= n; i++)
            {
                Vector3 next = i < n ? BendAt(i) : PositionB;
                float d = Vector3.Distance(last, next);
                if (s <= d || i == n) return d > 0.0001f ? Vector3.Lerp(last, next, Mathf.Clamp01(s / d)) : next;
                s -= d;
                last = next;
            }
            return PositionB;
        }

        /// <summary>The direction of the rope at <paramref name="s"/> (toward end B).</summary>
        public Vector3 DirectionAlong(float s)
        {
            Vector3 here = PointAlong(s), ahead = PointAlong(s + 0.1f);
            return (ahead - here).sqrMagnitude > 1e-6f ? (ahead - here).normalized : Vector3.up;
        }

        /// <summary>How far along the rope (from end A) the point nearest <paramref name="p"/> is.</summary>
        public float ClosestAlong(Vector3 p)
        {
            Vector3 last = PositionA;
            float walked = 0f, best = 0f, bestD = float.MaxValue;
            int n = View.Count;
            for (int i = 0; i <= n; i++)
            {
                Vector3 next = i < n ? BendAt(i) : PositionB;
                float d = Vector3.Distance(last, next);
                Vector3 c = ClosestOnSegment(last, next, p);
                float dist = (c - p).sqrMagnitude;
                if (dist < bestD) { bestD = dist; best = walked + Vector3.Distance(last, c); }
                walked += d;
                last = next;
            }
            return best;
        }

        /// <summary>Is the rope within <paramref name="radius"/> of the ray (up to <paramref name="reach"/> along it)? Where along the rope.</summary>
        public bool RayNear(Ray ray, float reach, float radius, out float along, out float rayDistance)
        {
            along = 0f; rayDistance = float.MaxValue;
            if (hanging && _chainInit && _chain != null)
            {
                // the hanging part, link by link (where it actually is, bent and swinging)
                Vector3 end = ray.origin + ray.direction * reach;
                float best = radius * radius, walkedChain = 0f;
                bool hit = false;
                for (int i = 0; i < _chain.Length - 1; i++)
                {
                    ClosestBetweenSegments(ray.origin, end, _chain[i], _chain[i + 1], out float tRay, out float tRope);
                    Vector3 onRay = Vector3.Lerp(ray.origin, end, tRay), onRope = Vector3.Lerp(_chain[i], _chain[i + 1], tRope);
                    float dist = (onRay - onRope).sqrMagnitude;
                    if (dist < best) { best = dist; hit = true; along = walkedChain; rayDistance = tRay * reach; }
                    walkedChain += Vector3.Distance(_chain[i], _chain[i + 1]);
                }
                return hit;
            }
            Vector3 last = PositionA;
            float walked = 0f, bestD = radius * radius;
            bool found = false;
            Vector3 rayEnd = ray.origin + ray.direction * reach;
            int n = View.Count;
            for (int i = 0; i <= n; i++)
            {
                Vector3 next = i < n ? BendAt(i) : PositionB;
                ClosestBetweenSegments(ray.origin, rayEnd, last, next, out float tRay, out float tRope);
                Vector3 onRay = Vector3.Lerp(ray.origin, rayEnd, tRay), onRope = Vector3.Lerp(last, next, tRope);
                float dist = (onRay - onRope).sqrMagnitude;
                if (dist < bestD) { bestD = dist; found = true; along = walked + Vector3.Distance(last, onRope); rayDistance = tRay * reach; }
                walked += Vector3.Distance(last, next);
                last = next;
            }
            return found;
        }

        /// <summary>Where two line segments come closest: <paramref name="s"/> along p1-q1 and <paramref name="t"/> along p2-q2 (0 to 1).</summary>
        private static void ClosestBetweenSegments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float t)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            if (a < 1e-8f && e < 1e-8f) { s = t = 0f; return; }
            if (a < 1e-8f) { s = 0f; t = Mathf.Clamp01(f / e); return; }
            float c = Vector3.Dot(d1, r);
            if (e < 1e-8f) { t = 0f; s = Mathf.Clamp01(-c / a); return; }
            float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
            s = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
            t = (b * s + f) / e;
            if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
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

        /// <summary>
        /// Adds a prefab to the NetworkManager's spawn list, and registers it with the client straight away if it's already connected.
        /// </summary>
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
