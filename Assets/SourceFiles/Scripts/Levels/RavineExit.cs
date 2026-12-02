using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The ravine exit (the plank bridge over the ravine on Forest1 / Forest2, and its MapExitZone) is switched off for
    /// now: the Pledge Van is the way out. On every game, as each map loads, the bridge's planks are hidden (so you can't
    /// cross) and its exit zone is turned off. Nothing in the scenes is changed: set <see cref="Enabled"/> to true to
    /// bring the bridge back.
    /// </summary>
    public static class RavineExit
    {
        /// <summary>Is the ravine bridge a way out? (False: the van is the only exit.)</summary>
        public const bool Enabled = false;

        private const string BridgeName = "Exit Bridge";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply(scene);

        /// <summary>Unless enabled: hides the "Exit Bridge" planks in <paramref name="scene"/> and turns off its exit zone.</summary>
        private static void Apply(Scene scene)
        {
            if (Enabled || !scene.IsValid() || !scene.isLoaded) return;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform bridge = FindDeep(root.transform, BridgeName);
                if (bridge == null) continue;
                foreach (Transform child in bridge)
                {
                    // the planks are plain scene objects: hide them (and their colliders) on every game
                    if (child.name.StartsWith("Plank")) child.gameObject.SetActive(false);
                }
                // the exit zone is networked: leave the object alone, just stop it from working
                foreach (LevelExitZone zone in bridge.GetComponentsInChildren<LevelExitZone>(true)) zone.enabled = false;
            }
        }

        /// <summary>The first object named <paramref name="name"/> at or anywhere under <paramref name="t"/> (null if none).</summary>
        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                Transform found = FindDeep(c, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
