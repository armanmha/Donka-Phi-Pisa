using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    // Client -> server: fire a rocket from the launcher I'm holding
    public struct FireLauncherMessage : NetworkMessage
    {
        public Vector3 eye, direction;
    }

    // Server -> everyone: a rocket's away (every game flies the same path from this)
    public struct FireworkShotMessage : NetworkMessage
    {
        public Vector3 from, velocity;
        public byte burst; // which firework it bursts into
    }

    /// <summary>
    /// The firework launcher from the van shop (the "firework" item: one in the stack per rocket). Hold it and press F:
    /// a firework rocket shoots out where you're looking, trailing sparks, and bursts in a firework where it hits
    /// something (or after a moment in the air): a loud, bright burst whose bang pulls anything listening toward it
    /// (NoiseEvents), away from you. The launcher's gone with the last rocket.
    ///
    /// The host checks you're holding one and takes a rocket; every game flies the rocket along the same path (same
    /// start, speed and gravity, stopping at the first thing it hits), so nothing about the flight is networked.
    /// The rocket and bursts are made by Party Junk > Build Party Junk (Resources/Items/Visuals). Creates itself.
    /// </summary>
    public class FireworkLauncher : MonoBehaviour
    {
        public const float Speed = 32f, Gravity = 4f, MaxFlight = 1.4f, NoiseRange = 70f, Cooldown = 0.7f;
        private const float Step = 1f / 60f;

        private static FireworkLauncher _instance;
        private bool _serverHooked, _clientHooked;
        private float _nextShot;
        private static Material _trailMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Firework Launcher");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<FireworkLauncher>();
        }

        private void Update()
        {
            if (NetworkServer.active && !_serverHooked)
            {
                NetworkServer.ReplaceHandler<FireLauncherMessage>(OnFire);
                _serverHooked = true;
            }
            if (!NetworkServer.active) _serverHooked = false;

            if (!NetworkClient.active) { _clientHooked = false; return; }
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<FireworkShotMessage>(OnShot);
                _clientHooked = true;
            }

            // F, while holding the launcher (F is free when your hands are full: the flashlight needs an empty hand)
            PlayerInventory inventory = LocalInventory();
            if (inventory == null || !Holding(inventory) || PauseMenu.IsOpen || Time.unscaledTime < _nextShot) return;
            if (!Keybinds.Pressed(GameAction.Flashlight)) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            _nextShot = Time.unscaledTime + Cooldown;
            NetworkClient.Send(new FireLauncherMessage { eye = cam.transform.position, direction = cam.transform.forward });
        }

        private static PlayerInventory LocalInventory()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            return me != null ? me.GetComponentInChildren<PlayerInventory>() : null;
        }

        private static bool Holding(PlayerInventory inventory) => inventory.SelectedSlotData.itemId == JunkCatalog.FireworkId;

        // ---------------- the host ----------------

        private static void OnFire(NetworkConnectionToClient conn, FireLauncherMessage msg)
        {
            PlayerInventory inventory = conn.identity != null ? conn.identity.GetComponentInChildren<PlayerInventory>() : null;
            PlayerHealth health = inventory != null ? inventory.GetComponent<PlayerHealth>() : null;
            if (inventory == null || (health != null && health.isDead) || !Holding(inventory)) return;
            // don't trust the client: the shot comes from roughly where this player's head is
            Vector3 head = inventory.transform.position + Vector3.up * 1.5f;
            Vector3 eye = Vector3.Distance(msg.eye, head) <= 2.5f ? msg.eye : head;
            Vector3 dir = msg.direction.sqrMagnitude > 0.01f ? msg.direction.normalized : inventory.transform.forward;
            if (!inventory.TryRemoveFromSlot(inventory.selectedSlot, 1)) return;

            var shot = new FireworkShotMessage
            {
                from = eye + dir * 0.9f, // out of the launcher's mouth, clear of the shooter
                velocity = dir * Speed,
                burst = (byte)Random.Range(0, 3),
            };
            NetworkServer.SendToAll(shot);
            // the bang, where every game's rocket will burst: anything listening comes to look
            Fly(shot.from, shot.velocity, out Vector3 at, out float time);
            _instance.StartCoroutine(ServerNoiseLater(at, time, inventory.gameObject));
        }

        private static IEnumerator ServerNoiseLater(Vector3 at, float delay, GameObject by)
        {
            yield return new WaitForSeconds(delay);
            NoiseEvents.ServerMake(at, NoiseRange, by);
        }

        // ---------------- the flight (the same on every game) ----------------

        /// <summary>Where a rocket fired from <paramref name="from"/> bursts, and after how long.</summary>
        public static List<Vector3> Fly(Vector3 from, Vector3 velocity, out Vector3 burstAt, out float time)
        {
            var path = new List<Vector3> { from };
            Vector3 p = from, v = velocity;
            time = 0f;
            while (time < MaxFlight)
            {
                Vector3 next = p + v * Step;
                v += Vector3.down * Gravity * Step;
                if (Physics.Linecast(p, next, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    burstAt = hit.point - (next - p).normalized * 0.4f; // just short of whatever it hit
                    time += Step * (hit.distance / Mathf.Max(0.001f, (next - p).magnitude));
                    path.Add(burstAt);
                    return path;
                }
                p = next;
                time += Step;
                path.Add(p);
            }
            burstAt = p;
            return path;
        }

        // ---------------- every game: the rocket and its burst ----------------

        private void OnShot(FireworkShotMessage msg) => StartCoroutine(FlyRocket(msg));

        private IEnumerator FlyRocket(FireworkShotMessage msg)
        {
            List<Vector3> path = Fly(msg.from, msg.velocity, out Vector3 at, out float time);
            GameObject rocket = MakeRocket(msg.from, msg.velocity);
            float t = 0f;
            while (t < time && rocket != null)
            {
                t += Time.deltaTime;
                float f = Mathf.Clamp(t / Step, 0f, path.Count - 1.001f);
                int i = Mathf.FloorToInt(f);
                Vector3 p = Vector3.Lerp(path[i], path[Mathf.Min(i + 1, path.Count - 1)], f - i);
                Vector3 heading = path[Mathf.Min(i + 1, path.Count - 1)] - path[i];
                rocket.transform.position = p;
                if (heading.sqrMagnitude > 0.0001f) rocket.transform.rotation = Quaternion.LookRotation(heading);
                yield return null;
            }
            if (rocket != null)
            {
                // leave the sparks trailing in the air a moment, then go
                if (rocket.GetComponent<TrailRenderer>() is TrailRenderer trail) trail.transform.SetParent(null, true);
                Destroy(rocket);
            }
            Burst(at, msg.burst);
        }

        private static GameObject MakeRocket(Vector3 at, Vector3 velocity)
        {
            GameObject prefab = Resources.Load<GameObject>("Items/Visuals/Firework Rocket");
            GameObject rocket = prefab != null ? Instantiate(prefab) : NewPlainRocket();
            rocket.transform.SetPositionAndRotation(at, Quaternion.LookRotation(velocity));
            foreach (Collider c in rocket.GetComponentsInChildren<Collider>()) Destroy(c);

            // a spitting trail of sparks behind it
            var trail = rocket.AddComponent<TrailRenderer>();
            trail.time = 0.5f;
            trail.startWidth = 0.18f;
            trail.endWidth = 0f;
            trail.minVertexDistance = 0.1f;
            if (_trailMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh != null)
                {
                    _trailMaterial = new Material(sh);
                    _trailMaterial.SetFloat("_Surface", 1f);
                    _trailMaterial.SetFloat("_Blend", 2f); // glowing
                    _trailMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _trailMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _trailMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                    _trailMaterial.SetFloat("_ZWrite", 0f);
                    _trailMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
            }
            trail.sharedMaterial = _trailMaterial;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.8f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;

            // its shriek, riding with it
            var src = rocket.AddComponent<AudioSource>();
            src.clip = FireworkFuse.Whistle;
            src.time = 0.9f; // straight to the rising part (the fuse is already lit)
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = 70f;
            src.Play();

            var glow = new GameObject("Glow");
            glow.transform.SetParent(rocket.transform, false);
            Light l = glow.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 6f;
            l.intensity = 2f;
            l.color = new Color(1f, 0.6f, 0.25f);
            l.shadows = LightShadows.None;
            return rocket;
        }

        /// <summary>If the rocket hasn't been built (Build Party Junk): a small red stick.</summary>
        private static GameObject NewPlainRocket()
        {
            GameObject rocket = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rocket.transform.localScale = new Vector3(0.06f, 0.2f, 0.06f);
            var holder = new GameObject("Firework Rocket");
            rocket.transform.SetParent(holder.transform, false);
            rocket.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return holder;
        }

        /// <summary>The bang and the light show, with one of the firework bursts (or simple sparks if they aren't built).</summary>
        private static void Burst(Vector3 at, int which)
        {
            GameObject prefab = Resources.Load<GameObject>($"Items/Visuals/Firework Burst {which + 1}") ??
                                Resources.Load<GameObject>("Items/Visuals/Firework Burst 1");
            FireworkFuse.Burst(at, sparks: prefab == null);
            if (prefab == null) return;
            GameObject burst = Instantiate(prefab, at, Quaternion.identity);
            foreach (ParticleSystem ps in burst.GetComponentsInChildren<ParticleSystem>()) if (ps.main.playOnAwake) ps.Play();
            Destroy(burst, 6f);
        }

        // ---------------- the hint while holding it ----------------

        private void OnGUI()
        {
            if (!NetworkClient.active || PauseMenu.IsOpen) return;
            PlayerInventory inventory = LocalInventory();
            if (inventory == null || !Holding(inventory)) return;
            int left = inventory.SelectedSlotData.count;
            float s = HudTheme.Scale;
            HudTheme.Prompts(Screen.width / 2f, Screen.height - 150f * s, 26f, TextAnchor.MiddleCenter,
                Keybinds.KeyName(GameAction.Flashlight), left == 1 ? "Fire (last rocket)" : $"Fire ({left} rockets)");
        }
    }
}
