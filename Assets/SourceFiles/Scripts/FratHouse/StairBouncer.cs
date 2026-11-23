using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// A frat brother standing at the foot of the stairs, blocking the way up. He doesn't scare or haze anyone: an
    /// invisible wall across the stairs keeps players off until <see cref="requiredObjective"/> is done (for the whole
    /// team), then the wall goes and he walks off to <see cref="restSpot"/>, which is the sign that you can go up.
    /// Put it on an empty object; the brother (scripted only) and the blocker collider are set by the setup menu.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Stair Bouncer")]
    public class StairBouncer : MonoBehaviour
    {
        [Tooltip("The brother doing the blocking (Scripted Only, so he never hazes on his own).")]
        public FratBrotherNPC brother;
        [Tooltip("Where he walks to once you're allowed up.")]
        public Transform restSpot;
        [Tooltip("He steps aside when this objective is done, e.g. \"through_laundry\".")]
        public string requiredObjective = "through_laundry";
        [Tooltip("The invisible wall across the stairs; turned off when he steps aside.")]
        public Collider blocker;

        [Tooltip("Shown when you walk up to him while he's blocking. Empty = nothing.")]
        public string blockedMessage = "He's not letting you up. Get through the laundry room first.";
        public float messageRange = 3f;

        private bool _open;
        private GUIStyle _style;

        private void Update()
        {
            if (_open) return;
            ObjectiveTracker tracker = ObjectiveTracker.Instance;
            if (tracker == null || !tracker.TryGet(requiredObjective, out ObjectiveState o) || !o.done) return;

            // every game drops the wall itself (players move themselves); the server walks him away for everyone
            _open = true;
            if (blocker != null) blocker.enabled = false;
            if (NetworkServer.active && brother != null) brother.ServerWalkTo(restSpot);
        }

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (_open || string.IsNullOrEmpty(blockedMessage) || NetworkClient.localPlayer == null) return;
            Vector3 me = NetworkClient.localPlayer.transform.position;
            Vector3 at = blocker != null ? blocker.bounds.center : transform.position;
            if (Vector3.Distance(me, at) > messageRange) return;

            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
            _style.normal.textColor = new Color(1f, 0.85f, 0.7f);
            GUI.Label(new Rect(0f, Screen.height * 0.5f + 90f, Screen.width, 26f), blockedMessage, _style);
        }
    }
}
