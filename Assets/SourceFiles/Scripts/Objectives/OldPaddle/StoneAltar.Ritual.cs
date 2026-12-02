using System.Collections.Generic;
using DonkaPhiPisa.CameraEffects;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// The ritual: once all four paddle pieces are on the altar and all four candles are lit.
    ///
    ///  0    – 1.5 s  the candles flare up tall, the altar's glow surges
    ///  1    – 4 s    the paddle lifts out of its slot and rises ~1.6 m, turning, glowing brighter; a hum swells
    ///  4    – 11.5 s it hangs in the air shaking harder and harder while black smoke pours out of it (7.5 s) until
    ///                the clearing is buried and everyone nearby sees only black; cameras shake; the candles blow out
    ///  11.5 s        the paddle is gone: the Were-Donkey stands on the altar where it was
    ///  11.5 – 13.2 s the smoke is gone and the view clears; it turns to the nearest player and roars (~12.5 s)
    ///  14.5 s        it would start hunting (its AI is the next step)
    ///
    /// The host only syncs when it started (<see cref="ritualStart"/>); every player's game plays the same timeline
    /// from that, so it's in step for everyone, late joiners included.
    /// </summary>
    public partial class StoneAltar
    {
        public const float FlareEnd = 1.5f, RiseStart = 1f, RiseEnd = 4f, SmokeStart = 4f, Blowout = 11.1f,
            Reveal = 11.5f, Roar = 12.5f, ClearEnd = 13.2f, ChaseAt = 14.5f;
        private const float RiseHeight = 1.6f;
        private const float SmokeRadius = 45f;  // players closer than this get buried in the smoke
        private const float ShakeRadius = 30f;
        public const string SmokeMaterialResource = "OldPaddle/RitualSmoke";

        /// <summary>NetworkTime when the ritual began (0 = not yet). Synced.</summary>
        [SyncVar] public double ritualStart;

        /// <summary>The ritual has reached the point where the paddle is gone (it became the Were-Donkey).</summary>
        public bool RitualPaddleGone => ritualStart > 0 && NetworkTime.time - ritualStart >= Reveal;

        private float _altarGlowMul = 1f, _paddleGlowMul = 1f;
        private float _overlay;           // 0..1: how buried in smoke the local player's view is
        private Transform _floatingPaddle;
        private Vector3 _floatBase;
        private float _spin;
        private ParticleSystem _smoke;
        private AudioSource _hum;
        private bool _ritualSeen, _blewOut, _revealed, _roared, _donkeySpawned, _chaseStarted, _transitioned;
        private static AudioClip _humClip, _blowoutClip, _roarClip;
        private static Texture2D _smokeTex;

        // ---------------- server ----------------

        [Server]
        private void ServerCheckRitual()
        {
            if (ritualStart > 0 || !paddleWhole || CandleCount == 0 || LitCount < CandleCount) return;
            ritualStart = NetworkTime.time + 0.6; // a beat after the last candle catches
            Debug.Log("[OldPaddle] All pieces placed and all candles lit: the ritual begins.");
        }

        /// <summary>TESTING (server): puts all four pieces on the altar and lights every candle, which starts the ritual.</summary>
        [Server]
        public void ServerDebugCompleteAltar()
        {
            piecesPlaced = (byte)((1 << PaddlePiece.PieceCount) - 1);
            candlesLit = (byte)((1 << CandleCount) - 1);
            PaddlePieceSpawner.ServerCompleteStep(PaddlePieceSpawner.ObjectiveId);
            PaddlePieceSpawner.ServerCompleteStep(PaddlePieceSpawner.PlaceStepId);
            PaddlePieceSpawner.ServerCompleteStep(PaddlePieceSpawner.CandlesStepId);
            ServerCheckRitual();
        }

        /// <summary>Server: the ritual's networked moments: puts the candles out, spawns the Were-Donkey on the altar,
        /// then starts its chase, brings the van and ticks off the ritual step.</summary>
        [Server]
        private void ServerRitualTick(float t)
        {
            if (t >= Blowout && candlesLit != 0) candlesLit = 0;
            if (t >= Reveal && !_donkeySpawned)
            {
                _donkeySpawned = true;
                GameObject prefab = Resources.Load<GameObject>(WereDonkey.PrefabResource);
                if (prefab == null)
                {
                    Debug.LogWarning("[OldPaddle] No Were-Donkey to spawn. Run Tools > Donka Phi Pisa > Objectives > " +
                                     "Broken Paddle Pieces > Set Up Ritual (Were-Donkey + Smoke).");
                }
                else
                {
                    Vector3 at = transform.TransformPoint(new Vector3(0f, 0.93f, 0f)); // standing on the slab
                    GameObject donkey = Instantiate(prefab, at, transform.rotation);
                    NetworkServer.Spawn(donkey);
                }
            }
            if (t >= ChaseAt && !_chaseStarted)
            {
                _chaseStarted = true;
                foreach (WereDonkey d in FindObjectsByType<WereDonkey>(FindObjectsSortMode.None)) d.ServerStartChase();
                // and the brothers' van shows up at the edge of the map: headlights, horn, door open
                DonkaPhiPisa.Props.PledgeVan.ServerArriveAll();
                PaddlePieceSpawner.ServerCompleteStep(PaddlePieceSpawner.RitualStepId);
            }
        }

        // ---------------- everyone ----------------

        /// <summary>Every game, every frame: plays the ritual timeline from <see cref="ritualStart"/> (candles, glow, rising paddle,
        /// smoke, sounds, the reveal and the smoke overlay). Skips sounds a late joiner already missed.</summary>
        private void RitualTick()
        {
            _altarGlowMul = 1f;
            _paddleGlowMul = 1f;
            if (ritualStart <= 0)
            {
                _overlay = 0f;
                return;
            }
            float t = (float)(NetworkTime.time - ritualStart);
            if (t < 0f) return;
            if (isServer) ServerRitualTick(t);
            if (!_ritualSeen)
            {
                // joined (or loaded in) part-way through: don't replay sounds that already happened
                _ritualSeen = true;
                _blewOut = t > Blowout + 1f;
                _roared = t > Roar + 1f;
            }

            // --- candles flare up, then (blowout) go out
            float candleBoost = t < Blowout ? 1f + 1.3f * Mathf.Clamp01(t / 0.6f) * (t < FlareEnd ? 1f : Mathf.Lerp(1f, 0.6f, Mathf.Clamp01((t - FlareEnd) / 3f))) : 1f;
            foreach (CandleFlame f in GetComponentsInChildren<CandleFlame>()) f.boost = candleBoost;

            // --- the altar's glow: surges with the candles, climbs while the paddle shakes, dies at the blowout
            if (t < FlareEnd) _altarGlowMul = 1f + 1.2f * Mathf.Sin(t / FlareEnd * Mathf.PI);
            else if (t < Blowout) _altarGlowMul = Mathf.Lerp(1f, 1.8f, (t - FlareEnd) / (Blowout - FlareEnd));
            else _altarGlowMul = Mathf.Lerp(0f, 0.25f, Mathf.Clamp01((t - Reveal) / 3f)); // a faint red after

            // --- the paddle
            if (t < Reveal)
            {
                if (_floatingPaddle == null) LiftPaddleOut();
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RiseStart, RiseEnd, t));
                float shake = Mathf.Clamp01((t - SmokeStart) / (Reveal - SmokeStart));
                shake *= shake;
                _spin += Time.deltaTime * Mathf.Lerp(15f, 120f, shake) * rise;
                Vector3 jitter = new Vector3(Noise(t, 1f), Noise(t, 2f), Noise(t, 3f)) * 0.06f * shake;
                float bob = Mathf.Sin(t * 1.7f) * 0.04f * rise;
                if (_floatingPaddle != null)
                {
                    _floatingPaddle.position = _floatBase + Vector3.up * (RiseHeight * rise + bob) + jitter;
                    _floatingPaddle.rotation = transform.rotation * Quaternion.Euler(Noise(t, 4f) * 18f * shake, _spin,
                        Noise(t, 5f) * 18f * shake);
                }
                _paddleGlowMul = 1f + 2.5f * rise + 2f * shake;

                if (t >= SmokeStart) UpdateSmoke(t);
                ShakeCamera(t, shake);
                if (_hum == null && t < Reveal - 0.5f) StartHum(t);
            }
            else if (!_revealed)
            {
                // the paddle is gone: it became the Were-Donkey
                _revealed = true;
                if (_floatingPaddle != null) Destroy(_floatingPaddle.gameObject);
                _placedVisuals.Clear();
                if (_paddleLight != null) _paddleLight.enabled = false;
                if (_hum != null) Destroy(_hum.gameObject);
                // the smoke is gone with the paddle: cleared while the screen is still black, so nobody sees it pop
                if (_smoke != null)
                {
                    Destroy(_smoke.gameObject);
                    _smoke = null;
                }
                CameraKick.Kick(new Vector3(-2.5f, Random.Range(-1f, 1f), Random.Range(-1.5f, 1.5f)));
            }

            // the demon's coming: a hit as the smoke starts to pour, swelling to its peak just as the Were-Donkey appears
            // (the recording is 7.5 s, loudest at the very end; the smoke starts 7.5 s before the reveal)
            if (t >= SmokeStart && !_transitioned)
            {
                _transitioned = true;
                if (t < SmokeStart + 0.5f) // not for someone who joined halfway through it
                    DonkaPhiPisa.Sound.SoundBank.Play("Altar/DemonTransition", transform.position + Vector3.up * 1.5f, 1f, 5f, 80f);
            }

            if (t >= Blowout && !_blewOut)
            {
                _blewOut = true;
                PlayClip(ref _blowoutClip, MakeBlowoutSound, transform.position + Vector3.up, 1f, 30f);
            }
            if (t >= Roar && !_roared)
            {
                _roared = true;
                WereDonkey donkey = FindAnyObjectByType<WereDonkey>();
                Vector3 at = donkey != null ? donkey.transform.position + Vector3.up * 2f : transform.position + Vector3.up * 2.5f;
                // the creature, summoned, growls (the made-up roar if the recording's missing)
                if (DonkaPhiPisa.Sound.SoundBank.Play("Altar/DemonGrowl", at, 1f, 5f, 90f) == null)
                    PlayClip(ref _roarClip, MakeRoarSound, at, 1f, 60f);
                CameraKick.Kick(new Vector3(3f, Random.Range(-1.5f, 1.5f), Random.Range(-2f, 2f)));
            }

            // --- how buried in smoke the local player is
            float buried;
            if (t < SmokeStart) buried = 0f;
            else if (t < Reveal) buried = Mathf.Pow(Mathf.Clamp01((t - SmokeStart) / (Reveal - SmokeStart)), 1.6f);
            else if (t < Reveal + 0.3f) buried = 1f;
            else buried = 1f - Mathf.SmoothStep(0f, 1f, (t - Reveal - 0.3f) / (ClearEnd - Reveal - 0.3f));
            _overlay = buried * DistanceFactor(SmokeRadius);
        }

        /// <summary>Moves the placed pieces into one floating object, starting from where they lie.</summary>
        private void LiftPaddleOut()
        {
            var go = new GameObject("FloatingPaddle");
            _floatingPaddle = go.transform;
            Transform sockets = transform.Find("Altar/Sockets");
            _floatBase = sockets != null && sockets.childCount > 0 ? AveragePosition(sockets) : transform.TransformPoint(new Vector3(0f, 0.9f, 0f));
            _floatingPaddle.SetPositionAndRotation(_floatBase, transform.rotation);
            _floatingPaddle.SetParent(transform, true);
            foreach (KeyValuePair<int, GameObject> v in _placedVisuals)
                if (v.Value != null) v.Value.transform.SetParent(_floatingPaddle, true);
            // the slot's light follows it up
            if (_paddleLight != null) _paddleLight.transform.SetParent(_floatingPaddle, false);
            if (_paddleLight != null) _paddleLight.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        }

        private static Vector3 AveragePosition(Transform parent)
        {
            Vector3 sum = Vector3.zero;
            foreach (Transform c in parent) sum += c.position;
            return sum / parent.childCount;
        }

        private static float Noise(float t, float seed) => (Mathf.PerlinNoise(t * 9f, seed * 13.7f) - 0.5f) * 2f;

        private float DistanceFactor(float radius)
        {
            Transform me = NetworkClient.localPlayer != null ? NetworkClient.localPlayer.transform : null;
            Vector3 eye = me != null ? me.position : Camera.main != null ? Camera.main.transform.position : transform.position;
            float d = Vector3.Distance(eye, transform.position);
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(radius * 0.7f, radius, d));
        }

        /// <summary>Shakes the local camera while the paddle rises and shakes, stronger the closer you are (off with Reduce
        /// Flashing).</summary>
        private void ShakeCamera(float t, float shake)
        {
            if (t < RiseStart) return;
            float near = DistanceFactor(ShakeRadius);
            if (near <= 0f || DonkaPhiPisa.UI.GameSettings.ReduceFlashing) return;
            float rise = Mathf.InverseLerp(RiseStart, RiseEnd, t);
            float amp = (0.08f * rise + 0.55f * shake) * near;
            CameraKick.Kick(new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * amp);
        }

        // ---------------- smoke ----------------

        /// <summary>Makes the black smoke on first use (none if its material is missing), keeps it on the paddle and makes it pour
        /// harder over time.</summary>
        private void UpdateSmoke(float t)
        {
            if (_smoke == null)
            {
                Material mat = Resources.Load<Material>(SmokeMaterialResource);
                if (mat == null) return; // the screen still goes black; just no smoke clouds
                // on the altar, not on the paddle: the smoke has to outlive it
                var go = new GameObject("RitualSmoke");
                go.transform.SetParent(transform, false);
                _smoke = go.AddComponent<ParticleSystem>();
                SetUpSmoke(_smoke, mat);
            }
            if (_floatingPaddle != null) _smoke.transform.position = _floatingPaddle.position;
            float s = Mathf.Clamp01((t - SmokeStart) / (Reveal - SmokeStart));
            ParticleSystem.EmissionModule em = _smoke.emission;
            em.rateOverTime = Mathf.Lerp(18f, 190f, s * s);
            ParticleSystem.MainModule main = _smoke.main;
            main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Lerp(0.6f, 2.8f, s), Mathf.Lerp(1.2f, 4.5f, s));
            main.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Lerp(0.6f, 2.5f, s), Mathf.Lerp(1.5f, 5f, s));
        }

        /// <summary>Sets up the smoke particles: dark billowing puffs that shoot out, slow down, grow and drift up, staying where
        /// they're left.</summary>
        private static void SetUpSmoke(ParticleSystem ps, Material mat)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.02f, 0.02f, 0.025f, 0.9f), new Color(0.06f, 0.05f, 0.05f, 0.75f));
            main.simulationSpace = ParticleSystemSimulationSpace.World; // it pours out and stays as the paddle shakes
            main.gravityModifier = -0.015f;
            main.maxParticles = 2500;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;

            ParticleSystem.LimitVelocityOverLifetimeModule drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 0.6f;
            drag.dampen = 0.08f; // shoots out, then slows and billows

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.4f, 2.2f), new Keyframe(1f, 3.5f)));

            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.9f, 0.7f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.7f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.3f;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 3f;
            ps.Play();
        }

        /// <summary>The local player's view filling with black smoke (drawn over everything).</summary>
        private void DrawRitualOverlay()
        {
            if (_overlay <= 0.001f || Event.current.type != EventType.Repaint) return;
            if (_smokeTex == null) _smokeTex = MakeSmokeTexture(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            int depth = GUI.depth;
            GUI.depth = -1000;
            Color old = GUI.color;
            float t = Time.time;
            // swirling smoke layers, then solid black underneath them as it closes in
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(_overlay * 1.4f));
            var full = new Rect(0f, 0f, Screen.width, Screen.height);
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            GUI.DrawTextureWithTexCoords(full, _smokeTex, new Rect(t * 0.03f, t * 0.05f, 1.2f * aspect, 1.2f));
            GUI.DrawTextureWithTexCoords(full, _smokeTex, new Rect(-t * 0.045f, t * 0.02f + 0.37f, 0.8f * aspect, 0.8f));
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01((_overlay - 0.35f) / 0.65f));
            GUI.DrawTexture(full, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.depth = depth;
        }

        /// <summary>Makes the tiling dark cloud texture the smoke overlay scrolls across the screen.</summary>
        private static Texture2D MakeSmokeTexture()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = 0f, a = 1f, norm = 0f, f = 3f;
                for (int o = 0; o < 4; o++)
                {
                    // tileable: blend four shifted samples
                    float s00 = Mathf.PerlinNoise(u * f + o * 7f, v * f), s10 = Mathf.PerlinNoise((u - 1f) * f + o * 7f, v * f);
                    float s01 = Mathf.PerlinNoise(u * f + o * 7f, (v - 1f) * f), s11 = Mathf.PerlinNoise((u - 1f) * f + o * 7f, (v - 1f) * f);
                    n += Mathf.Lerp(Mathf.Lerp(s00, s10, u), Mathf.Lerp(s01, s11, u), v) * a;
                    norm += a; a *= 0.5f; f *= 2f;
                }
                n /= norm;
                float alpha = Mathf.Clamp01((n - 0.3f) * 2.2f);
                byte g = (byte)(10 + n * 18f);
                px[y * size + x] = new Color32(g, g, g, (byte)(alpha * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // ---------------- sound (made in code: no sound files) ----------------

        /// <summary>Starts the rising hum on the paddle, skipped ahead to where the ritual is now so late joiners hear it in
        /// step.</summary>
        private void StartHum(float t)
        {
            if (_humClip == null) _humClip = MakeHumSound(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var go = new GameObject("RitualHum");
            go.transform.SetParent(_floatingPaddle != null ? _floatingPaddle : transform, false);
            _hum = go.AddComponent<AudioSource>();
            _hum.clip = _humClip;
            _hum.spatialBlend = 1f;
            _hum.minDistance = 3f;
            _hum.maxDistance = 45f;
            _hum.rolloffMode = AudioRolloffMode.Linear;
            _hum.volume = 0.9f;
            _hum.time = Mathf.Clamp(t - RiseStart, 0f, _humClip.length - 0.05f); // in step for late joiners
            _hum.Play();
        }

        /// <summary>Plays a made-in-code sound once at a spot (making the clip the first time) and cleans up after it.</summary>
        private static void PlayClip(ref AudioClip clip, System.Func<AudioClip> make, Vector3 at, float volume, float maxDistance)
        {
            if (clip == null) clip = make(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var go = new GameObject(clip.name);
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = volume;
            src.Play();
            Destroy(go, clip.length + 0.1f);
        }

        /// <summary>A low drone that climbs in pitch and swells, with a rumble growing under it (10.5 s).</summary>
        private static AudioClip MakeHumSound()
        {
            const int rate = 44100;
            const float length = Reveal - RiseStart;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(3);
            float low = 0f, p1 = 0f, p2 = 0f, p3 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, k = t / length;
                float freq = Mathf.Lerp(48f, 92f, k * k);
                p1 += freq / rate; p2 += freq * 1.012f / rate; p3 += freq * 2.003f / rate;
                float tone = Mathf.Sin(p1 * Mathf.PI * 2f) + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.8f + Mathf.Sin(p3 * Mathf.PI * 2f) * 0.3f;
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.02f;
                float env = Mathf.Clamp01(t / 2f) * Mathf.Lerp(0.35f, 1f, k);
                data[i] = Mathf.Clamp((tone * 0.22f + low * 2.2f * k) * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RitualHum", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Every candle snuffed at once: a deep "whump" of air.</summary>
        private static AudioClip MakeBlowoutSound()
        {
            const int rate = 44100;
            int n = (int)(rate * 1.4f);
            var data = new float[n];
            var rng = new System.Random(5);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.05f;
                float thump = Mathf.Sin(t * Mathf.PI * 2f * Mathf.Lerp(70f, 35f, t)) * Mathf.Exp(-t * 6f);
                data[i] = Mathf.Clamp((low * 3f * Mathf.Exp(-t * 3.5f) + thump * 0.8f) * Mathf.Clamp01(t / 0.02f), -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RitualBlowout", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// The Were-Donkey's roar: a donkey's "hee-haw" pitched down and torn up with a throaty growl, so it sounds
        /// like a donkey and like something that shouldn't exist.
        /// </summary>
        private static AudioClip MakeRoarSound()
        {
            const int rate = 44100;
            const float length = 2.6f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(9);
            float phase = 0f, low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                // hee (high, falling) / haw (low, falling), twice
                float cycle = t % 1.2f;
                bool hee = cycle < 0.45f;
                float local = hee ? cycle / 0.45f : (cycle - 0.45f) / 0.75f;
                float freq = (hee ? Mathf.Lerp(390f, 300f, local) : Mathf.Lerp(190f, 120f, local)) * 0.62f;
                phase += freq / rate;
                float saw = (phase % 1f) * 2f - 1f;                       // buzzy, like a voice
                float growl = 0.6f + 0.4f * Mathf.Sin(t * Mathf.PI * 2f * 31f); // throat rattle
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.18f;
                float breath = Mathf.Clamp01(Mathf.Sin(local * Mathf.PI)) * (hee ? 0.9f : 1f);
                float env = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((length - t) / 0.4f);
                float s = (saw * growl * 0.8f + low * 1.4f) * breath * env;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(s * 2.2f) * 0.85f, -1f, 1f); // distortion
            }
            AudioClip clip = AudioClip.Create("WereDonkeyRoar", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
