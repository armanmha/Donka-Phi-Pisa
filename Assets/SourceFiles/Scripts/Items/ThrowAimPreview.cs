using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Local player only: while you hold the throw key with an item that has "Show Landing Marker" (the TP roll),
    /// draws the arc it will fly and a ring where it will land. The ring turns green over a TPTarget, so you know
    /// the throw will count before you let go. It predicts the same launch the server does
    /// (PlayerInventory.CmdThrowSelected + ItemPhysics gravity), so it's accurate for normal throws.
    /// Added automatically by PlayerInteractor.
    /// </summary>
    public class ThrowAimPreview : MonoBehaviour
    {
        private const float MaxTime = 3f;
        private const float RingRadius = 0.3f;
        private const int RingPoints = 40;
        private static readonly Color Normal = new Color(1f, 0.85f, 0.45f);
        private static readonly Color OnTarget = new Color(0.35f, 1f, 0.45f);

        private PlayerInteractor _interactor;
        private PlayerInventory _inventory;
        private Transform _playerRoot;
        private LineRenderer _arc, _ring;
        private Material _material;
        private GameObject _visuals;
        private readonly List<Vector3> _points = new List<Vector3>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private void Awake()
        {
            _interactor = GetComponent<PlayerInteractor>();
            _inventory = GetComponent<PlayerInventory>();
            Mirror.NetworkIdentity id = GetComponentInParent<Mirror.NetworkIdentity>();
            _playerRoot = id != null ? id.transform : transform.root;
        }

        /// <summary>
        /// While charging a throw of an item with a landing marker: draws the predicted arc and landing ring, green over a TP target.
        /// </summary>
        private void LateUpdate()
        {
            ItemData item = _inventory != null ? _inventory.SelectedItem : null;
            bool show = _interactor != null && _interactor.IsCharging && item != null && item.throwable && item.showLandingMarker;
            Camera cam = show ? _interactor.AimCamera : null;
            if (cam == null) { SetVisible(false); return; }

            EnsureVisuals();
            bool landed = Simulate(cam, item, _interactor.ThrowPower(item), out RaycastHit hit);

            _arc.positionCount = _points.Count;
            _arc.SetPositions(_points.ToArray());

            bool onTarget = landed && TPTarget.FindHit(hit.point) != null;
            Color c = onTarget ? OnTarget : Normal;
            _material.SetColor("_BaseColor", c);
            _material.SetColor("_Color", c);

            _ring.enabled = landed;
            if (landed) PlaceRing(hit.point, hit.normal, onTarget ? RingRadius * 1.4f : RingRadius);
            SetVisible(true);
        }

        /// <summary>Steps the throw through the air like the physics engine will. True if it hits something.</summary>
        private bool Simulate(Camera cam, ItemData item, float power, out RaycastHit hit)
        {
            hit = default;
            _points.Clear();

            // same launch as PlayerInventory.CmdThrowSelected
            Vector3 dir = (cam.transform.forward + Vector3.up * item.throwArc).normalized;
            Vector3 pos = cam.transform.position + dir * 0.5f;
            Vector3 velocity = dir * Mathf.Lerp(item.minThrowSpeed, item.maxThrowSpeed, power);

            // same fall as ItemPhysics, same air drag as the prefab's Rigidbody
            Rigidbody body = item.worldPrefab != null ? item.worldPrefab.GetComponent<Rigidbody>() : null;
            float drag = body != null ? body.linearDamping : 0f;
            bool customGravity = item.worldPrefab != null && item.worldPrefab.GetComponent<ItemPhysics>() != null;
            Vector3 gravity = customGravity
                ? Physics.gravity * (ItemPhysics.GravityScale(item.weight) * ItemPhysics.FallSpeed)
                : Physics.gravity;

            // a TP roll meets trees' real branches and leaves, not their tall trunk capsules (TPTreeCollision): show that
            _tpRoll = item.worldPrefab != null && item.worldPrefab.GetComponent<TPRoll>() != null;

            float dt = Time.fixedDeltaTime;
            _points.Add(pos);
            int step = 0;
            for (float t = 0f; t < MaxTime; t += dt)
            {
                velocity += gravity * dt;
                velocity *= 1f / (1f + drag * dt);
                Vector3 next = pos + velocity * dt;
                if (_tpRoll && step++ % 6 == 0) TPTreeCollision.EnsureAround(pos, 5f);
                if (Cast(pos, next, out hit))
                {
                    _points.Add(hit.point);
                    return true;
                }
                pos = next;
                _points.Add(pos);
            }
            return false;
        }

        private bool _tpRoll;

        /// <summary>
        /// A thin sphere cast for one step of the arc: the nearest hit, ignoring our own body (and trees' trunk capsules for a TP roll).
        /// </summary>
        private bool Cast(Vector3 from, Vector3 to, out RaycastHit best)
        {
            best = default;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 1e-5f) return false;
            int count = Physics.SphereCastNonAlloc(from, 0.05f, delta / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].transform.IsChildOf(_playerRoot)) continue; // our own body
                if (_tpRoll && TPTreeCollision.IsSimpleTreeCollider(_hits[i].collider, _hits[i].point)) continue; // a tree's tall capsule
                if (_hits[i].distance <= 0f && _hits[i].point == Vector3.zero) continue; // started inside something
                if (_hits[i].distance < bestDistance) { bestDistance = _hits[i].distance; best = _hits[i]; }
            }
            return bestDistance < float.MaxValue;
        }

        /// <summary>Lays the landing ring flat on the surface that was hit, just above it.</summary>
        private void PlaceRing(Vector3 point, Vector3 normal, float radius)
        {
            Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            Vector3 a = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 b = Vector3.Cross(n, a);
            Vector3 center = point + n * 0.02f;
            _ring.positionCount = RingPoints;
            for (int i = 0; i < RingPoints; i++)
            {
                float angle = i * Mathf.PI * 2f / RingPoints;
                _ring.SetPosition(i, center + (a * Mathf.Cos(angle) + b * Mathf.Sin(angle)) * radius);
            }
        }

        /// <summary>Makes the arc and ring lines the first time they're needed, on their own object outside the player.</summary>
        private void EnsureVisuals()
        {
            if (_visuals != null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _material = new Material(shader) { name = "Throw preview" };
            _visuals = new GameObject("Throw preview (local)"); // not under the player, so the body-hiding camera setup can't hide it
            _arc = MakeLine("Arc", 0.012f, 0.03f, false);
            _ring = MakeLine("Landing ring", 0.025f, 0.025f, true);
        }

        /// <summary>One unlit, shadowless line under the preview object.</summary>
        private LineRenderer MakeLine(string name, float startWidth, float endWidth, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_visuals.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.startWidth = startWidth;
            line.endWidth = endWidth;
            line.numCapVertices = 2;
            line.sharedMaterial = _material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void SetVisible(bool visible)
        {
            if (_visuals != null && _visuals.activeSelf != visible) _visuals.SetActive(visible);
        }

        private void OnDestroy()
        {
            if (_visuals != null) Destroy(_visuals);
            if (_material != null) Destroy(_material);
        }
    }
}
