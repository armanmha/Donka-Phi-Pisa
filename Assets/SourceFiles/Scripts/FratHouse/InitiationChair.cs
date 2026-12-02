using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Flashlight;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// A chair in the basement hazing room. [E] Sit (only once you've put new batteries in your flashlight, R).
    /// While seated you can look around but not walk; Jump gets you back up. Once every living pledge is sitting in one
    /// of these chairs, everyone's screen fades to black and the host loads the next level (the forest).
    /// (The kidnapping cutscene will go between the fade and the load later.)
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    [AddComponentMenu("Donka Phi Pisa/Initiation Chair")]
    public class InitiationChair : NetworkBehaviour, IInteractable
    {
        [Tooltip("Where the seated player is put (their feet), facing this object's forward.")]
        public Transform seatPoint;

        [Tooltip("Scene loaded once every pledge is seated. Must be in File > Build Profiles' scene list.")]
        public string nextScene = "Forest1";
        [Tooltip("Seconds to fade to black, then how long it stays black before the level loads.")]
        public float fadeTime = 1.5f;
        public float holdBlack = 0.75f;

        /// <summary>Who's sitting here (synced), or null.</summary>
        [SyncVar] public NetworkIdentity occupant;

        private static readonly List<InitiationChair> All = new List<InitiationChair>();
        private static bool _leaving;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public override void OnStartServer() => _leaving = false;

        // ---------------- interaction ----------------

        public string GetPrompt(PlayerInteractor player) =>
            HasNewBatteries(player) ? "Sit" : "Sit (put new batteries in your flashlight first)";

        public bool CanInteract(PlayerInteractor player) =>
            occupant == null && !_leaving && player != null && SeatOf(player.netIdentity) == null;

        /// <summary>
        /// Server: sits the player down if the chair's free and they've put new batteries in (otherwise tells them to),
        /// reports the seat to the objectives, then checks whether everyone's seated.
        /// </summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            if (occupant != null || _leaving || player == null || SeatOf(player.netIdentity) != null) return;
            if (!HasNewBatteries(player))
            {
                if (player.TryGetComponent(out PlayerInventory inventory))
                    inventory.TargetShowMessage($"Put new batteries in your flashlight first [{Keybinds.KeyName(GameAction.Reload)}]");
                return;
            }
            occupant = player.netIdentity;
            ObjectiveTracker.ServerReport(ObjectiveEvents.SeatTaken);
            ServerCheckEveryoneSeated();
        }

        /// <summary>Has this player swapped fresh batteries into their flashlight (R) yet?</summary>
        private static bool HasNewBatteries(PlayerInteractor player)
        {
            PlayerFlashlight light = player != null ? player.GetComponent<PlayerFlashlight>() : null;
            return light == null || light.swappedBattery; // no flashlight component: don't lock anyone out
        }

        private static InitiationChair SeatOf(NetworkIdentity who)
        {
            if (who == null) return null;
            foreach (InitiationChair c in All)
                if (c != null && c.occupant == who) return c;
            return null;
        }

        [Command(requiresAuthority = false)]
        private void CmdStandUp(NetworkConnectionToClient sender = null)
        {
            if (_leaving || occupant == null || occupant.connectionToClient != sender) return;
            occupant = null;
        }

        // ---------------- everyone seated -> the forest ----------------

        /// <summary>Server: once every living pledge is in a chair, starts the fade out and the load into the next level (only once).</summary>
        [Server]
        private void ServerCheckEveryoneSeated()
        {
            int pledges = 0;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                pledges++;
                if (SeatOf(p.netIdentity) == null) return; // someone's still standing
            }
            if (pledges == 0 || _leaving) return;
            _leaving = true;
            StartCoroutine(ServerLeave());
        }

        [Server]
        private IEnumerator ServerLeave()
        {
            RpcFadeOut(fadeTime);
            yield return new WaitForSeconds(fadeTime + holdBlack);
            // TODO: the kidnapping cutscene goes here
            NetworkManager.singleton.ServerChangeScene(nextScene);
        }

        [ClientRpc]
        private void RpcFadeOut(float seconds) => ScreenFader.FadeOut(seconds, fadeInOnNextScene: true);

        // ---------------- the seated player (their own game) ----------------

        private bool _snappedFacing;

        /// <summary>
        /// On the seated player's own game: pins them to the seat every frame (turning them to face forward once),
        /// and Jump asks the server to stand them up.
        /// </summary>
        private void LateUpdate()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null || occupant != me) { _snappedFacing = false; return; }

            // keep them in the chair: put them back on the seat every frame (they can still look around)
            CharacterController body = me.GetComponentInChildren<CharacterController>();
            Transform t = body != null ? body.transform : me.transform;
            Transform seat = seatPoint != null ? seatPoint : transform;
            if (body != null) body.enabled = false;
            t.position = seat.position;
            if (!_snappedFacing) { t.rotation = Quaternion.Euler(0f, seat.eulerAngles.y, 0f); _snappedFacing = true; }
            if (body != null) body.enabled = true;

            if (!_leaving && !Keybinds.Blocked && Keybinds.Pressed(GameAction.Jump)) CmdStandUp();
        }

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null || occupant != me || _leaving || ScreenFader.Alpha > 0.01f) return;
            float s = HudTheme.Scale;
            HudTheme.Prompts(Screen.width / 2f, Screen.height - 220f * s, 26f, TextAnchor.MiddleCenter,
                Keybinds.KeyName(GameAction.Jump), "Get up");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _leaving = false;
    }
}
