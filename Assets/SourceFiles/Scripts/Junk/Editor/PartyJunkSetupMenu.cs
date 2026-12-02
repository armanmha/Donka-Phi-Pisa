using System;
using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DonkaPhiPisa.Junk.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Party Junk > Build Party Junk. Makes the party junk the brothers left all over the forest
    /// (design: "Party Junk, Rep &amp; the Van Shop"): a beer can, a red cup, an energy drink, a Gatorade, someone's wallet,
    /// a lost frat jacket, a disposable camera and a trophy. Each gets an item (Resources/Items) and a world prefab with
    /// real physics (Prefabs/Items/Junk), with a simple model built from shapes, like the cooler and the van.
    /// JunkSpawner scatters them at runtime and registers them with the network itself: nothing to add to a scene.
    /// Safe to run again: it rebuilds the models and keeps the items' ids.
    /// </summary>
    public static class PartyJunkSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Party Junk/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items/Junk";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items/Junk";

        private class Spec
        {
            public string id, name, description;
            public float weight = 0.4f;
            public int maxStack = 1;
            public Action<Transform> build;
            public Action<ItemData> configure;
            public bool clatters, firework;
        }

        /// <summary>
        /// Builds (or rebuilds) every party junk item and its prefab, then upgrades the older items' models and the firework visuals.
        /// </summary>
        [MenuItem(Menu + "Build Party Junk", priority = 0)]
        public static void Build()
        {
            EnsureFolder(ItemsFolder);
            EnsureFolder(PrefabFolder);
            EnsureFolder(MaterialsFolder);
            var built = new List<string>();
            foreach (Spec spec in Specs())
            {
                BuildOne(spec);
                built.Add(spec.name);
            }
            ItemModels.UpgradeExistingItems(); // the battery, flashlight, TP, basketball, flare, key and donkey juice too
            ItemModels.BuildFireworkVisuals(); // the launcher's rocket and bursts
            AssetDatabase.SaveAssets();
            Debug.Log($"[Junk] Built {built.Count} party junk items: {string.Join(", ", built)}. They spawn on the forest maps by themselves.");
        }

        // ---------------- testing (Play mode, as host) ----------------

        // ---------------- the van shop on or off ----------------

        private const string ShopToggle = Menu + "Van Shop";
        private const string ShopPref = "DonkaPhiPisa.VanShopEnabled";

        /// <summary>
        /// Checked: the van opens its shop at every drop-off. Unchecked: the van only (the team gets out and it drives
        /// off, back doors shut). Remembered in this editor; applies from the next drop-off. Builds always have the shop.
        /// </summary>
        [MenuItem(ShopToggle, priority = 30)]
        public static void ToggleShop()
        {
            bool on = !EditorPrefs.GetBool(ShopPref, true);
            EditorPrefs.SetBool(ShopPref, on);
            DonkaPhiPisa.Props.PledgeVan.ShopEnabled = on;
            Debug.Log(on ? "[Junk] The van shop is on: it opens at every drop-off." : "[Junk] The van shop is off: the van only (no shop at the drop-off).");
        }

        [MenuItem(ShopToggle, true)]
        private static bool ToggleShopCheck()
        {
            UnityEditor.Menu.SetChecked(ShopToggle, EditorPrefs.GetBool(ShopPref, true));
            return true;
        }

        [InitializeOnLoadMethod]
        private static void ApplyShopToggle() => DonkaPhiPisa.Props.PledgeVan.ShopEnabled = EditorPrefs.GetBool(ShopPref, true);

        /// <summary>
        /// Play mode, hosting: opens the van's shop right away and puts your player a few metres behind the van, facing its back doors.
        /// </summary>
        [MenuItem(Menu + "Play Mode: Open The Van Shop And Take Me There", priority = 40)]
        public static void OpenShop()
        {
            if (!HostingInPlayMode("[Junk]")) return;
            DonkaPhiPisa.Props.PledgeVan van = Object.FindAnyObjectByType<DonkaPhiPisa.Props.PledgeVan>();
            if (van == null) { Debug.LogWarning("[Junk] No Pledge Van on this map (forest maps only, once it's parked)."); return; }
            if (van.backDoorLeft == null) Debug.LogWarning("[Junk] This van has no back doors yet: run Tools > Donka Phi Pisa > Props > Build Pledge Van (outside Play mode).");
            // the shop normally opens once everyone's out of the van at the start; this skips straight to it
            van.ServerDebugOpenShop();
            // stand a couple of metres behind it, facing the back doors
            Mirror.NetworkIdentity me = Mirror.NetworkClient.localPlayer;
            Transform body = me != null && me.GetComponentInChildren<CharacterController>() is CharacterController cc ? cc.transform : null;
            if (body == null) return;
            Vector3 behind = van.transform.TransformPoint(new Vector3(0f, 0f, -5.2f));
            if (Physics.Raycast(behind + Vector3.up * 20f, Vector3.down, out RaycastHit ground, 40f, ~0, QueryTriggerInteraction.Ignore)) behind = ground.point;
            CharacterController controller = body.GetComponent<CharacterController>();
            controller.enabled = false;
            body.position = behind + Vector3.up * 0.1f;
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(van.transform.position - behind, Vector3.up));
            controller.enabled = true;
        }

        [MenuItem(Menu + "Play Mode: Give The Team 100 Rep", priority = 42)]
        public static void GiveRep()
        {
            if (!HostingInPlayMode("[Junk]")) return;
            TeamRep.ServerAddRep(100);
            Debug.Log($"[Junk] The team has {TeamRep.ServerRep} rep.");
        }

        /// <summary>Play mode, hosting: puts everything on this map's wanted list into your inventory (as much as fits).</summary>
        [MenuItem(Menu + "Play Mode: Give Me The Wanted List", priority = 41)]
        public static void GiveWanted()
        {
            if (!HostingInPlayMode("[Junk]")) return;
            Mirror.NetworkIdentity me = Mirror.NetworkClient.localPlayer;
            PlayerInventory inventory = me != null ? me.GetComponentInChildren<PlayerInventory>() : null;
            if (inventory == null) { Debug.LogWarning("[Junk] No local player yet."); return; }
            if (TeamRep.ServerWanted.Count == 0) { Debug.LogWarning("[Junk] No wanted list on this map (forest maps only, once the junk has spawned)."); return; }
            var given = new List<string>();
            foreach (WantedEntry w in TeamRep.ServerWanted)
            {
                ItemData item = ItemDatabase.Get(w.itemId);
                if (item == null) continue;
                int left = inventory.TryAdd(item, w.count);
                if (left < w.count) given.Add($"{item.displayName} x{w.count - left}");
                if (left > 0) Debug.LogWarning($"[Junk] No room for {left} {item.displayName}.");
            }
            Debug.Log($"[Junk] Gave you: {string.Join(", ", given)}.");
        }

        private static bool HostingInPlayMode(string tag)
        {
            if (Application.isPlaying && Mirror.NetworkServer.active) return true;
            Debug.LogWarning($"{tag} Enter Play mode and host a game first.");
            return false;
        }

        /// <summary>Every item this menu builds: the party junk, then the van shop's own goods, with their weights, models and settings.</summary>
        private static IEnumerable<Spec> Specs()
        {
            yield return new Spec
            {
                id = "beer_can", name = "Beer Can", weight = 0.37f, clatters = true,
                build = BeerCan,
                configure = i =>
                {
                    i.throwable = true;
                    i.throwVerb = "Throw";
                    i.minThrowSpeed = 4f;
                    i.maxThrowSpeed = 12f;
                    i.chargeTime = 0.7f;
                    i.throwArc = 0.2f;
                    i.throwSpin = 6f;
                    i.showLandingMarker = true;
                },
            };
            yield return new Spec { id = "red_cup", name = "Red Cup", weight = 0.02f, maxStack = 5, build = RedCup };
            yield return new Spec
            {
                id = "energy_drink", name = "Energy Drink", weight = 0.5f, build = EnergyDrink,
                configure = i => Drink(i, "Wired. You could run forever (for a bit)."),
            };
            yield return new Spec
            {
                id = "gatorade", name = "Gatorade", weight = 0.6f, build = Gatorade,
                configure = i => Drink(i, "Electrolytes. Your paddle feels a little better."),
            };
            yield return new Spec { id = "someones_wallet", name = "Someone's Wallet", weight = 0.15f, build = Wallet };
            yield return new Spec { id = "frat_jacket", name = "Lost Frat Jacket", weight = 0.9f, build = Jacket };
            yield return new Spec { id = "disposable_camera", name = "Disposable Camera", weight = 0.2f, build = CameraModel };
            yield return new Spec { id = "trophy", name = "Trophy", weight = 2.5f, build = Trophy };

            // the van shop's own goods (Paolo's "Van Shop Items": the ones that weren't in the game yet)
            yield return new Spec
            {
                id = JunkCatalog.PaddleTapeId, name = "Paddle Tape", weight = 0.3f, build = PaddleTape,
                description = "Duct tape. Wrap your paddle up and it'll hold together a bit longer (heals some health).",
                configure = i => { Drink(i, "Taped up. Good as new. Nearly."); i.consumeVerb = "Patch"; i.consumeTime = 2f; },
            };
            yield return new Spec
            {
                id = JunkCatalog.WalkieTalkieId, name = "Walkie-Talkie", weight = 0.35f, build = WalkieTalkie,
                description = "Keep it on you: whoever has the other one hears you anywhere on the map, and you hear them.",
            };
            yield return new Spec
            {
                id = JunkCatalog.FireworkId, name = "Firework", weight = 2.5f, build = Firework, maxStack = 20,
                description = "A rocket launcher loaded with fireworks. Left-click fires one where you're looking (right-click to aim): " +
                              "a loud, bright burst that sends the Wendigo running and dazes any frat brother it hits. Each one in the stack is a shot.",
                configure = i => { i.displayName = "Firework Launcher"; i.throwable = false; },
            };
            yield return new Spec
            {
                id = JunkCatalog.FoundersPaddleId, name = "Founder's Paddle", weight = 1.2f, build = FoundersPaddle,
                description = "The original paddle, from the frat's founding. Slam it down and every dead pledge rises. One use.",
                configure = i => { Drink(i, ""); i.consumeVerb = "Slam"; i.consumeTime = 2f; },
            };
        }

        /// <summary>Makes the item something you use up (drink by default), with no intoxication, showing <paramref name="message"/>.</summary>
        private static void Drink(ItemData i, string message)
        {
            i.consumable = true;
            i.consumeVerb = "Drink";
            i.consumeTime = 1.2f;
            i.intoxication = 0f;
            i.effectDuration = 0f;
            i.consumeMessage = message;
        }

        // =====================================================================
        // Item + prefab
        // =====================================================================

        /// <summary>
        /// Creates or updates one item asset and rebuilds its dropped prefab from scratch: the pack model (or the shapes),
        /// a physics box and a bigger grab trigger, Rigidbody, WorldItem, and the clatter/fuse scripts if it needs them.
        /// </summary>
        private static void BuildOne(Spec spec)
        {
            string assetPath = $"{ItemsFolder}/{spec.name}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = spec.id;
                AssetDatabase.CreateAsset(item, assetPath);
            }
            item.itemId = spec.id;
            item.displayName = spec.name;
            item.maxStack = spec.maxStack;
            item.weight = spec.weight;
            JunkCatalog.TryGet(spec.id, out JunkInfo info);
            item.description = spec.description ??
                $"Party junk. Worth {info.rep} rep to the brothers ({info.listRep} if it's on their list) if it's in the van when it leaves.";
            spec.configure?.Invoke(item);

            string prefabPath = $"{PrefabFolder}/{spec.name}_Dropped.prefab";
            var root = new GameObject(spec.name);
            var model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            // a real model from an Asset Store pack if it has one (ItemModels), otherwise its made-from-shapes look
            if (!ItemModels.TryBuild(spec.id, model.transform)) spec.build(model.transform);

            // shapes only for looks: one box around the whole thing for physics, and a bigger trigger to aim E at
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            Bounds b = ModelBounds(model.transform);
            var box = root.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = b.size;
            var grab = root.AddComponent<BoxCollider>();
            grab.isTrigger = true;
            grab.center = b.center;
            grab.size = Vector3.Max(b.size * 1.5f, Vector3.one * 0.14f);

            root.AddComponent<Rigidbody>();
            WorldItem worldItem = root.AddComponent<WorldItem>(); // also adds NetworkIdentity
            worldItem.item = item;
            worldItem.amount = 1;
            if (spec.clatters) root.AddComponent<ClatterOnLanding>();
            if (spec.firework) root.AddComponent<FireworkFuse>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(prefabPath, null);

            item.worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) ?? prefab;
            EditorUtility.SetDirty(item);
        }

        /// <summary>The box around everything drawn under <paramref name="model"/> (a small default box if nothing is).</summary>
        private static Bounds ModelBounds(Transform model)
        {
            Renderer[] rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(Vector3.up * 0.05f, Vector3.one * 0.1f);
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return b; // the root sits at the world origin, unrotated, so world = local
        }

        // =====================================================================
        // Models (metres; the root is at the bottom, so it sits on whatever it's placed on)
        // =====================================================================

        private static void BeerCan(Transform m)
        {
            Color silver = new Color(0.72f, 0.74f, 0.77f), blue = new Color(0.12f, 0.24f, 0.62f), red = new Color(0.7f, 0.1f, 0.1f);
            const float d = 0.066f, h = 0.122f;
            Cylinder(m, "Body", d, h, 0f, Mat("Can_Silver", silver, 0.75f, 0.8f));
            Cylinder(m, "Label", d * 1.01f, h * 0.55f, h * 0.2f, Mat("Can_Blue", blue, 0.6f, 0.3f));
            Cylinder(m, "Stripe", d * 1.02f, h * 0.08f, h * 0.45f, Mat("Can_Red", red, 0.6f, 0.3f));
            Cylinder(m, "Lid", d * 0.86f, 0.004f, h, Mat("Can_Silver", silver, 0.75f, 0.8f));
        }

        private static void RedCup(Transform m)
        {
            Color red = new Color(0.75f, 0.08f, 0.07f), white = new Color(0.9f, 0.88f, 0.84f), inside = new Color(0.85f, 0.82f, 0.78f);
            // tapered: three bands, wider toward the top
            Cylinder(m, "Base", 0.062f, 0.04f, 0f, Mat("Cup_Red", red, 0.55f));
            Cylinder(m, "Middle", 0.072f, 0.045f, 0.04f, Mat("Cup_Red", red, 0.55f));
            Cylinder(m, "Top", 0.082f, 0.025f, 0.085f, Mat("Cup_Red", red, 0.55f));
            Cylinder(m, "Rim", 0.088f, 0.008f, 0.11f, Mat("Cup_White", white, 0.5f));
            Cylinder(m, "Inside", 0.078f, 0.002f, 0.117f, Mat("Cup_Inside", inside, 0.4f));
        }

        private static void EnergyDrink(Transform m)
        {
            Color black = new Color(0.06f, 0.06f, 0.07f), lime = new Color(0.45f, 0.9f, 0.15f), silver = new Color(0.72f, 0.74f, 0.77f);
            const float d = 0.058f, h = 0.168f;
            Cylinder(m, "Body", d, h, 0f, Mat("Energy_Black", black, 0.7f, 0.6f));
            // three claw marks down the front
            for (int i = 0; i < 3; i++)
            {
                Transform claw = Box(m, $"Claw {i + 1}", new Vector3(0.006f, h * 0.5f, 0.004f), new Vector3((i - 1) * 0.011f, h * 0.28f, -d * 0.5f), Mat("Energy_Lime", lime, 0.5f, 0f, emission: 0.6f));
                claw.localRotation = Quaternion.Euler(0f, 0f, (i - 1) * 6f);
            }
            Cylinder(m, "Lid", d * 0.86f, 0.004f, h, Mat("Can_Silver", silver, 0.75f, 0.8f));
        }

        private static void Gatorade(Transform m)
        {
            Color drink = new Color(0.98f, 0.45f, 0.05f), label = new Color(0.08f, 0.08f, 0.08f), bolt = new Color(1f, 0.55f, 0.1f), cap = new Color(0.1f, 0.6f, 0.2f);
            Cylinder(m, "Bottle", 0.072f, 0.16f, 0f, Mat("Gatorade_Drink", drink, 0.8f));
            Cylinder(m, "Label", 0.0735f, 0.07f, 0.04f, Mat("Gatorade_Label", label, 0.3f));
            Box(m, "Bolt", new Vector3(0.018f, 0.04f, 0.003f), new Vector3(0f, 0.075f, -0.0372f), Mat("Gatorade_Bolt", bolt, 0.3f)).localRotation = Quaternion.Euler(0f, 0f, 20f);
            Cylinder(m, "Neck", 0.05f, 0.025f, 0.16f, Mat("Gatorade_Drink", drink, 0.8f));
            Cylinder(m, "Cap", 0.042f, 0.022f, 0.185f, Mat("Gatorade_Cap", cap, 0.4f));
        }

        private static void Wallet(Transform m)
        {
            Color leather = new Color(0.28f, 0.16f, 0.09f), stitch = new Color(0.55f, 0.42f, 0.28f), card = new Color(0.2f, 0.45f, 0.75f);
            Box(m, "Leather", new Vector3(0.11f, 0.02f, 0.09f), new Vector3(0f, 0.01f, 0f), Mat("Wallet_Leather", leather, 0.35f));
            Box(m, "Fold", new Vector3(0.112f, 0.004f, 0.006f), new Vector3(0f, 0.02f, 0.042f), Mat("Wallet_Stitch", stitch, 0.2f));
            Box(m, "Card", new Vector3(0.05f, 0.002f, 0.03f), new Vector3(0.035f, 0.012f, -0.05f), Mat("Wallet_Card", card, 0.6f));
        }

        private static void Jacket(Transform m)
        {
            Color navy = new Color(0.08f, 0.1f, 0.22f), gold = new Color(0.85f, 0.68f, 0.25f), cuff = new Color(0.75f, 0.72f, 0.65f);
            // a frat jacket, folded up and left on the ground
            Box(m, "Body", new Vector3(0.36f, 0.06f, 0.3f), new Vector3(0f, 0.03f, 0f), Mat("Jacket_Navy", navy, 0.2f));
            Box(m, "Sleeve L", new Vector3(0.08f, 0.05f, 0.28f), new Vector3(-0.13f, 0.08f, 0.01f), Mat("Jacket_Navy", navy, 0.2f));
            Box(m, "Sleeve R", new Vector3(0.08f, 0.05f, 0.28f), new Vector3(0.13f, 0.08f, 0.01f), Mat("Jacket_Navy", navy, 0.2f));
            Box(m, "Cuff L", new Vector3(0.082f, 0.052f, 0.02f), new Vector3(-0.13f, 0.08f, -0.13f), Mat("Jacket_Cuff", cuff, 0.2f));
            Box(m, "Cuff R", new Vector3(0.082f, 0.052f, 0.02f), new Vector3(0.13f, 0.08f, -0.13f), Mat("Jacket_Cuff", cuff, 0.2f));
            // the letters across the back: three gold bars (Delta Phi Pi, roughly)
            for (int i = 0; i < 3; i++)
                Box(m, $"Letter {i + 1}", new Vector3(0.04f, 0.004f, 0.06f), new Vector3((i - 1) * 0.055f, 0.061f, 0.05f), Mat("Jacket_Gold", gold, 0.6f, 0.4f));
        }

        private static void CameraModel(Transform m)
        {
            Color yellow = new Color(0.95f, 0.75f, 0.1f), black = new Color(0.07f, 0.07f, 0.07f), glass = new Color(0.25f, 0.3f, 0.35f), flash = new Color(0.9f, 0.9f, 0.88f);
            Box(m, "Body", new Vector3(0.115f, 0.06f, 0.04f), new Vector3(0f, 0.03f, 0f), Mat("Camera_Yellow", yellow, 0.4f));
            Box(m, "Front", new Vector3(0.117f, 0.035f, 0.042f), new Vector3(0f, 0.022f, 0f), Mat("Camera_Black", black, 0.3f));
            Transform lens = Cylinder(m, "Lens", 0.028f, 0.012f, 0f, Mat("Camera_Black", black, 0.3f));
            lens.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lens.localPosition = new Vector3(0.015f, 0.03f, -0.02f);
            Transform eye = Cylinder(m, "Glass", 0.018f, 0.002f, 0f, Mat("Camera_Glass", glass, 0.95f));
            eye.localRotation = Quaternion.Euler(90f, 0f, 0f);
            eye.localPosition = new Vector3(0.015f, 0.03f, -0.0325f);
            Box(m, "Flash", new Vector3(0.03f, 0.014f, 0.003f), new Vector3(-0.035f, 0.048f, -0.021f), Mat("Camera_Flash", flash, 0.8f));
            Cylinder(m, "Wheel", 0.016f, 0.008f, 0.06f, Mat("Camera_Black", black, 0.3f)).localPosition = new Vector3(0.04f, 0.06f, 0.008f);
        }

        private static void PaddleTape(Transform m)
        {
            Color tape = new Color(0.55f, 0.56f, 0.58f), core = new Color(0.62f, 0.5f, 0.34f), hole = new Color(0.05f, 0.05f, 0.05f);
            Cylinder(m, "Tape", 0.11f, 0.05f, 0f, Mat("Tape_Grey", tape, 0.55f, 0.2f));
            Cylinder(m, "Core", 0.066f, 0.052f, -0.001f, Mat("Tape_Core", core, 0.2f));
            Cylinder(m, "Hole", 0.058f, 0.054f, -0.002f, Mat("Tape_Hole", hole, 0.1f));
            // a loose end hanging off
            Box(m, "LooseEnd", new Vector3(0.048f, 0.002f, 0.06f), new Vector3(0.02f, 0.001f, -0.08f), Mat("Tape_Grey", tape, 0.55f, 0.2f));
        }

        private static void WalkieTalkie(Transform m)
        {
            Color body = new Color(0.08f, 0.08f, 0.09f), grille = new Color(0.03f, 0.03f, 0.03f), yellow = new Color(0.95f, 0.75f, 0.1f), led = new Color(1f, 0.1f, 0.05f);
            // lying on its back, antenna along the ground
            Box(m, "Body", new Vector3(0.06f, 0.035f, 0.15f), new Vector3(0f, 0.0175f, 0f), Mat("Walkie_Body", body, 0.4f));
            Box(m, "Grille", new Vector3(0.045f, 0.003f, 0.06f), new Vector3(0f, 0.036f, -0.03f), Mat("Walkie_Grille", grille, 0.2f));
            Box(m, "TalkButton", new Vector3(0.012f, 0.014f, 0.04f), new Vector3(0.033f, 0.02f, 0.02f), Mat("Walkie_Yellow", yellow, 0.5f));
            Box(m, "Led", new Vector3(0.008f, 0.003f, 0.008f), new Vector3(-0.015f, 0.036f, 0.05f), Mat("Walkie_Led", led, 0.8f, 0f, emission: 2f));
            Transform antenna = Cylinder(m, "Antenna", 0.01f, 0.11f, 0f, Mat("Walkie_Body", body, 0.4f));
            antenna.localRotation = Quaternion.Euler(90f, 0f, 0f);
            antenna.localPosition = new Vector3(0.018f, 0.02f, 0.13f);
        }

        private static void Firework(Transform m)
        {
            Color red = new Color(0.8f, 0.1f, 0.08f), white = new Color(0.9f, 0.88f, 0.82f), fuse = new Color(0.15f, 0.12f, 0.08f), gold = new Color(0.85f, 0.65f, 0.2f);
            // a rocket lying on its side, fuse out the back
            Transform root = new GameObject("Rocket").transform;
            root.SetParent(m, false);
            root.localRotation = Quaternion.Euler(0f, 0f, 90f);
            root.localPosition = new Vector3(0.11f, 0.03f, 0f);
            Cylinder(root, "Tube", 0.055f, 0.2f, 0f, Mat("Firework_Red", red, 0.4f));
            Cylinder(root, "Band", 0.057f, 0.03f, 0.08f, Mat("Firework_White", white, 0.3f));
            Cylinder(root, "Nose", 0.04f, 0.03f, 0.2f, Mat("Firework_Gold", gold, 0.6f, 0.6f));
            Cylinder(root, "Tip", 0.02f, 0.02f, 0.23f, Mat("Firework_Gold", gold, 0.6f, 0.6f));
            Cylinder(root, "Fuse", 0.006f, 0.05f, -0.05f, Mat("Firework_Fuse", fuse, 0.1f));
        }

        /// <summary>The revive paddle's own model, cast in gold.</summary>
        private static void FoundersPaddle(Transform m)
        {
            ItemData revive = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/Revive Paddle.asset");
            Transform model = revive != null && revive.worldPrefab != null ? revive.worldPrefab.transform.Find("Model") : null;
            Material gold = Mat("Founders_Gold", new Color(0.92f, 0.72f, 0.25f), 0.85f, 0.9f);
            if (model == null)
            {
                // no revive paddle to copy: a plain golden paddle
                Box(m, "Blade", new Vector3(0.55f, 0.03f, 0.16f), new Vector3(0.12f, 0.015f, 0f), gold);
                Box(m, "Handle", new Vector3(0.25f, 0.035f, 0.04f), new Vector3(-0.27f, 0.0175f, 0f), gold);
                return;
            }
            GameObject copy = Object.Instantiate(model.gameObject, m, false);
            copy.name = "Paddle";
            copy.transform.localPosition = model.localPosition;
            copy.transform.localRotation = model.localRotation;
            copy.transform.localScale = model.localScale;
            foreach (Light l in copy.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject == copy ? (Object)l : l.gameObject);
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = gold;
                r.sharedMaterials = mats;
            }
        }

        private static void Trophy(Transform m)
        {
            Color wood = new Color(0.2f, 0.11f, 0.06f), gold = new Color(0.9f, 0.7f, 0.22f), plate = new Color(0.8f, 0.78f, 0.7f);
            Box(m, "Base", new Vector3(0.14f, 0.05f, 0.14f), new Vector3(0f, 0.025f, 0f), Mat("Trophy_Wood", wood, 0.5f));
            Box(m, "Step", new Vector3(0.1f, 0.03f, 0.1f), new Vector3(0f, 0.065f, 0f), Mat("Trophy_Wood", wood, 0.5f));
            Box(m, "Plate", new Vector3(0.08f, 0.02f, 0.002f), new Vector3(0f, 0.025f, -0.071f), Mat("Trophy_Plate", plate, 0.7f, 0.6f));
            Material g = Mat("Trophy_Gold", gold, 0.85f, 0.9f);
            Cylinder(m, "Stem", 0.025f, 0.09f, 0.08f, g);
            Cylinder(m, "Knot", 0.045f, 0.015f, 0.12f, g);
            Cylinder(m, "Cup Low", 0.07f, 0.04f, 0.17f, g);
            Cylinder(m, "Cup High", 0.11f, 0.08f, 0.21f, g);
            Box(m, "Handle L", new Vector3(0.025f, 0.07f, 0.012f), new Vector3(-0.07f, 0.25f, 0f), g);
            Box(m, "Handle R", new Vector3(0.025f, 0.07f, 0.012f), new Vector3(0.07f, 0.25f, 0f), g);
        }

        // =====================================================================
        // Shapes and materials
        // =====================================================================

        /// <summary>An upright cylinder <paramref name="diameter"/> wide and <paramref name="height"/> tall, its bottom at <paramref name="y"/>.</summary>
        private static Transform Cylinder(Transform parent, string name, float diameter, float height, float y, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(diameter, height * 0.5f, diameter); // Unity's cylinder is 2 tall
            go.transform.localPosition = new Vector3(0f, y + height * 0.5f, 0f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>A box <paramref name="size"/> big, centred at <paramref name="centre"/>.</summary>
        private static Transform Box(Transform parent, string name, Vector3 size, Vector3 centre, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = size;
            go.transform.localPosition = centre;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>Loads or creates a plain lit junk material by name and sets its colour, shine and (optionally) glow.</summary>
        private static Material Mat(string name, Color color, float smoothness, float metallic = 0f, float emission = 0f)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
