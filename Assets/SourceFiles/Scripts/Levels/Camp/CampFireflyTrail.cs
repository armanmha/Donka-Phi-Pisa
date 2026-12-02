using System.Collections.Generic;
using DonkaPhiPisa.Props;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The Camp's firefly trail (every game, nothing networked): the "Firefly Bundle" objects start out dark, and once
    /// the Camp's van drives off they light up one after another, from the camp out to where the van is waiting, so
    /// the fireflies show the way. Anyone who joins after it's left sees the whole trail lit. Also switches off the
    /// Camp's old walk-out exit on this game (its count on screen): the van is the only way out now. Creates itself.
    /// </summary>
    public class CampFireflyTrail : MonoBehaviour
    {
        private const string BundlePrefix = "Firefly Bundle";
        private const float SecondsBetween = 0.7f;

        private static CampFireflyTrail _instance;
        private readonly List<GameObject> _bundles = new List<GameObject>();
        private bool _setUp, _lighting;
        private int _lit;
        private float _nextLight;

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
            _lit = 0;
        }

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
                _nextLight = Time.time;
                if (van.phase == PledgeVan.Phase.AtExit && van.arrived) LightAll(); // joined late: already lit
            }
            if (_lighting && _lit < _bundles.Count && Time.time >= _nextLight)
            {
                if (_bundles[_lit] != null) _bundles[_lit].SetActive(true);
                _lit++;
                _nextLight = Time.time + SecondsBetween;
            }
        }

        private void SetUp(PledgeVan van)
        {
            _setUp = true;
            foreach (LevelExitZone zone in FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None)) zone.enabled = false;

            Scene scene = SceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith(BundlePrefix)) _bundles.Add(t.gameObject);
            // from the camp (the van's drop-off) out along the trail
            Vector3 from = van.transform.position;
            _bundles.Sort((a, b) => Flat(a.transform.position, from).CompareTo(Flat(b.transform.position, from)));
            foreach (GameObject b in _bundles) b.SetActive(false);
            if (_bundles.Count == 0) Debug.LogWarning("[Camp] No \"Firefly Bundle\" objects found for the trail.");
        }

        private void LightAll()
        {
            foreach (GameObject b in _bundles) if (b != null) b.SetActive(true);
            _lit = _bundles.Count;
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
