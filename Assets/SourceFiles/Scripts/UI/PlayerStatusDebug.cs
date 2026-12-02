using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.NPC;
using Mirror;
using StarterAssets;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Debug: what's happening to YOU right now, under "You" in the debug menu (` key):
    /// health, hazing, how drunk you are and for how much longer, your strikes, and every consequence on you
    /// (pants down, must drink, slapped...) with what it does to you (slower, can't sprint / jump / use items).
    /// Tick "Show my status on screen" to keep it up in the corner while you play.
    /// Cheats for testing, also under You:
    ///   Fly        - no gravity: move where you look, Jump = up, Crouch = down, Sprint = fast
    ///   Invincible - no damage and no dying (the server is told, so it works for clients too)
    ///   Invisible  - the frat brothers, the Wendigo and the Blackout don't notice you
    /// Editor and development builds only. Creates itself.
    /// </summary>
    public class PlayerStatusDebug : MonoBehaviour
    {
        private const string Group = "You";
        private const string OnScreenKey = "you.status", OnScreenLabel = "Show my status on screen";
        private const string FlyKey = "you.fly", FlyLabel = "Fly (Jump = up, Crouch = down, Sprint = fast)";
        private const string InvincibleKey = "you.invincible", InvincibleLabel = "Invincible";
        private const string InvisibleKey = "you.invisible", InvisibleLabel = "Invisible (NPCs ignore you)";

        private FirstPersonController _fpc;
        private bool? _sentInvincible, _sentInvisible; // what we last asked the server for (null = nothing yet)

        private NetworkIdentity _owner;
        private PlayerHealth _health;
        private PlayerHazing _hazing;
        private PlayerStrikes _strikes;
        private PlayerConsumer _consumer;
        private DrunkEffects _drunk;
        private PlayerConsequences _consequences;

        private readonly StringBuilder _sb = new StringBuilder();
        private GUIStyle _style;

/// <summary>Makes the one object when the game starts (editor and development builds only).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!DebugOptions.Allowed || FindAnyObjectByType<PlayerStatusDebug>() != null) return;
            var go = new GameObject("Player Status Debug");
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerStatusDebug>();
        }

/// <summary>Adds the cheat and on-screen boxes under You (greyed out until you're in a game) and the status readouts.</summary>
        private void Start()
        {
            System.Func<bool> inGame = () => DonkaPhiPisa.Networking.LobbyMember.HasGameBody;
            DebugOptions.SetAvailability(FlyKey, FlyLabel, false, Group, inGame, "not in a game", ignoreMaster: true);
            DebugOptions.SetAvailability(InvincibleKey, InvincibleLabel, false, Group, inGame, "not in a game", ignoreMaster: true);
            DebugOptions.SetAvailability(InvisibleKey, InvisibleLabel, false, Group, inGame, "not in a game", ignoreMaster: true);
            DebugOptions.SetAvailability(OnScreenKey, OnScreenLabel, false, Group, inGame, "not in a game");
            DebugOptions.AddInfo(this, Group, () => Find() ? HealthLine() : "Not in a game");
            DebugOptions.AddInfo(this, Group, () => Find() ? HazingLine() : "");
            DebugOptions.AddInfo(this, Group, () => Find() ? DrunkLine() : "");
            DebugOptions.AddInfo(this, Group, () => Find() ? ConsequenceLine() : "");
            DebugOptions.AddInfo(this, Group, () => Find() ? MovementLine() : "");
        }

        private void OnDestroy() => DebugOptions.RemoveInfo(this);

        /// <summary>Applies Fly / Invincible / Invisible to your player (and to the new one after a map change).</summary>
        private void Update()
        {
            if (!Find()) return;
            bool fly = DebugOptions.Get(FlyKey, FlyLabel, false, Group, ignoreMaster: true);
            bool invincible = DebugOptions.Get(InvincibleKey, InvincibleLabel, false, Group, ignoreMaster: true);
            bool invisible = DebugOptions.Get(InvisibleKey, InvisibleLabel, false, Group, ignoreMaster: true);

            if (_fpc != null && _fpc.DebugFly != fly) _fpc.DebugFly = fly;
            if (_health != null && _health.debugInvincible != invincible && _sentInvincible != invincible)
            {
                _health.CmdSetDebugInvincible(invincible);
                _sentInvincible = invincible;
            }
            if (_hazing != null && _hazing.debugHidden != invisible && _sentInvisible != invisible)
            {
                _hazing.CmdSetDebugHidden(invisible);
                _sentInvisible = invisible;
            }
        }

        /// <summary>Finds the local player's parts (again when the player object changes, e.g. a new map).</summary>
        private bool Find()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return false;
            if (me == _owner) return true;
            _owner = me;
            _health = me.GetComponentInChildren<PlayerHealth>();
            _hazing = me.GetComponentInChildren<PlayerHazing>();
            _strikes = me.GetComponentInChildren<PlayerStrikes>();
            _consumer = me.GetComponentInChildren<PlayerConsumer>();
            _drunk = me.GetComponentInChildren<DrunkEffects>();
            _consequences = me.GetComponentInChildren<PlayerConsequences>();
            _fpc = me.GetComponentInChildren<FirstPersonController>();
            _sentInvincible = _sentInvisible = null; // a new player object: tell the server again
            return true;
        }

        // ---------------- lines ----------------

        /// <summary>Health (or DEAD), strikes, and which cheats are on.</summary>
        private string HealthLine()
        {
            string hp = _health == null ? "Health: ?" : _health.isDead ? "DEAD" : $"Health: {_health.health}/{_health.maxHealth}";
            string strikes = _strikes != null ? $"   Strikes: {_strikes.strikes}/{_strikes.maxStrikes}" : "";
            string cheats = (_fpc != null && _fpc.DebugFly ? "  [fly]" : "") +
                            (_health != null && _health.debugInvincible ? "  [invincible]" : "") +
                            (_hazing != null && _hazing.debugHidden ? "  [invisible]" : "");
            return hp + strikes + cheats;
        }

        /// <summary>Whether a frat brother has you scared or in a minigame right now.</summary>
        private string HazingLine()
        {
            if (_hazing == null) return "Hazing: ?";
            switch (_hazing.state)
            {
                case HazeState.Scared: return "Hazing: SCARED (a brother jumped you)";
                case HazeState.Minigame: return "Hazing: IN A MINIGAME";
                default: return "Hazing: none";
            }
        }

        /// <summary>How drunk you are, how long until you're sober, and drinks so far out of the deadly amount.</summary>
        private string DrunkLine()
        {
            float level = _drunk != null ? Mathf.Max(_drunk.Level, _drunk.Target) : 0f;
            string drinks = _consumer != null ? $"   Drinks: {_consumer.drinkCount:0.#}/{_consumer.lethalDrinks}" : "";
            if (_drunk == null || level <= 0.001f) return "Drunk: sober" + drinks;
            string hold = _drunk.HoldTimeLeft > 0f ? $"holds {_drunk.HoldTimeLeft:0}s, " : "fading, ";
            return $"Drunk: {Mathf.RoundToInt(level * 100f)}%  ({hold}sober in ~{_drunk.SecondsUntilSober:0}s)" + drinks;
        }

        /// <summary>Every consequence on you right now, comma separated ("none" if there aren't any).</summary>
        private string ConsequenceLine()
        {
            if (_consequences == null) return "Consequences: ?";
            _sb.Clear();
            foreach (PlayerConsequence c in _consequences.All)
            {
                if (c == null || !c.IsActive) continue;
                if (_sb.Length > 0) _sb.Append(", ");
                _sb.Append(Pretty(c));
            }
            return "Consequences: " + (_sb.Length > 0 ? _sb.ToString() : "none");
        }

        private static string Pretty(PlayerConsequence c)
        {
            if (c is PlayerPants pants) return pants.IsPullingUp ? "pants down (pulling up...)" : "pants down";
            if (c is PlayerForcedDrink) return "must drink";
            string name = c.DisplayName.Trim('!', ' ');
            return name.Length > 0 ? name.ToLowerInvariant() : c.Id;
        }

        /// <summary>What your active consequences add up to: the speed multiplier and anything you can't do.</summary>
        private string MovementLine()
        {
            if (_consequences == null) return "";
            float speed = 1f;
            bool noSprint = false, noJump = false, noItems = false;
            foreach (PlayerConsequence c in _consequences.All)
            {
                if (c == null || !c.IsActive) continue;
                speed *= c.SpeedMultiplier;
                noSprint |= c.BlocksSprint;
                noJump |= c.BlocksJump;
                noItems |= c.BlocksItems;
            }
            var limits = new List<string>();
            if (speed < 0.999f) limits.Add($"speed x{speed:0.##}");
            if (noSprint) limits.Add("can't sprint");
            if (noJump) limits.Add("can't jump");
            if (noItems) limits.Add("can't use items");
            return "Movement: " + (limits.Count > 0 ? string.Join(", ", limits) : "normal");
        }

        // ---------------- on screen ----------------

/// <summary>With "Show my status on screen" ticked: the same lines in a dark box on the left, hidden while a menu or the map is open.</summary>
        private void OnGUI()
        {
            if (DebugMenu.IsOpen || PauseMenu.IsOpen || MapHUD.IsOpen) return; // the menu shows the same lines
            if (!DebugOptions.Get(OnScreenKey, OnScreenLabel, false, Group) || !Find()) return;

            float s = HudTheme.Scale;
            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = false };
            _style.fontSize = Mathf.RoundToInt(15f * s);
            _style.fontStyle = FontStyle.Bold;

            string text = string.Join("\n", HealthLine(), HazingLine(), DrunkLine(), ConsequenceLine(), MovementLine());
            Vector2 size = _style.CalcSize(new GUIContent(text));
            var r = new Rect(24f * s, Screen.height * 0.3f, size.x + 20f * s, size.y + 14f * s);
            HudTheme.Fill(r, new Color(0f, 0f, 0f, 0.55f));
            var inner = new Rect(r.x + 10f * s, r.y + 7f * s, size.x, size.y);
            _style.normal.textColor = HudTheme.White;
            GUI.Label(inner, text, _style);
        }
    }
}
