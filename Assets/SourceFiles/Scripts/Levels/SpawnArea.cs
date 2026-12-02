using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// One of a map's possible starting areas. Put 3-4 of them in a map (Tools > Donka Phi Pisa > Levels >
    /// Suggest Spawn Areas For Open Scene picks good spots). Each match the host picks one of them, never the same
    /// one twice in a row on that map, and the whole team starts there together, each player on their own spot
    /// in a short row facing the way the area faces (its blue arrow).
    ///
    /// A map without any SpawnArea keeps working the old way (its NetworkStartPosition objects).
    /// </summary>
    public class SpawnArea : MonoBehaviour
    {
        [Tooltip("How many players can start here (one spot each).")]
        [Range(1, 8)] public int slots = 4;
        [Tooltip("Gap between the players' spots, in metres.")]
        public float spacing = 1.6f;

        /// <summary>The players' spots: a slightly curved row across the area's facing, each on the ground.</summary>
        public List<Pose> SlotPoses()
        {
            var poses = new List<Pose>();
            Vector3 right = transform.right, forward = transform.forward;
            right.y = 0f; forward.y = 0f;
            right.Normalize(); forward.Normalize();
            Quaternion facing = Quaternion.LookRotation(forward);
            for (int i = 0; i < slots; i++)
            {
                float side = (i - (slots - 1) * 0.5f) * spacing;
                Vector3 p = transform.position + right * side - forward * (Mathf.Abs(side) * 0.25f); // gentle arc
                p.y = GroundAt(p) + 0.1f;
                poses.Add(new Pose(p, facing));
            }
            return poses;
        }

        /// <summary>The ground height at <paramref name="p"/>: the terrain's, else whatever a raycast down hits, else p's own height.</summary>
        private static float GroundAt(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            return Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point.y : p.y;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.45f);
            foreach (Pose pose in SlotPoses())
            {
                Gizmos.DrawWireSphere(pose.position + Vector3.up * 0.9f, 0.35f);
                Gizmos.DrawLine(pose.position, pose.position + Vector3.up * 1.8f);
            }
            Gizmos.color = new Color(0.3f, 0.6f, 1f);
            Vector3 c = transform.position + Vector3.up * 0.2f, f = transform.forward;
            f.y = 0f; f.Normalize();
            Gizmos.DrawLine(c, c + f * 3f);
            Gizmos.DrawLine(c + f * 3f, c + f * 2.4f + Quaternion.Euler(0f, 90f, 0f) * f * 0.5f);
            Gizmos.DrawLine(c + f * 3f, c + f * 2.4f - Quaternion.Euler(0f, 90f, 0f) * f * 0.5f);
        }
    }

    /// <summary>
    /// When a map loads, picks which SpawnArea the team starts at and turns that area into the map's start
    /// positions (one NetworkStartPosition per player, handed out in turn), before anyone is placed.
    /// </summary>
    public static class SpawnAreaPicker
    {
        private static readonly Dictionary<string, int> LastPick = new Dictionary<string, int>();
        private static Scene _done; // the map already set up (Boot and sceneLoaded can both report the first one)

        /// <summary>The area picked for the current map (null on a map without SpawnAreas).</summary>
        public static SpawnArea Current { get; private set; }

        // the project enters Play mode without reloading scripts or the scene, so what the picker remembers from the
        // last Play would carry over (and it would think this map was already set up): forget it at every Play
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlay()
        {
            _done = default;
            Current = null;
            LastPick.Clear(); // the last pick is also kept in PlayerPrefs, so no repeats across Plays
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        /// <summary>
        /// Every game, as a map loads: picks one of its SpawnAreas (not the same as last time), hides the map's own start
        /// positions and makes one per player at the chosen area, handed out in turn.
        /// </summary>
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // done as soon as the map loads, even before Host is pressed (starting Play straight in a map loads it
            // first, and hosting doesn't load it again). Only the host's start positions are ever used, so a joining
            // player's game doing this too changes nothing.
            if (mode != LoadSceneMode.Single || !scene.IsValid() || scene == _done) return;
            _done = scene;

            var areas = new List<SpawnArea>();
            foreach (SpawnArea a in Object.FindObjectsByType<SpawnArea>(FindObjectsSortMode.None))
                if (a.gameObject.scene == scene && a.isActiveAndEnabled) areas.Add(a);
            Current = null;
            if (areas.Count == 0) return;
            areas.Sort((x, y) => string.CompareOrdinal(x.name, y.name)); // stable order, so "last pick" means the same area

            // a different area from last time on this map (if there's more than one); remembered between sessions
            string key = "SpawnArea.Last." + scene.name;
            int last = LastPick.TryGetValue(scene.name, out int l) ? l : PlayerPrefs.GetInt(key, -1);
            int pick = Random.Range(0, areas.Count);
            if (areas.Count > 1)
                while (pick == last) pick = Random.Range(0, areas.Count);
            LastPick[scene.name] = pick;
            PlayerPrefs.SetInt(key, pick);
            SpawnArea chosen = areas[pick];
            Current = chosen;

            // retire the map's own start positions, then make one per player at the chosen area
            foreach (NetworkStartPosition old in Object.FindObjectsByType<NetworkStartPosition>(FindObjectsSortMode.None))
            {
                NetworkManager.UnRegisterStartPosition(old.transform);
                old.gameObject.SetActive(false);
            }
            var parent = new GameObject("[Spawn: " + chosen.name + "]").transform;
            SceneManager.MoveGameObjectToScene(parent.gameObject, scene);
            List<Pose> poses = chosen.SlotPoses();
            for (int i = 0; i < poses.Count; i++)
            {
                var slot = new GameObject($"SpawnSlot_{i + 1}");
                slot.transform.SetParent(parent, false);
                slot.transform.SetPositionAndRotation(poses[i].position, poses[i].rotation);
                slot.AddComponent<NetworkStartPosition>(); // registers itself with the NetworkManager
            }
            if (NetworkManager.singleton != null) NetworkManager.singleton.playerSpawnMethod = PlayerSpawnMethod.RoundRobin;
            Debug.Log($"[Spawn] {scene.name}: the team starts at {chosen.name} ({pick + 1} of {areas.Count}).");
        }
    }
}
