using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// The Paddle Tree: where the dead come back. A big old dead birch (like the forest's, only wider) hung with the
    /// paddles of pledges who never made it, with a burned ΔΦΠ plank nailed to it and four iron hooks in the trunk.
    ///
    /// Bring a dead teammate's paddle here (it's in your inventory) and press E: it's hung on a free hook (for good), the candles at the roots
    /// flare up, and a moment later they rise at the foot of the tree at half health. Four hooks = four revives per
    /// map; once every hook holds a paddle, the tree can't bring anyone else back.
    /// Built by Tools > Donka Phi Pisa > Revive > Build Paddle Tree; planted somewhere new each match by PaddleTreeSpawner.
    /// </summary>
    public class PaddleTree : NetworkBehaviour, IInteractable
    {
        [Tooltip("Where a teammate's paddle hangs on the trunk (an iron hook each).")]
        public Transform[] hangSpots = new Transform[0];

        [Tooltip("The centre of the trunk at the ground (local), for distance checks.")]
        public Vector3 trunkBase;

        [Tooltip("The trunk's radius at chest height, in metres.")]
        public float trunkRadius = 0.4f;

        [Tooltip("What hangs on a used hook: the dead player's paddle item (its \"Model\" child).")]
        public GameObject revivePaddlePrefab;

        [Tooltip("Health a revived player comes back with, as a fraction of max.")]
        [Range(0.05f, 1f)] public float reviveHealth = 0.5f;

        [Tooltip("Seconds between hanging the paddle and the player rising (the candles flare meanwhile).")]
        public float reviveDelay = 1.6f;

        /// <summary>Which hooks already hold a paddle (bit i = hook i). Hung paddles stay for the rest of the map.</summary>
        [SyncVar(hook = nameof(OnHooksChanged))] public byte hooksUsed;

        /// <summary>Extra hooks from spare paddles bought in the van's shop (one more revive each). Synced.</summary>
        [SyncVar(hook = nameof(OnExtraHooksChanged))] public byte extraHooks;
        private int _builtHooks = -1; // the hooks the tree was built with (before any extra ones)

        /// <summary>The tree in this map (null if none).</summary>
        public static PaddleTree Current { get; private set; }

        public int HookCount => hangSpots != null ? Mathf.Min(hangSpots.Length, 8) : 0;
        public int FreeHooks { get { int n = 0; for (int i = 0; i < HookCount; i++) if (!IsUsed(i)) n++; return n; } }
        public bool IsUsed(int hook) => (hooksUsed & (1 << hook)) != 0;

        private const float PaddleHalfLength = 0.4f; // the paddle is 0.8 m long, handle at -X, letters facing -Z
        private readonly Dictionary<int, GameObject> _hung = new Dictionary<int, GameObject>();

        private void OnEnable() => Current = this;

        private void OnDisable()
        {
            if (Current == this) Current = null;
        }

        private void Start()
        {
            SettleRoots();
            StartAmbience();
        }

        // =====================================================================
        // Ambience: an unearthly hum close by, and the hung paddles knocking together now and then
        // =====================================================================

        [Header("Sound")]
        [Tooltip("The hum can be heard within this many metres (it's silent further away).")]
        public float humRange = 22f;
        [Tooltip("Seconds between the paddles knocking and the wood creaking (random in this range).")]
        public Vector2 woodEvery = new Vector2(2.5f, 8f);

        private static readonly string[] WoodSounds = { "Tree/TreeWood1", "Tree/TreeWood2", "Tree/TreeCreak" };

        /// <summary>Every game: the hum (Resources/Sounds/Tree/TreeHum) and the paddles knocking now and then.</summary>
        private void StartAmbience()
        {
            DonkaPhiPisa.Sound.SoundBank.Loop("Tree/TreeHum", transform, trunkBase + Vector3.up * 2f, 0.55f, 3f, humRange);
            StartCoroutine(Knocking());
        }

        /// <summary>Every game, forever: every few seconds a paddle knock or a creak from the tree, if the local camera is close enough to hear.</summary>
        private IEnumerator Knocking()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(woodEvery.x, woodEvery.y));
                // only worth playing if someone here could hear it
                Camera ears = Camera.main;
                Vector3 trunk = transform.TransformPoint(trunkBase);
                if (ears == null || Vector3.Distance(ears.transform.position, trunk) > humRange + 8f) continue;

                // from one of the hooks (where the paddles hang), or up in the branches
                Vector3 at = hangSpots.Length > 0 && Random.value < 0.75f && hangSpots[Random.Range(0, hangSpots.Length)] is Transform hook && hook != null
                    ? hook.position + Vector3.down * 0.3f
                    : trunk + Vector3.up * Random.Range(2f, 4f) + Random.insideUnitSphere.Flat() * trunkRadius;
                bool creak = Random.value < 0.3f;
                string clip = creak ? WoodSounds[2] : WoodSounds[Random.Range(0, 2)];
                DonkaPhiPisa.Sound.SoundBank.Play(clip, at, creak ? 0.6f : Random.Range(0.45f, 0.85f), 1.5f, humRange + 5f,
                    pitch: Random.Range(0.85f, 1.15f));
                // sometimes a second knock straight after, like two paddles swinging into each other
                if (!creak && Random.value < 0.35f)
                    DonkaPhiPisa.Sound.SoundBank.Play(WoodSounds[Random.Range(0, 2)], at + Random.insideUnitSphere * 0.3f,
                        Random.Range(0.3f, 0.6f), 1.5f, humRange + 5f, delay: Random.Range(0.15f, 0.4f), pitch: Random.Range(0.9f, 1.2f));
            }
        }

        public override void OnStartClient()
        {
            AddExtraHookSpots();
            ApplyHooks();
        }

        /// <summary>Server: spare paddles from the van add hooks to the tree (up to 8 in all).</summary>
        [Server]
        public void ServerAddHooks(int count)
        {
            if (_builtHooks < 0) _builtHooks = hangSpots.Length;
            extraHooks = (byte)Mathf.Clamp(extraHooks + count, 0, Mathf.Max(0, 8 - _builtHooks));
            AddExtraHookSpots();
            Debug.Log($"[PaddleTree] {extraHooks} extra hook(s) from spare paddles ({HookCount} in all).");
        }

        private void OnExtraHooksChanged(byte before, byte after)
        {
            AddExtraHookSpots();
            ApplyHooks();
        }

        /// <summary>Every game: copies of the tree's own hooks, turned around the trunk to sit between them.</summary>
        private void AddExtraHookSpots()
        {
            if (_builtHooks < 0) _builtHooks = hangSpots.Length;
            int want = Mathf.Min(8, _builtHooks + extraHooks);
            if (_builtHooks == 0 || hangSpots.Length >= want) return;
            var spots = new List<Transform>(hangSpots);
            Vector3 trunk = transform.TransformPoint(trunkBase);
            for (int i = hangSpots.Length; i < want; i++)
            {
                int k = i - _builtHooks;
                Transform source = hangSpots[k % _builtHooks];
                if (source == null) { spots.Add(null); continue; }
                Transform copy = Instantiate(source.gameObject, source.parent).transform;
                copy.name = $"{source.name} (spare {k + 1})";
                foreach (Transform child in copy) if (child.name == "HungPaddle") Destroy(child.gameObject);
                copy.SetPositionAndRotation(source.position, source.rotation);
                copy.RotateAround(trunk, Vector3.up, 360f / (_builtHooks * 2) * (1 + 2 * (k / _builtHooks)));
                copy.position += Vector3.down * 0.25f * (1 + k / _builtHooks);
                spots.Add(copy);
            }
            hangSpots = spots.ToArray();
        }

        // =====================================================================
        // E: hang a paddle
        // =====================================================================

        /// <summary>The E prompt: "Hang X's paddle on the tree" with the dead teammate's name, or that no hooks are left.</summary>
        public string GetPrompt(PlayerInteractor player)
        {
            if (FreeHooks == 0) return "No hooks left on the tree";
            string name = RevivePaddle.CarriedByLocalPlayer != null ? RevivePaddle.CarriedByLocalPlayer.ownerName : null;
            if (name == null && player.TryGetComponent(out PlayerInventory inventory))
            {
                int slot = RevivePaddleItem.SlotWithPaddle(inventory);
                if (slot >= 0) name = RevivePaddleItem.OwnerName(inventory.slots[slot].itemId);
            }
            return $"Hang {name ?? "the"}'s paddle on the tree".Replace("the's", "the");
        }

        // only while you have a dead teammate's paddle (in your inventory, or the old carried kind)
        public bool CanInteract(PlayerInteractor player) =>
            RevivePaddle.CarriedByLocalPlayer != null ||
            (player.TryGetComponent(out PlayerInventory inventory) && RevivePaddleItem.SlotWithPaddle(inventory) >= 0);

        /// <summary>
        /// Server: takes the player's dead teammate's paddle (inventory item or old carried kind), hangs it on the nearest free hook,
        /// flares the candles and revives its owner after <see cref="reviveDelay"/>. Tells the player why if there's no hook or nobody to revive.
        /// </summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            NetworkIdentity who = player.GetComponentInParent<NetworkIdentity>();
            player.TryGetComponent(out PlayerInventory inventory);

            // the paddle: in the inventory (the item), or the old carried kind
            int slot = RevivePaddleItem.SlotWithPaddle(inventory);
            RevivePaddle carried = null;
            if (slot < 0)
                foreach (RevivePaddle p in RevivePaddle.ServerPaddles)
                    if (p != null && p.carrier == who) { carried = p; break; }
            if (slot < 0 && carried == null) return;
            string itemId = slot >= 0 ? inventory.slots[slot].itemId : null;
            string ownerName = slot >= 0 ? RevivePaddleItem.OwnerName(itemId) : carried.ownerName;
            PlayerHealth owner = slot >= 0 ? RevivePaddleItem.OwnerOf(itemId)
                : carried.owner != null ? carried.owner.GetComponentInChildren<PlayerHealth>() : null;

            int hook = FreeHookNearest(player.transform.position);
            if (hook < 0)
            {
                if (inventory != null) inventory.TargetShowMessage("Every hook on the tree holds a paddle. It can't bring anyone else back.");
                return;
            }
            if (owner == null || !owner.isDead)
            {
                if (inventory != null) inventory.TargetShowMessage(owner == null ? $"{ownerName} isn't here any more." : $"{ownerName} isn't dead.");
                return;
            }

            // the paddle stays on the hook for good; its owner rises at the foot of the tree
            if (slot >= 0) { if (!inventory.TryRemoveFromSlot(slot, 1)) return; }
            else NetworkServer.Destroy(carried.gameObject);
            hooksUsed = (byte)(hooksUsed | (1 << hook));
            RpcFlare();
            StartCoroutine(ServerReviveSoon(owner, hook));
            Debug.Log($"[PaddleTree] {ownerName}'s paddle is on hook {hook + 1} ({FreeHooks} hooks left).");
        }

        /// <summary>Server: the empty hook closest to a point, or -1 if every hook holds a paddle.</summary>
        [Server]
        private int FreeHookNearest(Vector3 from)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < HookCount; i++)
            {
                if (IsUsed(i) || hangSpots[i] == null) continue;
                float d = Vector3.Distance(hangSpots[i].position, from);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        /// <summary>Server: after a short wait, brings the player back on the ground below the hook, facing away from the tree.</summary>
        [Server]
        private IEnumerator ServerReviveSoon(PlayerHealth owner, int hook)
        {
            yield return new WaitForSeconds(reviveDelay);
            if (owner == null || !owner.isDead) yield break;
            // on the ground a step out from the trunk, under the hook, facing away from the tree
            Vector3 trunk = transform.TransformPoint(trunkBase);
            Vector3 dir = hangSpots[hook] != null ? hangSpots[hook].position - trunk : transform.forward;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
            Vector3 at = trunk + dir * (trunkRadius + 1.4f);
            float ground = GroundHeight(at);
            at.y = (float.IsNaN(ground) ? trunk.y : ground) + 0.1f;
            owner.ServerRevive(at, Quaternion.LookRotation(dir), reviveHealth);
        }

        // =====================================================================
        // Every game: the hung paddles, and the candles flaring
        // =====================================================================

        private void OnHooksChanged(byte before, byte after) => ApplyHooks();

        /// <summary>Every game: hangs a copy of the paddle model (no lights or colliders) on each used hook that doesn't show one yet.</summary>
        private void ApplyHooks()
        {
            for (int i = 0; i < HookCount; i++)
            {
                if (!IsUsed(i) || _hung.ContainsKey(i) || hangSpots[i] == null) continue;
                Transform model = revivePaddlePrefab != null ? revivePaddlePrefab.transform.Find("Model") : null;
                if (model == null) continue;
                GameObject hung = Instantiate(model.gameObject, hangSpots[i], false);
                hung.name = "HungPaddle";
                // hanging from its handle on the hook, blade down, letters facing out from the trunk
                hung.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(0f, 0f, -90f);
                hung.transform.localPosition = new Vector3(0f, -PaddleHalfLength + 0.02f, 0.03f);
                foreach (Light l in hung.GetComponentsInChildren<Light>()) Destroy(l);
                hung.transform.localScale = model.localScale;
                foreach (Collider c in hung.GetComponentsInChildren<Collider>()) Destroy(c);
                _hung[i] = hung;
            }
        }

        [ClientRpc]
        private void RpcFlare() => StartCoroutine(Flare());

        /// <summary>The candles at the roots flare up bright for a moment, then die back down.</summary>
        private IEnumerator Flare()
        {
            Transform roots = transform.Find("Roots");
            var flames = roots != null ? roots.GetComponentsInChildren<CandleFlame>() : new CandleFlame[0];
            bool calm = DonkaPhiPisa.UI.GameSettings.ReduceFlashing;
            var go = new GameObject("FlareLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = trunkBase + Vector3.up * 0.5f;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.25f);
            light.range = 8f;
            light.shadows = LightShadows.None;
            const float time = 2.6f;
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                float k = t < 0.25f ? t / 0.25f : 1f - (t - 0.25f) / (time - 0.25f); // up fast, down slow
                light.intensity = (calm ? 1.2f : 3.5f) * k;
                foreach (CandleFlame f in flames) if (f != null) f.boost = 1f + (calm ? 1f : 2.5f) * k;
                yield return null;
            }
            foreach (CandleFlame f in flames) if (f != null) f.boost = 1f;
            Destroy(go);
        }

        // =====================================================================
        // Ground
        // =====================================================================

        /// <summary>
        /// Every game: sets the stones, candle stubs and wax around the roots on the ground under each of them, so they
        /// don't float or sink on uneven ground (the tree itself is planted by the server).
        /// </summary>
        private void SettleRoots()
        {
            Transform roots = transform.Find("Roots");
            if (roots == null) return;
            foreach (Transform part in roots)
            {
                Vector3 local = part.localPosition;
                float ground = GroundHeight(part.position);
                if (float.IsNaN(ground)) continue;
                // keep its height above the ground as built (built on flat ground at y = 0)
                Vector3 world = part.position;
                world.y = ground + local.y * transform.lossyScale.y;
                part.position = world;
            }
        }

        /// <summary>The terrain's height under a point, or NaN if there's no terrain there.</summary>
        public static float GroundHeight(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            return float.NaN;
        }
    }
}
