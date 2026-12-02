using System.Collections;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// The one friendly frat brother in the game: he keeps the campfire at Anita's Camp. He doesn't haze anyone, he just
    /// stands across the fire from the van, watching. Get close and he talks (a subtitle on your own screen):
    ///   - while the van's parked: rest up, the shop's round the back, the van leaves when you're ready, follow the lights;
    ///   - once the van's driven off: "There it goes. Follow the lights, pledge."
    /// The server puts him there (CampVan calls ServerSpawn); the talking is each player's own. Creates itself.
    /// </summary>
    public class CampBrother : MonoBehaviour
    {
        private const float TalkDistance = 5f, CallDistance = 14f;
        private const float LineSeconds = 4.5f;

        private static readonly string[] RestLines =
        {
            "Sit. Rest up, pledge.",
            "Shop's open round the back of the van. Spend what you earned.",
            "Van leaves when you're ready. Follow the lights.",
        };
        private const string GoneLine = "There it goes. Follow the lights, pledge.";

        private static CampBrother _instance;
        private FratBrotherNPC _brother;
        private float _nextLook, _lineUntil;
        private string _line;
        private int _restIndex;
        private bool _saidGone, _wasNear;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Camp Brother");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<CampBrother>();
            SceneManager.sceneLoaded += (_, __) =>
            {
                if (_instance == null) return;
                _instance._brother = null;
                _instance._saidGone = false;
                _instance._restIndex = 0;
                _instance._line = null;
            };
        }

        // =====================================================================
        // Server: put him by the fire
        // =====================================================================

        /// <summary>Server: the brother stands across the campfire from the van, facing it. Calm (scripted: no hazing).</summary>
        public static IEnumerator ServerSpawn(Scene scene)
        {
            FratBrotherSpawning settings = FratBrotherSpawner.Settings;
            if (settings == null || settings.prefab == null) yield break;
            if (FindAnyObjectByType<FratBrotherNPC>() != null) yield break; // one already there
            yield return RuntimeNavMesh.BuildAsync(); // he needs walkable ground to stand on
            if (!NetworkServer.active || SceneManager.GetActiveScene() != scene) yield break;

            GameObject fire = GameObject.Find("Campfire");
            Vector3 centre = fire != null ? fire.transform.position
                : FindAnyObjectByType<PledgeVan>() is PledgeVan v ? v.transform.position + v.transform.forward * 6f : Vector3.zero;
            // across the fire from the van, so he faces the team as they climb out
            Vector3 away = Vector3.forward;
            if (FindAnyObjectByType<PledgeVan>() is PledgeVan van)
            {
                away = centre - van.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                away.Normalize();
            }
            Vector3 spot = centre + away * 2.2f;
            if (Physics.Raycast(spot + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) spot.y = hit.point.y;
            Quaternion facing = Quaternion.LookRotation(-away);

            GameObject go = Instantiate(settings.prefab, spot, facing);
            if (go.TryGetComponent(out FratBrotherNPC npc)) npc.scriptedOnly = true; // stands where he is: no hiding, stalking or hazing
            NetworkServer.Spawn(go);
            Debug.Log($"[Camp] A brother is keeping the campfire at {spot}.");
        }

        // =====================================================================
        // Every game: he talks when you're close
        // =====================================================================

        private void Update()
        {
            if (SceneManager.GetActiveScene().name != PledgeVanSpawner.CampScene || !NetworkClient.active) { _line = null; return; }
            if (_brother == null && Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 1f;
                _brother = FindAnyObjectByType<FratBrotherNPC>();
            }
            NetworkIdentity me = NetworkClient.localPlayer;
            if (_brother == null || me == null) return;

            float d = Vector3.Distance(me.transform.position, _brother.transform.position);
            PledgeVan van = FindAnyObjectByType<PledgeVan>();
            bool vanGone = van != null && (van.phase == PledgeVan.Phase.Departing || van.phase == PledgeVan.Phase.AtExit);

            if (vanGone && !_saidGone && d < CallDistance)
            {
                _saidGone = true;
                Say(GoneLine);
                return;
            }
            bool near = d < TalkDistance;
            // a new line each time you come up to him, and every few seconds while you stay
            if (near && (!_wasNear || Time.unscaledTime > _lineUntil + 3f))
            {
                Say(vanGone ? GoneLine : RestLines[_restIndex % RestLines.Length]);
                if (!vanGone) _restIndex++;
            }
            _wasNear = near;
        }

        private void Say(string line)
        {
            _line = line;
            _lineUntil = Time.unscaledTime + LineSeconds;
        }

        private void OnGUI()
        {
            if (_line == null || Time.unscaledTime > _lineUntil || PauseMenu.IsOpen) return;
            float s = HudTheme.Scale;
            float a = Mathf.Clamp01((_lineUntil - Time.unscaledTime) / 0.6f);
            Color name = HudTheme.Yellow, text = HudTheme.White;
            name.a *= a;
            text.a *= a;
            float y = Screen.height * 0.78f;
            HudTheme.Text(new Rect(0f, y, Screen.width, 30f * s), "BROTHER", HudTheme.Heading(22f), name);
            HudTheme.Text(new Rect(0f, y + 30f * s, Screen.width, 36f * s), _line, HudTheme.Body(28f), text);
        }
    }
}
