using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Title Screen > Save Screenshot: renders exactly what TitleCamera sees
    /// (fog, lights, post-processing) at 1920x1080 and saves it as a PNG on the Desktop.
    /// Used as the backdrop for UI mockups in Photoshop. Works in or out of Play mode.
    /// </summary>
    public static class TitleScreenshot
    {
        private const int Width = 1920;
        private const int Height = 1080;
        private const string CameraName = "TitleCamera";

        /// <summary>Renders TitleCamera once into a 1920x1080 texture, saves it to the Desktop with a timestamp and shows it in Finder.</summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Save Screenshot (1920x1080)", priority = 50)]
        public static void Save()
        {
            Camera cam = FindTitleCamera();
            if (cam == null)
            {
                EditorUtility.DisplayDialog("Title Screenshot", $"No camera named \"{CameraName}\" in the open scene.", "OK");
                return;
            }

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture oldTarget = cam.targetTexture;
            RenderTexture oldActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                tex.Apply();
                byte[] png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);

                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string path = Path.Combine(desktop, $"TitleScreen_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png");
                File.WriteAllBytes(path, png);
                Debug.Log($"[Title Screenshot] Saved {path}");
                EditorUtility.RevealInFinder(path);
            }
            finally
            {
                cam.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static Camera FindTitleCamera()
        {
            foreach (Camera cam in UnityEngine.Object.FindObjectsByType<Camera>())
                if (cam.name == CameraName) return cam;
            return null;
        }
    }
}
