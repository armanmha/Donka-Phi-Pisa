using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// The brothers' handwritten wanted list, lying on the lid of the frat cooler at the team's spawn (every game
    /// builds its own copy from TeamRep.Wanted). Look at it and press E to pick it up and read it close; E again
    /// (or walking off) puts it down. Items on it pay about 3x their normal rep when they're in the van.
    /// Creates itself; no scene setup.
    /// </summary>
    public class WantedNote : MonoBehaviour
    {
        private static WantedNote _instance;
        private GameObject _note;
        private FratCooler _cooler;
        private string _shownFor;
        private float _nextLook;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Wanted Note");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WantedNote>();
        }

        /// <summary>
        /// Twice a second: finds the frat cooler and (re)builds the note when the wanted list changes, or removes it
        /// when there's no cooler or nothing wanted.
        /// </summary>
        private void Update()
        {
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 0.5f;

            string list = JunkCatalog.Describe(TeamRep.Wanted);
            if (_cooler == null) _cooler = TeamRep.Wanted.Count > 0 ? FindAnyObjectByType<FratCooler>() : null;
            if (_cooler == null || string.IsNullOrEmpty(list))
            {
                if (_note != null) Destroy(_note);
                _shownFor = null;
                return;
            }
            if (_note != null && _shownFor == list) return;
            if (_note != null) Destroy(_note);
            _note = Build(_cooler);
            _shownFor = list;
        }

        // =====================================================================
        // The paper on the lid
        // =====================================================================

        /// <summary>
        /// Makes the note: a slightly crooked sheet of paper lying flat on a clear spot of the cooler's lid, with the
        /// list written on it and a trigger collider so you can look at it and press E.
        /// </summary>
        private static GameObject Build(FratCooler cooler)
        {
            Transform ct = cooler.transform;
            var parts = new List<Bounds>();
            Bounds box = CoolerBox(ct, parts, out Bounds? panel);

            // it lies on the lid's raised panel if there is one (so no edge of it ends up under the panel), else the lid
            Bounds area = panel ?? box;
            float h = Mathf.Clamp(Mathf.Min(area.size.x, area.size.z) * 0.75f, 0.1f, 0.2f), w = h * 0.78f;
            float half = Mathf.Sqrt(w * w + h * h) * 0.5f; // turned a little, it needs this much room around its centre
            Vector3 spot = ClearSpotOnLid(cooler, area, Mathf.Min(half, Mathf.Min(area.extents.x, area.extents.z)));
            float top = LidHeight(ct, spot, half, parts, box.max.y);

            var note = new GameObject("Brothers' Wanted List");
            note.transform.SetParent(ct, false);
            note.transform.localPosition = new Vector3(spot.x, top + 0.003f, spot.z);
            // lying flat, reading the right way up from the team's side (the cooler's -Z), a little crooked
            note.transform.localRotation = Quaternion.Euler(0f, Random.Range(-8f, 8f), 0f) * Quaternion.Euler(90f, 0f, 0f);

            GameObject paper = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paper.name = "Paper";
            Destroy(paper.GetComponent<Collider>());
            paper.transform.SetParent(note.transform, false);
            paper.transform.localScale = new Vector3(w, h, 1f);
            Renderer pr = paper.GetComponent<Renderer>();
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(lit);
            Color paperColour = new Color(0.86f, 0.82f, 0.7f);
            mat.SetColor("_BaseColor", paperColour);
            mat.SetColor("_Color", paperColour);
            mat.SetFloat("_Smoothness", 0.05f);
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // the writing, in marker
            var textGo = new GameObject("Writing", typeof(RectTransform));
            textGo.transform.SetParent(note.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0f, -0.001f);
            var rect = (RectTransform)textGo.transform;
            rect.sizeDelta = new Vector2(w * 0.86f, h * 0.88f);
            var text = textGo.AddComponent<TextMeshPro>();
            MenuStyle style = MenuStyle.Instance;
            if (style != null && style.textFont != null) text.font = style.textFont;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.03f;
            text.fontSizeMax = 0.5f;
            text.color = new Color(0.12f, 0.08f, 0.06f);
            text.alignment = TextAlignmentOptions.TopLeft;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.text = ShortWriting();

            // something to look at and press E on (a little thicker than the paper, so it's easy to aim at)
            var hit = note.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.size = new Vector3(w * 1.1f, h * 1.1f, 0.03f);
            note.AddComponent<WantedNoteReader>();
            Debug.Log($"[Junk] The brothers' list is on the cooler's lid at {note.transform.position} (lid top {top:F3} m above the cooler's base).");
            return note;
        }

        /// <summary>The cooler's own box in its local space (not the lantern or cans beside it), from its meshes.</summary>
        private static Bounds CoolerBox(Transform ct, List<Bounds> parts, out Bounds? panel)
        {
            panel = null;
            bool any = false;
            var box = new Bounds();
            foreach (MeshFilter mf in ct.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.GetComponent<Renderer>() == null) continue;
                Transform top = mf.transform;
                while (top.parent != null && top.parent != ct) top = top.parent;
                if (top.name.StartsWith("Lantern") || top.name.StartsWith("Can") || top.name.StartsWith("Brothers'")) continue;
                Bounds mb = mf.sharedMesh.bounds;
                var part = new Bounds();
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 local = ct.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (i == 0) part = new Bounds(local, Vector3.zero);
                    else part.Encapsulate(local);
                    if (!any) { box = new Bounds(local, Vector3.zero); any = true; }
                    else box.Encapsulate(local);
                }
                parts.Add(part);
                if (top.name == "LidPanel") panel = panel.HasValue ? Grow(panel.Value, part) : part;
            }
            return any ? box : new Bounds(new Vector3(0f, 0.3f, 0f), new Vector3(0.8f, 0.6f, 0.5f));
        }

        private static Bounds Grow(Bounds a, Bounds b)
        {
            a.Encapsulate(b);
            return a;
        }

        /// <summary>The spot on the lid furthest from the things set on it (lid slots and the cup holder), in local space.</summary>
        private static Vector3 ClearSpotOnLid(FratCooler cooler, Bounds box, float halfSize)
        {
            var avoid = new List<Vector2> { new Vector2(0.27f, -0.13f) }; // the cup holder (ping pong ball)
            foreach (Transform slot in cooler.lidSlots)
                if (slot != null)
                {
                    Vector3 l = cooler.transform.InverseTransformPoint(slot.position);
                    avoid.Add(new Vector2(l.x, l.z));
                }

            float minX = box.min.x + halfSize + 0.02f, maxX = box.max.x - halfSize - 0.02f;
            float minZ = box.min.z + halfSize + 0.02f, maxZ = box.max.z - halfSize - 0.02f;
            if (minX > maxX) minX = maxX = box.center.x;
            if (minZ > maxZ) minZ = maxZ = box.center.z;

            Vector2 best = new Vector2(box.center.x, box.center.z);
            float bestScore = float.MinValue;
            const int steps = 9;
            for (int ix = 0; ix < steps; ix++)
                for (int iz = 0; iz < steps; iz++)
                {
                    var p = new Vector2(Mathf.Lerp(minX, maxX, ix / (steps - 1f)), Mathf.Lerp(minZ, maxZ, iz / (steps - 1f)));
                    float score = float.MaxValue;
                    foreach (Vector2 a in avoid) score = Mathf.Min(score, Vector2.Distance(a, p));
                    score -= Mathf.Abs(p.y - minZ) * 0.05f; // ties: nearer the front, where the team stands
                    if (score > bestScore) { bestScore = score; best = p; }
                }
            return new Vector3(best.x, box.max.y, best.y);
        }

        /// <summary>
        /// The height of the lid's surface under the sheet, in local space: the top of the highest part of the cooler that's
        /// under any of it (from the meshes you see; its collider can sit a bit lower than the lid), or the collider if that's higher.
        /// </summary>
        private static float LidHeight(Transform ct, Vector3 local, float half, List<Bounds> parts, float fallback)
        {
            // everything under any part of the sheet, not just its middle
            float best = float.NegativeInfinity;
            foreach (Bounds p in parts)
                if (local.x + half >= p.min.x && local.x - half <= p.max.x && local.z + half >= p.min.z && local.z - half <= p.max.z)
                    best = Mathf.Max(best, p.max.y);
            Vector3 world = ct.TransformPoint(new Vector3(local.x, fallback + 0.5f, local.z));
            foreach (RaycastHit hit in Physics.RaycastAll(world, -ct.up, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.transform.IsChildOf(ct)) best = Mathf.Max(best, ct.InverseTransformPoint(hit.point).y);
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        /// <summary>What fits on the little paper: just the list.</summary>
        private static string ShortWriting()
        {
            var sb = new StringBuilder("<b>WE WANT:</b>\n");
            foreach (WantedEntry w in TeamRep.Wanted)
            {
                if (!JunkCatalog.TryGet(w.itemId, out JunkInfo j)) continue;
                sb.Append("- ").Append(w.count <= 1 ? j.one : $"{w.count} {j.many}").Append('\n');
            }
            sb.Append("\nin the van.\n- the bros");
            return sb.ToString();
        }
    }
}
