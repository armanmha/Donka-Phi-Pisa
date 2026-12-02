using System.Collections;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// Puts the Pledge Van in Anita's Camp scene when it loads (the host does it; the Camp has no objectives, so the
    /// forest maps' spawner never runs there). The team wakes up in it, its shop opens once everyone's out, and it
    /// then drives off to wait at the end of the firefly trail, the only way out (PledgeVanSpawner.ServerSpawnCamp).
    /// Also puts the brother by the campfire (CampBrother) and the Paddle Tree beside it (CampPaddleTree).
    /// Creates itself; no scene setup.
    /// </summary>
    public class CampVan : MonoBehaviour
    {
        private static CampVan _instance;

        /// <summary>Makes the one Camp Van object (kept across scenes) at start-up and checks every scene that loads from now on.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Camp Van");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<CampVan>();
            SceneManager.sceneLoaded += _instance.OnSceneLoaded;
            _instance.OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || scene.name != PledgeVanSpawner.CampScene) return;
            StopAllCoroutines();
            StartCoroutine(SpawnWhenHosting(scene));
        }

        /// <summary>Host: waits for hosting to start, then spawns the van (unless one is already in the scene) and the campfire
        /// brother.</summary>
        private IEnumerator SpawnWhenHosting(Scene scene)
        {
            // hosting may start a while after the scene loads (pressing Host in the editor)
            while (!NetworkServer.active) yield return null;
            yield return null; // let the scene's own networked objects spawn first
            if (SceneManager.GetActiveScene() != scene) yield break;
            if (FindAnyObjectByType<PledgeVan>() == null) PledgeVanSpawner.ServerSpawnCamp(); // unless one's placed by hand
            yield return DonkaPhiPisa.Levels.CampBrother.ServerSpawn(scene); // the brother keeping the fire
            yield return DonkaPhiPisa.Levels.CampPaddleTree.ServerSpawn(scene); // where dead teammates are brought back
        }
    }
}
