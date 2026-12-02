using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Donkey.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Donkey > Make Sleeping Donkey Prefab (easter egg).
    /// Builds Assets/Prefabs/Donkey/SleepingDonkey.prefab from Models/Donkey/ShrekDonkey/"Donkey Avatar anims.fbx"
    /// (that file has the mesh as well as the animations): a decoration that loops its sleeping animation. It has a
    /// NetworkIdentity because DonkeySpawner puts one out on every forest map for everyone (it does nothing else).
    /// Safe to run again.
    /// </summary>
    public static class SleepingDonkeyMenu
    {
        private const string ModelPath = "Assets/SourceFiles/Models/Donkey/ShrekDonkey/Donkey Avatar anims.fbx";
        private const string PrefabPath = "Assets/Prefabs/Donkey/SleepingDonkey.prefab";
        private const string SleepClip = "m_Donkey_sleeping";
        private const float TargetLength = 1.6f; // nose to tail, metres

        // helper objects that came with the model from its original app (hit boxes, effect spawn points)
        private static readonly string[] HelperPrefixes = { "Collision_", "ExtraFoodColision", "CFXM3", "FeetParticle" };

        /// <summary>
        /// Builds the SleepingDonkey prefab: switches the model to Legacy animation, hides its helper objects, scales it to
        /// about 1.6 m long standing on the root, and loops the sleep clip. Also called by DonkeySpawningSetup.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Donkey/Make Sleeping Donkey Prefab (easter egg)", priority = 30)]
        public static void Make()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Donkey] Leave Play mode first.");
                return;
            }

            if (AssetImporter.GetAtPath(ModelPath) is ModelImporter importer &&
                importer.animationType != ModelImporterAnimationType.Legacy)
            {
                importer.animationType = ModelImporterAnimationType.Legacy;
                importer.SaveAndReimport();
            }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            AnimationClip sleep = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name.EndsWith(SleepClip));
            if (model == null || sleep == null)
            {
                Debug.LogError($"[Donkey] Couldn't find the model or its \"{SleepClip}\" animation in {ModelPath}.");
                return;
            }

            GameObject root = new GameObject("SleepingDonkey");
            try
            {
                GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Model";

                foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
                    if (HelperPrefixes.Any(p => t.name.StartsWith(p))) t.gameObject.SetActive(false);

                // ~1.6 m long, standing at the root
                Bounds b = Bounds(visual);
                float length = Mathf.Max(b.size.x, b.size.z);
                visual.transform.localScale = Vector3.one * (TargetLength / Mathf.Max(0.001f, length));
                b = Bounds(visual);
                visual.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);

                Animation animation = visual.GetComponentInChildren<Animation>();
                if (animation == null) animation = visual.AddComponent<Animation>();
                if (animation.GetClip(sleep.name) == null) animation.AddClip(sleep, sleep.name);
                animation.clip = sleep;
                animation.wrapMode = WrapMode.Loop;
                animation.playAutomatically = true;
                animation.cullingType = AnimationCullingType.BasedOnRenderers; // costs nothing when nobody's looking

                root.AddComponent<Mirror.NetworkIdentity>(); // spawned by the server (DonkeySpawner)

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[Donkey] Made {PrefabPath}, looping \"{sleep.name}\". DonkeySpawner puts one out on each forest map.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>The world-space box around all the visible renderers under <paramref name="go"/> (a 1 m box if it has none).</summary>
        private static Bounds Bounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
