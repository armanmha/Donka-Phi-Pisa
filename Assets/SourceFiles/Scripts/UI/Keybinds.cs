using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>Everything the player can rebind in Settings > Controls.</summary>
    public enum GameAction
    {
        MoveForward, MoveBack, MoveLeft, MoveRight, Jump, Sprint, Crouch,
        Interact, Drop, Flashlight, Reload, PledgeCard, PushToTalk, Chat, Map,
    }

    /// <summary>
    /// The keys for every GameAction, rebindable in Settings and saved on this computer (PlayerPrefs).
    /// Gameplay scripts ask Keybinds.Pressed / Held / Released instead of reading a fixed key, and get false while
    /// you're typing in the text chat, so typing "e" doesn't pick things up.
    ///
    /// Move / Jump / Sprint come from the Starter Assets input actions: ApplyTo() overrides their keyboard bindings
    /// on the local player's PlayerInput (the arrow keys still move too). Everything else is read here directly.
    /// Fixed (not rebindable): hotbar 1-9, Esc, the minigame keys, and the debug / voice-test F-keys.
    /// </summary>
    public static class Keybinds
    {
#if ENABLE_INPUT_SYSTEM
        private struct Binding
        {
            public GameAction action;
            public string label;
            public Key key;
            public string actionName, defaultPath; // the Starter Assets action it overrides, if any
        }

        private static readonly Binding[] Defaults =
        {
            new Binding { action = GameAction.MoveForward, label = "Move Forward", key = Key.W, actionName = "Move", defaultPath = "<Keyboard>/w" },
            new Binding { action = GameAction.MoveBack, label = "Move Back", key = Key.S, actionName = "Move", defaultPath = "<Keyboard>/s" },
            new Binding { action = GameAction.MoveLeft, label = "Move Left", key = Key.A, actionName = "Move", defaultPath = "<Keyboard>/a" },
            new Binding { action = GameAction.MoveRight, label = "Move Right", key = Key.D, actionName = "Move", defaultPath = "<Keyboard>/d" },
            new Binding { action = GameAction.Jump, label = "Jump / Pull Pants Up", key = Key.Space, actionName = "Jump", defaultPath = "<Keyboard>/space" },
            new Binding { action = GameAction.Sprint, label = "Sprint", key = Key.LeftShift, actionName = "Sprint", defaultPath = "<Keyboard>/leftShift" },
            new Binding { action = GameAction.Crouch, label = "Crouch", key = Key.C },
            new Binding { action = GameAction.Interact, label = "Interact / Pick Up", key = Key.E },
            new Binding { action = GameAction.Drop, label = "Drop", key = Key.G },
            new Binding { action = GameAction.Flashlight, label = "Flashlight / Drink / Throw", key = Key.F },
            new Binding { action = GameAction.Reload, label = "Swap Battery", key = Key.R },
            new Binding { action = GameAction.PledgeCard, label = "Pledge Card / Objectives", key = Key.Tab },
            new Binding { action = GameAction.PushToTalk, label = "Push to Talk", key = Key.V },
            new Binding { action = GameAction.Chat, label = "Text Chat", key = Key.T },
            new Binding { action = GameAction.Map, label = "Map (Forest)", key = Key.M },
        };

        private static readonly Key[] Keys = new Key[Defaults.Length];
        private const string Prefix = "keybind.";

        /// <summary>Every rebindable action, in the order Settings lists them.</summary>
        public static IEnumerable<GameAction> All
        {
            get { foreach (Binding b in Defaults) yield return b.action; }
        }

        /// <summary>Set by the text chat while you're typing: gameplay keys stop responding.</summary>
        public static bool Blocked { get; set; }

/// <summary>Reads the saved keys when the game starts; anything missing or invalid falls back to its default.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            for (int i = 0; i < Defaults.Length; i++)
            {
                int saved = PlayerPrefs.GetInt(Prefix + Defaults[i].action, (int)Defaults[i].key);
                Keys[i] = Enum.IsDefined(typeof(Key), saved) && saved != (int)Key.None ? (Key)saved : Defaults[i].key;
            }
        }

        public static Key Get(GameAction action) => Keys[(int)action];

        public static string Label(GameAction action) => Defaults[(int)action].label;

        /// <summary>The key's name as printed on this keyboard ("E", "Left Shift", "Tab").</summary>
        public static string KeyName(GameAction action) => KeyName(Get(action));

        public static string KeyName(Key key)
        {
            var control = Keyboard.current != null && key != Key.None ? Keyboard.current[key] : null;
            string name = control != null && !string.IsNullOrEmpty(control.displayName) ? control.displayName : key.ToString();
            return name.Length == 1 ? name.ToUpperInvariant() : name;
        }

        /// <summary>Binds a key. If another action already had it, that one gets this action's old key (a swap).</summary>
        public static void Set(GameAction action, Key key)
        {
            if (key == Key.None) return;
            int i = (int)action;
            for (int j = 0; j < Keys.Length; j++)
                if (j != i && Keys[j] == key) Keys[j] = Keys[i];
            Keys[i] = key;
            Save();
        }

        public static void ResetToDefaults()
        {
            for (int i = 0; i < Defaults.Length; i++) Keys[i] = Defaults[i].key;
            Save();
        }

        private static void Save()
        {
            for (int i = 0; i < Defaults.Length; i++) PlayerPrefs.SetInt(Prefix + Defaults[i].action, (int)Keys[i]);
            PlayerPrefs.Save();
        }

        // ---------------- reading ----------------

        public static bool Pressed(GameAction action) => Control(action) is { } k && k.wasPressedThisFrame;
        public static bool Held(GameAction action) => Control(action) is { } k && k.isPressed;
        public static bool Released(GameAction action) => Control(action) is { } k && k.wasReleasedThisFrame;

        private static UnityEngine.InputSystem.Controls.KeyControl Control(GameAction action)
        {
            if (Blocked || Keyboard.current == null) return null;
            Key key = Get(action);
            return key == Key.None ? null : Keyboard.current[key];
        }

        // ---------------- movement (Starter Assets input actions) ----------------

        /// <summary>Points the player's Move / Jump / Sprint keyboard bindings at the chosen keys.</summary>
        public static void ApplyTo(PlayerInput playerInput)
        {
            if (playerInput == null || playerInput.actions == null || Keyboard.current == null) return;
            foreach (Binding b in Defaults)
            {
                if (b.actionName == null) continue;
                InputAction action = playerInput.actions.FindAction(b.actionName);
                if (action == null) continue;
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    if (action.bindings[i].path != b.defaultPath) continue;
                    var control = Keyboard.current[Get(b.action)];
                    if (control != null) action.ApplyBindingOverride(i, "<Keyboard>/" + control.name);
                    break;
                }
            }
        }
#endif
    }
}
