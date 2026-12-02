using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Debug: what's happening to YOU right now, under "You" in the debug menu (` key):
    /// health, hazing, how drunk you are and for how much longer, your strikes, and every consequence on you
    /// (pants down, must drink, slapped...) with what it does to you (slower, can't sprint / jump / use items).
    /// Tick "Show my status on screen" to keep it up in the corner while you play.
    /// Editor and development builds only. Creates itself.
    /// </summary>
    public class PlayerStatusDebug : MonoBehaviour
    {
        private const string Group = "You";
        private const string OnScreenKey = "you.status", OnScreenLabel = "Show my status on screen";

        private NetworkIdentity _owner;
        private PlayerHealth _health;
        private PlayerHazing _hazing;
        private PlayerStrikes _strikes;
        private PlayerConsumer _consumer;
        private DrunkEffects _drunk;
        private PlayerConsequences _consequences;

        private readonly StringBuilder _sb = new StringBuilder();
        private GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!DebugOptions.Allowed || FindAnyObjectByType<PlayerStatusDebug>() != null) return;
            var go = new GameObject("Player Status Debug");
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerStatusDebug>();
        }

        private void Start()
        {
            DebugOptions.SetAvailability(OnScreenKey, OnScreenLabel, false, Group,
                () => NetworkClient.localPlayer != null, "not in a game");
            DebugOptions.AddInfo(this, Group, () => Find() ? HealthLine() : "Not in a game");
            DebugOptions.AddInfo(this, Group, () => Find() ? HazingLine() : "");
            DebugOptions.AddInfo(this, Group, () => Find() ? DrunkLine() : "");
            DebugOptions.AddInfo(this, Group, () => Find() ? ConsequenceLine() : "");
            DebugOptions.AddInfo(this, Group, () => Find() ? MovementLine() : "");
        }

        private void OnDestroy() => DebugOptions.RemoveInfo(this);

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
            return true;
        }

        // ---------------- lines ----------------

        private string HealthLine()
        {
            string hp = _health == null ? "Health: ?" : _health.isDead ? "DEAD" : $"Health: {_health.health}/{_health.maxHealth}";
            string strikes = _strikes != null ? $"   Strikes: {_strikes.strikes}/{_strikes.maxStrikes}" : "";
            return hp + strikes;
        }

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

        private string DrunkLine()
        {
            float level = _drunk != null ? Mathf.Max(_drunk.Level, _drunk.Target) : 0f;
            string drinks = _consumer != null ? $"   Drinks: {_consumer.drinkCount:0.#}/{_consumer.lethalDrinks}" : "";
            if (_drunk == null || level <= 0.001f) return "Drunk: sober" + drinks;
            string hold = _drunk.HoldTimeLeft > 0f ? $"holds {_drunk.HoldTimeLeft:0}s, " : "fading, ";
            return $"Drunk: {Mathf.RoundToInt(level * 100f)}%  ({hold}sober in ~{_drunk.SecondsUntilSober:0}s)" + drinks;
        }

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
