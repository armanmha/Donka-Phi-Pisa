using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// Sets out the brothers' goods in the shop behind the van's back doors (every game builds its own): a copy of each
    /// item's own model on its "ShopSlot:item_id" spot (made by the van builder), a price tag in front of it, and the
    /// shop's sign. Each item can be bought with E (VanShopItem). PledgeVan adds this to its "Shop" when it wakes up.
    /// </summary>
    public class VanShopShelves : MonoBehaviour
    {
        private const string SlotPrefix = "ShopSlot:";
        private static Material _paper;

        // where each of the goods goes, in the van's own space: the front of the counter, the shelf, the pegs on the wall
        private const float CounterY = 0.95f, CounterZ = -2.55f, ShelfY = 1.42f, ShelfZ = -2.40f, PegY = 1.78f, PegZ = -2.32f,
            WallZ = -2.27f; // the back wall's face, for things hung on it
        private static readonly System.Collections.Generic.Dictionary<string, Vector3> Layout =
            new System.Collections.Generic.Dictionary<string, Vector3>
            {
                { "battery", new Vector3(-0.30f, CounterY, CounterZ) },
                { JunkCatalog.PaddleTapeId, new Vector3(-0.02f, CounterY, CounterZ) },
                { "energy_drink", new Vector3(0.26f, CounterY, CounterZ) },
                { "tp_roll", new Vector3(0.55f, CounterY, CounterZ) },
                { JunkCatalog.BetterFlashlightId, new Vector3(-0.5f, ShelfY, ShelfZ) },
                { JunkCatalog.WalkieTalkieId, new Vector3(-0.05f, ShelfY, ShelfZ) },
                { JunkCatalog.FireworkId, new Vector3(0.45f, ShelfY + 0.17f, WallZ) }, // hung on the wall above the shelf
                { JunkCatalog.FoundersPaddleId, new Vector3(0f, PegY, PegZ) },
            };

        private readonly System.Collections.Generic.Dictionary<string, GameObject> _goods =
            new System.Collections.Generic.Dictionary<string, GameObject>();

        // the Camp only: lost paddles hang in a row on the front of the counter, one per dead teammate whose paddle
        // nobody carried out (up to 3: everyone else on a team of 4), their name on the tag. Pick who comes back.
        private const int LostSlots = 3;
        private const float LostY = 0.8f, LostZ = -2.85f, LostGap = 0.5f, LostLength = 0.42f; // the cabinet's front, above the door sill
        private readonly GameObject[] _lostSlot = new GameObject[LostSlots];
        private readonly VanShopItem[] _lostItem = new VanShopItem[LostSlots];
        private readonly TextMeshPro[] _lostTag = new TextMeshPro[LostSlots];
        private float _nextLostRefresh;
        private const string EmptyHook = "Lost paddles\n<b>(empty)</b>";

        /// <summary>Gone from the shelf once it's sold out for the run (the Founder's Paddle: there's only one). In the Camp, the lost paddles.</summary>
        private void Update()
        {
            if (_lostSlot[0] != null && Time.unscaledTime >= _nextLostRefresh) RefreshLostPaddles();
            if (VanShop.SoldOut.Count == 0) return;
            foreach (string id in VanShop.SoldOut)
                if (_goods.TryGetValue(id, out GameObject go) && go != null && go.activeSelf) go.SetActive(false);
        }

        /// <summary>Hides the van builder's old slots, sets out each shop item at its spot in the layout, and puts up the shop's sign.</summary>
        private void Start()
        {
            // the van builder's own spots from the first version of the shop aren't used any more
            foreach (Transform old in transform)
                if (old.name.StartsWith(SlotPrefix)) old.gameObject.SetActive(false);
            foreach (ShopEntry entry in JunkCatalog.Shop)
            {
                if (entry.kind == ShopKind.LostPaddle)
                {
                    if (VanShop.InCamp) SetOutLostPaddles(entry);
                    continue;
                }
                if (!Layout.TryGetValue(entry.itemId, out Vector3 at)) continue;
                if (entry.campOnly && !VanShop.InCamp) continue; // the Camp's extra goods
                var slot = new GameObject("Goods:" + entry.itemId).transform;
                slot.SetParent(transform, false);
                slot.localPosition = at;
                SetOut(slot, entry);
                _goods[entry.itemId] = slot.gameObject;
            }
            Transform sign = transform.Find("ShopSign");
            if (sign != null)
            {
                Transform holder = Unstretched(sign);
                Card(holder, new Vector3(0f, 0f, 0f), new Vector2(1.1f, 0.16f), new Color(0.1f, 0.07f, 0.05f));
                Label(holder, "PLEDGE COMMISSARY", new Vector3(0f, 0f, -0.002f), new Vector2(1.02f, 0.13f), MenuStyle.Bone, title: true);
            }
        }

        /// <summary>The Camp: three hooks on the front of the counter for lost paddles (shown when someone's paddle is lost).</summary>
        private void SetOutLostPaddles(ShopEntry entry)
        {
            for (int i = 0; i < LostSlots; i++)
            {
                var slot = new GameObject($"Goods:{entry.itemId}:{i + 1}").transform;
                slot.SetParent(transform, false);
                slot.localPosition = new Vector3((i - 1) * LostGap, LostY, LostZ);
                (_lostItem[i], _lostTag[i]) = SetOut(slot, entry, lost: true);
                _lostSlot[i] = slot.gameObject;
                _lostItem[i].gameObject.SetActive(false); // an empty hook until someone's paddle is lost
            }
            RefreshLostPaddles();
        }

        /// <summary>Every game, a few times a second: one hook per dead teammate whose paddle is lost (in join order), with their name.</summary>
        private void RefreshLostPaddles()
        {
            _nextLostRefresh = Time.unscaledTime + 0.25f;
            var lost = new System.Collections.Generic.List<DonkaPhiPisa.Health.PlayerHealth>();
            foreach (DonkaPhiPisa.Health.PlayerHealth p in FindObjectsByType<DonkaPhiPisa.Health.PlayerHealth>(FindObjectsSortMode.None))
                if (p != null && p.isDead && p.paddleLost) lost.Add(p);
            lost.Sort((a, b) => a.netId.CompareTo(b.netId));
            for (int i = 0; i < LostSlots; i++)
            {
                DonkaPhiPisa.Health.PlayerHealth who = i < lost.Count ? lost[i] : null;
                // the hooks and tag always show; the paddle (and buying it) only when someone's is lost
                GameObject paddle = _lostItem[i].gameObject;
                if (paddle.activeSelf != (who != null)) paddle.SetActive(who != null);
                _lostItem[i].forPlayer = who;
                if (who == null)
                {
                    if (_lostTag[i].text != EmptyHook) _lostTag[i].text = EmptyHook;
                    continue;
                }
                string name = DonkaPhiPisa.Networking.PlayerRoster.NameOf(who.GetComponentInParent<Mirror.NetworkIdentity>());
                string text = $"{name}'s Paddle\n<b>{_lostItem[i].entry.price} rep</b>";
                if (_lostTag[i].text != text) _lostTag[i].text = text;
            }
        }

        /// <summary>
        /// A child that undoes the van's sideways stretch (the van is built narrow and widened), so the goods keep their
        /// own shape.
        /// </summary>
        private static Transform Unstretched(Transform parent)
        {
            var go = new GameObject("Unstretched");
            go.transform.SetParent(parent, false);
            Vector3 s = parent.lossyScale;
            go.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, s.x), 1f / Mathf.Max(0.01f, s.y), 1f / Mathf.Max(0.01f, s.z));
            return go.transform;
        }

        /// <summary>
        /// Puts one item on display at <paramref name="slot"/>: a looks-only copy of its model (or a plain box), sized to fit,
        /// stood on the shelf, hung on the pegs or the wall hooks, with an E trigger to buy it and a price tag in front.
        /// </summary>
        private static (VanShopItem, TextMeshPro) SetOut(Transform slot, ShopEntry entry, bool lost = false)
        {
            // hangs on the pegs: the Founder's Paddle (the revive paddle's look, if it hasn't been built yet)
            bool paddle = entry.itemId == JunkCatalog.FoundersPaddleId;
            // hangs sideways on two hooks on the wall, like a gun on a rack: the firework launcher
            // (and the lost paddle, on the other side of the shelf)
            bool hung = entry.itemId == JunkCatalog.FireworkId || lost;
            ItemData item = ItemDatabase.Find(entry.looksLike ?? entry.itemId);
            if (item == null && paddle) item = ItemDatabase.Find(DonkaPhiPisa.Revive.RevivePaddleItem.BaseId);
            Transform holder = Unstretched(slot);
            var display = new GameObject(entry.name).transform;
            display.SetParent(holder, false);

            // a copy of the item's own look: just its meshes, nothing that acts like a real item
            Bounds b = default;
            bool any = false;
            if (item != null && item.worldPrefab != null)
            {
                Transform root = item.worldPrefab.transform;
                foreach (MeshFilter mf in item.worldPrefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || !mf.TryGetComponent(out MeshRenderer mr)) continue;
                    Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    var part = new GameObject(mf.name);
                    part.transform.SetParent(display, false);
                    part.transform.localPosition = m.GetColumn(3);
                    part.transform.localRotation = m.rotation;
                    part.transform.localScale = m.lossyScale;
                    part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var r = part.AddComponent<MeshRenderer>();
                    r.sharedMaterials = mr.sharedMaterials;
                    Bounds pb = TransformBounds(m, mf.sharedMesh.bounds);
                    if (!any) { b = pb; any = true; } else b.Encapsulate(pb);
                }
            }
            if (!any)
            {
                // no model: a plain box so there's still something to buy
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(box.GetComponent<Collider>());
                box.transform.SetParent(display, false);
                box.transform.localScale = new Vector3(0.12f, 0.12f, 0.12f);
                b = new Bounds(Vector3.zero, box.transform.localScale);
            }

            // hung things turn so their long side runs along the wall (you see them side-on)
            Quaternion turn = Quaternion.identity;
            if (hung)
            {
                if (b.size.z >= b.size.x && b.size.z >= b.size.y) turn = Quaternion.Euler(0f, 90f, 0f);
                else if (b.size.y >= b.size.x) turn = Quaternion.Euler(0f, 0f, 90f);
                display.localRotation = turn;
            }
            Bounds seen = hung ? TransformBounds(Matrix4x4.Rotate(turn), b) : b; // its size as it hangs

            // sized to fit its spot: small things as they are, the rope and the paddle no bigger than the shelf allows
            float limit = paddle ? 0.85f : lost ? LostLength : hung ? 0.55f : 0.3f;
            float biggest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            float scale = biggest > limit ? limit / biggest : 1f;
            display.localScale = Vector3.one * scale;
            // stood on the spot (the paddle hangs centred on its pegs, letters out; the launcher centred on its hooks)
            Vector3 centre = b.center * scale;
            display.localPosition = paddle ? -centre
                : hung ? -(turn * centre) + new Vector3(0f, 0f, -(seen.size.z * scale * 0.5f + 0.01f)) // its back just off the wall
                : new Vector3(-centre.x, -b.min.y * scale + 0.002f, -centre.z);
            if (hung) Hooks(holder, seen.size * scale);

            // look at it and press E to buy it
            var col = display.gameObject.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = b.center;
            col.size = Vector3.Max(b.size, Vector3.one * (0.14f / Mathf.Max(0.01f, scale)));
            VanShopItem buy = display.gameObject.AddComponent<VanShopItem>();
            buy.entry = entry;

            // the price tag, propped in front
            Vector3 tagAt = paddle ? new Vector3(0f, -b.size.y * scale * 0.5f - 0.06f, -0.02f)
                : lost ? new Vector3(0f, -0.12f, -0.012f) // pinned to the counter's front, under the paddle
                : hung ? new Vector3(0f, -0.17f + 0.035f, ShelfZ - 0.11f - WallZ) // propped on the shelf below it
                : new Vector3(0f, 0.035f, -0.11f);
            Card(holder, tagAt, new Vector2(0.15f, 0.07f), new Color(0.86f, 0.82f, 0.7f));
            TextMeshPro tag = Label(holder, $"{entry.name}\n<b>{entry.price} rep</b>", tagAt + new Vector3(0f, 0f, -0.002f), new Vector2(0.14f, 0.062f),
                new Color(0.14f, 0.1f, 0.08f), title: false);
            return (buy, tag);
        }

        /// <summary>Two dark hooks sticking out of the wall, under each end of something hung there (size: as it hangs).</summary>
        private static void Hooks(Transform holder, Vector3 size)
        {
            float reach = size.z + 0.03f; // from the wall to just past its front
            foreach (int side in new[] { -1, 1 })
            {
                GameObject hook = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hook.name = "Hook";
                Destroy(hook.GetComponent<Collider>());
                hook.transform.SetParent(holder, false);
                hook.transform.localPosition = new Vector3(side * size.x * 0.3f, -size.y * 0.5f - 0.01f, -reach * 0.5f);
                hook.transform.localScale = new Vector3(0.02f, 0.02f, reach);
                Paint(hook.GetComponent<Renderer>(), new Color(0.08f, 0.08f, 0.08f));
            }
        }

        /// <summary>The box around <paramref name="local"/> once moved by <paramref name="m"/> (all eight corners).</summary>
        private static Bounds TransformBounds(Matrix4x4 m, Bounds local)
        {
            var b = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                b.Encapsulate(m.MultiplyPoint3x4(c));
            }
            return b;
        }

        /// <summary>A flat card facing out of the back of the van (toward -Z).</summary>
        private static void Card(Transform parent, Vector3 at, Vector2 size, Color colour)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Card";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = at;
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            Renderer r = quad.GetComponent<Renderer>();
            Paint(r, colour);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A plain matte colour (one shared material, coloured per object).</summary>
        private static void Paint(Renderer r, Color colour)
        {
            if (_paper == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _paper = new Material(lit);
                _paper.SetFloat("_Smoothness", 0.05f);
            }
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", colour);
            block.SetColor("_Color", colour);
            r.sharedMaterial = _paper;
            r.SetPropertyBlock(block);
        }

        /// <summary>Centred text that shrinks to fit <paramref name="size"/>, in the menu's title or body font.</summary>
        private static TextMeshPro Label(Transform parent, string text, Vector3 at, Vector2 size, Color colour, bool title)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            ((RectTransform)go.transform).sizeDelta = size;
            var tmp = go.AddComponent<TextMeshPro>();
            MenuStyle style = MenuStyle.Instance;
            TMP_FontAsset font = style != null ? (title ? style.titleFont : style.textFont) : null;
            if (font != null) tmp.font = font;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.02f;
            tmp.fontSizeMax = 1.2f;
            tmp.color = colour;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.text = text;
            return tmp;
        }
    }
}
