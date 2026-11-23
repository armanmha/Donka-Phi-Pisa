using DonkaPhiPisa.Consumables;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// A tutorial door that stays shut until YOU have done the step before it (here: consumed an item, i.e.
    /// chugged a Fermented Donkey Juice). Each player's own game decides, so the door blocks you until you've done it,
    /// even if a teammate already has. (They'll look like they walk through it on your screen; that's expected.)
    /// NPCs ignore it. Put it on the hinge side of a doorway; the "hinge" child swings open.
    /// With a KeyLock on the same object it opens (for everyone) once someone unlocks it with the key instead.
    /// </summary>
    [RequireComponent(typeof(NavMeshIgnore))]
    [AddComponentMenu("Donka Phi Pisa/Tutorial Gate")]
    public class TutorialGate : MonoBehaviour
    {
        [Tooltip("The part that swings open (its children are the door).")]
        public Transform hinge;
        [Tooltip("Degrees the door swings when it opens.")]
        public float openAngle = -95f;
        public float openTime = 0.8f;

        [Tooltip("Consumed items you need before it opens.")]
        [Min(1)] public int itemsRequired = 1;

        [Tooltip("If set, the door opens when this objective is done (for the whole team) instead of when you've " +
                 "consumed items, e.g. \"tp_donkey_head\".")]
        public string requiredObjective = "";

        [Tooltip("Shown when you walk up to it while it's locked. Empty = nothing.")]
        public string lockedMessage = "Locked. Chug your Fermented Donkey Juice first (kitchen).";
        public float messageRange = 2.5f;

        private PlayerConsumer _local;
        private KeyLock _keyLock;
        private bool _open;
        private float _t;
        private GUIStyle _style;

        private void Update()
        {
            if (_local == null && NetworkClient.localPlayer != null)
                _local = NetworkClient.localPlayer.GetComponentInChildren<PlayerConsumer>();

            if (!_open && _local != null && Unlocked()) _open = true;

            _t = Mathf.MoveTowards(_t, _open ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, openTime));
            if (hinge != null) hinge.localRotation = Quaternion.Euler(0f, openAngle * Mathf.SmoothStep(0f, 1f, _t), 0f);
        }

        private void Awake() => _keyLock = GetComponent<KeyLock>();

        private bool Unlocked()
        {
            if (_keyLock != null) return _keyLock.unlocked; // a key door: opens once someone unlocks it
            if (string.IsNullOrEmpty(requiredObjective)) return _local.itemsConsumed >= itemsRequired;
            DonkaPhiPisa.Objectives.ObjectiveTracker tracker = DonkaPhiPisa.Objectives.ObjectiveTracker.Instance;
            return tracker != null && tracker.TryGet(requiredObjective, out DonkaPhiPisa.Objectives.ObjectiveState o) && o.done;
        }

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (_open || _local == null || string.IsNullOrEmpty(lockedMessage)) return; // empty = no message
            Vector3 door = hinge != null ? hinge.position : transform.position;
            if (Vector3.Distance(_local.transform.position, door) > messageRange) return;

            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
            _style.normal.textColor = new Color(1f, 0.85f, 0.7f);
            GUI.Label(new Rect(0f, Screen.height * 0.5f + 90f, Screen.width, 26f), lockedMessage, _style);
        }
    }
}
