using System.Collections.Generic;
using Mirror;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Inventory.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > Add Drop Physics To All Items.
    /// Gives every item's world prefab a Rigidbody, ItemPhysics (gravity from weight) and NetworkRigidbodyReliable
    /// (the host simulates, everyone sees it), and fills in a starting weight for items that still have the default.
    /// After this, G drops items from your hand and they fall. Safe to run again (e.g. after adding a new item).
    /// </summary>
    public static class ItemPhysicsSetupMenu
    {
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";

        /// <summary>Starting weights (kg) for the items we have. Tweak them on each item asset afterwards.</summary>
        private static readonly Dictionary<string, float> StartingWeights = new Dictionary<string, float>
        {
            { "battery", 0.1f },
            { "flare", 0.3f },
            { "flashlight", 0.4f },
            { "fermented_donkey_juice", 0.35f },
            { "basketball", 0.62f },
            { "ping_pong_ball", 0.0027f },
        };

        /// <summary>
        /// Menu: for every item asset, fills in a starting weight if it's still the default 0.5 kg, and adds drop physics
        /// to its world prefab (items without one are skipped).
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Items/Add Drop Physics To All Items", priority = 0)]
        public static void AddToAllItems()
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:ItemData", new[] { ItemsFolder }))
            {
                ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(guid));
                if (item == null) continue;

                if (Mathf.Approximately(item.weight, 0.5f) && StartingWeights.TryGetValue(item.itemId, out float w))
                {
                    item.weight = w;
                    EditorUtility.SetDirty(item);
                }
                if (item.worldPrefab == null) continue; // can't be dropped anyway

                AddPhysics(AssetDatabase.GetAssetPath(item.worldPrefab), null);
                count++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Items] Drop physics on {count} item prefab(s). Set each item's Weight (kg) on its asset in {ItemsFolder}.");
        }

        /// <summary>Adds Rigidbody + ItemPhysics + NetworkRigidbodyReliable to a world-item prefab (keeps existing settings).</summary>
        public static void AddPhysics(string prefabPath, PhysicsMaterial colliderMaterial)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null) return;
            try
            {
                if (!root.TryGetComponent(out Rigidbody body))
                {
                    body = root.AddComponent<Rigidbody>();
                    body.linearDamping = 0.05f;
                    body.angularDamping = 0.3f;
                }
                body.useGravity = false; // ItemPhysics applies gravity scaled by the item's weight
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // small/fast items don't fall through floors

                if (root.GetComponent<ItemPhysics>() == null) root.AddComponent<ItemPhysics>();

                if (root.GetComponent<NetworkRigidbodyReliable>() == null)
                {
                    // replaces a plain NetworkTransform if there is one
                    foreach (NetworkTransformBase old in root.GetComponents<NetworkTransformBase>()) Object.DestroyImmediate(old, true);
                    NetworkRigidbodyReliable sync = root.AddComponent<NetworkRigidbodyReliable>();
                    sync.target = root.transform;
                    sync.syncDirection = SyncDirection.ServerToClient;
                }

                foreach (Collider c in root.GetComponentsInChildren<Collider>())
                {
                    if (c.isTrigger) continue;
                    // a Rigidbody can only use convex mesh colliders
                    if (c is MeshCollider mesh) mesh.convex = true;
                    if (colliderMaterial != null) c.sharedMaterial = colliderMaterial;
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
