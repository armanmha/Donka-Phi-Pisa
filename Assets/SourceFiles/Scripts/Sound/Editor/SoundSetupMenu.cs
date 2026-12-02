using System.Collections.Generic;
using DonkaPhiPisa.Flashlight;
using DonkaPhiPisa.Health;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Sound.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Sound.
    /// Open the game scene to set up (FratHouse_Tutorial or Forest1) first, and don't be in Play mode. Safe to run more than once.
    /// </summary>
    public static class SoundSetupMenu
    {
        private const string SoundFolder = "Assets/SourceFiles/SoundFX";
        private const string Menu = "Tools/Donka Phi Pisa/Sound/";
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string AmbienceFolder = SoundFolder + "/Ambience/";
        private const string FlashlightFolder = SoundFolder + "/Flashlight/";
        private const string DamageFolder = SoundFolder + "/Damage";

        [MenuItem(Menu + "Set Up Everything (Splice Sounds)", priority = 0)]
        public static void SetUpEverything()
        {
            AssignFlashlightSounds();
            AddAmbientSoundscape();
            AssignAmbientSounds();
            AddDamageSounds();
        }

        /// <summary>
        /// Adds PlayerDamageSounds to the Robot and fills it from SoundFX/Damage:
        /// "heart" in the name = the heartbeat loop, "dying"/"death" = the death sound, anything else = a hit impact.
        /// </summary>
        [MenuItem(Menu + "4. Add Damage Sounds To PlayerRobot", priority = 24)]
        public static void AddDamageSounds()
        {
            EnsureFolder(DamageFolder);

            AudioClip heartbeat = null;
            AudioClip death = null;
            var impacts = new List<AudioClip>();
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { DamageFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;
                if (heartbeat == null && NameHas(clip, "heart")) heartbeat = clip;
                else if (death == null && (NameHas(clip, "dying") || NameHas(clip, "death"))) death = clip;
                else impacts.Add(clip);
            }
            if (heartbeat == null && impacts.Count == 0)
                Debug.LogWarning($"[Sound] No sounds in {DamageFolder} yet. Add an impact and a heartbeat (with 'heart' in its name), then run this again.");

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                PlayerHealth health = root.GetComponentInChildren<PlayerHealth>(true);
                if (health == null)
                {
                    Debug.LogError("[Sound] PlayerRobot has no PlayerHealth. Run Tools > Donka Phi Pisa > Health first.");
                    return;
                }

                PlayerDamageSounds sounds = health.GetComponent<PlayerDamageSounds>();
                if (sounds == null) sounds = health.gameObject.AddComponent<PlayerDamageSounds>();
                if (impacts.Count > 0) sounds.impactSounds = impacts.ToArray();
                if (heartbeat != null) sounds.heartbeatLoop = heartbeat;
                if (death != null) sounds.deathSound = death;
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log($"[Sound] Damage sounds on PlayerRobot: {impacts.Count} impact(s), " +
                          $"heartbeat: {(heartbeat != null ? heartbeat.name : "none")}, death: {(death != null ? death.name : "none")}.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Sets the flashlight's on/off clicks, battery insert/swap and low-battery sounds on the PlayerRobot prefab.</summary>
        [MenuItem(Menu + "1. Assign Flashlight Sounds To PlayerRobot", priority = 21)]
        public static void AssignFlashlightSounds()
        {
            AudioClip on = Load(FlashlightFolder + "flashlight_ON.ogg");
            AudioClip off = Load(FlashlightFolder + "flashlight_OFF.ogg");
            if (on == null && off == null) return;

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                PlayerFlashlight flashlight = root.GetComponentInChildren<PlayerFlashlight>(true);
                if (flashlight == null)
                {
                    Debug.LogError("[Sound] PlayerRobot has no PlayerFlashlight. Run Tools > Donka Phi Pisa > Flashlight first.");
                    return;
                }
                flashlight.clickSound = on;
                flashlight.clickOffSound = off; // also used for the dead-battery click

                AudioClip insert = Load(FlashlightFolder + "FlashlightInsert_AP1.1087.ogg");
                flashlight.plugInSound = insert;
                flashlight.batterySwapSound = insert; // swapping in a battery with R sounds like inserting it too
                flashlight.batteryDeadSound = Load(FlashlightFolder + "FF_CA_foley_smoke_alarm_replace_batteries_low.ogg");
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log("[Sound] Flashlight on/off clicks set on PlayerRobot.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Fills the scene's Ambient Soundscape with the team's Splice sounds: long ones loop, short ones play at random.</summary>
        [MenuItem(Menu + "3. Assign Ambient Sounds To Soundscape", priority = 23)]
        public static void AssignAmbientSounds()
        {
            AmbientSoundscape soundscape = Object.FindFirstObjectByType<AmbientSoundscape>();
            if (soundscape == null)
            {
                Debug.LogError("[Sound] No Ambient Soundscape in the open scene. Run '2. Add Ambient Soundscape To Open Scene' first.");
                return;
            }

            Undo.RecordObject(soundscape, "Assign Ambient Sounds");
            soundscape.loops = new List<AmbientSoundscape.Loop>
            {
                LoopOf("Forest night", "BRS_Atmos_Forest_Evening_Quiet.ogg", 0.5f),
                LoopOf("Night insects", "BRS_Atmos_Forest_Evening_Crickets-Birds_Distant_Frogs.ogg", 0.3f),
                LoopOf("Wind in the grass", "BRS_Leaves_Tall_Grass_Wind_Mvs_Rustles_2.ogg", 0.3f),
                LoopOf("Low drone", "Passive Drone.ogg", 0.2f),
            };
            soundscape.randomSounds = new List<AmbientSoundscape.RandomSound>
            {
                RandomOf("Owl", "KSHMR_sok5_fx_animal_owl_hoo_D.ogg", 0.6f, 1f),
                RandomOf("Owl call", "KSHMR_sok5_fx_animal_owl_melody_F.ogg", 0.5f, 0.6f),
                RandomOf("Twig snap", "TS_FOREST_STONE_foley_twigs_snapping_2.ogg", 0.8f, 1.5f),
                RandomOf("Distant knocking", "MNT_SLA_perc_wood_knocks_hole_taps_tick_tock.ogg", 0.6f, 0.4f),
                RandomOf("Dread swell", "Scary Drone.ogg", 0.4f, 0.2f),
            };

            EditorUtility.SetDirty(soundscape);
            EditorSceneManager.MarkSceneDirty(soundscape.gameObject.scene);
            Selection.activeGameObject = soundscape.gameObject;
            Debug.Log("[Sound] Ambient sounds assigned. Save the scene (Ctrl+S).");
        }

        private static AmbientSoundscape.Loop LoopOf(string name, string file, float volume) =>
            new AmbientSoundscape.Loop { name = name, clip = Load(AmbienceFolder + file), volume = volume };

        private static AmbientSoundscape.RandomSound RandomOf(string name, string file, float volume, float weight) =>
            new AmbientSoundscape.RandomSound { name = name, clip = Load(AmbienceFolder + file), volume = volume, weight = weight };

        private static bool NameHas(AudioClip clip, string part) =>
            clip.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0;

        private static AudioClip Load(string path)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) Debug.LogWarning($"[Sound] Couldn't find {path}");
            return clip;
        }

        /// <summary>
        /// Adds an Ambient Soundscape with empty, labelled loop and random-sound slots to the open scene (or selects the one
        /// already there), and makes the sound folders. Refuses during Play mode.
        /// </summary>
        [MenuItem(Menu + "2. Add Ambient Soundscape To Open Scene", priority = 22)]
        public static void AddAmbientSoundscape()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Sound] Leave Play mode first: anything added during Play is thrown away when it stops.");
                return;
            }

            // somewhere to drop the sounds
            EnsureFolder(SoundFolder + "/Flashlight");
            EnsureFolder(SoundFolder + "/Ambience");

            AmbientSoundscape existing = Object.FindFirstObjectByType<AmbientSoundscape>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[Sound] The scene already has an Ambient Soundscape; selected it.");
                return;
            }

            GameObject go = new GameObject("Ambient Soundscape");
            AmbientSoundscape soundscape = go.AddComponent<AmbientSoundscape>();

            // empty, labelled slots with starting volumes: drag clips into them
            soundscape.loops = new List<AmbientSoundscape.Loop>
            {
                new AmbientSoundscape.Loop { name = "Wind", volume = 0.5f },
                new AmbientSoundscape.Loop { name = "Night insects", volume = 0.35f },
                new AmbientSoundscape.Loop { name = "Low drone", volume = 0.25f },
            };
            soundscape.randomSounds = new List<AmbientSoundscape.RandomSound>
            {
                new AmbientSoundscape.RandomSound { name = "Owl", volume = 0.6f, weight = 1f },
                new AmbientSoundscape.RandomSound { name = "Twig snap", volume = 0.8f, weight = 1.5f },
                new AmbientSoundscape.RandomSound { name = "Leaves rustle", volume = 0.5f, weight = 2f },
                new AmbientSoundscape.RandomSound { name = "Distant knocking", volume = 0.7f, weight = 0.4f },
            };

            Undo.RegisterCreatedObjectUndo(go, "Create Ambient Soundscape");
            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
            Debug.Log("[Sound] Added 'Ambient Soundscape'. Drag clips into its slots, then save the scene (Ctrl+S). " +
                      $"Put the sound files in {SoundFolder}/Ambience and {SoundFolder}/Flashlight.");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
