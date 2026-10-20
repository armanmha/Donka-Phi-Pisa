using Mirror;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// A camera for when nobody's camera is running: before you Host / Join, and after you leave.
    /// Every real camera lives inside the player prefab, so without this the screen is never cleared
    /// (old frames smear together, and the editor shows "No cameras rendering").
    ///
    /// It slowly circles above the spawn area like a title screen, with the scene's post-processing and an
    /// audio listener (so the forest ambience plays behind the menu). As soon as any other camera is on, like
    /// your player's, it switches itself off. Creates itself when the game starts; no scene setup needed.
    /// </summary>
    public class MenuBackdropCamera : MonoBehaviour
    {
        [Tooltip("How far from the spawn area the camera circles, in metres.")]
        public float radius = 14f;

        [Tooltip("How high above the spawn area, in metres.")]
        public float height = 7f;

        [Tooltip("Degrees per second around the circle.")]
        public float orbitSpeed = 3f;

        private Camera _camera;
        private AudioListener _listener;
        private Vector3 _centre;
        private float _angle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindAnyObjectByType<MenuBackdropCamera>() != null) return;
            GameObject go = new GameObject("Menu Backdrop Camera");
            DontDestroyOnLoad(go);
            go.AddComponent<MenuBackdropCamera>();
        }

        private void Awake()
        {
            _camera = gameObject.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.Skybox;
            _camera.backgroundColor = Color.black;
            _camera.fieldOfView = 55f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 500f;
            _camera.depth = -100; // underneath any other camera, just in case both are on for a frame

            // use the scene's post-processing (night grade, vignette, grain) like the player's camera does
            UniversalAdditionalCameraData urp = gameObject.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;

            _listener = gameObject.AddComponent<AudioListener>();

            FindCentre();
            _angle = Random.Range(0f, 360f);
        }

        private void FindCentre()
        {
            NetworkStartPosition start = FindAnyObjectByType<NetworkStartPosition>();
            _centre = start != null ? start.transform.position : Vector3.zero;
        }

        private void LateUpdate()
        {
            // off while any other camera (your player's) is rendering
            bool otherCamera = false;
            foreach (Camera cam in Camera.allCameras)
                if (cam != _camera && cam.isActiveAndEnabled) { otherCamera = true; break; }

            if (_camera.enabled == otherCamera) _camera.enabled = !otherCamera;
            if (_listener.enabled == otherCamera) _listener.enabled = !otherCamera && !AnotherListenerOn();
            if (otherCamera) return;

            // slow circle, looking down at the spawn area
            _angle += orbitSpeed * Time.unscaledDeltaTime;
            Vector3 offset = Quaternion.Euler(0f, _angle, 0f) * new Vector3(0f, 0f, -radius);
            transform.position = _centre + offset + Vector3.up * height;
            transform.LookAt(_centre + Vector3.up * 1f);
        }

        private bool AnotherListenerOn()
        {
            foreach (AudioListener listener in FindObjectsByType<AudioListener>())
                if (listener != _listener && listener.isActiveAndEnabled) return true;
            return false;
        }
    }
}
