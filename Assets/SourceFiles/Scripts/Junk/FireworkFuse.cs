using System.Collections;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// A firework from the van shop: throw it and the fuse fizzes for a moment, then it shrieks up and goes off in a
    /// loud burst of coloured light. The bang carries a long way (NoiseEvents), so it pulls monsters toward it and away
    /// from you. Used up when it goes off. Lives on the Firework's world prefab (Party Junk > Build Party Junk);
    /// dropping or placing it does nothing.
    /// </summary>
    [RequireComponent(typeof(WorldItem))]
    public class FireworkFuse : NetworkBehaviour, IThrownItem
    {
        [Tooltip("Seconds from the throw to the bang.")]
        public float fuseSeconds = 1.6f;
        [Tooltip("How far away the bang can be heard (m): anything listening within this comes to look.")]
        public float noiseRange = 70f;

        private bool _lit;
        private GameObject _thrower;
        private static AudioClip _whistle, _bang;
        private static Material _sparkMaterial;

        /// <summary>Server: lights the fuse once (every game hears it fizz) and starts the countdown to the bang.</summary>
        [Server]
        public void ServerOnThrown(GameObject thrower)
        {
            if (_lit) return;
            _lit = true;
            _thrower = thrower;
            RpcFuse();
            StartCoroutine(ServerGoOff());
        }

        /// <summary>Server: after the fuse, makes the loud noise monsters come to, shows the burst everywhere, and removes the firework.</summary>
        [Server]
        private IEnumerator ServerGoOff()
        {
            yield return new WaitForSeconds(fuseSeconds);
            Vector3 at = transform.position + Vector3.up * 0.3f;
            NoiseEvents.ServerMake(at, noiseRange, _thrower);
            RpcBurst(at);
            yield return new WaitForSeconds(0.1f);
            NetworkServer.Destroy(gameObject); // used up
        }

        /// <summary>Every game: plays the fuse fizz and shriek from the firework itself, so it follows it.</summary>
        [ClientRpc]
        private void RpcFuse()
        {
            if (_whistle == null) _whistle = MakeWhistle(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var src = gameObject.AddComponent<AudioSource>();
            src.clip = _whistle;
            src.spatialBlend = 1f;
            src.minDistance = 2f;
            src.maxDistance = 60f;
            src.Play();
        }

        [ClientRpc]
        private void RpcBurst(Vector3 at) => Burst(at);

        /// <summary>The fuse fizzing and the rising shriek (the launcher's rocket uses it too).</summary>
        public static AudioClip Whistle => _whistle != null ? _whistle : _whistle = MakeWhistle();

        /// <summary>Every game: the bang, a few bursts of coloured light and sparks, a few metres up.</summary>
        private static void Burst(Vector3 at) => Burst(at + Vector3.up * 4f, sparks: true);

        /// <summary>
        /// Every game: the bang and the flashing coloured light at <paramref name="sky"/>, with this script's own simple
        /// sparks if asked (the launcher puts a proper firework burst there instead). Returns the burst's object.
        /// </summary>
        public static GameObject Burst(Vector3 sky, bool sparks)
        {
            if (_bang == null) _bang = MakeBang(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var go = new GameObject("Firework Burst");
            go.transform.position = sky;
            var src = go.AddComponent<AudioSource>();
            src.clip = _bang;
            src.spatialBlend = 1f;
            src.minDistance = 6f;
            src.maxDistance = 120f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.Play();
            go.AddComponent<FireworkLights>();
            if (sparks) Sparks(go.transform);
            Destroy(go, Mathf.Max(_bang.length, 3.5f) + 0.5f);
            return go;
        }

        /// <summary>A one-off spray of coloured sparks in three bursts, using the altar's smoke material (none if it can't be loaded).</summary>
        private static void Sparks(Transform at)
        {
            Material mat = Resources.Load<Material>(DonkaPhiPisa.Objectives.OldPaddle.StoneAltar.SmokeMaterialResource);
            if (mat == null) return;
            if (_sparkMaterial == null) _sparkMaterial = new Material(mat);
            var ps = at.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.35f, 0.25f), new Color(0.4f, 0.8f, 1f));
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 160), new ParticleSystem.Burst(0.35f, 90), new ParticleSystem.Burst(0.7f, 70) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(g);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _sparkMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>The fuse fizzing, then a rising shriek as it goes up.</summary>
        private static AudioClip MakeWhistle()
        {
            const int rate = 44100;
            float length = 1.6f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(4);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float fizz = ((float)rng.NextDouble() * 2f - 1f) * 0.25f * (t < 1.1f ? 1f : Mathf.Clamp01((1.6f - t) / 0.5f));
                float rise = Mathf.Clamp01((t - 0.9f) / 0.7f);
                phase += (900f + 2600f * rise * rise) / rate;
                float shriek = Mathf.Sin(phase * Mathf.PI * 2f) * 0.35f * rise;
                data[i] = Mathf.Clamp(fizz + shriek, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("FireworkWhistle", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>The bang, then a few seconds of crackle.</summary>
        private static AudioClip MakeBang()
        {
            const int rate = 44100;
            const float length = 3.2f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(19);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float bang = (white * 0.8f + Mathf.Sin(t * Mathf.PI * 2f * 60f)) * Mathf.Exp(-t * 6f);
                data[i] = bang;
            }
            // the crackle: sharp little pops scattered through the tail
            for (int k = 0; k < 140; k++)
            {
                int start = (int)(rate * (0.3f + (float)rng.NextDouble() * 2.6f));
                float amp = 0.5f * (float)rng.NextDouble();
                for (int j = 0; j < 300 && start + j < n; j++) data[start + j] += ((float)rng.NextDouble() * 2f - 1f) * amp * Mathf.Exp(-j / 40f);
            }
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i] * 0.8f, -1f, 1f);
            AudioClip clip = AudioClip.Create("FireworkBang", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>The burst's coloured light flashing over the trees for a few seconds.</summary>
    public class FireworkLights : MonoBehaviour
    {
        private static readonly Color[] Colours =
            { new Color(1f, 0.3f, 0.2f), new Color(0.35f, 0.75f, 1f), new Color(1f, 0.85f, 0.3f), new Color(0.5f, 1f, 0.45f) };
        private Light _light;
        private float _born;

        private void Start()
        {
            _born = Time.time;
            _light = gameObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.range = 35f;
            _light.shadows = LightShadows.None;
        }

        /// <summary>Flashes through the colours every 0.35 s, fading out over about 3 s (dimmer with Reduce Flashing on).</summary>
        private void Update()
        {
            float t = Time.time - _born;
            int flash = Mathf.FloorToInt(t / 0.35f);
            _light.color = Colours[flash % Colours.Length];
            float within = t % 0.35f;
            bool calm = DonkaPhiPisa.UI.GameSettings.ReduceFlashing;
            _light.intensity = (calm ? 2f : 9f) * Mathf.Exp(-within * 6f) * Mathf.Clamp01(1f - t / 3.2f);
        }
    }
}
