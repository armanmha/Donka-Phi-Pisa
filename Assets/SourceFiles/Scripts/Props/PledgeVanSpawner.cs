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

        /// <summary>Server: picks the exit the van will wait at (level ground, the right distances, not last time's), spawns it
        /// at the drop-off spot with the team inside, and sets where it goes next. Does nothing on a map without ExitPoints.</summary>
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
            // with Anita's Camp in the game, the van takes the team there instead, and the shop is at the Camp
            if (CampInRotation && here != CampScene)
            {
                van.nextScene = CampScene;
                van.shopHere = false;
            }
            NetworkServer.Spawn(_van);
            Debug.Log($"[Van] The Pledge Van waits at {chosen.name} ({pick + 1} of {points.Count}), " +
                      $"{Flat(at, spawn):F0} m from the spawn" + (altar != null ? $", {Flat(at, altar.transform.position):F0} m from the altar." : "."));
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>Anita's Camp: the stop between forest maps. The forest vans go there, and its own van runs the shop.</summary>
        public const string CampScene = "Camp";

        /// <summary>The Camp is in the build, so runs go Forest -> Camp -> Forest (and the shop is at the Camp).</summary>
        public static bool CampInRotation => Application.CanStreamedLevelBeLoaded(CampScene);

        /// <summary>
        /// Server: the Camp's van, the only way out of the Camp. It's parked by the campfire with the team inside (the same
        /// clear-of-trees search as a forest drop-off) and opens its shop once everyone's out. When nobody's near it any
        /// more (or after a while) it drives off and waits at the end of the firefly trail, where the Camp's old walk-out
        /// exit was, headlights back toward the camp; the fireflies light up the way to it (CampFireflyTrail). Climbing in
        /// there takes the team to the other forest map. The old exit zone is switched off.
        /// </summary>
        [Server]
        public static void ServerSpawnCamp()
        {
            GameObject prefab = Resources.Load<GameObject>(PledgeVan.PrefabResource);
            if (prefab == null || !DropOffPose(out Vector3 at, out Quaternion rot)) return;
            if (_van != null) NetworkServer.Destroy(_van);

            // the van is the only way out now: the old walk-out exit is off (its spot is where the van waits)
            Vector3? trailEnd = null;
            foreach (LevelExitZone zone in Object.FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None))
            {
                trailEnd = zone.transform.position;
                zone.enabled = false;
            }

            _van = Object.Instantiate(prefab, at, rot);
            PledgeVan van = _van.GetComponent<PledgeVan>();
            van.phase = PledgeVan.Phase.DropOff;
            van.fromCamp = true;
            van.staysParked = false;
            van.drivesTrail = true;
            van.nextScene = NextForestFromCamp();
            if (trailEnd.HasValue && TrailEndPose(trailEnd.Value, at, out Vector3 exitAt, out Quaternion exitRot))
            {
                van.exitPosition = exitAt;
                van.exitRotation = exitRot;
            }
            else
            {
                van.exitPosition = at; // nowhere to go: it leaves from the campfire
                van.exitRotation = rot;
                Debug.LogWarning("[Van] No clear spot at the end of the Camp's firefly trail: the van waits by the campfire instead.");
            }
            NetworkServer.Spawn(_van);
            Debug.Log($"[Van] The Camp's van (with the shop) is parked at {at}; it'll wait at {van.exitPosition}. Next stop: {van.nextScene}.");
        }

        /// <summary>The forest after the one the team just left (Forest1 -> Forest2 -> Forest1...); Forest1 if unknown.</summary>
        public static string NextForestFromCamp()
        {
            int last = System.Array.IndexOf(MapLoop, LevelExitZone.LastLevel);
            return MapLoop[(last + 1 + MapLoop.Length) % MapLoop.Length];
        }

        /// <summary>
        /// Where the Camp's van waits: as close to the end of the firefly trail as it fits (clear of trees and anything
        /// solid, on flat ground), facing on along the trail, the way it drove in (away from the camp).
        /// </summary>
        private static bool TrailEndPose(Vector3 end, Vector3 camp, out Vector3 at, out Quaternion rot)
        {
            at = default;
            rot = Quaternion.identity;
            Vector3 toCamp = camp - end;
            toCamp.y = 0f;
            float baseYaw = toCamp.sqrMagnitude > 0.01f ? Quaternion.LookRotation(-toCamp).eulerAngles.y : 0f; // nose away from camp
            List<Vector3> trees = TreesNear(end, 40f);
            Physics.SyncTransforms();
            float best = float.MaxValue;
            foreach (Vector3 offset in Offsets())
                foreach (float turnBy in new[] { 0f, -15f, 15f, -30f, 30f, -45f, 45f })
                {
                    Vector3 p = end + offset;
                    float yaw = baseYaw + turnBy;
                    Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                    if (!Clear(p, turn * Vector3.forward, turn * Vector3.right, trees)) continue;
                    if (!ExitPoint.MeasureGround(p, yaw, out float groundY, out Vector3 groundUp, out float slope, out float bump)) continue;
                    if (slope > ExitPoint.RuntimeMaxSlope || bump > ExitPoint.RuntimeMaxBump) continue;
                    if (!SolidClear(new Vector3(p.x, groundY, p.z), turn)) continue;
                    float score = offset.magnitude + Mathf.Abs(turnBy) / 15f + slope * 0.15f;
                    if (score >= best) continue;
                    best = score;
                    at = new Vector3(p.x, groundY, p.z);
                    rot = Quaternion.FromToRotation(Vector3.up, groundUp) * turn;
                }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Where the van stands at the start of the map, with the team inside. It's searched for around the spawn (its
        /// middle, then rings out to 8 m, at 24 headings) so that nothing is ever in the way of the brothers' shop:
        /// the van itself, the space behind its back doors where the team stands to shop, and the space outside its
        /// sliding door where they climb out must all be clear of trees and anything solid, on ground flat enough to
        /// park on. Of the spots that pass, it takes the best: near the middle of the spawn, sliding door toward the
        /// way the team faces, and a clear road ahead (it drives off forward when the shop closes).
        /// False if the map has no spawn.
        /// </summary>
        private static bool DropOffPose(out Vector3 at, out Quaternion rot)
        {
            at = default;
            rot = Quaternion.identity;
            Vector3 centre, facing;
            if (SpawnAreaPicker.Current != null) { centre = SpawnAreaPicker.Current.transform.position; facing = SpawnAreaPicker.Current.transform.forward; }
            else if (Object.FindAnyObjectByType<NetworkStartPosition>() is NetworkStartPosition s) { centre = s.transform.position; facing = s.transform.forward; }
            else return false;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;
            facing.Normalize();

            List<Vector3> trees = TreesNear(centre, 60f);
            Physics.SyncTransforms();
            float bestScore = float.MaxValue;
            bool found = false;
            foreach (Vector3 offset in Offsets())
            {
                Vector3 p = centre + offset;
                for (int h = 0; h < 24; h++)
                {
                    float yaw = h * 15f;
                    Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                    Vector3 fwd = turn * Vector3.forward, right = turn * Vector3.right;
                    if (!Clear(p, fwd, right, trees)) continue;
                    if (!ExitPoint.MeasureGround(p, yaw, out float groundY, out Vector3 groundUp, out float slope, out float bump)) continue;
                    if (slope > ExitPoint.RuntimeMaxSlope || bump > ExitPoint.RuntimeMaxBump) continue;
                    if (!SolidClear(new Vector3(p.x, groundY, p.z), turn)) continue;

                    // the best of the clear ones: close to the middle, door toward the team's facing, a clear road ahead
                    float doorOff = Vector3.Angle(right, facing) / 45f;
                    float score = offset.magnitude * 0.6f + doorOff + TreesAhead(trees, p, fwd) * 2f + slope * 0.15f;
                    if (score >= bestScore) continue;
                    bestScore = score;
                    found = true;
                    at = new Vector3(p.x, groundY, p.z);
                    rot = Quaternion.FromToRotation(Vector3.up, groundUp) * turn;
                }
            }
            if (found)
            {
                Debug.Log($"[Van] Drop-off spot {Flat(at, centre):F1} m from the middle of the spawn: the shop's clear.");
                return true;
            }

            // nowhere fully clear (a very crowded spawn): the middle, turned toward the clearer road, as before
            Debug.LogWarning("[Van] No spot near the spawn where the van and its shop are clear of trees: parking in the middle anyway. " +
                             "Move the spawn area somewhere more open.");
            Vector3 side = Vector3.Cross(Vector3.up, facing);
            Vector3 drive = TreesAhead(trees, centre, -side) <= TreesAhead(trees, centre, side) ? -side : side;
            float y = Quaternion.LookRotation(drive).eulerAngles.y;
            at = centre;
            rot = Quaternion.Euler(0f, y, 0f);
            if (ExitPoint.MeasureGround(at, y, out float gy, out Vector3 up, out _, out _))
            {
                at.y = gy;
                rot = Quaternion.FromToRotation(Vector3.up, up) * rot;
            }
            return true;
        }

        // the van's footprint and the space it needs, in metres around its middle (forward along it, right across it;
        // it's 2.3 m wide once widened, 5.9 m bumper to bumper)
        private const float HalfWidth = 1.2f, NoseAhead = 2.9f, TailBehind = 3.1f;
        private const float ShopDepth = 3.2f, ShopHalfWidth = 1.5f;      // behind the back doors: where the team shops
        private const float DoorOut = 2.4f, DoorFrom = -1.5f, DoorTo = 0.4f; // outside the sliding door (the right side)
        private const float TreeClearance = 0.7f;                         // a trunk's own size, and a little room

        /// <summary>Nudges to try round a spot, nearest first: none, then rings of 12 at 2, 4, 6 and 8 m.</summary>
        private static IEnumerable<Vector3> Offsets()
        {
            yield return Vector3.zero;
            foreach (float r in new[] { 2f, 4f, 6f, 8f })
                for (int i = 0; i < 12; i++)
                {
                    float a = (i + (r % 4f == 0f ? 0.5f : 0f)) / 12f * Mathf.PI * 2f;
                    yield return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                }
        }

        /// <summary>No tree trunk in the van's footprint, behind its back doors, or outside its sliding door.</summary>
        private static bool Clear(Vector3 p, Vector3 fwd, Vector3 right, List<Vector3> trees)
        {
            foreach (Vector3 t in trees)
            {
                Vector3 d = t - p;
                float along = Vector3.Dot(d, fwd), across = Vector3.Dot(d, right);
                if (Inside(along, across, -TailBehind, NoseAhead, -HalfWidth, HalfWidth)) return false;                   // the van
                if (Inside(along, across, -TailBehind - ShopDepth, -TailBehind, -ShopHalfWidth, ShopHalfWidth)) return false; // the shop
                if (Inside(along, across, DoorFrom, DoorTo, HalfWidth, HalfWidth + DoorOut)) return false;                 // the door
            }
            return true;
        }

        private static bool Inside(float along, float across, float a0, float a1, float c0, float c1) =>
            along > a0 - TreeClearance && along < a1 + TreeClearance && across > c0 - TreeClearance && across < c1 + TreeClearance;

        /// <summary>Nothing solid (a rock, a log, a building) in the same three spaces, from knee height up.</summary>
        private static bool SolidClear(Vector3 ground, Quaternion turn)
        {
            Vector3 Box(float a0, float a1, float c0, float c1, out Vector3 half)
            {
                half = new Vector3((c1 - c0) * 0.5f, 0.9f, (a1 - a0) * 0.5f);
                return ground + turn * new Vector3((c0 + c1) * 0.5f, 1.4f, (a0 + a1) * 0.5f);
            }
            var spaces = new[]
            {
                Box(-TailBehind, NoseAhead, -HalfWidth, HalfWidth, out Vector3 h0),
                Box(-TailBehind - ShopDepth, -TailBehind, -ShopHalfWidth, ShopHalfWidth, out Vector3 h1),
                Box(DoorFrom, DoorTo, HalfWidth, HalfWidth + DoorOut, out Vector3 h2),
            };
            var halves = new[] { h0, h1, h2 };
            for (int i = 0; i < spaces.Length; i++)
                foreach (Collider c in Physics.OverlapBox(spaces[i], halves[i], turn, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (c is TerrainCollider) continue;                                           // the ground itself
                    if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue; // loose things get pushed
                    if (c.GetComponentInParent<CharacterController>() != null) continue;           // players
                    if (c.GetComponentInParent<PledgeVan>() != null) continue;                     // an old van being replaced
                    return false;
                }
            return true;
        }

        /// <summary>Every terrain tree within <paramref name="radius"/> of a point (world positions).</summary>
        private static List<Vector3> TreesNear(Vector3 p, float radius)
        {
            var list = new List<Vector3>();
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                {
                    Vector3 w = Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position;
                    if (Flat(w, p) < radius) list.Add(w);
                }
            }
            return list;
        }

        /// <summary>Trees within a couple of metres of the line 30 m ahead (the drive-off path).</summary>
        private static int TreesAhead(List<Vector3> trees, Vector3 from, Vector3 dir)
        {
            int n = 0;
            foreach (Vector3 t in trees)
            {
                Vector3 p = t - from;
                p.y = 0f;
                float along = Vector3.Dot(p, dir);
                if (along < 2f || along > 30f) continue;
                if ((p - dir * along).magnitude < 2.2f) n++;
            }
            return n;
        }
    }
}
