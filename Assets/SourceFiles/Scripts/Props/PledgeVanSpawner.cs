using System.Collections.Generic;
using DonkaPhiPisa.Levels;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// Server: picks which of the map's ExitPoints the Pledge Van waits at this match. The van starts the map at the
    /// team's spawn (they're inside it, and its shop opens), then drives off to that exit and waits there, dark.
    /// The pick is far from where the team started and, if there's an altar, a good run from it (80-150 m) so the
    /// escape from the Were-Donkey is a real chase; never the same exit twice in a row on a map.
    /// A map without ExitPoints keeps its old exit (LevelExitZone); a map with them has its old exit switched off.
    /// </summary>
    public static class PledgeVanSpawner
    {
        private const float MinFromSpawn = 80f, AltarIdealMin = 80f, AltarIdealMax = 150f;
        private static GameObject _van;

        /// <summary>For now the van just loops through these maps, forever (each one a new random objective).
        /// Every scene here must be in File > Build Profiles' scene list.</summary>
        public static readonly string[] MapLoop = { "Forest1", "Forest2" };
        public static bool LoopMaps = true;

        [Server]
        public static void ServerSpawn()
        {
            if (_van != null) NetworkServer.Destroy(_van);
            _van = null;

            var points = new List<ExitPoint>();
            foreach (ExitPoint p in Object.FindObjectsByType<ExitPoint>(FindObjectsSortMode.None))
                if (p.isActiveAndEnabled) points.Add(p);
            if (points.Count == 0) return; // the map's own exit stays in charge
            points.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            // skip any exit on bumpy or steep ground (unless they all are: then the smoothest one)
            float Rough(ExitPoint p) =>
                ExitPoint.MeasureGround(p.transform.position, p.transform.eulerAngles.y, out _, out _, out float sl, out float bu)
                    ? Mathf.Max(sl / ExitPoint.RuntimeMaxSlope, bu / ExitPoint.RuntimeMaxBump) : 0f;
            var level = points.FindAll(p => Rough(p) <= 1f);
            if (level.Count < points.Count)
            {
                foreach (ExitPoint p in points)
                    if (!level.Contains(p)) Debug.LogWarning($"[Van] Skipping {p.name}: the ground there is too bumpy for the van. Re-run Suggest Exit Points For Open Scene.");
                if (level.Count == 0) { points.Sort((a, b) => Rough(a).CompareTo(Rough(b))); level.Add(points[0]); }
                points = level;
            }

            GameObject prefab = Resources.Load<GameObject>(PledgeVan.PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[Van] No Pledge Van to park. Run Tools > Donka Phi Pisa > Props > Build Pledge Van.");
                return;
            }

            // the old exit (e.g. Forest2's bridge) is replaced by the van
            foreach (LevelExitZone old in Object.FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None))
                old.enabled = false;

            Vector3 spawn = SpawnAreaPicker.Current != null ? SpawnAreaPicker.Current.transform.position
                : Object.FindAnyObjectByType<NetworkStartPosition>() is NetworkStartPosition s ? s.transform.position : Vector3.zero;
            var altar = Object.FindAnyObjectByType<DonkaPhiPisa.Objectives.OldPaddle.StoneAltar>();

            // score: how far outside the good ranges it is (0 = perfect)
            float Miss(ExitPoint p)
            {
                float miss = Mathf.Max(0f, MinFromSpawn - Flat(p.transform.position, spawn));
                if (altar != null)
                {
                    float d = Flat(p.transform.position, altar.transform.position);
                    miss += Mathf.Max(0f, AltarIdealMin - d) + Mathf.Max(0f, d - AltarIdealMax);
                }
                return miss;
            }

            string key = "ExitPoint.Last." + SceneManager.GetActiveScene().name;
            int last = PlayerPrefs.GetInt(key, -1);
            float bestMiss = float.MaxValue;
            for (int i = 0; i < points.Count; i++) if (i != last || points.Count == 1) bestMiss = Mathf.Min(bestMiss, Miss(points[i]));
            // any exit close to the best counts as good; pick one of those at random
            var good = new List<int>();
            for (int i = 0; i < points.Count; i++)
                if ((i != last || points.Count == 1) && Miss(points[i]) <= bestMiss + 20f) good.Add(i);
            int pick = good[Random.Range(0, good.Count)];
            PlayerPrefs.SetInt(key, pick);
            ExitPoint chosen = points[pick];

            Vector3 at = chosen.transform.position;
            Quaternion rot = Quaternion.Euler(0f, chosen.transform.eulerAngles.y, 0f);
            // sit it on the ground: at the ground's height, tilted with any gentle slope
            if (ExitPoint.MeasureGround(at, chosen.transform.eulerAngles.y, out float groundY, out Vector3 groundUp, out _, out _))
            {
                at.y = groundY;
                rot = Quaternion.FromToRotation(Vector3.up, groundUp) * rot;
            }
            // it starts the map at the spawn with the team inside (the drop-off and the shop), then drives off to the exit
            bool dropOff = DropOffPose(out Vector3 dropAt, out Quaternion dropRot);
            _van = Object.Instantiate(prefab, dropOff ? dropAt : at, dropOff ? dropRot : rot);
            PledgeVan van = _van.GetComponent<PledgeVan>();
            van.exitPosition = at;
            van.exitRotation = rot;
            van.phase = dropOff ? PledgeVan.Phase.DropOff : PledgeVan.Phase.AtExit;
            van.nextScene = string.IsNullOrEmpty(chosen.nextScene) ? "Camp" : chosen.nextScene;
            // for now the forest maps loop forever: Forest1 -> Forest2 -> Forest1 -> ... (a fresh objective each time)
            string here = SceneManager.GetActiveScene().name;
            int loopIndex = LoopMaps ? System.Array.IndexOf(MapLoop, here) : -1;
            if (loopIndex >= 0) van.nextScene = MapLoop[(loopIndex + 1) % MapLoop.Length];
            NetworkServer.Spawn(_van);
            Debug.Log($"[Van] The Pledge Van waits at {chosen.name} ({pick + 1} of {points.Count}), " +
                      $"{Flat(at, spawn):F0} m from the spawn" + (altar != null ? $", {Flat(at, altar.transform.position):F0} m from the altar." : "."));
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>
        /// Where the van stands at the start of the map, with the team inside: in the middle of the spawn area, side-on,
        /// its sliding door toward the way the area faces. It's turned whichever way has fewer trees ahead, since it
        /// drives off forward when the shop closes. False if the map has no spawn.
        /// </summary>
        private static bool DropOffPose(out Vector3 at, out Quaternion rot)
        {
            at = default;
            rot = Quaternion.identity;
            Vector3 forward;
            if (SpawnAreaPicker.Current != null) { at = SpawnAreaPicker.Current.transform.position; forward = SpawnAreaPicker.Current.transform.forward; }
            else if (Object.FindAnyObjectByType<NetworkStartPosition>() is NetworkStartPosition s) { at = s.transform.position; forward = s.transform.forward; }
            else return false;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // driving toward -right puts the sliding door (the van's right side) toward the area's facing
            Vector3 drive = TreesAhead(at, -right) <= TreesAhead(at, right) ? -right : right;
            float yaw = Quaternion.LookRotation(drive).eulerAngles.y;
            rot = Quaternion.Euler(0f, yaw, 0f);
            if (ExitPoint.MeasureGround(at, yaw, out float groundY, out Vector3 groundUp, out _, out _))
            {
                at.y = groundY;
                rot = Quaternion.FromToRotation(Vector3.up, groundUp) * rot;
            }
            return true;
        }

        /// <summary>Trees within a couple of metres of the line 30 m ahead (the drive-off path).</summary>
        private static int TreesAhead(Vector3 from, Vector3 dir)
        {
            int n = 0;
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                {
                    Vector3 p = Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position - from;
                    p.y = 0f;
                    float along = Vector3.Dot(p, dir);
                    if (along < 2f || along > 30f) continue;
                    if ((p - dir * along).magnitude < 2.2f) n++;
                }
            }
            return n;
        }
    }
}
