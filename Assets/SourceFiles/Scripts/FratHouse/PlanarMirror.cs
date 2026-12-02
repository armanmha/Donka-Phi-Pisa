using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// A real mirror (local, visual only). Put it on a quad whose front faces the room, with the
    /// "DonkaPhiPisa/PlanarMirror" material. A hidden camera renders the room as seen in the glass.
    ///
    /// Your own body is normally hidden from your camera (shadow only), so while the mirror camera renders,
    /// it's switched back on: you can see your own player model in the mirror.
    /// To stay cheap it only renders while you're close and the glass is on screen.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    [AddComponentMenu("Donka Phi Pisa/Planar Mirror")]
    public class PlanarMirror : MonoBehaviour
    {
        [Tooltip("Stops rendering when you're further than this (metres).")]
        public float maxDistance = 12f;
        [Tooltip("Reflection resolution compared with the screen (lower = cheaper, blurrier).")]
        [Range(0.25f, 1f)] public float resolutionScale = 0.6f;
        [Tooltip("What shows up in the mirror.")]
        public LayerMask reflectLayers = ~0;

        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        private Renderer _glass;
        private Material _material;
        private Camera _mirrorCam;
        private RenderTexture _rt;
        private Renderer[] _ownBody;
        private ShadowCastingMode[] _ownBodyModes; // what they were, so we put back exactly that

        private void OnEnable()
        {
            _glass = GetComponent<Renderer>();
            _material = _glass.material; // our own copy
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            if (_mirrorCam != null) Destroy(_mirrorCam.gameObject);
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            if (_material != null) Destroy(_material);
            _mirrorCam = null; _rt = null; _material = null;
        }

        /// <summary>
        /// Puts the mirror camera at your reflection in the glass and clips everything behind the glass. Turns the camera off
        /// when you're too far, behind the mirror, or it's off screen.
        /// </summary>
        private void LateUpdate()
        {
            Camera main = Camera.main;
            Vector3 normal = -transform.forward; // a quad's visible side faces -Z
            Vector3 plane = transform.position;
            bool render = main != null && _glass.isVisible
                          && Vector3.Distance(main.transform.position, plane) <= maxDistance
                          && Vector3.Dot(main.transform.position - plane, normal) > 0.02f; // in front of it
            if (!render)
            {
                if (_mirrorCam != null) _mirrorCam.enabled = false;
                return;
            }

            EnsureTargets(main);

            // stand the camera at your reflection, looking at your reflected view
            Vector3 camPos = main.transform.position;
            float d = Vector3.Dot(camPos - plane, normal);
            Vector3 pos = camPos - 2f * d * normal;
            Vector3 fwd = Vector3.Reflect(main.transform.forward, normal);
            Vector3 up = Vector3.Reflect(main.transform.up, normal);
            _mirrorCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, up));

            _mirrorCam.fieldOfView = main.fieldOfView;
            _mirrorCam.aspect = main.aspect;
            _mirrorCam.nearClipPlane = main.nearClipPlane;
            _mirrorCam.farClipPlane = main.farClipPlane;
            _mirrorCam.cullingMask = reflectLayers;
            _mirrorCam.ResetProjectionMatrix();

            // don't render anything behind the glass (the wall it hangs on, the next room)
            Matrix4x4 view = _mirrorCam.worldToCameraMatrix;
            Vector3 cPos = view.MultiplyPoint(plane + normal * 0.03f);
            Vector3 cNormal = view.MultiplyVector(normal).normalized;
            _mirrorCam.projectionMatrix = _mirrorCam.CalculateObliqueMatrix(new Vector4(cNormal.x, cNormal.y, cNormal.z, -Vector3.Dot(cPos, cNormal)));

            _material.SetTexture(MainTex, _rt);
            _mirrorCam.enabled = true;
        }

        /// <summary>Makes the reflection texture (again if the screen size changed) and, the first time, the hidden mirror camera.</summary>
        private void EnsureTargets(Camera main)
        {
            int w = Mathf.Max(64, Mathf.RoundToInt(Screen.width * resolutionScale));
            int h = Mathf.Max(64, Mathf.RoundToInt(Screen.height * resolutionScale));
            if (_rt == null || _rt.width != w || _rt.height != h)
            {
                if (_rt != null) { _rt.Release(); Destroy(_rt); }
                _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Mirror (local)", hideFlags = HideFlags.DontSave };
                if (_mirrorCam != null) _mirrorCam.targetTexture = _rt;
            }
            if (_mirrorCam != null) return;

            var go = new GameObject("Mirror camera (local)") { hideFlags = HideFlags.DontSave };
            _mirrorCam = go.AddComponent<Camera>();
            _mirrorCam.CopyFrom(main);
            _mirrorCam.targetTexture = _rt;
            _mirrorCam.depth = main.depth - 1;
            UniversalAdditionalCameraData data = _mirrorCam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; // same look as your own view
            data.renderShadows = true;
        }

        // ---------------- show your own body to the mirror camera only ----------------

        /// <summary>Just before the mirror camera renders: switches your hidden body to fully visible, remembering how it was.</summary>
        private void BeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != _mirrorCam) return;
            _ownBody = LocalBody();
            if (_ownBody == null) return;
            _ownBodyModes = new ShadowCastingMode[_ownBody.Length];
            for (int i = 0; i < _ownBody.Length; i++)
            {
                if (_ownBody[i] == null) continue;
                _ownBodyModes[i] = _ownBody[i].shadowCastingMode;
                _ownBody[i].shadowCastingMode = ShadowCastingMode.On;
            }
        }

        /// <summary>Right after the mirror camera renders: hides your body again.</summary>
        private void EndCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != _mirrorCam || _ownBody == null) return;
            // put back what it was (not always "shadow only": a ragdoll shows your body to your own camera too)
            for (int i = 0; i < _ownBody.Length; i++)
                if (_ownBody[i] != null) _ownBody[i].shadowCastingMode = _ownBodyModes[i];
            _ownBody = null;
        }

        /// <summary>The local player's body renderers, or null if there's no local player or their body isn't hidden from them.</summary>
        private static Renderer[] LocalBody()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return null;
            FirstPersonController fpc = me.GetComponentInChildren<FirstPersonController>();
            if (fpc == null || !fpc.HideOwnBody) return null;
            Transform body = fpc.BodyRoot != null ? fpc.BodyRoot : me.transform;
            return body.GetComponentsInChildren<Renderer>(false);
        }
    }
}
