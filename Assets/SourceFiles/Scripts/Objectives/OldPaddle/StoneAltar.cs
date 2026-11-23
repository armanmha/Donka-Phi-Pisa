using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// Sits on the root of the Stone Altar prefab (Broken Paddle Pieces objective). The host spawns it in a random
    /// clearing when a map rolls the objective (PaddlePieceSpawner). It also picks a random ring of stone pillars
    /// with fires on top around it (4 to 6, different every match; synced so every player sees the same).
    /// The placing / candle logic comes next.
    ///
    /// Test markers (same switch as the pieces: Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces >
    /// Show Test Markers):
    ///   - Play mode: "Stone Altar" and its distance on screen, through walls, pinned to the screen edge when off-screen
    ///   - Scene view (editing too): a tall beam and a ring so it can be spotted from far away
    /// </summary>
    public class StoneAltar : NetworkBehaviour
    {
        /// <summary>One pillar around the altar: where (in the altar's own space) and which of the pillar models.</summary>
        public struct PillarSpot
        {
            public float angle;  // degrees around the altar
            public float radius; // metres from its centre
            public float yaw;    // the pillar's own turn
            public byte variant; // Resources/OldPaddle/Altar Pillar {variant}
        }

        public const int PillarVariants = 3;
        public const string PillarResource = "OldPaddle/Altar Pillar ";

        [Header("Pillars")]
        [Tooltip("How many fire pillars stand around the altar (picked at random each match).")]
        public Vector2Int pillarCount = new Vector2Int(4, 6);
        [Tooltip("How far out they stand, in metres (random between x and y for each).")]
        public Vector2 pillarRadius = new Vector2(5f, 6.8f);

        /// <summary>The pillars' layout, picked by the host and synced to everyone.</summary>
        public readonly SyncList<PillarSpot> pillars = new SyncList<PillarSpot>();
        private bool _pillarsBuilt;
        private Light _letterLight;
        private float _letterLightBase;

        /// <summary>Where the game looks for the altar to spawn it (Resources/OldPaddle/Stone Altar.prefab).</summary>
        public const string PrefabResource = "OldPaddle/Stone Altar";

        private static readonly Color MarkerColor = new Color(0.45f, 0.85f, 1f);
        private static GUIStyle _style;

        [Header("Glow")]
        [Tooltip("The altar's own glow (not the candles): a dim light hanging over it that slowly breathes.")]
        public bool glow = true;
        public Color glowColor = new Color(0.95f, 0.32f, 0.28f);
        [Min(0f)] public float glowIntensity = 0.6f;
        [Min(0.5f)] public float glowRange = 9f;
        [Tooltip("Height of the light above the ground, in metres.")]
        public float glowHeight = 2.8f; // high enough that it doesn't wash the top of the slab in red
        [Tooltip("How much the glow breathes in and out (0 = steady).")]
        [Range(0f, 1f)] public float pulseAmount = 0.25f;
        [Tooltip("Breaths per second.")]
        [Min(0f)] public float pulseSpeed = 0.35f;

        private Light _glow;
        private float _seed;

        // the glowing letters (front carving, and the ones in the paddle slot) breathe with the light
        private readonly System.Collections.Generic.List<(Renderer r, Color baseColor)> _glowing =
            new System.Collections.Generic.List<(Renderer, Color)>();
        private MaterialPropertyBlock _block;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public override void OnStartServer()
        {
            if (pillars.Count == 0) ServerLayoutPillars();
        }

        private void Start()
        {
            _seed = Random.value * 100f;
            Transform letterLight = transform.Find("Altar/LetterLight");
            if (letterLight != null && letterLight.TryGetComponent(out _letterLight)) _letterLightBase = _letterLight.intensity;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                if ((r.name == "Carving" || r.name == "SlotGlyphs") && r.sharedMaterial != null &&
                    r.sharedMaterial.HasProperty(EmissionColor))
                    _glowing.Add((r, r.sharedMaterial.GetColor(EmissionColor)));
            if (glow)
            {
                var go = new GameObject("AltarGlow");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, glowHeight, 0f);
                _glow = go.AddComponent<Light>();
                _glow.type = LightType.Point;
                _glow.color = glowColor;
                _glow.range = glowRange;
                _glow.intensity = glowIntensity;
                _glow.shadows = LightShadows.None; // shadowed point lights can flicker as the shadow atlas fills up
            }

            // every player's game fits the candles, the stone ring and the moss to the ground here (the ground is the
            // same for everyone); the altar's own position comes from the host
            AltarPlacement.AlignToGround(transform, moveBase: false);
            BuildPillars();
        }

        // ---------------- pillars ----------------

        /// <summary>
        /// Server: picks 4-6 pillar spots in a rough ring around the altar, evenly spread but each nudged at random.
        /// A spot is skipped if it's outside the map, in water, against a tree or a rock, or on a steep bit.
        /// </summary>
        [Server]
        public void ServerLayoutPillars()
        {
            pillars.Clear();
            var rng = new System.Random(Random.Range(0, int.MaxValue));
            int want = rng.Next(pillarCount.x, pillarCount.y + 1);
            float start = (float)rng.NextDouble() * 360f;

            MapBoundary boundary = MapBoundary.Find();
            WaterAreas water = WaterAreas.Find();
            Vector3 spawn = AltarPlacement.SpawnPosition(transform.position);
            var trees = new List<Vector3>();
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 c = transform.position, size = t.terrainData.size, o = t.transform.position;
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                {
                    Vector3 p = Vector3.Scale(tree.position, size) + o;
                    if (AltarPlacement.FlatDistance(p, c) < pillarRadius.y + 3f) trees.Add(p);
                }
            }
            float Ground(Vector3 p) => AltarPlacement.GroundUnder(p, transform);

            for (int i = 0; i < want; i++)
            {
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    float slice = 360f / want;
                    float jitter = ((float)rng.NextDouble() - 0.5f) * slice * (attempt == 0 ? 0.35f : 0.9f);
                    float angle = start + i * slice + jitter;
                    float radius = Mathf.Lerp(pillarRadius.x, pillarRadius.y, (float)rng.NextDouble());
                    Vector3 world = transform.TransformPoint(Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius);
                    world.y = Ground(world);
                    if (world.y > float.MaxValue * 0.5f) continue;

                    if (!boundary.Inside(world, spawn)) continue;
                    if (water.InWater(world, 0.8f, Ground)) continue;
                    bool nearTree = false;
                    foreach (Vector3 t in trees) if (AltarPlacement.FlatDistance(t, world) < 1.4f) { nearTree = true; break; }
                    if (nearTree) continue;
                    bool steep = false;
                    for (int k = 0; k < 4 && !steep; k++)
                    {
                        Vector3 q = world + Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward * 0.5f;
                        if (Mathf.Abs(Ground(q) - world.y) > 0.3f) steep = true;
                    }
                    if (steep) continue;
                    bool blocked = false;
                    foreach (Collider c in Physics.OverlapCapsule(world + Vector3.up * 0.4f, world + Vector3.up * 2.4f, 0.5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (c is TerrainCollider || boundary.WallColliders.Contains(c) || c.transform.IsChildOf(transform)) continue;
                        if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                        if (c.GetComponentInParent<CharacterController>() != null) continue;
                        blocked = true;
                        break;
                    }
                    if (blocked) continue;

                    pillars.Add(new PillarSpot
                    {
                        angle = angle,
                        radius = radius,
                        yaw = (float)rng.NextDouble() * 360f,
                        variant = (byte)rng.Next(0, PillarVariants),
                    });
                    break;
                }
            }
        }

        /// <summary>Every player: puts up the pillars from the synced layout, each on the ground under it.</summary>
        private void BuildPillars()
        {
            if (_pillarsBuilt) return;
            _pillarsBuilt = true;
            if (pillars.Count == 0) return;
            var parent = new GameObject("Pillars").transform;
            parent.SetParent(transform, false);
            foreach (PillarSpot spot in pillars)
            {
                GameObject prefab = Resources.Load<GameObject>(PillarResource + spot.variant);
                if (prefab == null) continue;
                Vector3 world = transform.TransformPoint(Quaternion.Euler(0f, spot.angle, 0f) * Vector3.forward * spot.radius);
                float g = AltarPlacement.GroundUnder(world, transform);
                if (g < float.MaxValue * 0.5f) world.y = g - 0.08f; // sunk a little into the dirt
                Instantiate(prefab, world, Quaternion.Euler(0f, spot.yaw, 0f), parent);
            }
        }

        private void Update()
        {
            // a slow breath with a little unsteady flicker on top
            float t = Time.time + _seed;
            float breath = Mathf.Sin(t * pulseSpeed * Mathf.PI * 2f);
            float flicker = (Mathf.PerlinNoise(t * 2.3f, _seed) - 0.5f) * 0.3f;
            float level = Mathf.Max(0f, 1f + pulseAmount * (breath + flicker));

            if (_letterLight != null) _letterLight.intensity = _letterLightBase * level;

            if (_glow != null)
            {
                _glow.intensity = glowIntensity * level;
                _glow.color = glowColor;
                _glow.range = glowRange;
            }

            if (_glowing.Count == 0) return;
            _block ??= new MaterialPropertyBlock();
            foreach ((Renderer r, Color baseColor) in _glowing)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(EmissionColor, baseColor * level);
                r.SetPropertyBlock(_block);
            }
        }

        private void OnGUI()
        {
            if (!PaddlePiece.ShowTestMarkers || !Debug.isDebugBuild) return;
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 1.6f);
            float distance = Vector3.Distance(cam.transform.position, transform.position);
            bool behind = screen.z < 0f;
            if (behind) { screen.x = Screen.width - screen.x; screen.y = Screen.height - screen.y; }

            const float margin = 40f;
            bool offScreen = behind || screen.x < margin || screen.x > Screen.width - margin ||
                             screen.y < margin || screen.y > Screen.height - margin;
            if (behind) screen.y = margin;
            float x = Mathf.Clamp(screen.x, margin, Screen.width - margin);
            float y = Mathf.Clamp(Screen.height - screen.y, margin, Screen.height - margin);

            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold };
            string text = (offScreen ? "" : "▼\n") + "Stone Altar\n" + Mathf.RoundToInt(distance) + " m";
            var rect = new Rect(x - 90f, y - 40f, 180f, 60f);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _style);
            _style.normal.textColor = MarkerColor;
            GUI.Label(rect, text, _style);
        }

        private void OnDrawGizmos()
        {
            if (!PaddlePiece.ShowTestMarkers) return;
            Vector3 p = transform.position;
            Gizmos.color = MarkerColor;
            Gizmos.DrawLine(p, p + Vector3.up * 60f);
            Gizmos.DrawWireSphere(p + Vector3.up * 60f, 2f);
            Gizmos.DrawWireSphere(p + Vector3.up * 0.5f, 3.4f);
        }
    }
}
