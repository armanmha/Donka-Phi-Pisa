using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Consequence: the frat brother hands you a Fermented Donkey Juice and stands there watching until you drink it.
    /// Lives on "Robot".
    ///
    /// You can't move (you can still look around) until you hold F to drink it. The cup is just in your hand,
    /// it doesn't go in your inventory. Drinking it works like a normal Fermented Donkey Juice (you get drunk and it
    /// counts toward alcohol poisoning). The frat brother waits (FratBrotherNPC.State.Watching) and leaves once you're done.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Consequences/Forced Drink")]
    public class PlayerForcedDrink : PlayerConsequence
    {
        public const string ConsequenceId = "forced_drink";

        [SyncVar(hook = nameof(OnMustDrinkChanged))] public bool mustDrink;

        [Header("The drink")]
        [Tooltip("The item you're handed. Its drink time, verb and drunk effect are used.")]
        public string drinkItemId = "fermented_donkey_juice";
        [Tooltip("Used if that item can't be found: seconds to hold F.")]
        public float fallbackDrinkTime = 1.5f;
#if !ENABLE_INPUT_SYSTEM
        public KeyCode drinkKey = KeyCode.F; // with the Input System it's the Flashlight / Drink key (Settings > Controls)
#endif

        // ---- PlayerConsequence ----
        public override string Id => ConsequenceId;
        public override string DisplayName => "DRINK UP!";
        public override string Description => "He's not leaving until you finish it.";
        public override bool IsActive => mustDrink;
        public override float SpeedMultiplier => 0f; // frozen until you drink
        public override bool BlocksSprint => true;
        public override bool BlocksJump => true;
        public override bool BlocksItems => true;    // F drinks this, not whatever you're holding
        public override bool HoldsHazer => true;     // he stands there watching

        public override void ServerApply() => mustDrink = true;
        public override void ServerClear() => mustDrink = false;

        /// <summary>0-1 progress of the drink (local player only).</summary>
        public float Progress01 { get; private set; }

        private FirstPersonController _fpc;
        private PlayerHazing _hazing;
        private PlayerConsumer _consumer;

        private float _elapsed;
        private bool _sent;
        private GameObject _cup;
        private Material _cupMaterial;

        protected override void Awake()
        {
            base.Awake();
            _fpc = GetComponent<FirstPersonController>();
            _hazing = GetComponent<PlayerHazing>();
            _consumer = GetComponent<PlayerConsumer>();
        }

        private ItemData Drink => ItemDatabase.Get(drinkItemId);

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>Server, from your game once you've held the key long enough: clears it and counts it as a real drink.</summary>
        [Command]
        private void CmdDrank()
        {
            if (!mustDrink) return;
            mustDrink = false;
            if (_consumer != null)
            {
                _consumer.TargetConsumed(drinkItemId);  // the drunk effect, same as drinking one yourself
                _consumer.ServerRegisterDrink();       // counts toward alcohol poisoning
            }
        }

        // =====================================================================
        // Local player
        // =====================================================================

        /// <summary>Local player: resets the drink progress and shows the banner and the cup (or takes the cup away).</summary>
        private void OnMustDrinkChanged(bool was, bool now)
        {
            if (!isLocalPlayer) return;
            _elapsed = 0f;
            Progress01 = 0f;
            _sent = false;
            if (now) { ShowBanner(); ShowCup(true); }
            else ShowCup(false);
        }

        private bool Busy => _hazing != null && _hazing.state != HazeState.None;

        /// <summary>
        /// Local player: while you hold the drink key, fills the progress over the item's drink time and tells the server
        /// when it's done. Letting go starts it over.
        /// </summary>
        private void Update()
        {
            if (!isLocalPlayer || !mustDrink) return;

            bool held = !Busy && !PauseMenu.IsOpen && KeyHeld() && !_sent;
            if (held)
            {
                ItemData drink = Drink;
                float time = drink != null ? drink.consumeTime : fallbackDrinkTime;
                _elapsed += Time.deltaTime;
                Progress01 = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, time));
                if (Progress01 >= 1f)
                {
                    _sent = true;
                    CmdDrank();
                }
            }
            else if (!_sent)
            {
                _elapsed = 0f;
                Progress01 = 0f;
            }

            AnimateCup();
        }

#if ENABLE_INPUT_SYSTEM
        private static string DrinkKeyName => Keybinds.KeyName(GameAction.Flashlight);
#else
        private string DrinkKeyName => drinkKey.ToString();
#endif

        private bool KeyHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Held(GameAction.Flashlight);
#else
            return Input.GetKey(drinkKey);
#endif
        }

        // ---------------- the cup in your hand (a red cup, local only) ----------------

        /// <summary>The item whose model is the handed cup (issue #259: it was a plain red cylinder).</summary>
        private const string CupItemId = "red_cup";
        private const float CupHeight = 0.12f; // metres

        /// <summary>Makes (or removes) the red cup held in front of your camera. Only you see it.</summary>
        private void ShowCup(bool show)
        {
            if (!show)
            {
                if (_cup != null) Destroy(_cup);
                _cup = null;
                return;
            }
            if (_cup != null) return;
            Transform head = _fpc != null && _fpc.CinemachineCameraTarget != null ? _fpc.CinemachineCameraTarget.transform : transform;

            _cup = RealCup(head);
            if (_cup != null) { AnimateCup(); return; }

            // no Red Cup model: a red cylinder instead
            _cup = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _cup.name = "Handed drink (local)";
            Destroy(_cup.GetComponent<Collider>());
            _cup.transform.SetParent(head, false);
            _cup.transform.localScale = new Vector3(0.08f, 0.06f, 0.08f); // a cylinder is 2 units tall: 12 cm cup
            Renderer r = _cup.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_cupMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _cupMaterial = new Material(shader);
                Color red = new Color(0.8f, 0.08f, 0.08f);
                _cupMaterial.SetColor("_BaseColor", red);
                _cupMaterial.SetColor("_Color", red);
                _cupMaterial.SetFloat("_Smoothness", 0.6f);
            }
            r.sharedMaterial = _cupMaterial;
            AnimateCup();
        }

        /// <summary>
        /// The Red Cup item's model, 12 cm tall and centred on its middle (like the old cylinder, so it animates the
        /// same), with no shadows. Null if the item or its model can't be found.
        /// </summary>
        private static GameObject RealCup(Transform head)
        {
            ItemData item = ItemDatabase.Find(CupItemId);
            if (item == null || item.worldPrefab == null) return null;
            var cup = new GameObject("Handed drink (local)");
            cup.transform.SetParent(head, false);
            var model = new GameObject("Model").transform;
            model.SetParent(cup.transform, false);
            Bounds b = DonkaPhiPisa.Inventory.HeldItemView.CopyMeshes(item.worldPrefab, model);
            if (b.size.y <= 0.0001f) { Destroy(cup); return null; }
            float scale = CupHeight / b.size.y;
            model.localScale = Vector3.one * scale;
            model.localPosition = -b.center * scale;
            foreach (Renderer r in cup.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return cup;
        }

        /// <summary>Moves the cup from your hand up to your mouth and tips it back as the drink progress fills.</summary>
        private void AnimateCup()
        {
            if (_cup == null) return;
            // held low on the right, raised to your mouth and tipped back as you drink
            float p = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Progress01 * 3f));
            Vector3 low = new Vector3(0.22f, -0.22f, 0.45f), mouth = new Vector3(0.04f, -0.1f, 0.22f);
            _cup.transform.localPosition = Vector3.Lerp(low, mouth, p);
            _cup.transform.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -70f, Mathf.Clamp01(Progress01 * 1.5f)) * p, 0f, Mathf.Lerp(-8f, 0f, p));
        }

        /// <summary>Local player: the brother's line, then the "Hold F" prompt or the drink's progress bar.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer || !mustDrink || Busy) return;
            float s = HudTheme.Scale;
            float y = Screen.height * 0.7f;

            HudTheme.Text(new Rect(0, y - 70f * s, Screen.width, 30f * s), "“Drink up, pledge. I'm not going anywhere.”",
                HudTheme.Body(24f * s), new Color(1f, 0.78f, 0.72f));

            if (Progress01 > 0.001f)
            {
                float w = 240f * s, h = 12f * s;
                HudTheme.Bar(new Rect((Screen.width - w) / 2f, y, w, h), Progress01, HudTheme.Green);
            }
            else
            {
                ItemData drink = Drink;
                string verb = drink != null && !string.IsNullOrEmpty(drink.consumeVerb) ? drink.consumeVerb : "Drink";
                HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, "Hold " + DrinkKeyName, verb);
            }
        }

        private void OnDisable() => ShowCup(false);

        private void OnDestroy()
        {
            if (_cupMaterial != null) Destroy(_cupMaterial);
        }
    }
}
