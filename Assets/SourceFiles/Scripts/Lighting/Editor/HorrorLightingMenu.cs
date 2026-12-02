using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DonkaPhiPisa.Lighting.EditorTools
{
    /// <summary>
    /// One-click night-time horror lighting under  Tools > Donka Phi Pisa > Lighting.
    /// Open the scene first, and don't be in Play mode. Undo (Ctrl+Z) reverts the scene changes.
    /// Safe to run again: it re-applies the values below, so change them here to retune the look.
    ///
    /// Changes the open scene's Lighting > Environment settings (sky, ambient, fog, reflections),
    /// turns the sun into dim moonlight, and points the global post-processing Volume at a new
    /// "Horror Profile" (the old profile is left untouched). Tweak afterwards in
    /// Window > Rendering > Lighting > Environment and on the Horror Profile asset.
    /// </summary>
    public static class HorrorLightingMenu
    {
        private const string Folder = "Assets/SourceFiles/Settings/Horror";
        private const string ProfilePath = Folder + "/Horror Profile.asset";
        private const string SkyboxPath = Folder + "/Night Sky.mat";
        private const string Menu = "Tools/Donka Phi Pisa/Lighting/";

        // the look, in one place
        private static readonly Color AmbientSky = new Color(0.11f, 0.125f, 0.165f);
        private static readonly Color AmbientEquator = new Color(0.075f, 0.082f, 0.1f);
        private static readonly Color AmbientGround = new Color(0.03f, 0.03f, 0.036f);
        private static readonly Color FogColor = new Color(0.045f, 0.053f, 0.07f);
        private const float FogDensity = 0.02f;            // exponential: things fade out ~80 m away
        private static readonly Color MoonColor = new Color(0.55f, 0.65f, 0.85f);
        private const float MoonIntensity = 0.4f;
        private static readonly Vector3 MoonAngle = new Vector3(38f, -60f, 0f);
        private const float ReflectionIntensity = 0.35f;  // the baked reflections still show the old daytime sky
        private const float SkyExposure = 0.15f;
        private const float MoonSize = 0.035f;            // size of the moon disc in the sky
        private const float PostExposure = 0.2f;
        private const float VignetteIntensity = 0.3f;

        /// <summary>The menu item: applies the environment, moonlight and post-processing as one undo step.</summary>
        [MenuItem(Menu + "Apply Horror Lighting", priority = 0)]
        public static void ApplyHorrorLighting()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Lighting] Leave Play mode first: changes made during Play are thrown away when it stops.");
                return;
            }

            EnsureFolder(Folder);
            Undo.SetCurrentGroupName("Apply Horror Lighting");
            int undoGroup = Undo.GetCurrentGroup();

            ApplyEnvironment();
            ApplyMoonlight();
            ApplyPostProcessing();

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Lighting] Horror lighting applied. Save the scene (Ctrl+S). " +
                      "Tweak in Window > Rendering > Lighting > Environment and on " + ProfilePath);
        }

        // ---------------- sky, ambient, fog, reflections ----------------

        /// <summary>Sets the scene's night sky, dark three-colour ambient light, blue-black fog and dimmer reflections.</summary>
        private static void ApplyEnvironment()
        {
            Object settings = RenderSettingsObject();
            if (settings != null) Undo.RecordObject(settings, "Horror Environment");

            RenderSettings.skybox = GetOrCreateNightSky();

            // dark blue from above, nearly black from below: shadows read as black, not grey
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;
            RenderSettings.ambientIntensity = 1f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = FogDensity;

            RenderSettings.reflectionIntensity = ReflectionIntensity;
        }

        /// <summary>
        /// Loads (or creates) the "Night Sky" procedural skybox and sets it up dark, with a crisp moon disc.
        /// Null if the procedural sky shader can't be found.
        /// </summary>
        private static Material GetOrCreateNightSky()
        {
            Material sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxPath);
            if (sky == null)
            {
                Shader shader = Shader.Find("Skybox/Procedural");
                if (shader == null) return null;
                sky = new Material(shader);
                AssetDatabase.CreateAsset(sky, SkyboxPath);
            }

            // a near-black, slightly blue sky that the fog blends into at the horizon.
            // The sky draws a disc where the scene's main light comes from: with the sun turned into
            // moonlight, that disc is the moon, and it lines up with the moonlight's shadows.
            sky.SetFloat("_SunDisk", 2f);   // high quality disc
            sky.DisableKeyword("_SUNDISK_NONE");
            sky.DisableKeyword("_SUNDISK_SIMPLE");
            sky.EnableKeyword("_SUNDISK_HIGH_QUALITY");
            sky.SetFloat("_SunSize", MoonSize);
            sky.SetFloat("_SunSizeConvergence", 10f); // crisp edge, like a moon rather than a hazy sun
            sky.SetFloat("_AtmosphereThickness", 0.35f);
            sky.SetColor("_SkyTint", new Color(0.25f, 0.3f, 0.45f));
            sky.SetColor("_GroundColor", FogColor);
            sky.SetFloat("_Exposure", SkyExposure);
            EditorUtility.SetDirty(sky);
            return sky;
        }

        private static Object RenderSettingsObject()
        {
            // RenderSettings isn't a normal object; this is the scene's settings object, so Undo can track it
            var method = typeof(RenderSettings).GetMethod("GetRenderSettings",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            return method != null ? (Object)method.Invoke(null, null) : null;
        }

        // ---------------- the sun becomes the moon ----------------

        /// <summary>Turns the scene's sun (or first directional light) into dim, blue, soft-shadowed moonlight called "Moonlight".</summary>
        private static void ApplyMoonlight()
        {
            Light moon = RenderSettings.sun;
            if (moon == null)
            {
                foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (light.type == LightType.Directional) { moon = light; break; }
            }
            if (moon == null)
            {
                Debug.LogWarning("[Lighting] No directional light in the scene, so there's no moonlight.");
                return;
            }

            Undo.RecordObject(moon, "Horror Moonlight");
            Undo.RecordObject(moon.transform, "Horror Moonlight");
            moon.color = MoonColor;
            moon.intensity = MoonIntensity;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.7f;
            moon.transform.rotation = Quaternion.Euler(MoonAngle);
            moon.name = "Moonlight";
        }

        // ---------------- post-processing ----------------

        /// <summary>Points the scene's global Volume (made if there isn't one) at the Horror Profile.</summary>
        private static void ApplyPostProcessing()
        {
            VolumeProfile profile = GetOrCreateHorrorProfile();

            Volume volume = null;
            foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (v.isGlobal) { volume = v; break; }

            if (volume == null)
            {
                GameObject go = new GameObject("Postprocessing");
                Undo.RegisterCreatedObjectUndo(go, "Horror Post-processing");
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
            }

            Undo.RecordObject(volume, "Horror Post-processing");
            volume.sharedProfile = profile;
        }

        /// <summary>
        /// Loads (or creates) the Horror Profile asset and sets its tonemapping, cold washed-out colour, vignette,
        /// film grain and bloom, then saves it.
        /// </summary>
        private static VolumeProfile GetOrCreateHorrorProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            // film-like contrast that keeps dark areas dark and lights from blowing out
            Tonemapping tonemapping = GetOrAddOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            // washed-out and cold
            ColorAdjustments color = GetOrAddOverride<ColorAdjustments>(profile);
            color.postExposure.Override(PostExposure);
            color.contrast.Override(18f);
            color.saturation.Override(-35f);
            color.colorFilter.Override(new Color(0.86f, 0.93f, 1f));

            // dark edges pull your eye to the flashlight beam
            Vignette vignette = GetOrAddOverride<Vignette>(profile);
            vignette.color.Override(Color.black);
            vignette.intensity.Override(VignetteIntensity);
            vignette.smoothness.Override(0.45f);

            // grain, like cheap found-footage film
            FilmGrain grain = GetOrAddOverride<FilmGrain>(profile);
            grain.type.Override(FilmGrainLookup.Medium1);
            grain.intensity.Override(0.35f);
            grain.response.Override(0.8f);

            // lights glow through the fog
            Bloom bloom = GetOrAddOverride<Bloom>(profile);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(0.7f);
            bloom.scatter.Override(0.75f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T GetOrAddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing)) return existing;
            return AddOverride<T>(profile);
        }

        private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component = profile.Add<T>();
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile); // stored inside the profile asset
            return component;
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
