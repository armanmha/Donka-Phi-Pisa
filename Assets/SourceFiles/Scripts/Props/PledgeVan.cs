using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Objectives;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// The brothers' Pledge Van: it drops the team off, sells them gear, and picks them up again.
    ///  1. DropOff: the map starts with everyone inside it, parked at the spawn (you come to in the back: VanWakeUp).
    ///     The side door rolls open and the brothers' shop is announced: spend the rep you earned last round.
    ///  2. Shop: once everyone's out, the back doors swing open on the shop (VanShop); the side door stays open.
    ///  3. Departing: once everyone's walked off (or the shop's been open long enough), both doors shut, the night
    ///     begins, and the van pulls away over the ground on its springs, into a bank of mist that rolls in (VanMist).
    ///  4. AtExit: out of sight it's moved to one of the map's ExitPoints (PledgeVanSpawner picked it), dark and silent.
    ///     When the night's work is done (the altar's ritual ends, or every required objective is finished) it
    ///     "arrives": headlights snap on, the horn honks, the engine idles, and the sliding door rolls open. Once every
    ///     living player has climbed inside, it slams shut, the screen fades, and the next map loads.
    /// The host decides the phase; every game plays it out from the synced phase and exit spot.
    /// </summary>
    public class PledgeVan : NetworkBehaviour
    {
        public const string PrefabResource = "Props/Pledge Van";

        [Tooltip("The sliding door (it slides back along the van to open).")]
        public Transform slidingDoor;
        [Tooltip("The two back doors (pivots at their hinges). They stand open on the brothers' shop from the start of the map.")]
        public Transform backDoorLeft, backDoorRight;
        [Tooltip("How far the back doors swing open, in degrees.")]
        public float backDoorSwing = 112f;
        [Tooltip("How far back the door slides, in metres (local -Z).")]
        public float doorTravel = 1.15f;
        [Tooltip("The area inside the van, behind the sliding door, where the whole team has to be to leave (local to the van).")]
        public Vector3 zoneCentre = new Vector3(0f, 1.43f, -1.2f), zoneSize = new Vector3(1.8f, 1.9f, 3.4f);
        [Tooltip("Objects switched on when it arrives (headlights, their glow, the dash light).")]
        public GameObject[] onWhenArrived = new GameObject[0];
        public float fadeTime = 1.5f, holdBlack = 0.75f;

        public enum Phase : byte { AtExit, DropOff, Shop, Departing }

        [Header("Drop-off and shop")]
        [Tooltip("The shop closes once every living player is this far from the van (m).")]
        public float shopRadius = 12f;
        [Tooltip("...or after this long (s), so nobody can hold the night up.")]
        public float shopSeconds = 90f;
        [Tooltip("It drives at least this long (s), then keeps going until nobody can see it before it's gone.")]
        public float driveOffSeconds = 4.5f;
        [Tooltip("How long the host waits after the shop closes before the van is moved to the exit (s). Each game hides it as soon as it's out of sight; this is the latest that can be.")]
        public float departSeconds = 15f;

        /// <summary>Where the van is in its night (synced).</summary>
        [SyncVar(hook = nameof(OnPhaseChanged))] public Phase phase;
        /// <summary>Where it waits to pick the team up (synced; the host picked one of the map's ExitPoints).</summary>
        [SyncVar] public Vector3 exitPosition;
        [SyncVar] public Quaternion exitRotation = Quaternion.identity;
        /// <summary>NetworkTime the current phase began (synced, for the shop's countdown).</summary>
        [SyncVar] public double phaseSince;

        /// <summary>The scene loaded when the team leaves.</summary>
        [SyncVar] public string nextScene = "Camp";
        [SyncVar(hook = nameof(OnArrivedChanged))] public bool arrived;
        [SyncVar] private int _inside, _needed;

        private bool _leaving;
        private readonly HashSet<uint> _wasInside = new HashSet<uint>(); // server: players seen in the van at the drop-off
        private Vector3 _dropOffPosition;          // where it stood at the spawn (for the drive-off)
        private bool _placedLocalPlayer;           // this game's player has been sat in the van
        private float _localSeenAt = -1f;
        private float _doorOpen;      // 0 shut .. 1 open
        private float _backOpen;      // the back doors: 0 shut .. 1 open
        private bool _slamming;
        private Vector3 _doorShut;
        private AudioSource _engine;
        private static AudioClip _engineClip;

        private void Awake()
        {
            if (slidingDoor != null) _doorShut = slidingDoor.localPosition;
            // the shop behind the back doors: set out the goods (every game builds its own from the items)
            Transform shop = transform.Find("Shop");
            if (shop != null && shop.GetComponent<DonkaPhiPisa.Junk.VanShopShelves>() == null) shop.gameObject.AddComponent<DonkaPhiPisa.Junk.VanShopShelves>();
            foreach (GameObject g in onWhenArrived) if (g != null) g.SetActive(false);
            SetShopLight(false);
        }

        public override void OnStartServer()
        {
            ObjectiveTracker.ServerAllMainDone += ServerArrive;
            ObjectiveTracker.ServerReadyToLeave += ServerArrive; // every objective done (only "Find the exit" left)
            phaseSince = NetworkTime.time;
            // a dedicated server still needs the doors for its colliders (a host's game shows it in OnStartClient)
            if (!NetworkClient.active) ShowPhase(phase, animate: false);
        }

        public override void OnStopServer()
        {
            ObjectiveTracker.ServerAllMainDone -= ServerArrive;
            ObjectiveTracker.ServerReadyToLeave -= ServerArrive;
        }

        public override void OnStartClient()
        {
            _dropOffPosition = transform.position;
            // joined partway through: show where it's at, without replaying the horn or the drive
            if (phase == Phase.DropOff) ShowPhase(phase, animate: true); // the start of the map: the door rolls open
            else ShowPhase(phase, animate: false);
            if (phase == Phase.AtExit && arrived) ShowArrived(playSounds: false);
        }

        /// <summary>Server: the night's work is done, the van is here.</summary>
        [Server]
        public void ServerArrive()
        {
            if (arrived) return;
            if (phase != Phase.AtExit) ServerSetPhase(Phase.AtExit); // the night's work was done before it even left
            arrived = true;
            DonkaPhiPisa.Junk.TeamRep.ServerEarn("Finished the night's work", DonkaPhiPisa.Junk.JunkCatalog.ObjectiveRep);
            if (!isClient) ShowArrived(playSounds: false); // a dedicated server still needs the door open for its colliders
            Debug.Log($"[Van] The Pledge Van is waiting at {transform.position}. Next stop: {nextScene}.");
        }

        /// <summary>
        /// Server: every van in the map arrives (the ritual calls this when it ends), but only once every objective on the
        /// map is done: with another objective still open, the van comes when that one's finished instead
        /// (ObjectiveTracker.ServerReadyToLeave).
        /// </summary>
        public static void ServerArriveAll()
        {
            if (!NetworkServer.active) return;
            if (ObjectiveTracker.Instance != null && ObjectiveTracker.Instance.objectives.Count > 0 && !ObjectiveTracker.Instance.ReadyToLeave) return;
            foreach (PledgeVan v in FindObjectsByType<PledgeVan>(FindObjectsSortMode.None)) v.ServerArrive();
        }

        private void OnArrivedChanged(bool before, bool after)
        {
            if (after && !before) ShowArrived(playSounds: true);
        }

        private void ShowArrived(bool playSounds)
        {
            foreach (GameObject g in onWhenArrived) if (g != null) g.SetActive(true);
            StopAllCoroutines();
            StartCoroutine(ArriveSequence(playSounds));
        }

        private IEnumerator ArriveSequence(bool playSounds)
        {
            if (playSounds)
            {
                // three honks, the third one long, then the engine turns over and idles, then the door rolls open
                for (int i = 0; i < 3; i++)
                {
                    bool last = i == 2;
                    PlayAt(() => MakeHorn(last ? 1.1f : 0.35f), HornPoint(), 1f, 120f, last ? "HornLong" : "Horn");
                    yield return new WaitForSeconds(last ? 1.3f : 0.55f);
                }
            }
            StartEngine();
            if (playSounds) yield return new WaitForSeconds(0.6f);
            if (playSounds) PlayAt(MakeDoorSlide, DoorPoint(), 0.9f, 25f, "DoorSlide");
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / (playSounds ? 1.2f : 0.01f);
                SetDoor(Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            SetDoor(1f);
        }

        // ---------------- the drop-off, the shop, the drive-off ----------------

        [Server]
        private void ServerSetPhase(Phase next)
        {
            if (phase == next) return;
            phase = next;
            phaseSince = NetworkTime.time;
            if (!isClient) ShowPhase(next, animate: false); // (a host's game gets the hook)
            Debug.Log($"[Van] {next}.");
        }

        private void OnPhaseChanged(Phase before, Phase after) => ShowPhase(after, animate: true);

        /// <summary>TESTING (server): skips the drop-off and opens the shop now (wherever the van is).</summary>
        [Server]
        public void ServerDebugOpenShop()
        {
            arrived = false;
            ServerSetPhase(Phase.Shop);
        }

        /// <summary>Every game: the doors, lights, engine and position for a phase (animated, or straight there).</summary>
        private void ShowPhase(Phase p, bool animate)
        {
            StopAllCoroutines();
            switch (p)
            {
                case Phase.DropOff:
                    SetLights(true);
                    SetShopLight(true);
                    StartEngine();
                    SetBackDoors(0f);
                    if (!animate) { SetDoor(1f); break; }
                    SetDoor(0f);
                    // you come to in the back of the van; then the door rolls open and the brothers' shop is announced
                    VanWakeUp.AfterWaking(() =>
                    {
                        if (this == null || phase != Phase.DropOff) return;
                        StartCoroutine(SlideDoor(1f, 1.2f, 0.9f));
                        DonkaPhiPisa.Junk.VanShop.ShowNotice("THE SHOP IS OPEN",
                            DonkaPhiPisa.Junk.TeamRep.Rep > 0
                                ? $"Get out and go round the back: {DonkaPhiPisa.Junk.TeamRep.Rep} rep to spend from last round"
                                : "Get out and go round the back. No rep yet: the brothers take paddle swats");
                    });
                    break;
                case Phase.Shop:
                    SetLights(true);
                    SetShopLight(true);
                    StartEngine();
                    StartCoroutine(SlideDoor(1f, animate ? 0.8f : 0f, 0f)); // the side door stays open while the shop is
                    StartCoroutine(SwingBackDoors(1f, animate ? 1.4f : 0f, animate ? 0.4f : 0f));
                    break;
                case Phase.Departing:
                    StartEngine();
                    if (animate)
                    {
                        DonkaPhiPisa.Junk.VanShop.ShowNotice("THE NIGHT BEGINS", "The van will be waiting somewhere when the work is done");
                        StartCoroutine(DriveOff());
                    }
                    else ShowPhase(Phase.AtExit, animate: false);
                    break;
                default: // AtExit
                    MoveToExit();
                    SetBackDoors(0f);
                    SetDoor(0f);
                    SetShopLight(false);
                    if (!arrived)
                    {
                        SetLights(false);
                        StopEngine();
                    }
                    break;
            }
        }

        /// <summary>Both doors shut, the engine revs, and it pulls away into the dark; then it's at the exit.</summary>
        private IEnumerator DriveOff()
        {
            // mist rolls in down the road ahead: the van drives into it and is swallowed up, not just gone
            VanMist.RollIn(transform.position, transform.forward, 12f, 75f, 9f, GroundY);
            StartCoroutine(SlideDoor(0f, 0.45f, 0f));
            yield return SwingBackDoors(0f, 0.5f, 0f);
            PlayAt(MakeSlam, transform.TransformPoint(new Vector3(0f, 1.3f, -2.95f)), 0.8f, 40f, "DoorSlam");
            SetColliders(false); // it doesn't shove anyone on the way out (and the ground checks don't hit it)
            ParticleSystem exhaust = VanMist.Exhaust(transform, new Vector3(-0.62f, 0.27f, -3.05f));
            yield return new WaitForSeconds(0.35f);

            // it rolls over the ground on springs: the body follows the ground under its four wheels a moment late,
            // bobs over bumps and squats back as it pulls away; each wheel rides its own patch of ground and spins
            FindWheels();
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 pos = transform.position;
            float y = pos.y, vy = 0f;
            float pitch = Mathf.Asin(Mathf.Clamp(transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg, vPitch = 0f;
            float roll = Mathf.Asin(Mathf.Clamp(transform.right.y, -1f, 1f)) * Mathf.Rad2Deg, vRoll = 0f;
            var wheelLift = new float[_wheels.Length];
            const float accel = 3.2f, topSpeed = 13f, squatDegrees = 2.2f;
            float speed = 0f, spin = 0f;
            // it keeps going until it's out of this player's sight (or long enough that nobody could still be watching)
            for (float t = 0f; t < driveOffSeconds || (!OutOfSight() && t < departSeconds); t += Time.deltaTime)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                speed = Mathf.Min(topSpeed, speed + accel * dt);
                pos += fwd * speed * dt;
                spin += speed * dt / WheelRadius * Mathf.Rad2Deg;

                SampleGround(pos, fwd, right, out float groundY, out float groundPitch, out float groundRoll);
                float squat = speed < topSpeed ? squatDegrees : 0f; // the nose lifts while it's pulling hard
                Spring(ref y, ref vy, groundY, 90f, 12f, dt);
                Spring(ref pitch, ref vPitch, groundPitch + squat, 55f, 7f, dt);
                Spring(ref roll, ref vRoll, groundRoll, 55f, 7f, dt);

                float pr = pitch * Mathf.Deg2Rad, rr = roll * Mathf.Deg2Rad;
                Vector3 bodyFwd = (fwd * Mathf.Cos(pr) + Vector3.up * Mathf.Sin(pr)).normalized;
                Vector3 bodyRight = (right * Mathf.Cos(rr) + Vector3.up * Mathf.Sin(rr)).normalized;
                transform.SetPositionAndRotation(new Vector3(pos.x, y, pos.z), Quaternion.LookRotation(bodyFwd, Vector3.Cross(bodyFwd, bodyRight)));

                // the wheels: down onto the ground under each (within the springs' travel), turning as it rolls
                for (int i = 0; i < _wheels.Length; i++)
                {
                    if (_wheels[i] == null) continue;
                    Vector3 at = transform.TransformPoint(_wheelBase[i]);
                    float ground = GroundY(at);
                    float want = float.IsNaN(ground) ? 0f
                        : Mathf.Clamp(transform.InverseTransformPoint(new Vector3(at.x, ground, at.z)).y + WheelRadius - _wheelBase[i].y, -0.12f, 0.12f);
                    wheelLift[i] = Mathf.Lerp(wheelLift[i], want, 1f - Mathf.Exp(-30f * dt));
                    _wheels[i].localPosition = _wheelBase[i] + Vector3.up * wheelLift[i];
                    _wheels[i].localRotation = Quaternion.AngleAxis(spin, Vector3.right) * _wheelTurn[i];
                }

                if (_engine != null) _engine.pitch = 1.15f + speed * 0.035f;
                yield return null;
            }
            // the exhaust it left hangs in the air and thins away (it doesn't follow the van to the exit)
            if (exhaust != null)
            {
                exhaust.transform.SetParent(null, true);
                exhaust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Destroy(exhaust.gameObject, 4f);
            }
            // gone: hidden here until the host moves it to the exit (where it shows again)
            SetVisible(false);
            StopEngine();
        }

        private const float WheelRadius = 0.38f;
        private Transform[] _wheels = new Transform[0];
        private Vector3[] _wheelBase = new Vector3[0];
        private Quaternion[] _wheelTurn = new Quaternion[0];

        /// <summary>The four wheels (children named "Wheel"), and how they sit when parked.</summary>
        private void FindWheels()
        {
            if (_wheels.Length > 0) return;
            var found = new List<Transform>();
            foreach (Transform child in transform) if (child.name == "Wheel") found.Add(child);
            _wheels = found.ToArray();
            _wheelBase = new Vector3[_wheels.Length];
            _wheelTurn = new Quaternion[_wheels.Length];
            for (int i = 0; i < _wheels.Length; i++)
            {
                _wheelBase[i] = _wheels[i].localPosition;
                _wheelTurn[i] = _wheels[i].localRotation;
            }
        }

        private void ResetWheels()
        {
            for (int i = 0; i < _wheels.Length; i++)
                if (_wheels[i] != null) _wheels[i].SetLocalPositionAndRotation(_wheelBase[i], _wheelTurn[i]);
        }

        /// <summary>
        /// The ground under the van's four wheels (heading <paramref name="fwd"/>, centred on <paramref name="pos"/>):
        /// its height there, and how steeply it pitches (nose up +) and rolls (right side up +), in degrees.
        /// </summary>
        private void SampleGround(Vector3 pos, Vector3 fwd, Vector3 right, out float height, out float pitch, out float roll)
        {
            Vector3 scale = transform.lossyScale;
            float front = 0f, rear = 0f, left = 0f, rightSide = 0f, sum = 0f;
            float frontZ = 0f, rearZ = 0f, halfTrack = 0f;
            int n = 0, nf = 0, nr = 0, nl = 0, nrt = 0;
            foreach (Vector3 b in _wheelBase)
            {
                Vector3 at = pos + fwd * (b.z * scale.z) + right * (b.x * scale.x);
                float g = GroundY(at);
                if (float.IsNaN(g)) g = pos.y;
                sum += g; n++;
                if (b.z > 0f) { front += g; nf++; frontZ = b.z * scale.z; } else { rear += g; nr++; rearZ = b.z * scale.z; }
                if (b.x < 0f) { left += g; nl++; } else { rightSide += g; nrt++; halfTrack = b.x * scale.x; }
            }
            if (n == 0)
            {
                height = GroundY(pos);
                if (float.IsNaN(height)) height = pos.y;
                pitch = roll = 0f;
                return;
            }
            height = sum / n;
            front /= Mathf.Max(1, nf); rear /= Mathf.Max(1, nr); left /= Mathf.Max(1, nl); rightSide /= Mathf.Max(1, nrt);
            pitch = Mathf.Atan2(front - rear, Mathf.Max(0.5f, frontZ - rearZ)) * Mathf.Rad2Deg;
            roll = Mathf.Atan2(rightSide - left, Mathf.Max(0.5f, halfTrack * 2f)) * Mathf.Rad2Deg;
        }

        /// <summary>The terrain's height at a point (or whatever solid is under it), NaN if nothing.</summary>
        private float GroundY(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, sz = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + sz.x && p.z >= o.z && p.z <= o.z + sz.z) return t.SampleHeight(p) + o.y;
            }
            foreach (RaycastHit hit in Physics.RaycastAll(p + Vector3.up * 6f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<CharacterController>() == null) return hit.point.y;
            return float.NaN;
        }

        /// <summary>A damped spring pulling <paramref name="x"/> toward <paramref name="target"/> (stiffness k, damping c).</summary>
        private static void Spring(ref float x, ref float v, float target, float k, float c, float dt)
        {
            v += (k * (target - x) - c * v) * dt;
            x += v * dt;
        }

        /// <summary>Nobody's looking at it from this game: off screen, hidden behind something, or lost in the mist far off.</summary>
        private bool OutOfSight()
        {
            Camera cam = Camera.main;
            if (cam == null) return true;
            Vector3 centre = transform.TransformPoint(new Vector3(0f, 1.2f, 0f));
            float distance = Vector3.Distance(cam.transform.position, centre);
            if (distance > 70f) return true;                      // a speck in the fog by now
            Vector3 view = cam.WorldToViewportPoint(centre);
            bool onScreen = view.z > 0f && view.x > -0.15f && view.x < 1.15f && view.y > -0.15f && view.y < 1.15f;
            if (!onScreen) return true;
            if (distance < 30f) return false;                     // close enough to still see through the mist
            // past the thin veil: hidden if something solid (a tree, a hill) is in the way
            foreach (RaycastHit hit in Physics.RaycastAll(cam.transform.position, (centre - cam.transform.position).normalized, distance - 2f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<CharacterController>() == null) return true;
            return distance > 50f;                                // deep in the thick of it
        }

        /// <summary>Shows or hides the whole van (its parts and its lights) on this game.</summary>
        private void SetVisible(bool visible)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
            foreach (Light l in GetComponentsInChildren<Light>(true)) l.enabled = visible;
        }

        private void MoveToExit()
        {
            SetVisible(true);
            if (exitPosition != Vector3.zero) transform.SetPositionAndRotation(exitPosition, exitRotation);
            ResetWheels();
            SetColliders(true);
            if (_engine != null) _engine.pitch = 1f;
        }

        private IEnumerator SlideDoor(float to, float seconds, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (Mathf.Approximately(_doorOpen, to)) { SetDoor(to); yield break; } // already there: no sound
            if (seconds > 0f) PlayAt(to > _doorOpen ? (System.Func<AudioClip>)MakeDoorSlide : MakeSlam, DoorPoint(), to > _doorOpen ? 0.9f : 0.7f, 25f, to > _doorOpen ? "DoorSlide" : "DoorSlam");
            float from = _doorOpen;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                SetDoor(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds)));
                yield return null;
            }
            SetDoor(to);
        }

        private IEnumerator SwingBackDoors(float to, float seconds, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            float from = _backOpen;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                // a heavy door: quick off the latch, slowing as it swings wide (and the same shutting)
                SetBackDoors(Mathf.Lerp(from, to, 1f - (1f - k) * (1f - k) * (1f - k)));
                yield return null;
            }
            SetBackDoors(to);
        }

        private void SetLights(bool on)
        {
            foreach (GameObject g in onWhenArrived) if (g != null) g.SetActive(on);
        }

        private void SetShopLight(bool on)
        {
            Transform bulb = transform.Find("Shop/ShopLight");
            if (bulb != null) bulb.gameObject.SetActive(on);
        }

        private void SetColliders(bool on)
        {
            foreach (Collider c in GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) c.enabled = on;
        }

        private void StopEngine()
        {
            if (_engine != null) _engine.Stop();
        }

        // ---------------- sitting this game's player in the van at the start ----------------

        // standing room behind the sliding door (van space), one spot per player
        private static readonly Vector3[] Seats =
        {
            new Vector3(-0.45f, 0.34f, -1.2f), new Vector3(0.3f, 0.34f, -1.2f),
            new Vector3(-0.45f, 0.34f, -0.3f), new Vector3(0.3f, 0.34f, -0.3f),
        };

        private void PlaceLocalPlayer()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            CharacterController body = me != null ? me.GetComponentInChildren<CharacterController>() : null;
            if (body == null) { _localSeenAt = -1f; return; }
            // let a player who just spawned settle first, so nothing puts them back at the spawn afterwards
            if (_localSeenAt < 0f) _localSeenAt = Time.unscaledTime;
            if (Time.unscaledTime - _localSeenAt < 0.25f) return;
            // a spot each, in the same order on every game (by player)
            var ids = new List<uint>();
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers)
                if (p != null && p.GetComponentInParent<NetworkIdentity>() is NetworkIdentity id) ids.Add(id.netId);
            ids.Sort();
            int index = Mathf.Max(0, ids.IndexOf(me.netId));
            Vector3 seat = transform.TransformPoint(Seats[index % Seats.Length]);
            body.enabled = false;
            body.transform.SetPositionAndRotation(seat, Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.right, Vector3.up)));
            body.enabled = true;
            _placedLocalPlayer = true;
            VanWakeUp.Seated = true; // the screen can come up now
        }

        [Server]
        private void ServerUpdatePhase()
        {
            double since = NetworkTime.time - phaseSince;
            switch (phase)
            {
                case Phase.DropOff:
                {
                    // once everyone has been sat inside (or a few seconds for anyone still loading), and nobody's left in it
                    int alive = 0, inside = 0;
                    foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                    {
                        if (p == null || p.isDead) continue;
                        alive++;
                        if (!InZone(p.transform.position + Vector3.up * 0.9f)) continue;
                        inside++;
                        if (p.GetComponentInParent<NetworkIdentity>() is NetworkIdentity id) _wasInside.Add(id.netId);
                    }
                    bool settled = _wasInside.Count >= alive || since > 10.0;
                    if (alive > 0 && settled && inside == 0 && since > 2.5) ServerSetPhase(Phase.Shop);
                    break;
                }
                case Phase.Shop:
                {
                    bool anyoneNear = false;
                    foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                        if (p != null && !p.isDead && Vector3.Distance(p.transform.position, transform.position) < shopRadius) anyoneNear = true;
                    if (!anyoneNear || since > shopSeconds) ServerSetPhase(Phase.Departing);
                    break;
                }
                case Phase.Departing:
                    // long enough for it to have driven out of everyone's sight (each game hides it as soon as it is)
                    if (since > departSeconds) ServerSetPhase(Phase.AtExit);
                    break;
            }
        }

        /// <summary>0 shut .. 1 swung wide open (the left door turns one way, the right the other).</summary>
        private void SetBackDoors(float open)
        {
            _backOpen = open;
            if (backDoorLeft != null) backDoorLeft.localRotation = Quaternion.Euler(0f, backDoorSwing * open, 0f);
            if (backDoorRight != null) backDoorRight.localRotation = Quaternion.Euler(0f, -backDoorSwing * open, 0f);
        }

        /// <summary>The shop's open: after the drop-off, until everyone's walked off (every game).</summary>
        public bool ShopOpen => phase == Phase.Shop && !_leaving && _backOpen > 0.9f && !_slamming;

        /// <summary>The middle of the back doorway (world), where the shop is.</summary>
        public Vector3 ShopPoint => transform.TransformPoint(new Vector3(0f, 1.2f, -2.75f));

        private void SetDoor(float open)
        {
            _doorOpen = open;
            if (slidingDoor == null) return;
            // out a little first, then back along the side
            float outward = Mathf.Clamp01(open * 4f) * 0.08f;
            slidingDoor.localPosition = _doorShut + new Vector3(outward, 0f, -doorTravel * open);
        }

        private void StartEngine()
        {
            if (_engine != null)
            {
                if (!_engine.isPlaying) _engine.Play();
                return;
            }
            _engineClip ??= MakeEngine();
            _engine = gameObject.AddComponent<AudioSource>();
            _engine.clip = _engineClip;
            _engine.loop = true;
            _engine.spatialBlend = 1f;
            _engine.minDistance = 4f;
            _engine.maxDistance = 60f;
            _engine.rolloffMode = AudioRolloffMode.Linear;
            _engine.volume = 0.55f;
            _engine.Play();
        }

        // ---------------- leaving ----------------

        private void Update()
        {
            // the start of the map: this game's player is sat inside, by the side door
            if (phase == Phase.DropOff && !_placedLocalPlayer && isClient) PlaceLocalPlayer();
            if (isServer && phase != Phase.AtExit) ServerUpdatePhase();
            if (!isServer || phase != Phase.AtExit || !arrived || _leaving || _doorOpen < 0.99f) return;
            int inside = 0, needed = 0;
            foreach (PlayerHealth player in PlayerHealth.ServerPlayers)
            {
                if (player == null || player.isDead) continue;
                needed++;
                if (InZone(player.transform.position + Vector3.up * 0.9f)) inside++;
            }
            _inside = inside;
            _needed = needed;
            if (inside > 0) DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner.ServerCompleteStep(DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner.ExitStepId);
            if (needed > 0 && inside == needed)
            {
                _leaving = true;
                StartCoroutine(ServerLeave());
            }
        }

        /// <summary>Whether a point is inside the van, behind the sliding door (where the team and the haul have to be).</summary>
        public bool InZone(Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world) - zoneCentre;
            return Mathf.Abs(local.x) <= zoneSize.x * 0.5f && Mathf.Abs(local.y) <= zoneSize.y * 0.5f && Mathf.Abs(local.z) <= zoneSize.z * 0.5f;
        }

        [Server]
        private IEnumerator ServerLeave()
        {
            // junk still in pockets is handed over as the doors shut, and everyone who made it counts
            DonkaPhiPisa.Junk.VanShop.ServerHandInEveryone(this);
            DonkaPhiPisa.Junk.TeamRep.ServerEarn(_needed == 1 ? "1 pledge made it" : $"{_needed} pledges made it",
                _needed * DonkaPhiPisa.Junk.JunkCatalog.AliveRep);
            RpcLeave();
            yield return new WaitForSeconds(fadeTime + holdBlack);
            // a few seconds in the dark van: the night's rep ticks up, then the next map
            if (!DonkaPhiPisa.Junk.VanRide.ServerBegin(nextScene)) NetworkManager.singleton.ServerChangeScene(nextScene);
        }

        [ClientRpc]
        private void RpcLeave()
        {
            StartCoroutine(SlamShut());
            ScreenFader.FadeOut(fadeTime, fadeInOnNextScene: true);
        }

        private IEnumerator SlamShut()
        {
            _slamming = true;
            float t = 0f, backFrom = _backOpen;
            while (t < 1f)
            {
                t += Time.deltaTime / 0.35f;
                SetDoor(1f - t * t);
                SetBackDoors(backFrom * (1f - t * t));
                yield return null;
            }
            SetDoor(0f);
            SetBackDoors(0f);
            PlayAt(MakeSlam, DoorPoint(), 1f, 40f, "DoorSlam");
            if (_engine != null) _engine.pitch = 1.35f; // revs as it pulls away
        }

        // ---------------- HUD ----------------

        private void OnGUI()
        {
            DrawShopTimer();
            if (PauseMenu.IsOpen || _leaving || !arrived || _needed <= 1) return;
            if (_inside == 0 || _inside >= _needed) return;
            NetworkIdentity me = NetworkClient.localPlayer;
            PlayerHealth myHealth = me != null ? me.GetComponentInChildren<PlayerHealth>() : null;
            if (myHealth == null || myHealth.isDead || !InZone(myHealth.transform.position + Vector3.up * 0.9f)) return;
            float s = HudTheme.Scale;
            HudTheme.Text(new Rect(0, Screen.height * 0.5f + 90f * s, Screen.width, 30f * s),
                $"Waiting for teammates ({_inside}/{_needed})", HudTheme.Body(22f), HudTheme.White);
        }

        /// <summary>While the shop is open: how long until the van leaves, at the top of the screen (like a buy timer).</summary>
        private void DrawShopTimer()
        {
            if (phase != Phase.Shop || PauseMenu.IsOpen || VanWakeUp.Asleep || DonkaPhiPisa.Junk.VanRide.IsOpen) return;
            float left = Mathf.Max(0f, shopSeconds - (float)(NetworkTime.time - phaseSince));
            int secs = Mathf.CeilToInt(left);
            bool hurry = left <= 10f;
            float s = HudTheme.Scale, y = 22f * s;
            // a soft pulse once a second in the last ten
            float pulse = hurry ? 1f + 0.08f * Mathf.Max(0f, 1f - (Mathf.Ceil(left) - left) * 4f) : 1f;
            HudTheme.Text(new Rect(0, y, Screen.width, 44f * s), $"VAN LEAVES IN {secs / 60}:{secs % 60:00}",
                HudTheme.Heading(34f * pulse), hurry ? HudTheme.Red : HudTheme.White, hurry ? 0.5f : 0f);
            HudTheme.Text(new Rect(0, y + 42f * s, Screen.width, 26f * s), "or as soon as everyone's walked away",
                HudTheme.Body(19f), HudTheme.WhiteDim);
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 1f, 0.45f, 0.35f);
            Gizmos.DrawCube(zoneCentre, zoneSize);
            Gizmos.matrix = Matrix4x4.identity;
        }

        // ---------------- sound (made in code: no sound files) ----------------

        private Vector3 HornPoint() => transform.TransformPoint(new Vector3(0f, 1f, 2.7f));
        private Vector3 DoorPoint() => transform.TransformPoint(new Vector3(1.05f, 1.2f, -0.6f));

        private static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        private void PlayAt(System.Func<AudioClip> make, Vector3 at, float volume, float maxDistance, string key)
        {
            if (!Cache.TryGetValue(key, out AudioClip clip) || clip == null) { clip = make(); Cache[key] = clip; }
            var go = new GameObject(key);
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = 5f;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = volume;
            src.Play();
            Destroy(go, clip.length + 0.1f);
        }

        /// <summary>A car horn: two flat, buzzy tones a third apart.</summary>
        private static AudioClip MakeHorn(float length)
        {
            const int rate = 44100;
            int n = (int)(rate * length);
            var data = new float[n];
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                p1 += 350f / rate; p2 += 440f / rate;
                float a = (p1 % 1f) < 0.5f ? 1f : -1f, b = (p2 % 1f) < 0.5f ? 1f : -1f; // square waves
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((length - t) / 0.04f);
                data[i] = (a + b) * 0.22f * env;
            }
            AudioClip clip = AudioClip.Create("VanHorn", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>An old engine idling: a low lumpy rumble that loops cleanly.</summary>
        private static AudioClip MakeEngine()
        {
            const int rate = 44100;
            const float length = 2f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(21);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                // firing pulses at 32 Hz (a whole number of cycles in 2 s, so the loop is seamless), a little uneven
                float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI * 2f * 32f)), 6f) * (0.8f + 0.2f * Mathf.Sin(t * Mathf.PI * 2f * 4f));
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.04f;
                data[i] = Mathf.Clamp(pulse * 0.6f + Mathf.Sin(t * Mathf.PI * 2f * 64f) * 0.12f + low * 0.5f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VanEngine", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A sliding van door rumbling along its rail.</summary>
        private static AudioClip MakeDoorSlide()
        {
            const int rate = 44100;
            const float length = 1.3f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(5);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                low += (((float)rng.NextDouble() * 2f - 1f) - low) * 0.15f;
                float rattle = 0.6f + 0.4f * Mathf.Sin(t * Mathf.PI * 2f * 23f);
                float env = Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((length - t) / 0.15f);
                float clunk = t > length - 0.12f ? Mathf.Sin(t * Mathf.PI * 2f * 90f) * Mathf.Exp(-(t - (length - 0.12f)) * 40f) : 0f;
                data[i] = Mathf.Clamp(low * 1.4f * rattle * env + clunk * 0.8f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VanDoorSlide", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>The door slamming shut: a heavy metal bang.</summary>
        private static AudioClip MakeSlam()
        {
            const int rate = 44100;
            const float length = 0.9f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(8);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float bang = (white * 0.7f + Mathf.Sin(t * Mathf.PI * 2f * 75f) + Mathf.Sin(t * Mathf.PI * 2f * 212f) * 0.4f) * Mathf.Exp(-t * 9f);
                data[i] = Mathf.Clamp(bang * 0.8f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("VanDoorSlam", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
