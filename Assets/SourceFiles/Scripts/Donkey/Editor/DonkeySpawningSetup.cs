using Mirror;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Donkey.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Donkey > Set Up Donkey Spawning: makes Resources/Donkey/DonkeySpawning (which prefabs
    /// DonkeySpawner puts out) and gives the sleeping easter-egg donkey a NetworkIdentity so it can be spawned for
    /// everyone. Runs on its own when the editor opens if anything's missing. Safe to run again.
    /// Also the Play mode test menus: respawn the donkeys, jump to a herd or the sleeping donkey, make one bray.
    /// </summary>
    [InitializeOnLoad]
    public static class DonkeySpawningSetup
    {
        private const string Menu = "Tools/Donka Phi Pisa/Donkey/";
        private const string DonkeyPrefabPath = "Assets/Prefabs/Donkey/RidableDonkey.prefab";
        private const string SleeperPrefabPath = "Assets/Prefabs/Donkey/SleepingDonkey.prefab";
        private const string SettingsFolder = "Assets/SourceFiles/Resources/Donkey";
        private const string SettingsPath = SettingsFolder + "/DonkeySpawning.asset";

        /// <summary>When the editor loads (not entering Play mode), runs <see cref="SetUp"/> if the settings or the sleeper's NetworkIdentity are missing.</summary>
        static DonkeySpawningSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (NeedsSetUp()) SetUp();
            };
        }

        private static bool NeedsSetUp()
        {
            var settings = AssetDatabase.LoadAssetAtPath<DonkeySpawning>(SettingsPath);
            GameObject sleeper = AssetDatabase.LoadAssetAtPath<GameObject>(SleeperPrefabPath);
            return settings == null || settings.donkeyPrefab == null || settings.sleepingDonkeyPrefab == null ||
                   (sleeper != null && sleeper.GetComponent<NetworkIdentity>() == null);
        }

        /// <summary>
        /// Makes the sleeping donkey prefab if it's missing and gives it a NetworkIdentity, then creates or updates the
        /// DonkeySpawning settings to point at both prefabs. Edit mode only.
        /// </summary>
        [MenuItem(Menu + "Set Up Donkey Spawning", priority = 40)]
        public static void SetUp()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Donkey] Leave Play mode first."); return; }

            GameObject donkey = AssetDatabase.LoadAssetAtPath<GameObject>(DonkeyPrefabPath);
            if (donkey == null) { Debug.LogWarning($"[Donkey] No {DonkeyPrefabPath}."); return; }

            // the sleeping donkey: made if missing, and networked so the server can put it out for everyone
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SleeperPrefabPath) == null) SleepingDonkeyMenu.Make();
            GameObject sleeper = AssetDatabase.LoadAssetAtPath<GameObject>(SleeperPrefabPath);
            if (sleeper != null && sleeper.GetComponent<NetworkIdentity>() == null)
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(SleeperPrefabPath);
                try
                {
                    contents.AddComponent<NetworkIdentity>();
                    PrefabUtility.SaveAsPrefabAsset(contents, SleeperPrefabPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
                sleeper = AssetDatabase.LoadAssetAtPath<GameObject>(SleeperPrefabPath);
            }

            if (!AssetDatabase.IsValidFolder(SettingsFolder)) AssetDatabase.CreateFolder("Assets/SourceFiles/Resources", "Donkey");
            var settings = AssetDatabase.LoadAssetAtPath<DonkeySpawning>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<DonkeySpawning>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            settings.donkeyPrefab = donkey;
            settings.sleepingDonkeyPrefab = sleeper;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Donkey] Donkey spawning set up ({SettingsPath}): herds of {DonkeyPrefabPath}, plus {SleeperPrefabPath}.");
        }

        // ---------------- Play mode testing ----------------

        [MenuItem(Menu + "Play Mode: Respawn Donkeys Now", priority = 60)]
        public static void Respawn()
        {
            if (!Hosting()) return;
            DonkeySpawner.ServerSpawn();
        }

        /// <summary>Host only: puts your player 12 m from the closest herd's middle.</summary>
        [MenuItem(Menu + "Play Mode: Teleport To Nearest Herd", priority = 61)]
        public static void ToNearestHerd()
        {
            if (!Hosting()) return;
            Transform me = LocalBody();
            if (me == null) return;
            Vector3? best = null;
            foreach (Vector3 c in DonkeySpawner.HerdCentres)
                if (best == null || Vector3.Distance(me.position, c) < Vector3.Distance(me.position, best.Value)) best = c;
            if (best == null) { Debug.LogWarning("[Donkey] No herds on this map (only forest maps get them)."); return; }
            Teleport(me, best.Value + new Vector3(0f, 0f, -12f)); // 12 m away, so they don't all get up at once
        }

        /// <summary>Host only: puts your player 4 m from the sleeping donkey, if this map has one.</summary>
        [MenuItem(Menu + "Play Mode: Teleport To Sleeping Donkey", priority = 62)]
        public static void ToSleeper()
        {
            if (!Hosting()) return;
            Transform me = LocalBody();
            if (me == null) return;
            if (DonkeySpawner.SleeperSpot == null) { Debug.LogWarning("[Donkey] No sleeping donkey on this map."); return; }
            Teleport(me, DonkeySpawner.SleeperSpot.Value + new Vector3(0f, 0f, -4f));
        }

        /// <summary>Host only: makes the donkey closest to you bray, heard on this game only.</summary>
        [MenuItem(Menu + "Play Mode: Make Nearest Donkey Bray", priority = 63)]
        public static void BrayNearest()
        {
            if (!Hosting()) return;
            Transform me = LocalBody();
            RidableDonkey best = null;
            foreach (RidableDonkey d in Object.FindObjectsByType<RidableDonkey>(FindObjectsSortMode.None))
                if (best == null || (me != null && Vector3.Distance(me.position, d.transform.position) < Vector3.Distance(me.position, best.transform.position)))
                    best = d;
            if (best == null) { Debug.LogWarning("[Donkey] No donkeys here."); return; }
            best.PlayBray(false); // only on this game (the real ones are sent to everyone by the server)
        }

        private static bool Hosting()
        {
            if (Application.isPlaying && NetworkServer.active) return true;
            Debug.LogWarning("[Donkey] Enter Play mode and host a game first.");
            return false;
        }

        private static Transform LocalBody()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) { Debug.LogWarning("[Donkey] No local player yet."); return null; }
            CharacterController body = me.GetComponentInChildren<CharacterController>();
            return body != null ? body.transform : me.transform;
        }

        /// <summary>Moves the player's body to a spot on the terrain, turning the CharacterController off for the move so it sticks.</summary>
        private static void Teleport(Transform body, Vector3 to)
        {
            float h = DonkaPhiPisa.Objectives.OldPaddle.WaterAreas.TerrainHeight(to);
            if (!float.IsNaN(h)) to.y = h + 0.2f;
            CharacterController cc = body.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            body.position = to;
            if (cc != null) cc.enabled = true;
        }
    }
}
