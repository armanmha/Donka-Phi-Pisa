using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Boot Intro:
    ///  - Build Boot Scene: makes Assets/Scenes/Boot.unity (black camera + the intro video + <see cref="BootIntro"/>)
    ///    and puts it first in the build's scene list, so the game launches on the intro. Uses the first video found
    ///    in Assets/SourceFiles/TitleScreen/Video. Safe to run again (e.g. after exporting a new video).
    ///  - Play Intro In Editor: a tick that turns the intro off in the editor for you only (saved on this machine).
    /// </summary>
    public static class BootSceneBuilder
    {
        public const string BootPath = "Assets/Scenes/Boot.unity";
        private const string TitlePath = "Assets/Scenes/TitleScreen.unity";
        private const string VideoFolder = "Assets/SourceFiles/TitleScreen/Video";
        private const string TogglePath = "Tools/Donka Phi Pisa/Boot Intro/Play Intro In Editor";

        /// <summary>
        /// Makes a fresh Boot scene (asks before replacing one): a black camera with the video player and its audio, and a
        /// BootIntro wired to them. Saves it and moves it to the top of the build's scene list.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Boot Intro/Build Boot Scene", priority = 60)]
        public static void Build()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Boot Intro] Leave Play mode first.");
                return;
            }

            string clipGuid = AssetDatabase.FindAssets("t:VideoClip", new[] { VideoFolder }).FirstOrDefault();
            if (clipGuid == null)
            {
                EditorUtility.DisplayDialog("Build Boot Scene", $"No video found in {VideoFolder}.", "OK");
                return;
            }
            var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(AssetDatabase.GUIDToAssetPath(clipGuid));

            if (File.Exists(BootPath) &&
                !EditorUtility.DisplayDialog("Build Boot Scene", $"{BootPath} already exists. Rebuild it?", "Rebuild", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // camera that shows nothing but the video (black bars on non-16:9 screens)
            var cameraObject = new GameObject("Boot Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 0;
            var listener = cameraObject.AddComponent<AudioListener>();

            var audio = cameraObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;

            var video = cameraObject.AddComponent<VideoPlayer>();
            video.playOnAwake = false;
            video.isLooping = false;
            video.waitForFirstFrame = true;
            video.skipOnDrop = true;
            video.clip = clip;
            video.renderMode = VideoRenderMode.RenderTexture; // BootIntro makes the texture and the screen it's shown on
            video.aspectRatio = VideoAspectRatio.FitInside;
            video.audioOutputMode = VideoAudioOutputMode.AudioSource;
            video.controlledAudioTrackCount = 1;
            video.EnableAudioTrack(0, true);
            video.SetTargetAudioSource(0, audio);

            var intro = new GameObject("Boot Intro").AddComponent<BootIntro>();
            intro.nextScene = TitlePath;
            intro.video = video;
            intro.videoAudio = audio;
            intro.listener = listener;

            EditorSceneManager.SaveScene(scene, BootPath);

            // launch on Boot, then the title screen
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == BootPath);
            scenes.Insert(0, new EditorBuildSettingsScene(BootPath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log($"[Boot Intro] Built {BootPath} with {clip.name} and made it the first scene in the build.");
        }

        /// <summary>Flips the Play Intro In Editor tick (saved in EditorPrefs, so it's yours only).</summary>
        [MenuItem(TogglePath, priority = 61)]
        private static void TogglePlayInEditor()
        {
            bool play = !EditorPrefs.GetBool(BootIntro.PlayInEditorPref, true);
            EditorPrefs.SetBool(BootIntro.PlayInEditorPref, play);
            Debug.Log(play
                ? "[Boot Intro] The intro will play in the editor."
                : "[Boot Intro] The intro is off in the editor (for you only). Builds always play it.");
        }

        [MenuItem(TogglePath, true)]
        private static bool TogglePlayInEditorCheck()
        {
            Menu.SetChecked(TogglePath, EditorPrefs.GetBool(BootIntro.PlayInEditorPref, true));
            return true;
        }
    }
}
