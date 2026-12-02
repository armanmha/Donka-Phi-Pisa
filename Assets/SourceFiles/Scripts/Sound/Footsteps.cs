using System.Collections.Generic;
using DonkaPhiPisa.Objectives.OldPaddle;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// Footsteps that sound like what you're walking on (issue #139): dirt, grass, water or wood.
    ///
    /// What's underfoot:
    ///   - Water: standing in the lake or river (the ground under you is below the water's surface and you're not up on
    ///     a bridge), or a water collider right under your feet.
    ///   - Terrain: whichever terrain layer is painted thickest under you. A layer named like grass/moss/leaves is grass,
    ///     like dirt/mud/sand/path is dirt; otherwise its texture's colour decides (green = grass, anything else = dirt).
    ///   - Anything else (floors, the van, porches): wood, unless its material is named like stone/metal/concrete, which
    ///     keeps the character's own steps (Hard).
    /// Sounds: Resources/Sounds/Footsteps/{Dirt,Grass,Water,Wood}. Used by the players (FirstPersonController) and
    /// anything with <see cref="WalkerFootsteps"/> (frat brothers, the Wendigo).
    /// </summary>
    public static class Footsteps
    {
        public enum Surface { Hard, Dirt, Grass, Water, Wood }

        private static readonly Dictionary<Surface, AudioClip[]> Sets = new Dictionary<Surface, AudioClip[]>();
        private static readonly Dictionary<string, int> Last = new Dictionary<string, int>();
        private static readonly Dictionary<TerrainLayer, Surface> LayerSurfaces = new Dictionary<TerrainLayer, Surface>();
        private static WaterAreas _water;
        private static bool _hooked;
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        /// <summary>What's under <paramref name="feet"/> (a point at the bottom of whoever's walking).</summary>
        public static Surface Under(Vector3 feet)
        {
            if (Wading(feet)) return Surface.Water;

            Vector3 from = feet + Vector3.up * 0.5f;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, Hits, 1.6f, ~0, QueryTriggerInteraction.Collide);
            Collider ground = null;
            float nearest = float.MaxValue;
            bool waterHit = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = Hits[i].collider;
                if (c == null) continue;
                if (c.TryGetComponent(out Renderer r) && WaterAreas.LooksLikeWater(r)) { waterHit = true; continue; }
                if (c.isTrigger || c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue; // items, zones
                if (c.GetComponentInParent<CharacterController>() != null) continue; // ourselves
                if (Hits[i].distance < nearest) { nearest = Hits[i].distance; ground = c; }
            }
            if (waterHit && ground is TerrainCollider) return Surface.Water;
            if (ground is TerrainCollider tc) return OnTerrain(tc.GetComponent<Terrain>(), feet);
            if (ground != null) return OnObject(ground);
            if (waterHit) return Surface.Water;
            // nothing under us (mid-step off an edge): go by the terrain, if there is one here
            foreach (Terrain t in Terrain.activeTerrains)
                if (Over(t, feet)) return OnTerrain(t, feet);
            return Surface.Hard;
        }

        /// <summary>A step sound for <paramref name="surface"/> (never the same one twice in a row), or null if none.</summary>
        public static AudioClip Clip(Surface surface)
        {
            if (surface == Surface.Hard) return null;
            return Pick("Footsteps/" + surface, Load(surface));
        }

        /// <summary>A random clip from Resources/Sounds/<paramref name="folder"/>, never the same one twice running.</summary>
        public static AudioClip Pick(string folder, AudioClip[] set = null)
        {
            set ??= SoundBank.GetAll(folder);
            if (set == null || set.Length == 0) return null;
            int i = Random.Range(0, set.Length);
            if (set.Length > 1 && Last.TryGetValue(folder, out int last) && i == last) i = (i + 1 + Random.Range(0, set.Length - 1)) % set.Length;
            Last[folder] = i;
            return set[i];
        }

        /// <summary>How loud each surface is next to the others (the recordings aren't the same level).</summary>
        public static float Loudness(Surface s) => s switch
        {
            Surface.Water => 0.9f,
            Surface.Grass => 0.75f,
            Surface.Wood => 0.8f,
            Surface.Dirt => 0.8f,
            _ => 1f,
        };

        /// <summary>Plays <paramref name="clip"/> at <paramref name="at"/>, a little higher or lower each time.</summary>
        public static AudioSource PlayAt(AudioClip clip, Vector3 at, float volume, float maxDistance = 25f, float minDistance = 1.5f,
            float pitch = 1f, float pitchSpread = 0.07f)
        {
            if (clip == null || volume <= 0f) return null;
            var go = new GameObject(clip.name);
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = pitch + Random.Range(-pitchSpread, pitchSpread);
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear; // footsteps stop at maxDistance, they don't carry forever
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
            src.Play();
            Object.Destroy(go, clip.length / src.pitch + 0.2f);
            return src;
        }

        // ---------------- what's underfoot ----------------

        private static AudioClip[] Load(Surface s)
        {
            if (!Sets.TryGetValue(s, out AudioClip[] set)) Sets[s] = set = SoundBank.GetAll("Footsteps/" + s);
            return set;
        }

        /// <summary>Are these feet in water? Finds the map's water once per scene (and clears the cached layers on scene load).</summary>
        private static bool Wading(Vector3 feet)
        {
            if (!_hooked)
            {
                SceneManager.sceneLoaded += (_, _) => { _water = null; LayerSurfaces.Clear(); };
                _hooked = true;
            }
            _water ??= WaterAreas.Find();
            return _water.Count > 0 && _water.Wading(feet);
        }

        private static bool Over(Terrain t, Vector3 p)
        {
            if (t == null || t.terrainData == null) return false;
            Vector3 o = t.transform.position, s = t.terrainData.size;
            return p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z;
        }

        /// <summary>The surface of whichever terrain layer is painted strongest at this point (dirt if the terrain has no layers).</summary>
        private static Surface OnTerrain(Terrain t, Vector3 p)
        {
            if (t == null || t.terrainData == null) return Surface.Dirt;
            TerrainData d = t.terrainData;
            TerrainLayer[] layers = d.terrainLayers;
            if (layers == null || layers.Length == 0 || d.alphamapLayers == 0) return Surface.Dirt;
            Vector3 local = p - t.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(local.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(local.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
            float[,,] mix = d.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int i = 1; i < mix.GetLength(2); i++) if (mix[0, 0, i] > mix[0, 0, best]) best = i;
            return best < layers.Length ? Of(layers[best]) : Surface.Dirt;
        }

        /// <summary>Grass or dirt for a terrain layer, guessed from its name (or its colour if the name doesn't say). Cached per layer.</summary>
        private static Surface Of(TerrainLayer layer)
        {
            if (layer == null) return Surface.Dirt;
            if (LayerSurfaces.TryGetValue(layer, out Surface s)) return s;
            string name = (layer.name + " " + (layer.diffuseTexture != null ? layer.diffuseTexture.name : "")).ToLowerInvariant();
            if (Has(name, "grass", "moss", "leaf", "leaves", "meadow", "lawn", "fern")) s = Surface.Grass;
            else if (Has(name, "dirt", "mud", "sand", "soil", "path", "gravel", "rock", "stone")) s = Surface.Dirt;
            else s = LooksGreen(layer) ? Surface.Grass : Surface.Dirt;
            LayerSurfaces[layer] = s;
            return s;
        }

        /// <summary>The layer's texture, averaged down to one colour on the GPU (it needn't be readable): green or not?</summary>
        private static bool LooksGreen(TerrainLayer layer)
        {
            Texture tex = layer.diffuseTexture;
            if (tex == null) return false;
            RenderTexture rt = RenderTexture.GetTemporary(4, 4, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture old = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
            read.Apply();
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            Color sum = Color.black;
            foreach (Color c in read.GetPixels()) sum += c;
            Object.Destroy(read);
            Color avg = sum / 16f * (Color)layer.diffuseRemapMax;
            return avg.g > avg.r * 1.05f && avg.g > avg.b * 1.1f;
        }

        /// <summary>The surface of a non-terrain floor, guessed from its object and material names. Anything unknown counts as wood.</summary>
        private static Surface OnObject(Collider c)
        {
            string name = c.name;
            if (c.sharedMaterial != null) name += " " + c.sharedMaterial.name;
            if (c.TryGetComponent(out Renderer r) && r.sharedMaterial != null) name += " " + r.sharedMaterial.name;
            name = name.ToLowerInvariant();
            if (Has(name, "grass", "moss", "lawn")) return Surface.Grass;
            if (Has(name, "dirt", "mud", "sand", "soil", "ground", "gravel")) return Surface.Dirt;
            if (Has(name, "stone", "rock", "concrete", "metal", "steel", "tile", "asphalt", "road", "brick", "marble")) return Surface.Hard;
            return Surface.Wood;
        }

        private static bool Has(string s, params string[] words)
        {
            foreach (string w in words) if (s.Contains(w)) return true;
            return false;
        }
    }
}
