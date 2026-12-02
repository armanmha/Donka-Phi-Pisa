using System;
using System.Collections.Generic;
using System.IO;
using DonkaPhiPisa.Inventory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace DonkaPhiPisa.Objectives.OldPaddle.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Build Stone Altar
    ///
    /// Generates the stone altar for the Broken Paddle Pieces objective, entirely in code (no model files):
    ///   - a rough plinth, a tapered block and a heavy slab, chipped and rounded, with a generated granite texture
    ///     (speckles, lichen, hairline cracks) and a matching normal map
    ///   - the paddle slot carved into the slab: the exact outline of the paddle picture, split into four slots by
    ///     ridges along the same jagged breaks as the pieces, with the Δ Φ Π faintly carved in their slots
    ///   - ΔΦΠ carved into the front, with old red paint run down from the letters
    ///   - wax puddles and drips over the edge, moss clumps on the corners and around the base
    ///   - four candles on stone stubs (each with a "Flame" child: flame + light, switched off until lit)
    ///   - a ring of flat stones marking the ritual space
    ///   - four empty "Socket_*" transforms where the pieces sit once placed (for the altar logic)
    ///
    /// Everything is saved under Assets/Prefabs/Altar. Running it again rebuilds the meshes and textures.
    /// </summary>
    public static class StoneAltarSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Objectives/Broken Paddle Pieces/";
        private const string Folder = "Assets/Prefabs/Altar";
        private const string MeshFolder = Folder + "/Meshes";
        private const string TextureFolder = Folder + "/Textures";
        private const string MaterialFolder = Folder + "/Materials";
        // in Resources so the game can spawn it in a random clearing each match (see PaddlePieceSpawner)
        private const string PrefabFolder = "Assets/SourceFiles/Resources/OldPaddle";
        private const string PrefabPath = PrefabFolder + "/Stone Altar.prefab";
        private const string OldPrefabPath = Folder + "/Stone Altar.prefab";
        private const string PaddleTexturePath = "Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png";

        // ---- sizes (metres) ----
        private static readonly Vector3 PlinthSize = new Vector3(1.5f, 0.13f, 0.9f);
        private static readonly Vector3 BlockSize = new Vector3(1.0f, 0.62f, 0.55f);
        private static readonly Vector3 SlabSize = new Vector3(1.3f, 0.18f, 0.7f);
        private const float PlinthY = 0.065f;                 // centres
        private const float BlockY = 0.13f + 0.31f;
        private const float SlabY = 0.13f + 0.62f + 0.09f;
        private const float SlabTop = SlabY + 0.09f;          // 0.93 m

        // ---- the paddle slot ----
        private const float MetresPerPixel = 0.001f;          // same scale as the pieces: 800 px = 0.8 m
        private const float SlotDepth = 0.026f;
        private const float LetterDepth = 0.004f;
        private const float RidgeHeight = 0.006f;
        private const float RidgeHalfWidthPx = 2.5f;
        private const float PieceThickness = 0.022f;

        // ---- candles and the stone ring ----
        private const float CandleDistance = 1.6f;
        private const float RingRadius = 3.2f;
        private const int RingStones = 18;

        // ---- colours ----
        private static readonly Color Wax = new Color(0.91f, 0.86f, 0.77f);
        private static readonly Color MossColor = new Color(0.25f, 0.36f, 0.17f);
        private static readonly Color Paint = new Color(0.43f, 0.10f, 0.12f);

        /// <summary>
        /// Menu: generates the textures and materials, builds the whole altar (and the fire pillar prefabs) and saves it to
        /// Resources/OldPaddle. Moves an old prefab from Assets/Prefabs/Altar first so placed altars stay linked. Null in Play mode.
        /// </summary>
        [MenuItem(Menu + "Build Stone Altar", priority = 60)]
        public static GameObject Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Altar] Leave Play mode first."); return null; }
            EnsureFolder(MeshFolder);
            EnsureFolder(TextureFolder);
            EnsureFolder(MaterialFolder);
            EnsureFolder(PrefabFolder);
            // the first version lived outside Resources: move it (keeps altars already placed in scenes linked)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(OldPrefabPath) != null && AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
                AssetDatabase.MoveAsset(OldPrefabPath, PrefabPath);

            try
            {
                EditorUtility.DisplayProgressBar("Stone Altar", "Painting the stone texture...", 0.1f);
                Texture2D stoneAlbedo, stoneNormal;
                MakeStoneTextures(out stoneAlbedo, out stoneNormal);
                EditorUtility.DisplayProgressBar("Stone Altar", "Carving the letters...", 0.3f);
                Texture2D carveAlbedo, carveNormal, carveGlow;
                MakeCarvingTextures(out carveAlbedo, out carveNormal, out carveGlow);

                Material stone = LitMaterial("Altar_Stone", Color.white, stoneAlbedo, stoneNormal, 0.12f);
                Material stoneDark = LitMaterial("Altar_StoneDark", new Color(0.78f, 0.78f, 0.8f), stoneAlbedo, stoneNormal, 0.1f);
                Material carving = LitMaterial("Altar_Carving", Color.white, carveAlbedo, carveNormal, 0.15f, cutout: true);
                // the letters glow red from inside the grooves; the paint runs below them faintly
                carving.EnableKeyword("_EMISSION");
                carving.SetTexture("_EmissionMap", carveGlow);
                carving.SetColor("_EmissionColor", new Color(2.6f, 2.6f, 2.6f));
                carving.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(carving);
                Material wax = LitMaterial("Altar_Wax", Wax, null, null, 0.45f);
                Material moss = LitMaterial("Altar_Moss", MossColor, null, null, 0.02f);
                Material wick = LitMaterial("Altar_Wick", new Color(0.08f, 0.07f, 0.06f), null, null, 0.1f);
                Material flame = FlameMaterial();

                EditorUtility.DisplayProgressBar("Stone Altar", "Cutting the stone...", 0.5f);
                Picture paddle = Picture.Load(PaddleTexturePath);
                if (paddle == null) Debug.LogWarning($"[Altar] Couldn't read {PaddleTexturePath}; the slab will have no paddle slot.");

                var root = new GameObject("Stone Altar");
                root.AddComponent<StoneAltar>();
                root.AddComponent<Mirror.NetworkIdentity>(); // spawned over the network in a random clearing
                try
                {
                    BuildAltar(root.transform, paddle, stone, stoneDark, carving, wax, moss);
                    if (paddle != null) BuildSlotGlyphs(root.transform.Find("Altar"), paddle);
                    EditorUtility.DisplayProgressBar("Stone Altar", "Pouring the candles...", 0.75f);
                    BuildCandles(root.transform, stoneDark, wax, wick, flame);
                    BuildRing(root.transform, stoneDark, moss);
                    EditorUtility.DisplayProgressBar("Stone Altar", "Raising the fire pillars...", 0.9f);
                    BuildPillarPrefabs(stone, stoneDark, moss);
                    GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[Altar] Stone Altar built at {PrefabPath}.");
                    return prefab;
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem(Menu + "Add Stone Altar To Open Scene (finds a clearing)", priority = 61)]
        public static void AddToScene() => Add(automatic: true);

        [MenuItem(Menu + "Add Stone Altar Where The Scene View Looks", priority = 62)]
        public static void AddWhereLooking() => Add(automatic: false);

        /// <summary>Menu: fits the selected altar (or the scene's only one) to the ground: base, candles, stone ring and moss.</summary>
        [MenuItem(Menu + "Fit Selected Stone Altar To The Ground", priority = 63)]
        public static void FitSelected()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Altar] Leave Play mode first."); return; }
            StoneAltar altar = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<StoneAltar>() : null;
            if (altar == null) altar = Object.FindFirstObjectByType<StoneAltar>();
            if (altar == null) { Debug.LogWarning("[Altar] There's no Stone Altar in the open scene."); return; }
            Undo.RegisterFullObjectHierarchyUndo(altar.gameObject, "Fit Stone Altar To Ground");
            AltarPlacement.AlignToGround(altar.transform, moveBase: true);
            EditorSceneManager.MarkSceneDirty(altar.gameObject.scene);
            Selection.activeGameObject = altar.gameObject;
            Debug.Log("[Altar] Fitted the Stone Altar, its candles and stone ring to the ground. Save the scene to keep it.");
        }

        /// <summary>
        /// Puts an altar in the open scene, in a clearing it finds (automatic) or where the Scene view looks, fitted to the
        /// ground. Rebuilds the prefab first if it's missing or out of date.
        /// </summary>
        private static void Add(bool automatic)
        {
            if (Application.isPlaying) { Debug.LogWarning("[Altar] Leave Play mode first."); return; }
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null || prefab.GetComponent<StoneAltar>() == null || prefab.GetComponent<Mirror.NetworkIdentity>() == null)
                prefab = Build(); // older builds had no marker / weren't networked
            if (prefab == null) return;

            Vector3 pos;
            if (automatic)
            {
                if (!AltarPlacement.FindClearing(out pos, new System.Random(Environment.TickCount)))
                {
                    Debug.LogWarning("[Altar] Couldn't find an open, flat clearing inside the map. Point the Scene view at " +
                                     "a spot and use Add Stone Altar Where The Scene View Looks instead.");
                    return;
                }
            }
            else
            {
                pos = PlacementPoint();
                if (!MapBoundary.Find().Inside(pos, AltarPlacement.SpawnPosition(pos)))
                {
                    Debug.LogWarning($"[Altar] {pos} is outside the map's invisible walls. Point the Scene view at a spot " +
                                     "inside the map, or use Add Stone Altar To Open Scene (finds a clearing).");
                    return;
                }
            }
            var altar = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
            altar.transform.position = pos;
            AltarPlacement.AlignToGround(altar.transform, moveBase: true);
            Undo.RegisterCreatedObjectUndo(altar, "Add Stone Altar");
            Selection.activeGameObject = altar;
            EditorSceneManager.MarkSceneDirty(altar.scene);
            // zoom the Scene view onto it so it's easy to find
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.Frame(new Bounds(pos + Vector3.up * 0.5f, new Vector3(7f, 2f, 7f)), false);
                SceneView.lastActiveSceneView.Focus();
            }
            Debug.Log($"[Altar] Added the Stone Altar at {pos} " + (automatic ? "(picked a clearing inside the map). " : "(where the Scene view looks). ") +
                      "Run it again for another spot, or save the scene to keep it.");
        }

        /// <summary>
        /// The ground in the middle of the Scene view: a ray from the Scene camera, skipping invisible walls,
        /// triggers and anything that isn't ground (tree trunks, props); else the terrain under the view's pivot.
        /// </summary>
        private static Vector3 PlacementPoint()
        {
            SceneView view = SceneView.lastActiveSceneView;
            Vector3 pivot = view != null ? view.pivot : Vector3.zero;
            if (view != null && view.camera != null)
            {
                var ray = new Ray(view.camera.transform.position, view.camera.transform.forward);
                RaycastHit[] hits = Physics.RaycastAll(ray, 2000f, ~0, QueryTriggerInteraction.Ignore);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit hit in hits)
                {
                    if (AltarPlacement.IsInvisibleWall(hit.collider)) continue;
                    if (hit.normal.y < 0.6f) continue; // walls, trunks: not ground
                    return hit.point;
                }
            }
            Terrain terrain = AltarPlacement.TerrainUnder(pivot);
            if (terrain != null)
                return new Vector3(pivot.x, terrain.SampleHeight(pivot) + terrain.transform.position.y, pivot.z);
            return pivot;
        }

        // =====================================================================
        // The altar itself
        // =====================================================================

        /// <summary>
        /// The altar under "Altar": plinth, block and slab (with the paddle slot), the carved letters and their red light,
        /// wax puddles and drips, moss, the four piece sockets, and box colliders.
        /// </summary>
        private static void BuildAltar(Transform root, Picture paddle, Material stone, Material stoneDark,
            Material carving, Material wax, Material moss)
        {
            var altar = new GameObject("Altar").transform;
            altar.SetParent(root, false);

            // --- plinth: wide, low, weathered
            Mesh plinth = RoughBox("Altar_Plinth", PlinthSize, new Vector3Int(48, 5, 30), 0.035f, 11,
                (p, n, face) => p + n * Stone(p, 0.016f, 0.004f, 11), 1.1f);
            AddPart(altar, "Plinth", plinth, stone, new Vector3(0f, PlinthY, 0f));

            // --- block: a little wider at the bottom, the front kept calmer where the letters are carved
            Func<Vector3, Vector3, int, Vector3> blockShape = BlockSurface;
            Mesh block = RoughBox("Altar_Block", BlockSize, new Vector3Int(40, 26, 22), 0.045f, 23, blockShape, 1.1f);
            AddPart(altar, "Block", block, stone, new Vector3(0f, BlockY, 0f));

            // --- slab: heavy top with the paddle slot carved into it
            Mesh slab = RoughBox("Altar_Slab", SlabSize, new Vector3Int(130, 8, 70), 0.03f, 37,
                (p, n, face) => SlabSurface(p, n, face, paddle), 1.1f);
            AddPart(altar, "Slab", slab, stone, new Vector3(0f, SlabY, 0f));

            // --- the carving on the front: a thin sheet that follows the block's surface
            Mesh carve = CarvingSheet();
            AddPart(altar, "Carving", carve, carving, new Vector3(0f, BlockY, 0f), shadows: false);
            var letterLight = new GameObject("LetterLight");
            letterLight.transform.SetParent(altar, false);
            letterLight.transform.localPosition = new Vector3(0f, BlockY - 0.02f, -BlockSize.z * 0.5f - 0.3f);
            Light ll = letterLight.AddComponent<Light>();
            ll.type = LightType.Point;
            ll.color = new Color(1f, 0.25f, 0.18f);
            ll.range = 2.2f;
            ll.intensity = 0.7f;
            ll.shadows = LightShadows.None;

            // --- wax: puddles on the top and drips running over the front and side edges
            var waxRoot = new GameObject("Wax").transform;
            waxRoot.SetParent(altar, false);
            var rng = new Random(5);
            var puddles = new[]
            {
                new Vector3(-0.56f, 0f, -0.27f), new Vector3(-0.5f, 0f, 0.26f), new Vector3(0.55f, 0f, 0.25f),
                new Vector3(0.58f, 0f, -0.22f), new Vector3(-0.08f, 0f, -0.29f), new Vector3(0.2f, 0f, 0.27f),
            };
            for (int i = 0; i < puddles.Length; i++)
            {
                float r = 0.035f + (float)rng.NextDouble() * 0.045f;
                Mesh m = Lathe($"Altar_WaxPuddle{i}", new[]
                {
                    new Vector2(0f, 0f), new Vector2(r, 0f), new Vector2(r * 0.96f, 0.004f), new Vector2(r * 0.7f, 0.007f),
                    new Vector2(0f, 0.008f),
                }, 20, 0.25f, 100 + i);
                Vector3 p = puddles[i];
                p.y = SlabTopAt(p.x, p.z) - 0.002f;
                AddPart(waxRoot, $"Puddle{i}", m, wax, p, Quaternion.Euler(0f, rng.Next(360), 0f), shadows: false);
            }
            var drips = new[] { (-0.33f, 0.11f), (-0.29f, 0.07f), (0.16f, 0.13f), (0.19f, 0.06f), (0.47f, 0.09f), (-0.08f, 0.05f) };
            for (int i = 0; i < drips.Length; i++)
            {
                (float x, float length) = drips[i];
                AddDrip(waxRoot, $"FrontDrip{i}", wax, new Vector3(x, 0f, -SlabSize.z * 0.5f), Vector3.back, length, 200 + i);
            }
            AddDrip(waxRoot, "SideDrip0", wax, new Vector3(SlabSize.x * 0.5f, 0f, 0.12f), Vector3.right, 0.1f, 300);
            AddDrip(waxRoot, "SideDrip1", wax, new Vector3(-SlabSize.x * 0.5f, 0f, -0.18f), Vector3.left, 0.07f, 301);

            // --- moss: on the slab's corners, the plinth and around the base
            var mossRoot = new GameObject("Moss").transform;
            mossRoot.SetParent(altar, false);
            var mossSpots = new List<(Vector3 pos, float r)>
            {
                (new Vector3(-0.6f, SlabTopAt(-0.6f, 0.3f), 0.3f), 0.07f),
                (new Vector3(0.6f, SlabTopAt(0.6f, -0.3f), -0.3f), 0.055f),
                (new Vector3(-0.62f, SlabTopAt(-0.62f, -0.31f), -0.31f), 0.04f),
                (new Vector3(-0.66f, 0.13f, -0.38f), 0.09f),
                (new Vector3(0.68f, 0.13f, 0.36f), 0.1f),
                (new Vector3(0.5f, 0.13f, -0.4f), 0.06f),
                (new Vector3(-0.45f, 0.13f, 0.4f), 0.07f),
                (new Vector3(-0.8f, 0f, 0.1f), 0.13f),
                (new Vector3(0.82f, 0f, -0.2f), 0.12f),
                (new Vector3(0.1f, 0f, 0.52f), 0.11f),
                (new Vector3(-0.3f, 0f, -0.52f), 0.09f),
                (new Vector3(0.62f, 0f, 0.5f), 0.1f),
            };
            for (int i = 0; i < mossSpots.Count; i++)
            {
                (Vector3 pos, float r) = mossSpots[i];
                Mesh m = MossClump($"Altar_Moss{i}", r, 400 + i);
                AddPart(mossRoot, $"Moss{i}", m, moss, pos - Vector3.up * 0.01f, Quaternion.Euler(0f, i * 47f, 0f));
            }

            // --- sockets: where each piece sits once placed (letters up, reading from the front)
            var sockets = new GameObject("Sockets").transform;
            sockets.SetParent(altar, false);
            for (int i = 0; i < PaddlePiece.PieceCount; i++)
            {
                Vector3 offset = PieceOffset((PaddlePiece.Part)i);
                var socket = new GameObject("Socket_" + (PaddlePiece.Part)i).transform;
                socket.SetParent(sockets, false);
                socket.localPosition = new Vector3(offset.x, SlabTop - SlotDepth + PieceThickness * 0.5f + 0.001f, offset.y);
                socket.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            }

            // --- solid colliders
            AddBox(altar, "Collider_Plinth", new Vector3(0f, PlinthY, 0f), PlinthSize);
            AddBox(altar, "Collider_Block", new Vector3(0f, BlockY, 0f), BlockSize + new Vector3(0.04f, 0f, 0.02f));
            AddBox(altar, "Collider_Slab", new Vector3(0f, SlabY, 0f), SlabSize);
        }

        /// <summary>Where a piece's centre sits in the slot, in metres from the paddle's centre (x along the paddle, y = +Z).</summary>
        private static Vector3 PieceOffset(PaddlePiece.Part part)
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(
                $"Assets/SourceFiles/Resources/Items/{PaddlePiece.DisplayNames[(int)part]}.asset");
            if (item != null && item.worldPrefab != null && item.worldPrefab.TryGetComponent(out PaddlePiece piece))
                return piece.assembledOffset;
            // fallback: rough centres of the four parts
            switch (part)
            {
                case PaddlePiece.Part.Handle: return new Vector3(-0.29f, 0.012f, 0f);
                case PaddlePiece.Part.Donka: return new Vector3(-0.09f, 0.014f, 0f);
                case PaddlePiece.Part.Phi: return new Vector3(0.074f, 0.014f, 0f);
                default: return new Vector3(0.25f, 0.014f, 0f);
            }
        }

        // --- the stone surfaces ----------------------------------------------

        /// <summary>Rough stone: big lumps plus fine chips, pushed along the surface normal.</summary>
        private static float Stone(Vector3 p, float big, float fine, int seed)
        {
            return big * Fbm(p * 5f, 4, seed) + fine * Fbm(p * 28f, 3, seed + 7);
        }

        /// <summary>
        /// Shapes the middle block: a little wider at the bottom and rough, but calmer on the front where the letters go.
        /// </summary>
        private static Vector3 BlockSurface(Vector3 p, Vector3 n, int face)
        {
            // wider at the bottom
            float t = Mathf.InverseLerp(BlockSize.y * 0.5f, -BlockSize.y * 0.5f, p.y);
            float widen = Mathf.Lerp(1f, 1.05f, t);
            p.x *= widen;
            p.z *= Mathf.Lerp(1f, 1.03f, t);
            // calmer where the carving sits so the letters lie flat on it
            float calm = face == FaceNegZ && Mathf.Abs(p.x) < 0.45f && p.y > -0.22f && p.y < 0.2f ? 0.25f : 1f;
            return p + n * Stone(p, 0.02f * calm, 0.004f * calm, 23);
        }

        /// <summary>Shapes the slab: rough sides, and a fairly flat top with the paddle slot, its letters and ridges carved in.</summary>
        private static Vector3 SlabSurface(Vector3 p, Vector3 n, int face, Picture paddle)
        {
            if (face != FacePosY || paddle == null) return p + n * Stone(p, 0.014f, 0.003f, 37);

            // the top: keep it fairly flat, then carve the paddle slot into it
            Slot(paddle, p.x, p.z, out float inside, out float letter, out float ridge);
            float rough = Stone(p, 0.006f, 0.002f, 37) * (1f - 0.85f * inside);
            p.y += rough - SlotDepth * inside - LetterDepth * letter + RidgeHeight * ridge;
            return p;
        }

        /// <summary>Height of the slab's top surface at (x, z), in altar space (without the slot).</summary>
        private static float SlabTopAt(float x, float z)
        {
            var p = new Vector3(x, SlabSize.y * 0.5f, z);
            return SlabY + SlabSize.y * 0.5f + Stone(p, 0.006f, 0.002f, 37);
        }

        /// <summary>
        /// The paddle slot at (x, z) on the slab: how much it's inside the paddle's outline (0..1, smoothed over
        /// a few mm), inside a carved letter, and on one of the ridges between the slots.
        /// </summary>
        private static void Slot(Picture paddle, float x, float z, out float inside, out float letter, out float ridge)
        {
            // slab centre = picture centre; picture x along +X, picture up = +Z
            float px = x / MetresPerPixel + paddle.Width * 0.5f;
            float py = paddle.Height * 0.5f - z / MetresPerPixel;

            int hits = 0, red = 0, n = 0;
            for (int dx = -4; dx <= 4; dx += 2)
            for (int dy = -4; dy <= 4; dy += 2)
            {
                int sx = Mathf.RoundToInt(px + dx), sy = Mathf.RoundToInt(py + dy);
                n++;
                if (!paddle.Solid(sx, sy)) continue;
                hits++;
                if (paddle.IsLetter(sx, sy)) red++;
            }
            inside = Mathf.SmoothStep(0f, 1f, hits / (float)n);
            letter = Mathf.SmoothStep(0f, 1f, red / (float)n);

            // ridges along the three jagged breaks (same lines the pieces are cut on)
            ridge = 0f;
            if (inside > 0.01f)
            {
                float best = float.MaxValue;
                foreach (BreakLine line in BreakLines)
                {
                    if (line.HandleRowsOnly && (py < paddle.HandleTop || py > paddle.HandleBottom)) continue;
                    best = Mathf.Min(best, Mathf.Abs(px - line.X(py)));
                }
                ridge = Mathf.Clamp01(1f - best / RidgeHalfWidthPx) * inside;
            }
        }

        // the break lines: the same numbers PaddlePieceSetupMenu cuts the pieces with
        private struct BreakLine
        {
            public float Centre, Depth; public int Seed; public bool HandleRowsOnly;
            public float X(float y)
            {
                const float spacing = 12f;
                float t = y / spacing;
                int k = Mathf.FloorToInt(t);
                return Centre + Depth * Mathf.Lerp(Peak(k), Peak(k + 1), t - k);
            }
            private float Peak(int k)
            {
                float sign = (k & 1) == 0 ? 1f : -1f;
                uint h = (uint)(k * 73856093) ^ (uint)(Seed * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return sign * (0.45f + 0.55f * ((h % 1000) / 1000f));
            }
        }

        private static readonly BreakLine[] BreakLines =
        {
            new BreakLine { Centre = 211f, Depth = 5f, Seed = 1, HandleRowsOnly = true },
            new BreakLine { Centre = 418f, Depth = 10f, Seed = 2 },
            new BreakLine { Centre = 530f, Depth = 10f, Seed = 3 },
        };

        // --- the carving sheet -----------------------------------------------

        private const float CarveWidth = 0.84f, CarveHeight = 0.315f, CarveCentreY = -0.02f; // block space

        /// <summary>A grid that lies on the block's front face (follows its bumps), 3 mm out.</summary>
        private static Mesh CarvingSheet()
        {
            const int sx = 48, sy = 18;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float hz = BlockSize.z * 0.5f;
            for (int j = 0; j <= sy; j++)
            for (int i = 0; i <= sx; i++)
            {
                float u = i / (float)sx, v = j / (float)sy;
                var p = new Vector3((u - 0.5f) * CarveWidth, CarveCentreY + (v - 0.5f) * CarveHeight, -hz);
                Vector3 surface = BlockSurface(p, Vector3.back, FaceNegZ);
                verts.Add(surface + Vector3.back * 0.006f);
                uvs.Add(new Vector2(u, v));
            }
            for (int j = 0; j < sy; j++)
            for (int i = 0; i < sx; i++)
            {
                int a = j * (sx + 1) + i, b = a + 1, c = a + sx + 1, d = c + 1;
                // facing -Z: clockwise seen from the front
                tris.AddRange(new[] { a, c, d, a, d, b });
            }
            var mesh = new Mesh { name = "Altar_Carving" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>
        /// The Δ Φ Π in the bottom of the paddle slot, glowing. A thin sheet sits just above the bottom of the carved
        /// letters but below the rest of the slot's floor, so only the letters show through; a piece placed on top
        /// covers its letter.
        /// </summary>
        private static void BuildSlotGlyphs(Transform altar, Picture paddle)
        {
            if (altar == null) return;
            int w = paddle.Width, h = paddle.Height;
            var pixels = new Color32[w * h];
            for (int row = 0; row < h; row++)
            for (int x = 0; x < w; x++)
            {
                int y = h - 1 - row; // texture rows start at the bottom; the picture's y at the top
                bool letter = paddle.IsLetter(x, y) || paddle.IsLetter(x - 1, y) || paddle.IsLetter(x + 1, y) ||
                              paddle.IsLetter(x, y - 1) || paddle.IsLetter(x, y + 1); // a pixel wider than the carving
                pixels[row * w + x] = letter ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            Texture2D tex = SaveTexture("Altar_SlotGlyphs", w, h, pixels, false, clamp: true);

            string matPath = $"{MaterialFolder}/Altar_SlotGlyphs.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", new Color(0.18f, 0.04f, 0.035f));
            mat.SetFloat("_Smoothness", 0.2f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_EmissionColor", new Color(0.9f, 0.15f, 0.11f)); // a dim glow: the slot letters are a hint, not a beacon
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(mat);

            // the picture's size at the pieces' scale, centred on the slab; picture up = +Z
            float hx = w * 0.5f * MetresPerPixel, hz = h * 0.5f * MetresPerPixel;
            float y0 = SlabTop - SlotDepth + 0.0028f; // clear of the slot floor (no flicker), under where a piece lies
            var mesh = new Mesh { name = "Altar_SlotGlyphs" };
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(-hx, y0, -hz), new Vector3(hx, y0, -hz), new Vector3(-hx, y0, hz), new Vector3(hx, y0, hz),
            });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) });
            mesh.SetTriangles(new List<int> { 0, 2, 1, 1, 2, 3 }, 0); // facing up
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            AddPart(altar, "SlotGlyphs", SaveMesh(mesh), mat, Vector3.zero, shadows: false);
        }

        /// <summary>A wax drip hanging over the slab's edge at <paramref name="edge"/>, with a short run of wax over the lip.</summary>
        private static void AddDrip(Transform parent, string name, Material wax, Vector3 edge, Vector3 outward, float length, int seed)
        {
            float r = 0.007f + length * 0.04f;
            Mesh m = Lathe("Altar_" + name, new[]
            {
                new Vector2(0f, -length), new Vector2(r * 1.25f, -length + r * 0.6f), new Vector2(r * 1.35f, -length + r * 1.8f),
                new Vector2(r * 0.85f, -length + r * 3.5f), new Vector2(r, -length * 0.4f), new Vector2(r * 1.3f, -0.006f),
                new Vector2(r * 1.6f, 0.004f), new Vector2(0f, 0.006f),
            }, 12, 0.12f, seed);
            float top = SlabTopAt(edge.x, edge.z);
            // hang just outside the slab's rounded edge, starting a little below the top
            Vector3 pos = new Vector3(edge.x, top - 0.012f, edge.z) + outward * 0.012f;
            AddPart(parent, name, m, wax, pos, Quaternion.identity, shadows: false);
            // and a short run of wax over the lip
            Mesh lip = Lathe("Altar_" + name + "Lip", new[]
            {
                new Vector2(0f, -0.012f), new Vector2(r * 1.7f, -0.01f), new Vector2(r * 1.9f, 0.002f), new Vector2(0f, 0.004f),
            }, 12, 0.2f, seed + 50);
            AddPart(parent, name + "Lip", lip, wax, new Vector3(edge.x, top - 0.004f, edge.z) + outward * 0.004f,
                Quaternion.identity, shadows: false);
        }

        // =====================================================================
        // Candles
        // =====================================================================

        /// <summary>
        /// The four candles at the corners: a stone stub, a melted wax pillar with drips, a wick, a collider, and a "Flame"
        /// child (flame mesh + light) that stays switched off until the candle is lit.
        /// </summary>
        private static void BuildCandles(Transform root, Material stone, Material wax, Material wick, Material flame)
        {
            var candles = new GameObject("Candles").transform;
            candles.SetParent(root, false);
            float d = CandleDistance / Mathf.Sqrt(2f);
            var spots = new[] { new Vector3(-d, 0f, -d), new Vector3(d, 0f, -d), new Vector3(d, 0f, d), new Vector3(-d, 0f, d) };
            float[] heights = { 0.24f, 0.19f, 0.27f, 0.21f };
            for (int i = 0; i < spots.Length; i++)
            {
                var candle = new GameObject($"Candle{i + 1}").transform;
                candle.SetParent(candles, false);
                candle.localPosition = spots[i];
                candle.localRotation = Quaternion.Euler(0f, i * 83f, 0f);

                // stone stub
                Mesh stub = Lathe($"Altar_CandleStub{i}", new[]
                {
                    new Vector2(0f, -0.03f), new Vector2(0.16f, -0.03f), new Vector2(0.17f, 0.03f), new Vector2(0.155f, 0.1f),
                    new Vector2(0.13f, 0.125f), new Vector2(0.06f, 0.132f), new Vector2(0f, 0.133f),
                }, 18, 0.12f, 500 + i, stoneUV: true);
                AddPart(candle, "Stub", stub, stone, Vector3.zero);

                // the wax pillar: melted into a crater on top, with drips down the side
                float h = heights[i], r = 0.05f + i % 2 * 0.008f;
                Mesh pillar = Lathe($"Altar_CandleWax{i}", new[]
                {
                    new Vector2(0f, 0f), new Vector2(r * 1.25f, 0f), new Vector2(r * 1.15f, 0.012f), new Vector2(r, 0.03f),
                    new Vector2(r * 0.98f, h * 0.6f), new Vector2(r * 1.02f, h - 0.012f), new Vector2(r * 0.94f, h),
                    new Vector2(r * 0.75f, h - 0.004f), new Vector2(r * 0.35f, h - 0.014f), new Vector2(0f, h - 0.016f),
                }, 20, 0.06f, 600 + i);
                AddPart(candle, "Wax", pillar, wax, new Vector3(0f, 0.13f, 0f));
                for (int k = 0; k < 3; k++)
                {
                    float a = (k * 120f + i * 31f) * Mathf.Deg2Rad, len = h * (0.35f + 0.2f * k);
                    Mesh drip = Lathe($"Altar_CandleDrip{i}_{k}", new[]
                    {
                        new Vector2(0f, -len), new Vector2(0.007f, -len + 0.005f), new Vector2(0.006f, -len * 0.5f),
                        new Vector2(0.008f, 0f), new Vector2(0f, 0.004f),
                    }, 8, 0.1f, 700 + i * 3 + k);
                    var at = new Vector3(Mathf.Cos(a) * r * 0.97f, 0.13f + h - 0.006f, Mathf.Sin(a) * r * 0.97f);
                    AddPart(candle, $"Drip{k}", drip, wax, at, Quaternion.identity, shadows: false);
                }

                // wick
                Mesh wickMesh = Lathe("Altar_Wick", new[]
                {
                    new Vector2(0f, 0f), new Vector2(0.0025f, 0f), new Vector2(0.0022f, 0.018f), new Vector2(0f, 0.022f),
                }, 6, 0f, 800);
                AddPart(candle, "Wick", wickMesh, wick, new Vector3(0f, 0.13f + h - 0.016f, 0f), Quaternion.Euler(8f, 0f, 0f));

                // flame + light, off until the candle is lit
                var flameGo = new GameObject("Flame");
                flameGo.transform.SetParent(candle, false);
                flameGo.transform.localPosition = new Vector3(0f, 0.13f + h + 0.004f, 0f);
                Mesh flameMesh = Lathe("Altar_Flame", new[]
                {
                    new Vector2(0f, 0f), new Vector2(0.007f, 0.004f), new Vector2(0.011f, 0.014f), new Vector2(0.009f, 0.026f),
                    new Vector2(0.004f, 0.04f), new Vector2(0f, 0.05f),
                }, 12, 0f, 801);
                AddPart(flameGo.transform, "FlameMesh", flameMesh, flame, Vector3.zero, Quaternion.identity, shadows: false);
                var lightGo = new GameObject("Light");
                lightGo.transform.SetParent(flameGo.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0.05f, 0f);
                Light light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.66f, 0.32f);
                light.range = 4.5f;
                light.intensity = 1.3f;
                light.shadows = LightShadows.None;
                flameGo.SetActive(false);

                AddBox(candle, "Collider", new Vector3(0f, 0.08f + h * 0.5f, 0f), new Vector3(0.3f, 0.16f + h, 0.3f));
            }
        }

        // =====================================================================
        // Fire pillars (the altar picks a random ring of them each match: StoneAltar.ServerLayoutPillars)
        // =====================================================================

        /// <summary>Particle fire: soft flames rising from a small circle (the bowl's coals) and a few drifting embers.</summary>
        private static void AddFire(Transform parent, Vector3 pos, Material mat)
        {
            var go = new GameObject("Fire");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // the cone shape points along +Z: turn it up
            ParticleSystem flames = go.AddComponent<ParticleSystem>();
            SetUpFlames(flames, mat);

            var embersGo = new GameObject("Embers");
            embersGo.transform.SetParent(go.transform, false);
            ParticleSystem embers = embersGo.AddComponent<ParticleSystem>();
            SetUpEmbers(embers, mat);
        }

        /// <summary>The fire's main flames: soft orange puffs rising from a small circle, shrinking and fading as they go.</summary>
        private static void SetUpFlames(ParticleSystem ps, Material mat)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.72f, 0.32f), new Color(1f, 0.45f, 0.15f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 70;

            var emission = ps.emission;
            emission.rateOverTime = 42f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = 0.14f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.85f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 0.45f),
                        new GradientColorKey(new Color(0.55f, 0.12f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(g);

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.75f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 1.4f;
            noise.scrollSpeed = 0.9f;
            noise.damping = true;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>A few tiny embers drifting up and away from the fire (in world space, so they trail behind if it moves).</summary>
        private static void SetUpEmbers(ParticleSystem ps, Material mat)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.035f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.7f, 0.3f), new Color(1f, 0.4f, 0.1f));
            main.simulationSpace = ParticleSystemSimulationSpace.World; // embers drift off with the air
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 30;

            var emission = ps.emission;
            emission.rateOverTime = 5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.12f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.8f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(g);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.8f;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Additive particle material with a soft, slightly flame-shaped blob.</summary>
        private static Material FireParticleMaterial()
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                // a teardrop: wider at the bottom, narrower towards the top
                float width = Mathf.Lerp(0.85f, 0.45f, (v + 1f) * 0.5f);
                float d = new Vector2(u / width, v * 0.95f).magnitude;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            Texture2D tex = SaveTexture("Altar_FireBlob", size, size, pixels, false, clamp: true);

            string path = $"{MaterialFolder}/Altar_Fire.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null) mat.shader = shader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 1f));
            // transparent, additive (glows over whatever is behind it), no depth writes
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Saves the fire pillar prefabs (a few heights) next to the altar: stone base, shaft and cap, a fire bowl with
        /// glowing coals, particle fire, a flickering light, moss and a collider.
        /// </summary>
        private static void BuildPillarPrefabs(Material stone, Material stoneDark, Material moss)
        {
            Material coal = LitMaterial("Altar_Coal", new Color(0.07f, 0.05f, 0.04f), null, null, 0.05f);
            coal.EnableKeyword("_EMISSION");
            coal.SetColor("_EmissionColor", new Color(1.6f, 0.45f, 0.1f));
            coal.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(coal);
            Material fireMat = FireParticleMaterial();

            float[] heights = { 2.0f, 2.4f, 1.7f };
            for (int v = 0; v < StoneAltar.PillarVariants; v++)
            {
                float h = heights[v];
                int seed = 1200 + v * 17;
                var root = new GameObject($"Altar Pillar {v}");
                try
                {
                    // base block
                    Mesh baseMesh = RoughBox($"Altar_PillarBase{v}", new Vector3(0.74f, 0.26f, 0.74f), new Vector3Int(10, 4, 10), 0.04f, seed,
                        (p, n, face) => p + n * Stone(p, 0.02f, 0.004f, seed), 1.1f);
                    AddPart(root.transform, "Base", baseMesh, stone, new Vector3(0f, 0.13f, 0f));

                    // shaft: a rough ten-sided column, thinner at the top
                    Mesh shaft = Lathe($"Altar_PillarShaft{v}", new[]
                    {
                        new Vector2(0f, 0f), new Vector2(0.27f, 0f), new Vector2(0.26f, h * 0.15f), new Vector2(0.25f, h * 0.5f),
                        new Vector2(0.235f, h * 0.85f), new Vector2(0.23f, h), new Vector2(0f, h),
                    }, 10, 0.07f, seed + 1, stoneUV: true);
                    AddPart(root.transform, "Shaft", shaft, stone, new Vector3(0f, 0.26f, 0f), Quaternion.Euler(0f, v * 13f, 0f));

                    // cap block and the fire bowl on top
                    float capY = 0.26f + h;
                    Mesh cap = RoughBox($"Altar_PillarCap{v}", new Vector3(0.62f, 0.15f, 0.62f), new Vector3Int(8, 3, 8), 0.035f, seed + 2,
                        (p, n, face) => p + n * Stone(p, 0.015f, 0.004f, seed + 2), 1.1f);
                    AddPart(root.transform, "Cap", cap, stone, new Vector3(0f, capY + 0.075f, 0f));
                    float bowlY = capY + 0.15f;
                    Mesh bowl = Lathe($"Altar_PillarBowl{v}", new[]
                    {
                        new Vector2(0f, 0f), new Vector2(0.17f, 0f), new Vector2(0.29f, 0.05f), new Vector2(0.36f, 0.16f),
                        new Vector2(0.37f, 0.19f), new Vector2(0.33f, 0.2f), new Vector2(0.29f, 0.11f), new Vector2(0.15f, 0.075f),
                        new Vector2(0f, 0.07f),
                    }, 18, 0.05f, seed + 3, stoneUV: true);
                    AddPart(root.transform, "Bowl", bowl, stoneDark, new Vector3(0f, bowlY, 0f));

                    // glowing coals in the bowl
                    var rng = new Random(seed);
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k / 6f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.5f, r = k == 0 ? 0f : 0.15f;
                        Mesh lump = MossClump($"Altar_Coal{v}_{k}", 0.07f + (float)rng.NextDouble() * 0.03f, seed + 10 + k);
                        AddPart(root.transform, $"Coal{k}", lump, coal,
                            new Vector3(Mathf.Cos(a) * r, bowlY + 0.07f, Mathf.Sin(a) * r), Quaternion.Euler(0f, k * 61f, 0f), shadows: false);
                    }

                    // the fire: rising flames and a few embers, sitting right in the bowl on the coals
                    AddFire(root.transform, new Vector3(0f, bowlY + 0.09f, 0f), fireMat);

                    // the light it throws
                    var lightGo = new GameObject("FireLight");
                    lightGo.transform.SetParent(root.transform, false);
                    lightGo.transform.localPosition = new Vector3(0f, bowlY + 0.55f, 0f);
                    Light light = lightGo.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.56f, 0.24f);
                    light.range = 10f;
                    light.intensity = 1.7f;
                    light.shadows = LightShadows.None;
                    lightGo.AddComponent<TorchFlicker>();

                    // moss at the foot
                    Mesh mossMesh = MossClump($"Altar_PillarMoss{v}", 0.12f, seed + 30);
                    AddPart(root.transform, "Moss", mossMesh, moss, new Vector3(0.3f, 0.2f, 0.18f), Quaternion.Euler(0f, v * 70f, 0f));

                    // solid
                    AddBox(root.transform, "Collider", new Vector3(0f, (bowlY + 0.2f) * 0.5f, 0f), new Vector3(0.66f, bowlY + 0.2f, 0.66f));

                    PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/Altar Pillar {v}.prefab");
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        // =====================================================================
        // The ring of flat stones
        // =====================================================================

        /// <summary>The ring of flat, half-sunk stones around the altar marking the ritual space (moss on every fourth one).</summary>
        private static void BuildRing(Transform root, Material stone, Material moss)
        {
            var ring = new GameObject("StoneRing").transform;
            ring.SetParent(root, false);
            var rng = new Random(91);
            for (int i = 0; i < RingStones; i++)
            {
                float a = (i + (float)rng.NextDouble() * 0.3f) / RingStones * Mathf.PI * 2f;
                float r = RingRadius + ((float)rng.NextDouble() - 0.5f) * 0.25f;
                var size = new Vector3(0.28f + (float)rng.NextDouble() * 0.22f, 0.07f + (float)rng.NextDouble() * 0.04f,
                    0.2f + (float)rng.NextDouble() * 0.14f);
                int seed = 900 + i;
                Mesh m = RoughBox($"Altar_RingStone{i}", size, new Vector3Int(8, 3, 6), Mathf.Min(size.y * 0.45f, 0.04f), seed,
                    (p, n, face) => p + n * Stone(p * 2f, 0.018f, 0.004f, seed), 1.1f);
                var pos = new Vector3(Mathf.Cos(a) * r, size.y * 0.25f, Mathf.Sin(a) * r); // half sunk into the ground
                var rot = Quaternion.Euler(((float)rng.NextDouble() - 0.5f) * 8f, (float)rng.NextDouble() * 360f,
                    ((float)rng.NextDouble() - 0.5f) * 8f);
                Transform s = AddPart(ring, $"Stone{i}", m, stone, pos, rot);
                if (i % 4 == 1)
                {
                    Mesh mm = MossClump($"Altar_RingMoss{i}", 0.06f, 950 + i);
                    AddPart(s, "Moss", mm, moss, new Vector3(0.05f, size.y * 0.4f, 0f), Quaternion.identity);
                }
            }
        }

        // =====================================================================
        // Mesh builders
        // =====================================================================

        private const int FacePosX = 0, FaceNegX = 1, FacePosY = 2, FaceNegY = 3, FacePosZ = 4, FaceNegZ = 5;

        // (normal axis, sign, u axis, v axis) chosen so cross(u, v) = the outward normal
        private static readonly (int axis, int sign, int u, int v)[] Faces =
        {
            (0, 1, 1, 2), (0, -1, 2, 1), (1, 1, 2, 0), (1, -1, 0, 2), (2, 1, 0, 1), (2, -1, 1, 0),
        };

        /// <summary>
        /// A box with rounded edges, built face by face as grids, then shaped by <paramref name="shape"/>
        /// (called with the rounded position, its normal and the face). Normals are smoothed across the edges.
        /// </summary>
        private static Mesh RoughBox(string name, Vector3 size, Vector3Int seg, float bevel, int seed,
            Func<Vector3, Vector3, int, Vector3> shape, float uvScale)
        {
            Vector3 h = size * 0.5f;
            Vector3 inner = new Vector3(Mathf.Max(0f, h.x - bevel), Mathf.Max(0f, h.y - bevel), Mathf.Max(0f, h.z - bevel));
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var keys = new List<Vector3Int>();
            var tris = new List<int>();

            for (int f = 0; f < 6; f++)
            {
                (int axis, int sign, int ua, int va) = Faces[f];
                int su = seg[ua], sv = seg[va];
                int start = verts.Count;
                for (int j = 0; j <= sv; j++)
                for (int i = 0; i <= su; i++)
                {
                    var p = Vector3.zero;
                    p[axis] = sign * h[axis];
                    p[ua] = Mathf.Lerp(-h[ua], h[ua], i / (float)su);
                    p[va] = Mathf.Lerp(-h[va], h[va], j / (float)sv);
                    keys.Add(new Vector3Int(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f)));

                    // round the box's edges
                    Vector3 q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y),
                        Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 d = p - q;
                    Vector3 n;
                    if (d.sqrMagnitude < 1e-10f) { n = Vector3.zero; n[axis] = sign; }
                    else n = d.normalized;
                    Vector3 rounded = q + n * bevel;

                    verts.Add(shape(rounded, n, f));
                    uvs.Add(new Vector2(p[ua], p[va]) * uvScale);
                }
                for (int j = 0; j < sv; j++)
                for (int i = 0; i < su; i++)
                {
                    int a = start + j * (su + 1) + i, b = a + 1, c = a + su + 1, dd = c + 1;
                    tris.AddRange(new[] { a, b, c, b, dd, c });
                }
            }

            // smooth normals across the face seams: average the triangle normals of every vertex at the same spot
            var sum = new Dictionary<Vector3Int, Vector3>();
            for (int t = 0; t < tris.Count; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                for (int k = 0; k < 3; k++)
                {
                    Vector3Int key = keys[tris[t + k]];
                    sum[key] = sum.TryGetValue(key, out Vector3 s) ? s + n : n;
                }
            }
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++) normals[i] = sum[keys[i]].normalized;

            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>
        /// Spins a profile (x = radius, y = height; first and last points on the axis) around Y,
        /// wobbling the radius with noise so nothing looks machined.
        /// </summary>
        private static Mesh Lathe(string name, Vector2[] profile, int segments, float wobble, int seed, bool stoneUV = false)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int rows = profile.Length;
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float noise = 1f + wobble * Fbm(new Vector3(Mathf.Cos(a) * 2f, profile[j].y * 12f, Mathf.Sin(a) * 2f), 3, seed);
                float r = profile[j].x * noise;
                var p = new Vector3(Mathf.Cos(a) * r, profile[j].y, Mathf.Sin(a) * r);
                verts.Add(p);
                uvs.Add(stoneUV ? new Vector2(a / (Mathf.PI * 2f) * 0.9f, profile[j].y * 1.1f) : new Vector2(i / (float)segments, j / (float)(rows - 1)));
            }
            for (int j = 0; j < rows - 1; j++)
            for (int i = 0; i < segments; i++)
            {
                int i2 = (i + 1) % segments;
                int a = j * segments + i, b = j * segments + i2, c = (j + 1) * segments + i, d = (j + 1) * segments + i2;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>A low, lumpy dome (moss, and reused for the pillars' coals).</summary>
        private static Mesh MossClump(string name, float r, int seed)
        {
            float h = r * 0.45f;
            return Lathe(name, new[]
            {
                new Vector2(0f, 0f), new Vector2(r, 0f), new Vector2(r * 0.97f, h * 0.35f), new Vector2(r * 0.8f, h * 0.7f),
                new Vector2(r * 0.5f, h * 0.95f), new Vector2(0f, h),
            }, 16, 0.45f, seed);
        }

        /// <summary>One static piece of the altar: a child with this mesh and material, casting shadows unless told not to.</summary>
        private static Transform AddPart(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos,
            Quaternion? rot = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                                       StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            return go.transform;
        }

        private static void AddBox(Transform parent, string name, Vector3 centre, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            go.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>Saves a mesh under Meshes by its name, updating the existing asset in place so the prefab keeps its link.</summary>
        private static Mesh SaveMesh(Mesh mesh)
        {
            string path = $"{MeshFolder}/{mesh.name}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // =====================================================================
        // Noise
        // =====================================================================

        /// <summary>3D-ish noise from three Perlin planes, -1..1.</summary>
        private static float Noise3(Vector3 p, int seed)
        {
            float o = seed * 17.137f;
            float xy = Mathf.PerlinNoise(p.x + 31.7f + o, p.y + 12.3f);
            float yz = Mathf.PerlinNoise(p.y + 71.1f, p.z + 5.9f + o);
            float zx = Mathf.PerlinNoise(p.z + 44.4f + o, p.x + 90.2f + o);
            return (xy + yz + zx) / 3f * 2f - 1f;
        }

        /// <summary>Layered noise (big shapes plus finer and finer detail), about -1..1.</summary>
        private static float Fbm(Vector3 p, int octaves, int seed)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise3(p, seed + i) * amp;
                norm += amp;
                amp *= 0.5f;
                p *= 2.03f;
            }
            return sum / norm * 1.6f; // Perlin rarely reaches its extremes: stretch it back to about -1..1
        }

        /// <summary>Tileable 2D fbm (0..1) over [0,1)², for textures.</summary>
        private static float TileFbm(float u, float v, float freq, int octaves, int seed)
        {
            float Sample(float x, float y)
            {
                float s = 0f, a = 1f, n = 0f, f = freq;
                for (int i = 0; i < octaves; i++)
                {
                    s += Mathf.PerlinNoise(x * f + seed * 13.1f + i * 7.7f, y * f + seed * 5.3f) * a;
                    n += a; a *= 0.5f; f *= 2f;
                }
                return s / n;
            }
            // blend four shifted copies so the edges match
            float a00 = Sample(u, v), a10 = Sample(u - 1f, v), a01 = Sample(u, v - 1f), a11 = Sample(u - 1f, v - 1f);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, u), Mathf.Lerp(a01, a11, u), v);
        }

        private static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
        }

        // =====================================================================
        // Textures
        // =====================================================================

        /// <summary>Paints the tiling granite texture (speckles, lichen, hairline cracks) and a normal map from the same height.</summary>
        private static void MakeStoneTextures(out Texture2D albedo, out Texture2D normal)
        {
            const int size = 1024;
            var height = new float[size * size];
            var colors = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float body = TileFbm(u, v, 6f, 5, 3);
                float grain = TileFbm(u, v, 40f, 3, 9);
                float lichen = TileFbm(u, v, 3.5f, 4, 21);
                float ridged = 1f - Mathf.Abs(TileFbm(u, v, 5f, 4, 33) * 2f - 1f); // thin bright lines = cracks
                float crack = Mathf.InverseLerp(0.94f, 0.985f, ridged);
                float speck = Hash(x, y, 7);

                float g = 0.36f + (body - 0.5f) * 0.28f + (grain - 0.5f) * 0.12f;
                var c = new Color(g, g * 1.01f, g * 1.03f);
                if (speck > 0.985f) c = Color.Lerp(c, new Color(0.62f, 0.62f, 0.6f), 0.7f);
                else if (speck < 0.02f) c = Color.Lerp(c, new Color(0.12f, 0.12f, 0.13f), 0.6f);
                float l = Mathf.InverseLerp(0.6f, 0.72f, lichen);
                c = Color.Lerp(c, new Color(0.52f, 0.55f, 0.44f), l * 0.45f);
                c = Color.Lerp(c, new Color(0.1f, 0.1f, 0.11f), crack * 0.75f);
                colors[y * size + x] = c;

                height[y * size + x] = body * 0.6f + grain * 0.35f - crack * 0.5f + (speck > 0.985f ? 0.05f : 0f);
            }
            albedo = SaveTexture("Altar_Stone_Albedo", size, size, colors, false);
            normal = SaveTexture("Altar_Stone_Normal", size, size, HeightToNormal(height, size, size, 4f, true), true);
        }

        /// <summary>
        /// ΔΦΠ chiselled in: dark grooves with chipped edges, old red paint in them and running down below.
        /// Alpha is 0 away from the letters (the sheet is cut out), so only the carving shows over the stone.
        /// </summary>
        private static void MakeCarvingTextures(out Texture2D albedo, out Texture2D normal, out Texture2D glow)
        {
            const int w = 1024, h = 384;
            var colors = new Color32[w * h];
            var glowColors = new Color32[w * h];
            var ember = new Color(1f, 0.2f, 0.14f);
            var height = new float[w * h];
            var drips = MakePaintRuns(w, h);

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // texture rows start at the bottom, so y already counts up the block
                float d = LetterDistance(x, y);
                float stroke = 13f;
                float inside = Mathf.Clamp01(-(d - stroke) / 2.5f + 0.5f); // soft edge around the stroke
                float chip = Mathf.Clamp01(1f - Mathf.Abs(d - stroke - 3f) / 3f) * (Hash(x / 3, y / 3, 61) > 0.45f ? 1f : 0f);
                float paintNoise = TileFbm(x / (float)w, y / (float)h, 9f, 3, 71);
                float run = drips[y * w + x];

                Color c = new Color(0f, 0f, 0f, 0f);
                float hgt = 0f;
                if (inside > 0f)
                {
                    float depth = Mathf.Clamp01((stroke - d) / stroke);
                    float g = Mathf.Lerp(0.3f, 0.16f, depth);
                    c = new Color(g, g, g * 1.04f, 1f);
                    if (paintNoise > 0.42f) c = Color.Lerp(c, Paint * Mathf.Lerp(1f, 0.7f, depth), 0.85f);
                    c.a = inside;
                    hgt = -depth * inside;
                }
                else if (chip > 0f)
                {
                    c = new Color(0.55f, 0.56f, 0.57f, 1f); // freshly chipped, lighter stone at the groove's lip
                    hgt = -0.15f;
                }
                if (run > 0f)
                {
                    Color paint = Paint * Mathf.Lerp(0.75f, 1f, paintNoise);
                    c = c.a > 0f ? Color.Lerp(c, paint, run * 0.8f) : new Color(paint.r, paint.g, paint.b, run);
                    c.a = Mathf.Max(c.a, run);
                    hgt += 0.05f * run;
                }
                colors[y * w + x] = c;
                // glow: strongest deep in the grooves, a faint glow along the paint runs, none on the chipped lip
                float glowAmount = 0f;
                if (inside > 0f) glowAmount = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01((stroke - d) / stroke)) * inside;
                glowAmount = Mathf.Max(glowAmount, run * 0.3f);
                glowColors[y * w + x] = new Color(ember.r * glowAmount, ember.g * glowAmount, ember.b * glowAmount, 1f);
                height[y * w + x] = hgt;
            }
            albedo = SaveTexture("Altar_Carving_Albedo", w, h, colors, false, clamp: true);
            glow = SaveTexture("Altar_Carving_Glow", w, h, glowColors, false, clamp: true);
            normal = SaveTexture("Altar_Carving_Normal", w, h, HeightToNormal(height, w, h, 6f, false), true, clamp: true);
        }

        /// <summary>Distance (pixels) from (x, y) to the centre line of the nearest letter stroke; y counts up.</summary>
        private static float LetterDistance(float x, float y)
        {
            const float top = 330f, bottom = 70f, mid = 200f;
            float best = float.MaxValue;
            // Δ (drawn like the paddle's: a triangle with the left side crossing over at the top)
            float cx = 205f;
            best = Mathf.Min(best, Seg(x, y, cx - 105f, bottom, cx + 105f, bottom));
            best = Mathf.Min(best, Seg(x, y, cx - 105f, bottom, cx + 12f, top));
            best = Mathf.Min(best, Seg(x, y, cx + 105f, bottom, cx - 12f, top));
            // Φ
            cx = 512f;
            best = Mathf.Min(best, Mathf.Abs(new Vector2((x - cx) / 72f, (y - mid) / 78f).magnitude - 1f) * 75f);
            best = Mathf.Min(best, Seg(x, y, cx, bottom - 15f, cx, top + 15f));
            // Π (double top bar, legs leaning a little)
            cx = 820f;
            best = Mathf.Min(best, Seg(x, y, cx - 100f, top, cx + 100f, top));
            best = Mathf.Min(best, Seg(x, y, cx - 80f, top - 32f, cx + 80f, top - 32f));
            best = Mathf.Min(best, Seg(x, y, cx - 50f, top - 32f, cx - 66f, bottom));
            best = Mathf.Min(best, Seg(x, y, cx + 46f, top - 32f, cx + 30f, bottom));
            return best;
        }

        private static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            var p = new Vector2(px, py); var a = new Vector2(ax, ay); var b = new Vector2(bx, by);
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Runs of paint from the bottom of the letters down the stone (0..1 coverage per pixel).</summary>
        private static float[] MakePaintRuns(int w, int h)
        {
            var runs = new float[w * h];
            var rng = new Random(13);
            float[] starts = { 120f, 180f, 250f, 300f, 470f, 512f, 548f, 770f, 790f, 856f, 862f };
            foreach (float sx in starts)
            {
                float x = sx + (float)rng.NextDouble() * 10f;
                float width = 4f + (float)rng.NextDouble() * 5f;
                float length = 40f + (float)rng.NextDouble() * 130f;
                float yStart = 80f; // y counts up; the letters' bottom is at ~70
                for (float t = 0f; t < length; t += 0.5f)
                {
                    float y = yStart - t;
                    if (y < 2f) break;
                    x += ((float)rng.NextDouble() - 0.5f) * 0.6f;
                    float wNow = width * (1f - t / length * 0.6f);
                    bool blob = t > length - wNow * 1.5f;
                    if (blob) wNow *= 1.5f;
                    for (int ox = -(int)wNow; ox <= (int)wNow; ox++)
                    {
                        int px = Mathf.RoundToInt(x + ox), py = Mathf.RoundToInt(y);
                        if (px < 0 || px >= w || py < 0 || py >= h) continue;
                        float cover = Mathf.Clamp01(1f - Mathf.Abs(ox) / (wNow + 0.01f)) * 1.6f;
                        runs[py * w + px] = Mathf.Max(runs[py * w + px], Mathf.Clamp01(cover) * (1f - t / length * 0.35f));
                    }
                }
            }
            return runs;
        }

        /// <summary>Turns a height map into normal map colours; wrap makes the edges tile.</summary>
        private static Color32[] HeightToNormal(float[] height, int w, int h, float strength, bool wrap)
        {
            var result = new Color32[w * h];
            float H(int x, int y)
            {
                if (wrap) { x = (x + w) % w; y = (y + h) % h; }
                else { x = Mathf.Clamp(x, 0, w - 1); y = Mathf.Clamp(y, 0, h - 1); }
                return height[y * w + x];
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (H(x + 1, y) - H(x - 1, y)) * strength;
                float dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                var n = new Vector3(-dx, -dy, 1f).normalized;
                result[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            return result;
        }

        /// <summary>Writes the pixels to a PNG under Textures and sets up its import (normal map or colour, tiling or clamped).</summary>
        private static Texture2D SaveTexture(string name, int w, int h, Color32[] pixels, bool isNormal, bool clamp = false)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            string path = $"{TextureFolder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.alphaIsTransparency = !isNormal && clamp;
            importer.sRGBTexture = !isNormal;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // =====================================================================
        // Materials
        // =====================================================================

        /// <summary>A URP Lit material saved under Materials (made if missing), with an optional texture, normal map and cutout.</summary>
        private static Material LitMaterial(string name, Color color, Texture2D albedo, Texture2D normal, float smoothness,
            bool cutout = false)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetTexture("_BaseMap", albedo);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.SetTexture("_BumpMap", null);
                mat.DisableKeyword("_NORMALMAP");
            }
            if (cutout)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>The candle flames' plain warm unlit material.</summary>
        private static Material FlameMaterial()
        {
            string path = $"{MaterialFolder}/Altar_Flame.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", new Color(1f, 0.78f, 0.38f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =====================================================================
        // The paddle picture (for the slot)
        // =====================================================================

        private class Picture
        {
            public int Width, Height, HandleTop, HandleBottom;
            private Color32[] _pixels;

            /// <summary>
            /// Reads the paddle PNG's pixels from the file and finds the rows the handle is drawn on. Null if it's missing or unreadable.
            /// </summary>
            public static Picture Load(string path)
            {
                if (!File.Exists(path)) return null;
                var tex = new Texture2D(2, 2);
                if (!tex.LoadImage(File.ReadAllBytes(path))) { Object.DestroyImmediate(tex); return null; }
                var p = new Picture { Width = tex.width, Height = tex.height, _pixels = tex.GetPixels32() };
                Object.DestroyImmediate(tex);
                // the rows the handle is drawn on (column 100)
                p.HandleTop = 0;
                while (p.HandleTop < p.Height - 1 && !p.Solid(100, p.HandleTop)) p.HandleTop++;
                p.HandleBottom = p.Height - 1;
                while (p.HandleBottom > p.HandleTop && !p.Solid(100, p.HandleBottom)) p.HandleBottom--;
                return p;
            }

            /// <summary>y counts from the top.</summary>
            public bool Solid(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
                return _pixels[(Height - 1 - y) * Width + x].a > 127;
            }

            /// <summary>The dark red letters.</summary>
            public bool IsLetter(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
                Color32 c = _pixels[(Height - 1 - y) * Width + x];
                return c.a > 127 && c.r > 95 && c.g < 70 && c.b < 80;
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
