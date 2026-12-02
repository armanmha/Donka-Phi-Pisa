using System.Collections;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Props;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The one calm frat brother in the game: he keeps the campfire at Anita's Camp. He doesn't haze anyone or say
    /// anything; he just stands across the fire from the van, watching the pledges. CampVan calls ServerSpawn.
    /// </summary>
    public static class CampBrother
    {
        /// <summary>Server: the brother stands across the campfire from the van, facing it. Calm (scripted: no hazing).</summary>
        public static IEnumerator ServerSpawn(Scene scene)
        {
            FratBrotherSpawning settings = FratBrotherSpawner.Settings;
            if (settings == null || settings.prefab == null) yield break;
            if (Object.FindAnyObjectByType<FratBrotherNPC>() != null) yield break; // one already there
            yield return RuntimeNavMesh.BuildAsync(); // he needs walkable ground to stand on
            if (!NetworkServer.active || SceneManager.GetActiveScene() != scene) yield break;

            PledgeVan van = Object.FindAnyObjectByType<PledgeVan>();
            GameObject fire = GameObject.Find("Campfire");
            Vector3 centre = fire != null ? fire.transform.position
                : van != null ? van.transform.position + van.transform.forward * 6f : Vector3.zero;
            // across the fire from the van, so he faces the team as they climb out
            Vector3 away = Vector3.forward;
            if (van != null)
            {
                away = centre - van.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                away.Normalize();
            }
            Vector3 spot = centre + away * 2.2f;
            if (Physics.Raycast(spot + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) spot.y = hit.point.y;

            GameObject go = Object.Instantiate(settings.prefab, spot, Quaternion.LookRotation(-away));
            if (go.TryGetComponent(out FratBrotherNPC npc)) npc.scriptedOnly = true; // stands where he is: no hiding, stalking or hazing
            NetworkServer.Spawn(go);
            Debug.Log($"[Camp] A brother is keeping the campfire at {spot}.");
        }
    }
}
