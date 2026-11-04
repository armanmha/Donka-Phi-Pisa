using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// The main menu: big title, tagline and Play / Settings / Exit on the same wooden board as the rest of the UI.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Main Menu")]
    public class MainMenu : MonoBehaviour
    {
        [Range(1f, 4f)] public float scale = 2f;
        public float fadeInSeconds = 0.8f;
        public string tagline = "Can you survive?";

        private float _time;

        private BigNetworkManagerHUD _hud;
        private void Awake()
        {
            // the host / join board lives on the same object; keep it hidden until Play is clicked
            _hud = GetComponent<BigNetworkManagerHUD>();
            if (_hud != null) _hud.enabled = false;
            else Debug.LogWarning("MainMenu: no BigNetworkManagerHUD on this object.");
        }


        private void Update() => _time += Time.unscaledDeltaTime;

        private void OnGUI()
        {
            if(SettingsMenu.IsOpen)
                return;
            
            float alpha = Mathf.Clamp01(_time / fadeInSeconds);
            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            float s = scale * MenuTheme.MenuScale;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            GUIStyle button = MenuTheme.Button(20);
            GUIStyle label = MenuTheme.Label(14);

            const float width = 340f;
            // slides up slightly as it fades in
            float slide = (1f - alpha) * 20f;
            float x = (Screen.width / s - width) / 2f;
            float y = Screen.height / s * 0.2f + slide;

            GUILayout.BeginArea(new Rect(x, y, width, 9999));
            GUILayout.BeginVertical(MenuTheme.Panel);
            GUILayout.Label("DONKA PHI PISA", MenuTheme.Title(38));
            GUILayout.Label(tagline, label);
            GUILayout.Space(14);

            if (GUILayout.Button("Play", button))
            {       
                if (_hud != null) _hud.enabled = true;
                    enabled = false;                       
                
            }
            GUILayout.Space(6);
            if (GUILayout.Button("Settings", button)) SettingsMenu.Open();
            GUILayout.Space(6);
            if (GUILayout.Button("Exit Game", button)) PauseMenu.QuitGame();

            GUILayout.EndVertical();
            GUILayout.EndArea();

            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }
    }
}