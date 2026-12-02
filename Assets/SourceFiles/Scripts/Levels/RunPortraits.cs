using System.Collections.Generic;
using DonkaPhiPisa.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// Each pledge's photo for the ending (the MISSING posters, the win's polaroids): a copy of the pledge model each
    /// player is playing is stood up in a little "photo booth" far below the map (idle pose, a flash, a plain
    /// backdrop) and photographed face-on, head and shoulders, by a temporary camera. Then a second, "dead" photo of
    /// the same copy: the head lolled to one side and dropped, eyes shut (if the model has a blink shape), the skin
    /// drained to a cold grey, one harsh cold light from above on a darker backdrop (the ending adds the blood).
    /// Taken while they're alive and standing (a collapsed body doesn't photograph properly): a few seconds into every
    /// map, every couple of minutes, and when the ending starts. Everything but the photos is thrown away straight after.
    /// </summary>
    public static class RunPortraits
    {
        public const int Size = 384;
        private static readonly Vector3 Booth = new Vector3(0f, -2000f, 0f);
        private static readonly Color Backdrop = new Color(0.36f, 0.37f, 0.39f);     // the grey of an ID photo
        private static readonly Color DeadBackdrop = new Color(0.16f, 0.17f, 0.18f); // the morgue
        private static readonly Color DrainedSkin = new Color(0.68f, 0.76f, 0.76f);  // multiplied over everything: bloodless

        private class Photos { public RenderTexture alive, dead; }

        private static readonly Dictionary<string, Photos> ByName = new Dictionary<string, Photos>();
        private static readonly List<Photos> InOrder = new List<Photos>(); // for previews with made-up names

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ByName.Clear();
            InOrder.Clear();
        }

        /// <summary>This pledge's photo (dead: the lifeless one): by name, else the i-th one taken (previews), else null.</summary>
        public static Texture For(string name, int index, bool dead = false)
        {
            Photos p = null;
            if (name != null) ByName.TryGetValue(name, out p);
            if (p == null && index >= 0 && index < InOrder.Count && (name == null || !ByName.ContainsKey(name))) p = InOrder[index];
            if (p == null) return null;
            return dead && p.dead != null ? p.dead : p.alive;
        }

        /// <summary>Photographs every player who's alive and on their feet right now; the others keep their last photos.</summary>
        public static void Refresh()
        {
            foreach (PlayerModelSelector p in Object.FindObjectsByType<PlayerModelSelector>(FindObjectsSortMode.InstanceID))
            {
                if (p == null || p.CurrentModel == null) continue;
                if (p.TryGetComponent(out DonkaPhiPisa.Health.PlayerHealth health) && health.isDead) continue;
                if (p.TryGetComponent(out PlayerRagdoll ragdoll) && (ragdoll.ragdolled || ragdoll.IsRagdolled)) continue;
                Photos photos = null;
                try { photos = Take(p); }
                catch (System.Exception e) { Debug.LogWarning("[Ending] Couldn't take a pledge's photo: " + e.Message); }
                if (photos == null) continue;
                string name = DonkaPhiPisa.Networking.PlayerRoster.NameOf(p.netIdentity);
                if (string.IsNullOrEmpty(name)) name = "#" + p.netId;
                if (ByName.TryGetValue(name, out Photos old) && old != null)
                {
                    InOrder.Remove(old);
                    Release(old);
                }
                ByName[name] = photos;
                InOrder.Add(photos);
            }
        }

        public static void Clear()
        {
            foreach (Photos p in InOrder) Release(p);
            InOrder.Clear();
            ByName.Clear();
        }

        private static void Release(Photos p)
        {
            if (p == null) return;
            foreach (RenderTexture rt in new[] { p.alive, p.dead })
                if (rt != null) { rt.Release(); Object.Destroy(rt); }
        }

        private static Photos Take(PlayerModelSelector player)
        {
            Animator source = player.GetComponent<Animator>();
            GameObject model = player.CurrentModel;

            // the booth, switched off while the copy's built so none of its scripts wake up
            var booth = new GameObject("Pledge Photo Booth");
            booth.SetActive(false);
            booth.transform.position = Booth;
            var rig = new GameObject("Pledge");
            rig.transform.SetParent(booth.transform, false);
            GameObject copy = Object.Instantiate(model, rig.transform, false);
            copy.name = model.name; // the Animator finds the bones by name, like on the real player
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.SetActive(true);
            Strip(copy);
            foreach (Transform t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
            Renderer[] renderers = copy.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in renderers)
            {
                r.enabled = true;
                r.shadowCastingMode = ShadowCastingMode.Off; // (your own body is shadow-only on your screen)
                if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;
            }

            // stood up in the idle pose (not however the ragdoll fell)
            Animator animator = rig.AddComponent<Animator>();
            if (source != null)
            {
                animator.avatar = source.avatar;
                animator.runtimeAnimatorController = source.runtimeAnimatorController;
            }
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            booth.SetActive(true);
            animator.Rebind();
            animator.Update(0f);
            animator.Update(0.5f);

            // where the face is
            Transform head = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform neck = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Neck) : null;
            Vector3 face = head != null ? head.position + Vector3.up * 0.06f : Booth + Vector3.up * 1.6f;
            Vector3 front = rig.transform.forward, right = rig.transform.right;

            var camGo = new GameObject("Photo Camera");
            camGo.transform.SetParent(booth.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 24f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 6f;
            cam.cullingMask = ~0;
            cam.transform.position = face + front * 1.15f + Vector3.down * 0.12f;
            cam.transform.LookAt(face + Vector3.down * 0.12f);

            // ---- alive: the ID photo ----
            var lights = new GameObject("Lights");
            lights.transform.SetParent(booth.transform, false);
            Light(lights, cam.transform.position + cam.transform.right * 0.15f + Vector3.up * 0.1f, 2.6f, new Color(1f, 0.97f, 0.92f)); // the flash
            Light(lights, face + front * 0.6f - cam.transform.right * 0.9f + Vector3.up * 0.4f, 1.1f, new Color(0.8f, 0.85f, 1f)); // fill
            Light(lights, face - front * 0.6f + Vector3.up * 0.8f, 1.4f, Color.white); // rim, off the backdrop
            var photos = new Photos { alive = Shoot(cam, Backdrop) };
            Object.DestroyImmediate(lights);

            // ---- dead ----
            // the head lolls to one side and drops, the neck gives a little
            float side = (player.netId % 2 == 0) ? 1f : -1f;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(9f * side, front) * Quaternion.AngleAxis(8f, right) * neck.rotation;
            if (head != null) head.rotation = Quaternion.AngleAxis(20f * side, front) * Quaternion.AngleAxis(14f, right) * head.rotation;
            animator.enabled = false; // keep it like that
            // eyes shut, if the model has a shape for it
            foreach (Renderer r in renderers)
            {
                if (!(r is SkinnedMeshRenderer sk) || sk.sharedMesh == null) continue;
                for (int i = 0; i < sk.sharedMesh.blendShapeCount; i++)
                {
                    string n = sk.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n.Contains("blink") || n.Contains("eyesclosed") || n.Contains("eyeclose") || n.Contains("eyes_closed") || n.Contains("eye_close"))
                        sk.SetBlendShapeWeight(i, 100f);
                }
            }
            // the blood drained out of them
            var block = new MaterialPropertyBlock();
            foreach (Renderer r in renderers)
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Color c = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor")
                        : mats[i].HasProperty("_Color") ? mats[i].GetColor("_Color") : Color.white;
                    float grey = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                    Color drained = Color.Lerp(c, new Color(grey, grey, grey, c.a), 0.6f) * DrainedSkin;
                    drained.a = c.a;
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", drained);
                    block.SetColor("_Color", drained);
                    r.SetPropertyBlock(block, i);
                }
            }
            // one hard cold light from above, a weak one from below; no warmth
            lights = new GameObject("Dead Lights");
            lights.transform.SetParent(booth.transform, false);
            Light(lights, face + front * 0.35f + Vector3.up * 0.75f + right * 0.1f, 2.4f, new Color(0.78f, 0.88f, 0.95f));
            Light(lights, face + front * 0.7f + Vector3.down * 0.7f, 0.35f, new Color(0.45f, 0.6f, 0.65f));
            photos.dead = Shoot(cam, DeadBackdrop);

            Object.Destroy(booth);
            return photos;
        }

        private static RenderTexture Shoot(Camera cam, Color backdrop)
        {
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { name = "PledgePhoto", antiAliasing = 2 };
            rt.Create();
            cam.backgroundColor = backdrop;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            return rt;
        }

        private static void Light(GameObject parent, Vector3 at, float intensity, Color color)
        {
            var go = new GameObject("Photo Light");
            go.transform.SetParent(parent.transform, false);
            go.transform.position = at;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 4f;
            l.intensity = intensity;
            l.color = color;
            l.shadows = LightShadows.None;
        }

        /// <summary>Only the look is wanted: off with the scripts, the ragdoll and the colliders.</summary>
        private static void Strip(GameObject copy)
        {
            foreach (Joint j in copy.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(j);
            foreach (Rigidbody b in copy.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(b);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (Animator a in copy.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
            // anything held (the flashlight's light, sounds, sparks) stays out of the photo
            foreach (Light l in copy.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
            foreach (Camera c in copy.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c);
            foreach (AudioSource a in copy.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true)) Object.DestroyImmediate(ps.gameObject);
            for (int pass = 0; pass < 2; pass++) // twice: some scripts need the others gone first
                foreach (MonoBehaviour m in copy.GetComponentsInChildren<MonoBehaviour>(true))
                    if (m != null) Object.DestroyImmediate(m);
        }
    }
}
