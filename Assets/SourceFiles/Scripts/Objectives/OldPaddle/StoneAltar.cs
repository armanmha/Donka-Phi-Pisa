using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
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
    public partial class StoneAltar : NetworkBehaviour, IInteractable
    {
        // ---------------- candles ----------------

        [Header("Candles")]
        [Tooltip("Only let the candles be lit once all four paddle pieces are on the altar (the story's order). " +
                 "Turn off to test the candles on their own.")]
        public bool candlesNeedWholePaddle = true;

        /// <summary>One bit per candle: lit or not. Synced; everyone's flames follow it.</summary>
        [SyncVar(hook = nameof(OnCandlesChanged))] public byte candlesLit;

        /// <summary>All four pieces are on the altar.</summary>
        public bool paddleWhole => piecesPlaced == (1 << PaddlePiece.PieceCount) - 1;

        // ---------------- paddle pieces ----------------

        [Header("Placed paddle")]
        [Tooltip("Warm glow of the placed pieces with one piece in, and with the whole paddle.")]
        public Vector2 paddleGlow = new Vector2(0.35f, 1.6f);
        public Color paddleGlowColor = new Color(1f, 0.55f, 0.3f);

        /// <summary>One bit per piece (PaddlePiece.Part): placed in its slot or not. Synced.</summary>
        [SyncVar(hook = nameof(OnPiecesChanged))] public byte piecesPlaced;

        private readonly Dictionary<int, GameObject> _placedVisuals = new Dictionary<int, GameObject>();
        private readonly List<Material> _placedMaterials = new List<Material>();
        private Light _paddleLight;
        private static AudioClip _placeSound;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        public bool IsPiecePlaced(int part) => (piecesPlaced & (1 << part)) != 0;
        public int PlacedCount { get { int n = 0; for (int i = 0; i < PaddlePiece.PieceCount; i++) if (IsPiecePlaced(i)) n++; return n; } }

        /// <summary>True if the player has a paddle piece selected; <paramref name="part"/> is which one (-1 if not).</summary>

        public static bool HoldingPiece(PlayerInteractor player, out int part)
        {
            part = -1;
            if (player == null || !player.TryGetComponent(out PlayerInventory inventory)) return false;
            ItemData held = inventory.SelectedItem;
            if (held == null) return false;
            part = PaddlePiece.IndexOf(held.itemId);
            return part >= 0;
        }

        private readonly List<Transform> _candles = new List<Transform>();
        private static AudioClip _igniteSound;

        public bool IsCandleLit(int i) => (candlesLit & (1 << i)) != 0;
        public bool CandlesCanBeLit => !candlesNeedWholePaddle || paddleWhole;
        public int CandleCount => _candles.Count;
        public int LitCount { get { int n = 0; for (int i = 0; i < _candles.Count; i++) if (IsCandleLit(i)) n++; return n; } }

        public static bool HoldingLighter(PlayerInteractor player)
        {
            if (player == null || !player.TryGetComponent(out PlayerInventory inventory)) return false;
            ItemData held = inventory.SelectedItem;
            return held != null && held.itemId == PaddlePieceSpawner.LighterItemId;
        }

        // looking at the altar with a paddle piece in hand: put it in its slot (the candles show their own prompt)
        public string GetPrompt(PlayerInteractor player) =>
            HoldingPiece(player, out int part) ? "Place " + PaddlePiece.DisplayNames[part] : null;

        public bool CanInteract(PlayerInteractor player) => HoldingPiece(player, out int part) && !IsPiecePlaced(part);

        /// <summary>
        /// Server: a player pressed E on one of the candles (the server only learns it was this altar), so light the
        /// unlit candle closest to them, if they're holding the Lighter.
        /// </summary>
        public void ServerInteract(PlayerInteractor player)
        {
            if (!isServer) return;
            if (HoldingPiece(player, out int part))
            {
                ServerPlacePiece(player, part);
                return;
            }
            if (!HoldingLighter(player)) return;
            if (!CandlesCanBeLit)
            {
                // tried to light a candle too early: tell them what's missing
                if (player.TryGetComponent(out PlayerInventory inventory))
                    inventory.TargetShowMessage($"Assemble the paddle on the altar first ({PlacedCount}/{PaddlePiece.PieceCount} pieces placed)");
                return;
            }
            int best = -1;
            float bestDist = 3.5f; // within reach of a candle
            for (int i = 0; i < _candles.Count; i++)
            {
                if (IsCandleLit(i) || _candles[i] == null) continue;
                Vector3 a = _candles[i].position, b = player.transform.position;
                float d = new Vector2(a.x - b.x, a.z - b.z).magnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (best >= 0) ServerLightCandle(best);
        }

        /// <summary>Server: lights candle <paramref name="i"/>, updates the objective's candle count and starts the ritual once
        /// all are lit.</summary>
        [Server]
        public void ServerLightCandle(int i)
        {
            if (i < 0 || i >= 8 || IsCandleLit(i)) return;
            candlesLit = (byte)(candlesLit | (1 << i));
            PaddlePieceSpawner.ServerSetCandlesLit(LitCount);
            if (CandleCount > 0 && LitCount >= CandleCount) PaddlePieceSpawner.ServerCompleteStep(PaddlePieceSpawner.CandlesStepId);
            ServerCheckRitual();
        }

        [Server]
        public void ServerSnuffCandles() => candlesLit = 0;

        /// <summary>Server: takes the piece out of the player's hand and sets it in its slot.</summary>
        [Server]
        public void ServerPlacePiece(PlayerInteractor player, int part)
        {
            if (part < 0 || part >= PaddlePiece.PieceCount || IsPiecePlaced(part)) return;
            if (!player.TryGetComponent(out PlayerInventory inventory)) return;
            if (!inventory.TryRemoveFromSlot(inventory.selectedSlot, 1)) return;
            piecesPlaced = (byte)(piecesPlaced | (1 << part));
            if (paddleWhole)
            {
                Debug.Log("[OldPaddle] The paddle is whole: the candles can be lit.");
                PaddlePieceSpawner.ServerCompleteStep(PaddlePieceSpawner.PlaceStepId);
            }
        }

        private void OnPiecesChanged(byte before, byte after) => ApplyPieces(before, after, playSound: true);

        /// <summary>Every player: shows each placed piece in its slot (a local copy of the piece's model).</summary>
        private void ApplyPieces(byte before, byte after, bool playSound)
        {
            for (int part = 0; part < PaddlePiece.PieceCount; part++)
            {
                bool placed = (after & (1 << part)) != 0;
                if (placed && !_placedVisuals.ContainsKey(part) && !RitualPaddleGone)
                {
                    GameObject visual = MakePlacedPiece(part);
                    if (visual != null)
                    {
                        _placedVisuals[part] = visual;
                        if (playSound && (before & (1 << part)) == 0) PlayPlace(visual.transform.position);
                    }
                }
                else if (!placed && _placedVisuals.TryGetValue(part, out GameObject old))
                {
                    if (old != null) Destroy(old);
                    _placedVisuals.Remove(part);
                }
            }
            if (_paddleLight != null) _paddleLight.enabled = PlacedCount > 0;
        }

        /// <summary>Every player: a copy of the piece's model set in its slot, with no colliders and glowing copies of its materials.
        /// Null if the slot or the item's model is missing.</summary>
        private GameObject MakePlacedPiece(int part)
        {
            Transform socket = transform.Find("Altar/Sockets/Socket_" + (PaddlePiece.Part)part);
            ItemData item = ItemDatabase.Get(PaddlePiece.ItemIds[part]);
            Transform model = item != null && item.worldPrefab != null ? item.worldPrefab.transform.Find("Model") : null;
            if (socket == null || model == null) return null;

            GameObject visual = Instantiate(model.gameObject, socket, false);
            visual.name = "Placed_" + (PaddlePiece.Part)part;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = model.localScale;
            foreach (Collider c in visual.GetComponentsInChildren<Collider>()) Destroy(c);

            // glowing copies of its materials (the paddle picture lights up from inside)
            foreach (Renderer r in visual.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var m = new Material(mats[i]);
                    m.EnableKeyword("_EMISSION");
                    if (m.HasProperty(BaseMap) && m.GetTexture(BaseMap) != null) m.SetTexture("_EmissionMap", m.GetTexture(BaseMap));
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    _placedMaterials.Add(m);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
            return visual;
        }

        /// <summary>Makes the (off at first) point light over the paddle slot that glows as pieces are placed.</summary>
        private void SetUpPaddleGlow()
        {
            Transform slab = transform.Find("Altar");
            var go = new GameObject("PaddleGlow");
            go.transform.SetParent(slab != null ? slab : transform, false);
            go.transform.localPosition = new Vector3(0f, 1.25f, 0f);
            _paddleLight = go.AddComponent<Light>();
            _paddleLight.type = LightType.Point;
            _paddleLight.color = paddleGlowColor;
            _paddleLight.range = 3.5f;
            _paddleLight.intensity = 0f;
            _paddleLight.shadows = LightShadows.None;
            _paddleLight.enabled = false;
        }

        /// <summary>How strongly the placed pieces glow right now: more with every piece, most when it's whole.</summary>
        private float PaddleGlowNow(float level)
        {
            int n = PlacedCount;
            if (n == 0) return 0f;
            float t = (n - 1) / (float)(PaddlePiece.PieceCount - 1);
            float glow = Mathf.Lerp(paddleGlow.x, paddleGlow.y, t * t);
            return glow * level;
        }

        /// <summary>Plays the piece-placed thud and hum at a spot (making the sound the first time).</summary>
        private static void PlayPlace(Vector3 at)
        {
            if (_placeSound == null) _placeSound = MakePlaceSound(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var go = new GameObject("PiecePlaced");
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = _placeSound;
            src.spatialBlend = 1f;
            src.minDistance = 1.5f;
            src.maxDistance = 20f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = 0.9f;
            src.Play();
            Destroy(go, _placeSound.length + 0.1f);
        }

        /// <summary>Wood set down on stone, then a low hum that swells and fades (made in code: no sound file).</summary>
        private static AudioClip MakePlaceSound()
        {
            const int rate = 44100;
            const float length = 1.6f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(11);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                low += (white - low) * 0.12f;
                // knock: a short thud of filtered noise plus a low body
                float knock = (low * 1.6f + Mathf.Sin(t * 2f * Mathf.PI * 95f) * 0.8f) * Mathf.Exp(-t * 38f);
                // hum: two low tones beating together, swelling in then fading
                float env = Mathf.Clamp01((t - 0.05f) / 0.35f) * Mathf.Exp(-Mathf.Max(0f, t - 0.4f) * 2.6f);
                float hum = (Mathf.Sin(t * 2f * Mathf.PI * 110f) + Mathf.Sin(t * 2f * Mathf.PI * 113.5f) * 0.8f +
                             Mathf.Sin(t * 2f * Mathf.PI * 220f) * 0.25f) * 0.22f * env;
                data[i] = Mathf.Clamp(knock + hum, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PiecePlaced", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (Material m in _placedMaterials) if (m != null) Destroy(m);
        }

        /// <summary>Finds the altar's candles, gives each its click target, flame wobble and flicker, and shows which are lit.</summary>
        private void SetUpCandles()
        {
            _candles.Clear();
            Transform root = transform.Find("Candles");
            if (root == null) return;
            foreach (Transform c in root)
            {
                if (!c.TryGetComponent(out AltarCandle candle)) candle = c.gameObject.AddComponent<AltarCandle>();
                candle.altar = this;
                candle.index = _candles.Count;
                _candles.Add(c);

                Transform flame = c.Find("Flame");
                if (flame == null) continue;
                Transform mesh = flame.Find("FlameMesh");
                if (mesh != null && mesh.GetComponent<CandleFlame>() == null) mesh.gameObject.AddComponent<CandleFlame>();
                Light light = flame.GetComponentInChildren<Light>(true);
                if (light != null && light.GetComponent<TorchFlicker>() == null)
                {
                    TorchFlicker f = light.gameObject.AddComponent<TorchFlicker>();
                    f.flicker = 0.3f;
                    f.speed = 8f;
                    f.wobble = 0.01f;
                }
            }
            ApplyCandles(0, candlesLit, playSound: false);
        }

        private void OnCandlesChanged(byte before, byte after) => ApplyCandles(before, after, playSound: true);

        /// <summary>Every player: shows or hides each candle's flame, with the ignite sound for ones that just caught.</summary>
        private void ApplyCandles(byte before, byte after, bool playSound)
        {
            for (int i = 0; i < _candles.Count; i++)
            {
                bool lit = (after & (1 << i)) != 0;
                Transform flame = _candles[i] != null ? _candles[i].Find("Flame") : null;
                if (flame == null) continue;
                bool wasLit = flame.gameObject.activeSelf;
                flame.gameObject.SetActive(lit);
                if (lit && !wasLit && playSound && (before & (1 << i)) == 0) PlayIgnite(flame.position);
            }
        }

        /// <summary>Plays the candle-catching sound at a spot (making the sound the first time).</summary>
        private static void PlayIgnite(Vector3 at)
        {
            if (_igniteSound == null) _igniteSound = MakeIgniteSound(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var go = new GameObject("CandleIgnite");
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = _igniteSound;
            src.spatialBlend = 1f;
            src.minDistance = 1.2f;
            src.maxDistance = 18f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = 0.8f;
            src.Play();
            Destroy(go, _igniteSound.length + 0.1f);
        }

        /// <summary>A lighter's spark click, then the soft whoosh of a wick catching (made in code: no sound file).</summary>
        private static AudioClip MakeIgniteSound()
        {
            const int rate = 44100;
            const float length = 0.75f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(7);
            float low = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                // click: a very short bright burst of noise
                float click = t < 0.025f ? (white - prev) * Mathf.Exp(-t * 260f) * 0.9f : 0f;
                // the flame: soft low noise that swells and fades
                low += (white - low) * 0.06f;
                float env = t < 0.04f ? 0f : Mathf.Clamp01((t - 0.04f) / 0.08f) * Mathf.Exp(-(t - 0.12f) * 4.5f);
                float whoosh = low * env * 1.6f;
                data[i] = Mathf.Clamp(click + whoosh, -1f, 1f);
                prev = white;
            }
            AudioClip clip = AudioClip.Create("CandleIgnite", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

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

        /// <summary>Every player: starts the altar's drone, sets up candles, glow and placed pieces, fits it to the ground and
        /// builds the pillars.</summary>
        private void Start()
        {
            // a demonic drone hangs over the altar the whole night (Resources/Sounds/Altar/AltarDrone), heard close by
            DonkaPhiPisa.Sound.SoundBank.Loop("Altar/AltarDrone", transform, Vector3.up * 1.2f, 0.5f, 4f, 40f);
            _seed = Random.value * 100f;
            SetUpCandles();
            SetUpPaddleGlow();
            ApplyPieces(0, piecesPlaced, playSound: false);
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

        /// <summary>Runs the ritual, then breathes all the altar's glows (light, carved letters, placed pieces) together.</summary>
        private void Update()
        {
            // a slow breath with a little unsteady flicker on top
            float t = Time.time + _seed;
            float breath = Mathf.Sin(t * pulseSpeed * Mathf.PI * 2f);
            float flicker = (Mathf.PerlinNoise(t * 2.3f, _seed) - 0.5f) * 0.3f;
            float level = Mathf.Max(0f, 1f + pulseAmount * (breath + flicker));
            RitualTick();
            float paddleLevel = level * _paddleGlowMul;
            level *= _altarGlowMul;

            if (_letterLight != null) _letterLight.intensity = _letterLightBase * level;

            // the placed pieces glow, stronger with every piece, breathing with the altar
            float paddle = PaddleGlowNow(paddleLevel);
            if (_paddleLight != null && _paddleLight.enabled)
            {
                _paddleLight.intensity = paddle * 0.9f;
                _paddleLight.color = paddleGlowColor;
            }
            if (_placedMaterials.Count > 0)
            {
                Color e = paddleGlowColor * paddle;
                foreach (Material m in _placedMaterials) if (m != null) m.SetColor(EmissionColor, e);
            }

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

        /// <summary>Draws the ritual's smoke overlay, plus (debug builds with test markers on) a "Stone Altar" marker on screen.</summary>
        private void OnGUI()
        {
            DrawRitualOverlay();
            if (!PaddlePiece.ShowTestMarkers || !Debug.isDebugBuild) return;
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return;
            if (!ObjectiveTestMarker.ObjectiveShown(PaddlePieceSpawner.ObjectiveId)) return; // only when the paddle is the objective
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
