using System.Collections;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.Serialization;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The way out of a map. Once every living player is standing inside this object's collider, everyone's screen
    /// fades to black and the host loads the next level (works like InitiationChair, but with an area instead of chairs).
    /// Players standing in it while waiting see "Waiting for teammates (2/4)".
    ///
    /// Setup: an object with a Box Collider (Is Trigger on) covering the exit area, a NetworkIdentity, and this.
    /// The next scene must be in File > Build Profiles' scene list.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [RequireComponent(typeof(NetworkIdentity))]
    [AddComponentMenu("Donka Phi Pisa/Level Exit Zone")]
    public class LevelExitZone : NetworkBehaviour
    {
        [Tooltip("Scene loaded once every living player is inside. Must be in File > Build Profiles' scene list.")]
        public string nextScene = "Camp";

        [Tooltip("If not empty, players go to the scene after the one they last came from, in list order " +
                 "(e.g. Forest1, Forest2 -> alternates). Overrides Next Scene. Each must be in the scene list.")]
        [FormerlySerializedAs("randomNextScenes")]
        public string[] alternateNextScenes;

        // the map players last left through a normal exit (e.g. "Forest1"), so the camp exit knows which comes next
        private static string _lastLevel;

        /// <summary>Server: the team left this map some other way (the Pledge Van), so the camp exit still alternates.</summary>
        public static void NoteLeft(string level) => _lastLevel = level;

        /// <summary>The map the team last left (e.g. "Forest1"), so the Camp's van knows which forest comes next.</summary>
        public static string LastLevel => _lastLevel;

        [Tooltip("Seconds to fade to black, then how long it stays black before the level loads.")]
        public float fadeTime = 1.5f;
        public float holdBlack = 0.75f;

        // synced so every player's HUD can show the count
        [SyncVar] private int _inside;
        [SyncVar] private int _needed;

        private Collider _zone;
        private bool _leaving;

        private void Awake()
        {
            _zone = GetComponent<Collider>();
        }

        // ---------------- server: is everyone here? ----------------

        /// <summary>Server: counts the living players inside the zone (synced for the HUD) and starts leaving once they all are.</summary>
        private void Update()
        {
            if (!isServer || _leaving) return;

            int inside = 0, needed = 0;
            foreach (PlayerHealth player in PlayerHealth.ServerPlayers)
            {
                if (player == null || player.isDead) continue; // dead players can't walk here, so don't wait for them
                needed++;
                if (IsInside(player)) inside++;
            }

            _inside = inside;
            _needed = needed;

            if (needed > 0 && inside == needed)
            {
                _leaving = true;
                StartCoroutine(ServerLeave());
            }
        }

        /// <summary>Server: fades everyone to black, saves what the team carries over, then loads the next scene.</summary>
        [Server]
        private IEnumerator ServerLeave()
        {
            RpcFadeOut(fadeTime);
            yield return new WaitForSeconds(fadeTime + holdBlack);
            // what everyone's holding (anything bought at the camp's van) and their health come along to the next map
            if (RunEnding.ServerLeftMap()) yield break; // the second forest: the run's won
            DonkaPhiPisa.Junk.MapCarryOver.ServerLeavingMap();
            NetworkManager.singleton.ServerChangeScene(PickScene());
        }

        // decided on the server only, so every player is sent to the same scene
        [Server]
        private string PickScene()
        {
            if (alternateNextScenes == null || alternateNextScenes.Length == 0)
            {
                _lastLevel = gameObject.scene.name; // e.g. leaving Forest1 for Camp
                return nextScene;
            }

            // the one after the map they last left; not in the list (or unknown) -> IndexOf is -1, so the first entry
            int last = System.Array.IndexOf(alternateNextScenes, _lastLevel);
            return alternateNextScenes[(last + 1) % alternateNextScenes.Length];
        }

        [ClientRpc]
        private void RpcFadeOut(float seconds) => ScreenFader.FadeOut(seconds, fadeInOnNextScene: true);

        private bool IsInside(PlayerHealth player)
        {
            Vector3 body = player.transform.position + Vector3.up * 0.9f; // roughly the waist
            // ClosestPoint returns the point itself when it's inside the collider
            return (_zone.ClosestPoint(body) - body).sqrMagnitude < 0.0001f;
        }

        // ---------------- HUD (every player's own screen) ----------------

        /// <summary>Shows "Waiting for teammates (2/4)" to a living player standing in the zone while others are still missing.</summary>
        private void OnGUI()
        {
            if (PauseMenu.IsOpen || _leaving || _needed <= 1) return; // nothing to wait for when you're alone
            if (_inside == 0 || _inside >= _needed) return;

            // only show it to players standing in the zone
            NetworkIdentity me = NetworkClient.localPlayer;
            PlayerHealth myHealth = me != null ? me.GetComponentInChildren<PlayerHealth>() : null;
            if (myHealth == null || myHealth.isDead || !IsInside(myHealth)) return;

            float s = HudTheme.Scale;
            HudTheme.Text(new Rect(0, Screen.height * 0.5f + 90f * s, Screen.width, 30f * s),
                $"Waiting for teammates ({_inside}/{_needed})", HudTheme.Body(22f), HudTheme.White);
        }

        private void OnDrawGizmos()
        {
            Collider c = GetComponent<Collider>();
            if (c == null) return;
            Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.25f);
            Gizmos.DrawCube(c.bounds.center, c.bounds.size);
        }
    }
}
