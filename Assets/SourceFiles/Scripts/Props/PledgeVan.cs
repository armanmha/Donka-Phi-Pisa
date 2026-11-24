using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Objectives;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// The brothers' Pledge Van: the way out of a forest map. The host parks it at one of the map's ExitPoints
    /// (PledgeVanSpawner), dark and silent, door shut. When the night's work is done (the altar's ritual ends, or
    /// every required objective is finished) it "arrives": headlights snap on, the horn honks, the engine idles,
    /// a dim red dash light shows the two hooded brothers up front, and the sliding door rolls open.
    /// Once every living player has climbed inside, it slams shut, the screen fades, and the next map loads.
    /// </summary>
    public class PledgeVan : NetworkBehaviour
    {
        public const string PrefabResource = "Props/Pledge Van";

        [Tooltip("The sliding door (it slides back along the van to open).")]
        public Transform slidingDoor;
        [Tooltip("How far back the door slides, in metres (local -Z).")]
        public float doorTravel = 1.15f;
        [Tooltip("The area inside the van, behind the sliding door, where the whole team has to be to leave (local to the van).")]
        public Vector3 zoneCentre = new Vector3(0f, 1.43f, -1.2f), zoneSize = new Vector3(1.8f, 1.9f, 3.4f);
        [Tooltip("Objects switched on when it arrives (headlights, their glow, the dash light).")]
        public GameObject[] onWhenArrived = new GameObject[0];
        public float fadeTime = 1.5f, holdBlack = 0.75f;

        /// <summary>The scene loaded when the team leaves.</summary>
        [SyncVar] public string nextScene = "Camp";
        [SyncVar(hook = nameof(OnArrivedChanged))] public bool arrived;
        [SyncVar] private int _inside, _needed;

        private bool _leaving;
        private float _doorOpen;      // 0 shut .. 1 open
        private Vector3 _doorShut;
        private AudioSource _engine;
        private static AudioClip _engineClip;

        private void Awake()
        {
            if (slidingDoor != null) _doorShut = slidingDoor.localPosition;
            foreach (GameObject g in onWhenArrived) if (g != null) g.SetActive(false);
        }

        public override void OnStartServer()
        {
            ObjectiveTracker.ServerAllMainDone += ServerArrive;
            ObjectiveTracker.ServerReadyToLeave += ServerArrive; // every objective done (only "Find the exit" left)
        }

        public override void OnStopServer()
        {
            ObjectiveTracker.ServerAllMainDone -= ServerArrive;
            ObjectiveTracker.ServerReadyToLeave -= ServerArrive;
        }

        public override void OnStartClient()
        {
            // joined after it arrived: show it arrived, without replaying the horn
            if (arrived) ShowArrived(playSounds: false);
        }

        /// <summary>Server: the night's work is done, the van is here.</summary>
        [Server]
        public void ServerArrive()
        {
            if (arrived) return;
            arrived = true;
            if (!isClient) ShowArrived(playSounds: false); // a dedicated server still needs the door open for its colliders
            Debug.Log($"[Van] The Pledge Van is waiting at {transform.position}. Next stop: {nextScene}.");
        }

        /// <summary>
        /// Server: every van in the map arrives (the ritual calls this when it ends), but only once every objective on the
        /// map is done: with another objective still open, the van comes when that one's finished instead
        /// (ObjectiveTracker.ServerReadyToLeave).
        /// </summary>
        public static void ServerArriveAll()
        {
            if (!NetworkServer.active) return;
            if (ObjectiveTracker.Instance != null && ObjectiveTracker.Instance.objectives.Count > 0 && !ObjectiveTracker.Instance.ReadyToLeave) return;
            foreach (PledgeVan v in FindObjectsByType<PledgeVan>(FindObjectsSortMode.None)) v.ServerArrive();
        }

        private void OnArrivedChanged(bool before, bool after)
        {
            if (after && !before) ShowArrived(playSounds: true);
        }

        private void ShowArrived(bool playSounds)
        {
            foreach (GameObject g in onWhenArrived) if (g != null) g.SetActive(true);
            StopAllCoroutines();
            StartCoroutine(ArriveSequence(playSounds));
        }

        private IEnumerator ArriveSequence(bool playSounds)
        {
            if (playSounds)
            {
                // three honks, the third one long, then the engine turns over and idles, then the door rolls open
                for (int i = 0; i < 3; i++)
                {
                    bool last = i == 2;
                    PlayAt(() => MakeHorn(last ? 1.1f : 0.35f), HornPoint(), 1f, 120f, last ? "HornLong" : "Horn");
                    yield return new WaitForSeconds(last ? 1.3f : 0.55f);
                }
            }
            StartEngine();
            if (playSounds) yield return new WaitForSeconds(0.6f);
            if (playSounds) PlayAt(MakeDoorSlide, DoorPoint(), 0.9f, 25f, "DoorSlide");
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / (playSounds ? 1.2f : 0.01f);
                SetDoor(Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            SetDoor(1f);
        }

        private void SetDoor(float open)
        {
            _doorOpen = open;
            if (slidingDoor == null) return;
            // out a little first, then back along the side
            float outward = Mathf.Clamp01(open * 4f) * 0.08f;
            slidingDoor.localPosition = _doorShut + new Vector3(outward, 0f, -doorTravel * open);
        }

        private void StartEngine()
        {
            if (_engine != null) return;
            _engineClip ??= MakeEngine();
            _engine = gameObject.AddComponent<AudioSource>();
            _engine.clip = _engineClip;
            _engine.loop = true;
            _engine.spatialBlend = 1f;
            _engine.minDistance = 4f;
            _engine.maxDistance = 60f;
            _engine.rolloffMode = AudioRolloffMode.Linear;
            _engine.volume = 0.55f;
            _engine.Play();
        }

        // ---------------- leaving ----------------

        private void Update()
        {
            if (!isServer || !arrived || _leaving || _doorOpen < 0.99f) return;
            int inside = 0, needed = 0;
            foreach (PlayerHealth player in PlayerHealth.ServerPlayers)
            {
                if (player == null || player.isDead) continue;
                needed++;
                if (InZone(player.transform.position + Vector3.up * 0.9f)) inside++;
            }
            _inside = inside;
            _needed = needed;
            if (inside > 0) DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner.ServerCompleteStep(DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner.ExitStepId);
            if (needed > 0 && inside == needed)
            {
                _leaving = true;
                StartCoroutine(ServerLeave());
            }
        }

        private bool InZone(Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world) - zoneCentre;
            return Mathf.Abs(local.x) <= zoneSize.x * 0.5f && Mathf.Abs(local.y) <= zoneSize.y * 0.5f && Mathf.Abs(local.z) <= zoneSize.z * 0.5f;
        }

        [Server]
        private IEnumerator ServerLeave()
        {
            RpcLeave();
            yield return new WaitForSeconds(fadeTime + holdBlack);
            NetworkManager.singleton.ServerChangeScene(nextScene);
        }

        [ClientRpc]
        private void RpcLeave()
        {
            StartCoroutine(SlamShut());
            ScreenFader.FadeOut(fadeTime, fadeInOnNextScene: true);
        }

        private IEnumerator SlamShut()
        {
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / 0.35f;
                SetDoor(1f - t * t);
                yield return null;
            }
            SetDoor(0f);
            PlayAt(MakeSlam, DoorPoint(), 1f, 40f, "DoorSlam");
            if (_engine != null) _engine.pitch = 1.35f; // revs as it pulls away
        }

        // ---------------- HUD ----------------

        private void OnGUI()
        {
            if (PauseMenu.IsOpen || _leaving || !arrived || _needed <= 1) return;
            if (_inside == 0 || _inside >= _needed) return;
            NetworkIdentity me = NetworkClient.localPlayer;
            PlayerHealth myHealth = me != null ? me.GetComponentInChildren<PlayerHealth>() : null;
            if (myHealth == null || myHealth.isDead || !InZone(myHealth.transform.position + Vector3.up * 0.9f)) return;
            float s = HudTheme.Scale;
            HudTheme.Text(new Rect(0, Screen.height * 0.5f + 90f * s, Screen.width, 30f * s),
                $"Waiting for teammates ({_inside}/{_needed})", HudTheme.Body(22f), HudTheme.White);
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 1f, 0.45f, 0.35f);
            Gizmos.DrawCube(zoneCentre, zoneSize);
            Gizmos.matrix = Matrix4x4.identity;
        }

        // ---------------- sound (made in code: no sound files) ----------------

        private Vector3 HornPoint() => transform.TransformPoint(new Vector3(0f, 1f, 2.7f));
        private Vector3 DoorPoint() => transform.TransformPoint(new Vector3(1.05f, 1.2f, -0.6f));

        private static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        private void PlayAt(System.Func<AudioClip> make, Vector3 at, float volume, float maxDistance, string key)
        {
            if (!Cache.TryGetValue(key, out AudioClip clip) || clip == null) { clip = make(); Cache[key] = clip; }
            var go = new GameObject(key);
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = 5f;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = volume;
            src.Play();
            Destroy(go, clip.length + 0.1f);
        }

        /// <summary>A car horn: two flat, buzzy tones a third apart.</summary>
        private static AudioClip MakeHorn(float length)
        {
            const int rate = 44100;
            int n = (int)(rate * length);
            var data = new float[n];
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                p1 += 350f / rate; p2 += 440f / rate;
                float a = (p1 % 1f) < 0.5f ? 1f : -1f, b = (p2 % 1f) < 0.5f ? 1f : -1f; // square waves
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((length - t) / 0.04f);
                data[i] = (a + b) * 0.22f * env;
            }
            AudioClip clip = AudioClip.Create("VanHorn", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>An old engine idling: a low lumpy rumble that loops cleanly.</summary>
        private static AudioClip MakeEngine()
        {
            const int rate = 44100;
            const float length = 2f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(21);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                // firing pulses at 32 Hz (a whole number of cycles in 2 s, so the loop is seamless), a little uneven
                float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI * 2f * 32f)), 6f) * (0.8f + 0.2f * Mathf.Sin(t * Mathf.PI * 2f * 4f));
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.04f;
                data[i] = Mathf.Clamp(pulse * 0.6f + Mathf.Sin(t * Mathf.PI * 2f * 64f) * 0.12f + low * 0.5f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VanEngine", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A sliding van door rumbling along its rail.</summary>
        private static AudioClip MakeDoorSlide()
        {
            const int rate = 44100;
            const float length = 1.3f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(5);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.15f;
                float rattle = 0.6f + 0.4f * Mathf.Sin(t * Mathf.PI * 2f * 23f);
                float env = Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((length - t) / 0.15f);
                float clunk = t > length - 0.12f ? Mathf.Sin(t * Mathf.PI * 2f * 90f) * Mathf.Exp(-(t - (length - 0.12f)) * 40f) : 0f;
                data[i] = Mathf.Clamp(low * 1.4f * rattle * env + clunk * 0.8f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VanDoorSlide", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>The door slamming shut: a heavy metal bang.</summary>
        private static AudioClip MakeSlam()
        {
            const int rate = 44100;
            const float length = 0.9f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(8);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float bang = (white * 0.7f + Mathf.Sin(t * Mathf.PI * 2f * 75f) + Mathf.Sin(t * Mathf.PI * 2f * 212f) * 0.4f) * Mathf.Exp(-t * 9f);
                data[i] = Mathf.Clamp(bang * 0.8f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VanDoorSlam", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
