using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// A thrown beer can: the clatter when it lands carries, and pulls anything listening (NoiseEvents) toward it.
    /// Lives on the Beer Can's world prefab (Tools > Donka Phi Pisa > Party Junk > Build Party Junk).
    /// </summary>
    [RequireComponent(typeof(WorldItem))]
    public class ClatterOnLanding : NetworkBehaviour, IThrownItem
    {
        [Tooltip("How far away it can be heard when it lands (m).")]
        public float noiseRange = 25f;

        private bool _armed;
        private GameObject _thrower;
        private Transform _throwerRoot;
        private static AudioClip _clatter;

        /// <summary>Server: the can was just thrown, so its next landing (not on the thrower) clatters.</summary>
        [Server]
        public void ServerOnThrown(GameObject thrower)
        {
            _armed = true;
            _thrower = thrower;
            NetworkIdentity id = thrower != null ? thrower.GetComponentInParent<NetworkIdentity>() : null;
            _throwerRoot = id != null ? id.transform : null;
        }

        /// <summary>
        /// Server: the first thing a thrown can hits (other than the thrower) makes a noise NPCs hear and plays the clatter everywhere.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (!isServer || !_armed) return;
            if (_throwerRoot != null && collision.transform.IsChildOf(_throwerRoot)) return;
            _armed = false;
            Vector3 at = collision.GetContact(0).point;
            NoiseEvents.ServerMake(at, noiseRange, _thrower);
            RpcClatter(at);
        }

        /// <summary>Every game: plays the can's clatter in 3D where it landed, on a throwaway object.</summary>
        [ClientRpc]
        private void RpcClatter(Vector3 at)
        {
            if (_clatter == null) _clatter = MakeClatter(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
            var go = new GameObject("Can Clatter");
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = _clatter;
            src.spatialBlend = 1f;
            src.minDistance = 2f;
            src.maxDistance = noiseRange * 1.6f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.pitch = Random.Range(0.9f, 1.12f);
            src.Play();
            Destroy(go, _clatter.length + 0.2f);
        }

        /// <summary>An aluminium can bouncing: a few bright metallic tinks, each quieter.</summary>
        private static AudioClip MakeClatter()
        {
            const int rate = 44100;
            const float length = 0.9f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(3);
            float[] hits = { 0f, 0.16f, 0.29f, 0.4f, 0.48f };
            for (int h = 0; h < hits.Length; h++)
            {
                float amp = 0.9f * Mathf.Pow(0.62f, h);
                float f1 = 2100f + h * 140f, f2 = 3350f - h * 90f, f3 = 5200f;
                int start = (int)(hits[h] * rate);
                for (int i = start; i < n; i++)
                {
                    float t = (i - start) / (float)rate;
                    float env = Mathf.Exp(-t * 38f);
                    if (env < 0.001f) break;
                    float white = (float)rng.NextDouble() * 2f - 1f;
                    data[i] += amp * env * (Mathf.Sin(t * 2f * Mathf.PI * f1) * 0.5f + Mathf.Sin(t * 2f * Mathf.PI * f2) * 0.35f +
                                            Mathf.Sin(t * 2f * Mathf.PI * f3) * 0.15f + white * Mathf.Exp(-t * 300f) * 0.6f);
                }
            }
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i] * 0.7f, -1f, 1f);
            AudioClip clip = AudioClip.Create("CanClatter", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
