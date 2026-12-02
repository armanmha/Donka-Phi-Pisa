using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Networking;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.UI;
using Mirror;
using TMPro;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    // Client -> server: stash all my junk in the haul cooler
    public struct StashJunkMessage : NetworkMessage { }

    // Server -> everyone: how many pieces of junk are in the haul cooler
    public struct HaulCountMessage : NetworkMessage
    {
        public int pieces;
    }

    /// <summary>
    /// The haul cooler: a frat cooler (with a lantern beside it) waiting by the back of the Pledge Van at the exit, from the
    /// moment the van parks there. Look at it and press E to stash all the junk you're carrying, so your pockets are free
    /// to go and find more. Stashed junk counts for rep straight away (TeamRep.ServerHandIn: wanted items at list value),
    /// and it's safe there: it isn't lost if you die later. A tag on the lid counts what's been stashed this map.
    ///
    /// Every game builds its own copy of the cooler's look (it isn't networked; the host counts what goes in).
    /// PledgeVan puts it beside itself at the exit (<see cref="PlaceBeside"/>) and hides it the rest of the time.
    /// </summary>
    public class HaulCooler : MonoBehaviour, IInteractable, ILocalInteractable
    {
        public const float Reach = 3.5f;

        /// <summary>Everyone's copy: junk stashed in the haul cooler this map.</summary>
        public static int Pieces { get; private set; }

        private static HaulCooler _current;
        private static int _serverPieces;
        private static bool _hooked, _serverHooked;
        private TMP_Text _tag;
        private int _shown = -1;
        private static float _nextSend;
        private static int _lastSent = -1;

        /// <summary>The haul cooler on this map that's out (at the exit), or null.</summary>
        public static HaulCooler Current => _current != null && _current.isActiveAndEnabled ? _current : null;

        /// <summary>Makes the haul cooler for a van (hidden until it's at the exit).</summary>
        public static HaulCooler Create(PledgeVan van)
        {
            var go = new GameObject("Haul Cooler");
            go.SetActive(false);
            // on the van (E only picks things that belong to something networked), with the van's sideways stretch undone
            go.transform.SetParent(van.transform, false);
            Vector3 s = van.transform.lossyScale;
            go.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, s.x), 1f / Mathf.Max(0.01f, s.y), 1f / Mathf.Max(0.01f, s.z));
            HaulCooler cooler = go.AddComponent<HaulCooler>();
            cooler.BuildLook();
            return cooler;
        }

        /// <summary>Stands it on the ground by the back corner of the van, on the side away from the sliding door.</summary>
        public void PlaceBeside(Transform van)
        {
            Vector3 at = van.TransformPoint(new Vector3(-1.75f, 0f, -2.2f));
            Vector3 side = Vector3.ProjectOnPlane(-van.right, Vector3.up).normalized; // facing out, away from the van
            float ground = GroundUnder(at, van);
            if (!float.IsNaN(ground)) at.y = ground;
            transform.SetPositionAndRotation(at, Quaternion.LookRotation(-side)); // the cooler's front is its -Z
            gameObject.SetActive(true);
            _current = this;
        }

        public void Hide() => gameObject.SetActive(false);

        private void OnDestroy()
        {
            if (_current == this) _current = null;
        }

        // ---------------- E ----------------

        public bool CanInteract(PlayerInteractor player) => !WantedNoteReader.Reading;

        public string GetPrompt(PlayerInteractor player)
        {
            int pieces = JunkOn(player);
            if (pieces == 0) return Pieces > 0 ? $"The haul cooler: {Pieces} pieces stashed. Bring more junk" : "The haul cooler: stash junk here for rep";
            return pieces == 1 ? "Stash your junk in the cooler (1 piece)" : $"Stash your junk in the cooler ({pieces} pieces)";
        }

        public void ServerInteract(PlayerInteractor player) { } // goes through StashJunkMessage

        public void LocalInteract(PlayerInteractor player)
        {
            if (JunkOn(player) > 0) NetworkClient.Send(new StashJunkMessage());
        }

        /// <summary>How many pieces of party junk the player is carrying.</summary>
        private static int JunkOn(PlayerInteractor player)
        {
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null) return 0;
            int n = 0;
            foreach (InventorySlot slot in inventory.slots)
                if (!slot.IsEmpty && JunkCatalog.IsJunk(slot.itemId)) n += slot.count;
            return n;
        }

        // ---------------- the host ----------------

        /// <summary>
        /// Server: a living player within reach of the cooler stashes all their junk. It's handed in for rep right away,
        /// added to the cooler's count, and they're told what it was worth.
        /// </summary>
        private static void OnStash(NetworkConnectionToClient conn, StashJunkMessage msg)
        {
            HaulCooler cooler = Current;
            PlayerHealth health = conn.identity != null ? conn.identity.GetComponentInChildren<PlayerHealth>() : null;
            PlayerInventory inventory = health != null ? health.GetComponent<PlayerInventory>() : null;
            if (cooler == null || inventory == null || health.isDead) return;
            if (Vector3.Distance(health.transform.position, cooler.transform.position) > Reach) return;

            int pieces = 0;
            foreach (InventorySlot slot in inventory.slots)
                if (!slot.IsEmpty && JunkCatalog.IsJunk(slot.itemId)) pieces += slot.count;
            int rep = VanShop.ServerHandIn(inventory, out List<HaulLine> lines);
            if (pieces == 0) return;
            _serverPieces += pieces;
            var what = new List<string>();
            foreach (HaulLine l in lines) what.Add(l.label);
            inventory.TargetShowMessage($"Stashed: +{rep} rep ({string.Join(", ", what)})");
            Debug.Log($"[Haul] {PlayerRoster.ServerNameOf(conn)} stashed {pieces} piece(s) for {rep} rep ({_serverPieces} in the cooler).");
        }

        // ---------------- listening (always on, not just while a cooler is out) ----------------
        // Mirror drops a connection that receives a message nobody's listening for, so both sides listen from the moment
        // a game starts, for the whole game. (This used to happen in the cooler's own Update, with a flag that outlived the
        // game: in the next game the count arrived with nobody listening, and the player was disconnected.)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _hooked = _serverHooked = false;
            _current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateListener()
        {
            if (FindAnyObjectByType<Listener>() != null) return;
            var go = new GameObject("Haul Cooler Listener");
            DontDestroyOnLoad(go);
            go.AddComponent<Listener>();
        }

        private class Listener : MonoBehaviour
        {
            private void Update()
            {
                // the host takes stashes from the moment hosting starts (handlers are cleared when it stops)
                if (NetworkServer.active && !_serverHooked)
                {
                    NetworkServer.ReplaceHandler<StashJunkMessage>(OnStash);
                    _serverHooked = true;
                }
                else if (!NetworkServer.active) _serverHooked = false;

                // every game hears the count from the moment it connects
                if (NetworkClient.active && !_hooked)
                {
                    NetworkClient.ReplaceHandler<HaulCountMessage>(OnCount);
                    _hooked = true;
                }
                else if (!NetworkClient.active) _hooked = false;
            }
        }

        /// <summary>
        /// Sends the count to everyone when it changes (and every few seconds for newcomers) on the host, and keeps the
        /// lid's tag showing the count. (The stash and count messages are hooked up by Listener, for the whole game.)
        /// </summary>
        private void Update()
        {
            // the host: tell everyone the count (new players included, every few seconds)
            if (NetworkServer.active)
            {
                if (_serverPieces != _lastSent || Time.unscaledTime >= _nextSend)
                {
                    _lastSent = _serverPieces;
                    _nextSend = Time.unscaledTime + 3f;
                    var m = new HaulCountMessage { pieces = _serverPieces };
                    foreach (NetworkConnectionToClient c in NetworkServer.connections.Values)
                        if (c != null && c.isAuthenticated) c.Send(m);
                }
            }

            if (_tag != null && _shown != Pieces)
            {
                _shown = Pieces;
                _tag.text = Pieces == 0 ? "HAUL" : $"HAUL\n<size=70%>{Pieces}</size>";
            }
        }

        private static bool _synced;

        /// <summary>The count from the host; when it goes up, someone just stashed junk: the completion sound, at the cooler.</summary>
        private static void OnCount(HaulCountMessage msg)
        {
            bool more = _synced && msg.pieces > Pieces;
            Pieces = msg.pieces;
            _synced = true;
            HaulCooler cooler = Current;
            if (more && cooler != null)
                DonkaPhiPisa.Sound.SoundBank.Play("ObjectiveComplete", cooler.transform.position + Vector3.up * 0.5f, 0.9f, 3f, 35f);
        }

        /// <summary>A new map: the cooler starts empty (the van comes back with an empty one).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ResetOnLoad()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, mode) =>
            {
                if (mode != UnityEngine.SceneManagement.LoadSceneMode.Single) return;
                _serverPieces = 0;
                Pieces = 0;
                _lastSent = -1;
                _synced = false; // the first count on a new map is just catching up, not a stash
            };
        }

        // ---------------- how it looks ----------------

        /// <summary>A copy of the frat cooler's box and one of its lanterns (just the meshes), a dim light and a tag.</summary>
        private void BuildLook()
        {
            GameObject prefab = Resources.Load<GameObject>(FratCooler.PrefabResource);
            Bounds box = new Bounds(new Vector3(0f, 0.25f, 0f), new Vector3(0.75f, 0.5f, 0.45f));
            if (prefab != null)
            {
                Transform root = prefab.transform;
                bool any = false;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || !mf.TryGetComponent(out MeshRenderer mr)) continue;
                    Transform top = mf.transform;
                    while (top.parent != null && top.parent != root) top = top.parent;
                    if (top.name != "Cooler" && top.name != "Lantern") continue; // the box and one lantern: not the cans
                    Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    var part = new GameObject(mf.name);
                    part.transform.SetParent(transform, false);
                    part.transform.localPosition = m.GetColumn(3);
                    part.transform.localRotation = m.rotation;
                    part.transform.localScale = m.lossyScale;
                    part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    part.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
                    if (top.name == "Cooler")
                    {
                        Bounds b = mf.sharedMesh.bounds;
                        Vector3 c = m.MultiplyPoint3x4(b.center);
                        if (!any) { box = new Bounds(c, Vector3.zero); any = true; }
                        box.Encapsulate(m.MultiplyPoint3x4(b.min));
                        box.Encapsulate(m.MultiplyPoint3x4(b.max));
                    }
                }
            }

            // solid, and easy to aim E at
            var solid = gameObject.AddComponent<BoxCollider>();
            solid.center = box.center;
            solid.size = box.size;
            var aim = gameObject.AddComponent<BoxCollider>();
            aim.isTrigger = true;
            aim.center = box.center + Vector3.up * 0.1f;
            aim.size = box.size + new Vector3(0.3f, 0.4f, 0.3f);

            // a dim lantern glow, so it's found in the dark next to the unlit van
            var glow = new GameObject("Lantern Glow");
            glow.transform.SetParent(transform, false);
            glow.transform.localPosition = new Vector3(-0.57f, 0.35f, -0.08f);
            Light l = glow.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 5f;
            l.intensity = 0.9f;
            l.color = new Color(1f, 0.75f, 0.45f);
            l.shadows = LightShadows.None;

            _lidTop = box.max.y;
            _lidFront = box.min.z;
        }

        private float _lidTop, _lidFront;

        /// <summary>
        /// "HAUL" and the count, on a strip of tape on the lid. Made the first time the cooler is out, not while it's
        /// hidden: TextMesh Pro only sets itself up once it's showing, and sizes given before that are lost (the text came
        /// out metres tall).
        /// </summary>
        private void Start()
        {
            var tagGo = new GameObject("Tag", typeof(RectTransform));
            tagGo.transform.SetParent(transform, false);
            tagGo.transform.localPosition = new Vector3(0f, _lidTop + 0.004f, _lidFront + 0.12f);
            tagGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var text = tagGo.AddComponent<TextMeshPro>();
            ((RectTransform)tagGo.transform).sizeDelta = new Vector2(0.4f, 0.16f); // after the text exists: it sets its own
            MenuStyle style = MenuStyle.Instance;
            if (style != null && style.titleFont != null) text.font = style.titleFont;
            text.enableAutoSizing = false;
            text.fontSize = 0.6f;                 // about 6 cm letters
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(0.93f, 0.89f, 0.78f);
            text.lineSpacing = -20f;
            _tag = text;
            _shown = -1; // write the count now
        }

        /// <summary>
        /// The ground height under <paramref name="p"/>: the terrain if there is one, otherwise something below that isn't the van. NaN if nothing.
        /// </summary>
        private static float GroundUnder(Vector3 p, Transform ignore)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            foreach (RaycastHit hit in Physics.RaycastAll(p + Vector3.up * 4f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(ignore)) return hit.point.y;
            return float.NaN;
        }
    }
}
