using System.Collections.Generic;
using DonkaPhiPisa.Props;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The Camp's firefly trail (every game, nothing networked): the "Firefly Bundle" objects start out dark. When the
    /// Camp's van drives down the trail (PledgeVan.DriveTrail steers along them, TrailPoints), each bundle lights up as
    /// the van passes it, so the fireflies are left glowing behind it all the way to where it parks. Anyone who joins
    /// after it's parked sees the whole trail lit. Also switches off the
    /// Camp's old walk-out exit on this game (its count on screen): the van is the only way out now. Creates itself.
    /// </summary>
    public class CampFireflyTrail : MonoBehaviour
    {
        private const string BundlePrefix = "Firefly Bundle";
        private const float LightWhenWithin = 7f; // a bundle lights up when the van passes this close (m)

        private static CampFireflyTrail _instance;
        private readonly List<GameObject> _bundles = new List<GameObject>();
        private bool _setUp, _lighting;
        private readonly HashSet<GameObject> _litSet = new HashSet<GameObject>();

        /// <summary>
        /// The road down the trail from <paramref name="from"/> to <paramref name="to"/>: from, then every firefly bundle
        /// that lies between them (in order along the way), then to. Flat positions (the van finds the ground itself).
        /// </summary>
        public static List<Vector3> TrailPoints(Vector3 from, Vector3 to)
        {
            var points = new List<Vector3> { from };
            Vector3 line = to - from;
            line.y = 0f;
            float length = line.magnitude;
            var between = new List<(float along, Vector3 p)>();
            if (length > 1f)
            {
                Vector3 dir = line / length;
                foreach (GameObject b in FindBundles())
                {
                    Vector3 d = b.transform.position - from;
                    d.y = 0f;
                    float along = Vector3.Dot(d, dir);
                    if (along > 3f && along < length - 3f) between.Add((along, new Vector3(b.transform.position.x, from.y, b.transform.position.z)));
                }
            }
            between.Sort((a, b) => a.along.CompareTo(b.along));
            foreach ((float _, Vector3 p) in between) points.Add(p);
            points.Add(to);
            return points;
        }

        /// <summary>Every "Firefly Bundle" object in the open scene, switched off ones included.</summary>
        private static List<GameObject> FindBundles()
        {
            var list = new List<GameObject>();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith(BundlePrefix)) list.Add(t.gameObject);
            return list;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Camp Firefly Trail");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<CampFireflyTrail>();
            SceneManager.sceneLoaded += (_, __) => { if (_instance != null) _instance.Reset(); };
        }

        private void Reset()
        {
            _bundles.Clear();
            _setUp = _lighting = false;
            _litSet.Clear();
        }

        /// <summary>
        /// On the Camp only: sets the trail up once the van exists, then lights each bundle as the van drives past it
        /// (and all of them once it's parked at the exit).
        /// </summary>
        private void Update()
        {
            if (SceneManager.GetActiveScene().name != PledgeVanSpawner.CampScene || !NetworkClient.active) return;
            PledgeVan van = FindAnyObjectByType<PledgeVan>();
            if (!_setUp)
            {
                if (van == null) return; // wait for the van, so the trail can run from it
                SetUp(van);
            }
            if (!_lighting && (van.phase == PledgeVan.Phase.Departing || van.phase == PledgeVan.Phase.AtExit))
            {
                _lighting = true;
                if (van.phase == PledgeVan.Phase.AtExit) LightAll(); // joined late (or it's already parked): all lit
            }
            if (!_lighting || _litSet.Count == _bundles.Count) return;
            if (van.phase == PledgeVan.Phase.AtExit) { LightAll(); return; } // parked: anything it didn't pass lights up too
            // the ones it's driving past light up behind it (and any nearer the camp than those, so none are skipped)
            Vector3 at = van.transform.position;
            int furthest = -1;
            for (int i = 0; i < _bundles.Count; i++)
                if (_bundles[i] != null && Flat(_bundles[i].transform.position, at) < LightWhenWithin) furthest = i;
            for (int i = 0; i <= furthest; i++) Light(_bundles[i]);
        }

        /// <summary>
        /// Once per Camp load: switches off the old walk-out exits, collects the bundles sorted nearest the van first,
        /// and turns them all dark.
        /// </summary>
        private void SetUp(PledgeVan van)
        {
            _setUp = true;
            foreach (LevelExitZone zone in FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None)) zone.enabled = false;

            _bundles.AddRange(FindBundles());
            // from the camp (the van's drop-off) out along the trail
            Vector3 from = van.transform.position;
            _bundles.Sort((a, b) => Flat(a.transform.position, from).CompareTo(Flat(b.transform.position, from)));
            foreach (GameObject b in _bundles) b.SetActive(false);
            if (_bundles.Count == 0) Debug.LogWarning("[Camp] No \"Firefly Bundle\" objects found for the trail.");
        }

        private void Light(GameObject bundle)
        {
            if (bundle == null || !_litSet.Add(bundle)) return;
            bundle.SetActive(true);
        }

        private void LightAll()
        {
            foreach (GameObject b in _bundles) Light(b);
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
