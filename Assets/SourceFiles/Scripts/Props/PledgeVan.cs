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
        [Tooltip("Once it has pulled up at the exit, anyone this close to it (m), or inside it, is safe: the frat brothers, " +
                 "the Wendigo and the Blackout ignore them, as if they were invisible.")]
        public float safeRadius = 8f;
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
        public float departSeconds = 22f;

        /// <summary>
        /// Whether the van runs the brothers' shop at the drop-off (the host's choice: Tools > Donka Phi Pisa > Party Junk >
        /// Van Shop). Off: the team gets out and it drives off, back doors shut, no shop.
        /// </summary>
        public static bool ShopEnabled = true;

        /// <summary>This van's shop opens at the drop-off (synced from <see cref="ShopEnabled"/> when it's spawned).</summary>
        [SyncVar] public bool hasShop = true;

        /// <summary>Server, before it's spawned: whether this van runs the shop (off for forest vans when the Camp has it).</summary>
        [System.NonSerialized] public bool shopHere = true;

        /// <summary>The Camp's van: once the shop's open it stays parked (no timer, no drive-off) until the team walks out.</summary>
        [SyncVar] public bool staysParked;
        /// <summary>Server: the Camp's van. It drops the team at the campfire, opens the shop, then drives off to wait at
        /// the end of the firefly trail; climbing in there takes the team to the next forest (no rep count: nothing earned at camp).</summary>
        [System.NonSerialized] public bool fromCamp;
        /// <summary>The Camp's van: instead of driving off out of sight, it drives down the firefly trail (in full view)
        /// and parks at its end (exitPosition).</summary>
        [SyncVar] public bool drivesTrail;
        /// <summary>The Camp's shop closes once nobody's near the van, or after this long (resting by the fire keeps it close).</summary>
        private const double CampShopSeconds = 150.0;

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
        private double _allOutSince = -1;          // server, no shop: when the last player got out
        private const float NoShopClearance = 5f;  // no shop: it leaves once everyone's this far from it (m)
        private float _localSeenAt = -1f;
        private float _doorOpen;      // 0 shut .. 1 open
        private float _backOpen;      // the back doors: 0 shut .. 1 open
        private bool _slamming;
        private Vector3 _doorShut;
        private AudioSource _engine;
        private static AudioClip _engineClip;

        /// <summary>Every game: remembers where the sliding door sits shut, sets up the shop shelves, turns the lights off and
        /// makes the haul cooler.</summary>
        private static readonly List<PledgeVan> Vans = new List<PledgeVan>();
        private void OnEnable() => Vans.Add(this);
        private void OnDisable() => Vans.Remove(this);

        /// <summary>Shown when you try to use an item inside the van.</summary>
        public const string NoItemsMessage = "Can't use items in the van";

        /// <summary>
        /// True if a player standing at <paramref name="feet"/> is inside any van. Items can't be used in there
        /// (issue #278): no drinking, throwing, firing or tying while you're sat inside.
        /// </summary>
        public static bool InsideAnyVan(Vector3 feet)
        {
            Vector3 waist = feet + Vector3.up * 0.9f;
            foreach (PledgeVan van in Vans)
                if (van != null && van.InZone(waist)) return true;
            return false;
        }

        /// <summary>
        /// For the item scripts: true (and a short "Can't use items in the van" message on that player's screen when
        /// <paramref name="tried"/>) if the player is inside a van.
        /// </summary>
        public static bool ItemsBlocked(Component player, bool tried = false)
        {
            if (player == null || !InsideAnyVan(player.transform.position)) return false;
            if (tried && player.GetComponentInParent<NetworkIdentity>() is NetworkIdentity id
                && id.GetComponentInChildren<DonkaPhiPisa.Inventory.PlayerInventory>() is DonkaPhiPisa.Inventory.PlayerInventory inv)
                inv.ShowLocalMessage(NoItemsMessage);
            return true;
        }

        private void Awake()
        {
            if (slidingDoor != null) _doorShut = slidingDoor.localPosition;
            // the shop behind the back doors: set out the goods (every game builds its own from the items)
            Transform shop = transform.Find("Shop");
            if (shop != null && shop.GetComponent<DonkaPhiPisa.Junk.VanShopShelves>() == null) shop.gameObject.AddComponent<DonkaPhiPisa.Junk.VanShopShelves>();
            foreach (GameObject g in onWhenArrived) if (g != null) g.SetActive(false);
            SetShopLight(false);
            _haul = DonkaPhiPisa.Junk.HaulCooler.Create(this); // stands beside it at the exit
        }

        private DonkaPhiPisa.Junk.HaulCooler _haul;

        /// <summary>Server: decides if this van has a shop and listens for the objectives being done, which bring the van to the
        /// exit.</summary>
        public override void OnStartServer()
        {
            hasShop = ShopEnabled && shopHere;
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

        /// <summary>Every game: shows the van as it is now (late joiners skip the horn and the drive; the drop-off door still
        /// rolls open).</summary>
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

        /// <summary>The van arriving: three honks, the engine starting and the sliding door opening. Without sounds it's just open
        /// and idling.</summary>
        private IEnumerator ArriveSequence(bool playSounds)
        {
            if (playSounds)
            {
                // three honks, the third one long, then the engine turns over and idles, then the door rolls open
                for (int i = 0; i < 3; i++)
                {
                    bool last = i == 2;
                    PlayHorn(last);
                    yield return new WaitForSeconds(last ? 1.3f : 0.55f);
                }
            }
            if (!playSounds)
            {
                StartEngine();
                SetDoor(1f);
                yield break;
            }
            // the engine turns over loud enough to hear across the map, settles to an idle, then the door's unlocked
            // and slides open
            StartEngine(withStart: true, farReaching: true);
            yield return new WaitForSeconds(3.2f);
            yield return OpenSlidingDoor();
        }

        // ---------------- the van's sounds (Resources/Sounds/Van; made-up ones if they're missing) ----------------

        /// <summary>Unlocked, then slid open: the door moves with the rumble of the recording.</summary>
        private IEnumerator OpenSlidingDoor()
        {
            Sfx("VanUnlock", DoorPoint(), 0.8f);
            yield return new WaitForSeconds(0.45f);
            if (Sfx("VanSlideOpen", DoorPoint(), 1f) == null) PlayAt(MakeDoorSlide, DoorPoint(), 0.9f, 25f, "DoorSlide");
            yield return SlideDoor(1f, 0.85f, 0.5f);
        }

        /// <summary>Slid shut: it thuds home just as the recording does (1.3 s in).</summary>
        private IEnumerator CloseSlidingDoor()
        {
            bool recorded = Sfx("VanSlideClose", DoorPoint(), 1f) != null;
            yield return SlideDoor(0f, recorded ? 0.6f : 0.45f, recorded ? 0.7f : 0f);
            if (!recorded) PlayAt(MakeSlam, DoorPoint(), 0.7f, 25f, "DoorSlam");
        }

        private AudioSource Sfx(string name, Vector3 at, float volume, float delay = 0f, float maxDistance = 40f) =>
            DonkaPhiPisa.Sound.SoundBank.Play("Van/" + name, at, volume, 2.5f, maxDistance, delay);

        // ---------------- the drop-off, the shop, the drive-off ----------------

        /// <summary>Server: moves the van on to the next phase (the synced hook shows it on every game; a dedicated server shows
        /// it itself).</summary>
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
            if (p != Phase.AtExit && _haul != null) _haul.Hide(); // only out at the exit
            switch (p)
            {
                case Phase.DropOff:
                    SetLights(true);
                    SetShopLight(false);
                    SetBackDoors(0f, 0f);
                    if (!animate) { SetDoor(1f); break; }
                    SetDoor(0f);
                    StopEngine(); // you hear it idling as you come to (DropOffSequence)
                    // you come to in the back of the van; it pulls up and the engine dies, the door's unlocked and slides
                    // open, and the brothers' shop is announced
                    VanWakeUp.AfterWaking(() =>
                    {
                        if (this == null || phase != Phase.DropOff) return;
                        StartCoroutine(DropOffSequence());
                    });
                    break;
                case Phase.Shop:
                    SetLights(true);
                    SetDoor(1f); // the side door stays open while the shop is
                    if (animate) StartCoroutine(OpenShop());
                    else { SetBackDoors(1f, 1f); SetShopLight(true); }
                    break;
                case Phase.Departing:
                    if (animate)
                    {
                        if (drivesTrail)
                        {
                            DonkaPhiPisa.Junk.VanShop.ShowNotice("REST IS OVER", "Follow the fireflies to the van");
                            StartCoroutine(DriveTrail());
                        }
                        else
                        {
                            DonkaPhiPisa.Junk.VanShop.ShowNotice("THE NIGHT BEGINS", "The van will be waiting somewhere when the work is done");
                            StartCoroutine(DriveOff());
                        }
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

        /// <summary>The drop-off: the engine dies, the door's unlocked and slides open, the shop's announced.</summary>
        private IEnumerator DropOffSequence()
        {
            // your hearing comes back with your sight: the engine idling fades up as your eyes open
            StartEngine();
            if (_engine != null)
            {
                float full = _engine.volume;
                for (float t = 0f; t < 1.8f && _engine != null; t += Time.deltaTime)
                {
                    float k = t / 1.8f;
                    _engine.volume = full * k * k; // slow at first, like coming round
                    yield return null;
                }
                if (_engine != null) _engine.volume = full;
            }
            // then it's switched off (the recording idles a moment before it dies), and the door's unlocked as the
            // engine shudders to a stop
            StopEngine(withStop: true);
            yield return new WaitForSeconds(2f);
            yield return OpenSlidingDoor();
            if (!hasShop) yield break; // the van only: no shop to announce
            DonkaPhiPisa.Sound.SoundBank.Play2D("Shop/CashCount", 0.7f); // the brothers counting the takings
            DonkaPhiPisa.Junk.VanShop.ShowNotice("THE SHOP IS OPEN",
                DonkaPhiPisa.Junk.TeamRep.Rep > 0
                    ? $"Get out and go round the back: {DonkaPhiPisa.Junk.TeamRep.Rep} rep to spend from last round"
                    : "Get out and go round the back. No rep yet: the brothers take paddle swats");
        }

        /// <summary>The door-open chime, then the back doors swing open and the shop's light clicks on.</summary>
        private IEnumerator OpenShop()
        {
            Vector3 back = BackPoint();
            Sfx("VanDoorAlarm", DoorPoint(), 0.5f);
            yield return new WaitForSeconds(1.0f);
            Sfx("VanBackDoorOpen", back + transform.right * -0.5f, 1f);
            Sfx("VanBackDoorOpen", back + transform.right * 0.5f, 0.9f, delay: 0.3f);
            StartCoroutine(SwingBackDoor(left: true, to: 1f, seconds: 1.4f, delay: 0.15f));
            StartCoroutine(SwingBackDoor(left: false, to: 1f, seconds: 1.4f, delay: 0.45f));
            yield return new WaitForSeconds(0.35f);
            SetShopLight(true);
            Sfx("VanDomeLight", back + Vector3.up, 0.8f);
        }

        /// <summary>
        /// Both doors shut (the slide, then the tailgate), it locks, the engine starts and idles, then it pulls away
        /// into the dark; then it's at the exit.
        /// </summary>
        private IEnumerator DriveOff()
        {
            // mist rolls in down the road ahead: the van drives into it and is swallowed up, not just gone
            VanMist.RollIn(transform.position, transform.forward, 12f, 75f, 9f, GroundY);
            yield return CloseSlidingDoor();

            // the tailgate: each back door slams on the recording's thud (0.35 s in)
            Vector3 back = BackPoint();
            bool recorded = Sfx("VanTailgateClose", back + transform.right * -0.5f, 1f) != null;
            Sfx("VanTailgateClose", back + transform.right * 0.5f, 0.9f, delay: 0.3f);
            StartCoroutine(SwingBackDoor(left: true, to: 0f, seconds: 0.35f, delay: 0f));
            yield return SwingBackDoor(left: false, to: 0f, seconds: 0.35f, delay: 0.3f);
            if (!recorded) PlayAt(MakeSlam, back, 0.8f, 40f, "DoorSlam");
            SetShopLight(false);

            yield return new WaitForSeconds(0.5f);
            Sfx("VanLock", DoorPoint(), 0.8f);
            yield return new WaitForSeconds(0.7f);
            StartEngine(withStart: true, farReaching: false);
            yield return new WaitForSeconds(3.6f);

            // it pulls away: the drive-away recording rides with it (and fades on its own as it goes)
            AudioSource driveAway = DonkaPhiPisa.Sound.SoundBank.Play("Van/VanDriveAway", transform.position, 1f, 6f, 150f, follow: transform);
            if (driveAway != null) StartCoroutine(FadeEngine(0.6f));
            SetColliders(false); // it doesn't shove anyone on the way out (and the ground checks don't hit it)
            ParticleSystem exhaust = VanMist.Exhaust(transform, new Vector3(-0.62f, 0.27f, -3.05f));
            yield return new WaitForSeconds(0.4f);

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
            // gone: hidden here until the host moves it to the exit (where it shows again); the drive-away sound
            // carries on fading out where it vanished
            if (driveAway != null) driveAway.transform.SetParent(null, true);
            SetVisible(false);
            StopEngine();
        }

        /// <summary>
        /// The Camp's van leaving: it pulls away from the campfire and drives down the firefly trail, steering from one
        /// bundle of fireflies to the next (CampFireflyTrail.TrailPoints), slows down and stops at the end of it
        /// (exitPosition), engine idling. Everyone can watch it go. Same springy body and rolling wheels as DriveOff.
        /// </summary>
        private IEnumerator DriveTrail()
        {
            SetBackDoors(0f);
            SetDoor(0f);
            SetShopLight(false);
            yield return new WaitForSeconds(0.5f);
            Sfx("VanLock", DoorPoint(), 0.8f);
            yield return new WaitForSeconds(0.7f);
            StartEngine(withStart: true, farReaching: false);
            yield return new WaitForSeconds(2.5f);

            SetColliders(false); // it doesn't shove anyone on the way (and the ground checks don't hit it)
            ParticleSystem exhaust = VanMist.Exhaust(transform, new Vector3(-0.62f, 0.27f, -3.05f));
            FindWheels();

            Vector3 end = exitPosition != Vector3.zero ? exitPosition : transform.position;
            Vector3 endFwd = Vector3.ProjectOnPlane(exitRotation * Vector3.forward, Vector3.up).normalized;
            List<Vector3> path = DonkaPhiPisa.Levels.CampFireflyTrail.TrailPoints(transform.position, end);
            if (endFwd.sqrMagnitude > 0.01f) path.Insert(path.Count - 1, end - endFwd * 6f); // line up with where it parks
            // never through the campfire or the brother keeping it: the route bends round them, and it swerves if close
            List<Vector3> avoid = CampObstacles();
            DetourAround(path, avoid);

            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 pos = transform.position;
            float y = pos.y, vy = 0f;
            float pitch = Mathf.Asin(Mathf.Clamp(transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg, vPitch = 0f;
            float roll = Mathf.Asin(Mathf.Clamp(transform.right.y, -1f, 1f)) * Mathf.Rad2Deg, vRoll = 0f;
            var wheelLift = new float[_wheels.Length];
            const float accel = 2.4f, topSpeed = 6.5f, lookAhead = 4.5f, turnRate = 50f;
            float speed = 0f, spin = 0f;
            int next = 1;
            for (float t = 0f; t < departSeconds - 1f; t += Time.deltaTime)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                // steer toward a point a little way along the path (pure pursuit), turning no faster than a van can
                while (next < path.Count - 1 && Flat(pos, path[next]) < lookAhead) next++;
                Vector3 aim = path[Mathf.Min(next, path.Count - 1)] - pos;
                aim.y = 0f;
                if (aim.sqrMagnitude > 0.01f) aim = aim.normalized + Repel(pos, fwd, avoid);
                float left = Flat(pos, end);
                if (aim.sqrMagnitude > 0.01f && left > 0.6f)
                    fwd = Vector3.RotateTowards(fwd, aim.normalized, turnRate * Mathf.Deg2Rad * dt * Mathf.Clamp01(speed / 2f), 0f);
                // ease to a stop at the end
                float want = next >= path.Count - 1 ? Mathf.Min(topSpeed, Mathf.Sqrt(2f * 1.6f * Mathf.Max(0f, left - 0.2f))) : topSpeed;
                speed = Mathf.MoveTowards(speed, want, (want < speed ? 3.5f : accel) * dt);
                if (left < 0.25f && speed < 0.15f) break;
                pos += fwd * speed * dt;
                spin += speed * dt / WheelRadius * Mathf.Rad2Deg;

                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                SampleGround(pos, fwd, right, out float groundY, out float groundPitch, out float groundRoll);
                Spring(ref y, ref vy, groundY, 90f, 12f, dt);
                Spring(ref pitch, ref vPitch, groundPitch, 55f, 7f, dt);
                Spring(ref roll, ref vRoll, groundRoll, 55f, 7f, dt);
                float pr = pitch * Mathf.Deg2Rad, rr = roll * Mathf.Deg2Rad;
                Vector3 bodyFwd = (fwd * Mathf.Cos(pr) + Vector3.up * Mathf.Sin(pr)).normalized;
                Vector3 bodyRight = (right * Mathf.Cos(rr) + Vector3.up * Mathf.Sin(rr)).normalized;
                transform.SetPositionAndRotation(new Vector3(pos.x, y, pos.z), Quaternion.LookRotation(bodyFwd, Vector3.Cross(bodyFwd, bodyRight)));

                for (int i = 0; i < _wheels.Length; i++)
                {
                    if (_wheels[i] == null) continue;
                    Vector3 at = transform.TransformPoint(_wheelBase[i]);
                    float ground = GroundY(at);
                    float lift = float.IsNaN(ground) ? 0f
                        : Mathf.Clamp(transform.InverseTransformPoint(new Vector3(at.x, ground, at.z)).y + WheelRadius - _wheelBase[i].y, -0.12f, 0.12f);
                    wheelLift[i] = Mathf.Lerp(wheelLift[i], lift, 1f - Mathf.Exp(-30f * dt));
                    _wheels[i].localPosition = _wheelBase[i] + Vector3.up * wheelLift[i];
                    _wheels[i].localRotation = Quaternion.AngleAxis(spin, Vector3.right) * _wheelTurn[i];
                }
                if (_engine != null) _engine.pitch = 1f + speed * 0.04f;
                yield return null;
            }
            if (exhaust != null) exhaust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (_engine != null) _engine.pitch = 1f; // idling at the end of the trail until the team climbs in
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>How far the van's middle stays from the campfire / the brother (its half-length plus some room), m.</summary>
        private const float AvoidClearance = 4f;

        /// <summary>What the Camp's van must not drive through: the campfire and any frat brother (the one keeping it).</summary>
        private static List<Vector3> CampObstacles()
        {
            var list = new List<Vector3>();
            GameObject fire = GameObject.Find("Campfire");
            if (fire != null) list.Add(fire.transform.position);
            foreach (DonkaPhiPisa.NPC.FratBrotherNPC b in FindObjectsByType<DonkaPhiPisa.NPC.FratBrotherNPC>(FindObjectsSortMode.None))
                list.Add(b.transform.position);
            if (DonkaPhiPisa.Revive.PaddleTree.Current != null) list.Add(DonkaPhiPisa.Revive.PaddleTree.Current.transform.position); // the Paddle Tree
            return list;
        }

        /// <summary>Where a leg of the route passes too close to something, adds a point that bends round it (the open side).</summary>
        private static void DetourAround(List<Vector3> path, List<Vector3> avoid)
        {
            foreach (Vector3 o in avoid)
                for (int i = 0; i < path.Count - 1; i++)
                {
                    Vector3 a = path[i], b = path[i + 1];
                    Vector3 ab = new Vector3(b.x - a.x, 0f, b.z - a.z);
                    float len = ab.magnitude;
                    if (len < 0.01f) continue;
                    Vector3 dir = ab / len;
                    Vector3 ao = new Vector3(o.x - a.x, 0f, o.z - a.z);
                    float along = Mathf.Clamp(Vector3.Dot(ao, dir), 0f, len);
                    Vector3 closest = a + dir * along;
                    Vector3 off = new Vector3(closest.x - o.x, 0f, closest.z - o.z);
                    if (off.magnitude >= AvoidClearance) continue;
                    // go round on the side the leg already leans to (straight through the middle: either side)
                    Vector3 side = off.sqrMagnitude > 0.01f ? off.normalized : Vector3.Cross(Vector3.up, dir);
                    Vector3 around = new Vector3(o.x, a.y, o.z) + side * (AvoidClearance + 1f);
                    path.Insert(i + 1, around);
                    i++; // the new leg is clear by construction
                }
        }

        /// <summary>A last-moment swerve: pushes the heading away from anything close in front.</summary>
        private static Vector3 Repel(Vector3 pos, Vector3 fwd, List<Vector3> avoid)
        {
            Vector3 push = Vector3.zero;
            foreach (Vector3 o in avoid)
            {
                Vector3 d = new Vector3(o.x - pos.x, 0f, o.z - pos.z);
                float dist = d.magnitude;
                if (dist > AvoidClearance + 3f || dist < 0.01f || Vector3.Dot(d, fwd) < 0f) continue; // only what's ahead
                push -= d / dist * (AvoidClearance + 3f - dist) / (AvoidClearance + 3f) * 2f;
            }
            return push;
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

        /// <summary>Puts the van at its exit spot, visible and solid, with the haul cooler beside it.</summary>
        private void MoveToExit()
        {
            SetVisible(true);
            if (exitPosition != Vector3.zero) transform.SetPositionAndRotation(exitPosition, exitRotation);
            ResetWheels();
            // the haul cooler waits beside it, for stashing junk until the team leaves
            if (_haul != null) _haul.PlaceBeside(transform);
            SetColliders(true);
            if (_engine != null) _engine.pitch = 1f;
        }

        /// <summary>Eases the sliding door to <paramref name="to"/> (0 shut, 1 open) over a few seconds, after a delay. Movement
        /// only, no sound.</summary>
        private IEnumerator SlideDoor(float to, float seconds, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (Mathf.Approximately(_doorOpen, to)) { SetDoor(to); yield break; }
            // (just the movement: whatever opens or shuts it plays the recorded sounds, OpenSlidingDoor / CloseSlidingDoor)
            float from = _doorOpen;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                SetDoor(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds)));
                yield return null;
            }
            SetDoor(to);
        }

        /// <summary>Swings both back doors together to <paramref name="to"/> (0 shut, 1 open) over a few seconds, after a delay.</summary>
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

        /// <summary>The engine stops. With <paramref name="withStop"/> you hear it die (the end of the recording).</summary>
        private void StopEngine(bool withStop = false)
        {
            if (withStop && DonkaPhiPisa.Sound.SoundBank.Play("Van/VanStop", HornPoint(), 1f, 3f, 60f) != null && _engine != null && _engine.isPlaying)
            {
                StartCoroutine(FadeEngine(0.4f)); // the recording takes over from the idle
                return;
            }
            if (_engine != null) _engine.Stop();
        }

        private IEnumerator IdleAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            StartEngine();
        }

        /// <summary>Fades the engine loop out and stops it, then puts its volume back for next time.</summary>
        private IEnumerator FadeEngine(float seconds)
        {
            if (_engine == null) yield break;
            float from = _engine.volume;
            for (float t = 0f; t < seconds && _engine != null; t += Time.deltaTime)
            {
                _engine.volume = Mathf.Lerp(from, 0f, t / seconds);
                yield return null;
            }
            if (_engine != null) { _engine.Stop(); _engine.volume = from; }
        }

        // ---------------- sitting this game's player in the van at the start ----------------

        // standing room behind the sliding door (van space), one spot per player
        private static readonly Vector3[] Seats =
        {
            new Vector3(-0.45f, 0.34f, -1.2f), new Vector3(0.3f, 0.34f, -1.2f),
            new Vector3(-0.45f, 0.34f, -0.3f), new Vector3(0.3f, 0.34f, -0.3f),
        };

        /// <summary>The start of the map: stands this game's player inside the van, a spot each in the same order on every game,
        /// then lets the wake-up screen come up.</summary>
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

        /// <summary>Server, every frame until it's at the exit: drop-off, then the shop (or straight off if there's none), then
        /// driving away until it's parked at the exit. The Camp's van is ready to go as soon as it's parked.</summary>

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
                    if (alive == 0 || !settled || inside > 0 || since <= 2.5) break;
                    if (hasShop) { ServerSetPhase(Phase.Shop); break; }
                    // no shop: once everyone's stepped back from it (or a little while), it leaves
                    if (_allOutSince < 0) _allOutSince = NetworkTime.time;
                    bool clear = true;
                    foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                        if (p != null && !p.isDead && Vector3.Distance(p.transform.position, transform.position) < NoShopClearance) clear = false;
                    if (clear || NetworkTime.time - _allOutSince > 15.0) ServerSetPhase(Phase.Departing);
                    break;
                }
                case Phase.Shop:
                {
                    bool anyoneNear = false;
                    foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                        if (p != null && !p.isDead && Vector3.Distance(p.transform.position, transform.position) < shopRadius) anyoneNear = true;
                    if (staysParked) break; // a van told to stay: open for good
                    if (!anyoneNear || since > (fromCamp ? CampShopSeconds : shopSeconds)) ServerSetPhase(Phase.Departing);
                    break;
                }
                case Phase.Departing:
                    // long enough for it to have driven out of everyone's sight (each game hides it as soon as it is)
                    if (since > departSeconds)
                    {
                        ServerSetPhase(Phase.AtExit);
                        // the Camp's van has no objective to wait for: it's ready to go as soon as it's parked
                        if (fromCamp && !arrived)
                        {
                            arrived = true;
                            if (!isClient) ShowArrived(playSounds: false);
                            Debug.Log($"[Van] The Camp's van is waiting at the end of the firefly trail. Next stop: {nextScene}.");
                        }
                    }
                    break;
            }
        }

        /// <summary>0 shut .. 1 swung wide open, for each back door (the left one turns one way, the right the other).</summary>
        private void SetBackDoors(float left, float right)
        {
            _backLeft = left;
            _backRight = right;
            _backOpen = Mathf.Min(left, right);
            if (backDoorLeft != null) backDoorLeft.localRotation = Quaternion.Euler(0f, backDoorSwing * left, 0f);
            if (backDoorRight != null) backDoorRight.localRotation = Quaternion.Euler(0f, -backDoorSwing * right, 0f);
        }

        private void SetBackDoors(float open) => SetBackDoors(open, open);

        private float _backLeft, _backRight;

        /// <summary>Swings one back door to <paramref name="to"/> (0 shut, 1 open), after a delay; slams faster as it shuts.</summary>
        private IEnumerator SwingBackDoor(bool left, float to, float seconds, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            float from = left ? _backLeft : _backRight;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                // opening: quick off the latch, slowing as it swings wide; shutting: speeding up into the slam
                float e = to > from ? 1f - (1f - k) * (1f - k) * (1f - k) : k * k;
                float v = Mathf.Lerp(from, to, e);
                if (left) SetBackDoors(v, _backRight); else SetBackDoors(_backLeft, v);
                yield return null;
            }
            if (left) SetBackDoors(to, _backRight); else SetBackDoors(_backLeft, to);
        }

        /// <summary>The shop's open: after the drop-off, until everyone's walked off (every game).</summary>
        public bool ShopOpen => phase == Phase.Shop && !_leaving && _backOpen > 0.9f && !_slamming;

        /// <summary>The middle of the back doorway (world), where the shop is.</summary>
        public Vector3 ShopPoint => transform.TransformPoint(new Vector3(0f, 1.2f, -2.75f));

        /// <summary>Puts the sliding door at <paramref name="open"/> (0 shut, 1 open).</summary>
        private void SetDoor(float open)
        {
            _doorOpen = open;
            if (slidingDoor == null) return;
            // out a little first, then back along the side
            float outward = Mathf.Clamp01(open * 4f) * 0.08f;
            slidingDoor.localPosition = _doorShut + new Vector3(outward, 0f, -doorTravel * open);
        }

        /// <summary>
        /// The engine idles (a loop). With <paramref name="withStart"/> it's turned over first (the starter, then it catches);
        /// <paramref name="farReaching"/> makes the start carry across most of the map (the van arriving at the exit).
        /// </summary>
        private void StartEngine(bool withStart = false, bool farReaching = false)
        {
            if (withStart)
            {
                AudioSource start = DonkaPhiPisa.Sound.SoundBank.Play("Van/VanStart", HornPoint(), 1f,
                    farReaching ? 15f : 3f, farReaching ? 400f : 60f);
                if (start != null)
                {
                    StartCoroutine(IdleAfter(2.9f)); // the idle takes over as the start settles
                    return;
                }
            }
            if (_engine != null)
            {
                _engine.volume = 0.55f;
                if (!_engine.isPlaying) _engine.Play();
                return;
            }
            AudioClip idle = DonkaPhiPisa.Sound.SoundBank.Get("Van/VanIdle");
            if (_engineClip == null) _engineClip = idle != null ? idle : MakeEngine(); // == null, not ??=: Unity objects destroyed since (a new game) must be remade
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

        /// <summary>Seats the local player at the drop-off, runs the server's phases, and once the van's waiting at the exit,
        /// counts who's inside: when every living player is, it leaves.</summary>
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

        /// <summary>
        /// Safe zone: is this point at the exit van (inside it, or within <see cref="safeRadius"/> of it) after it has
        /// arrived? The NPCs leave players there alone (PlayerHazing.NPCTargets).
        /// </summary>
        public static bool InSafeZone(Vector3 world)
        {
            foreach (PledgeVan van in Vans)
            {
                if (van == null || van.fromCamp || van.phase != Phase.AtExit || !van.arrived) continue; // the forest maps' exit van only
                if (van.InZone(world + Vector3.up * 0.9f)) return true;
                Vector3 d = world - van.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude <= van.safeRadius * van.safeRadius) return true;
            }
            return false;
        }

        /// <summary>Whether a point is inside the van, behind the sliding door (where the team and the haul have to be).</summary>
        public bool InZone(Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world) - zoneCentre;
            return Mathf.Abs(local.x) <= zoneSize.x * 0.5f && Mathf.Abs(local.y) <= zoneSize.y * 0.5f && Mathf.Abs(local.z) <= zoneSize.z * 0.5f;
        }

        /// <summary>Server: everyone's in. Hands in their junk and rep (not from the Camp), shuts the door and fades out on every game,
        /// then the van ride (or straight to the next map, or the end of the demo).</summary>
        [Server]
        private IEnumerator ServerLeave()
        {
            if (fromCamp)
            {
                // leaving the Camp: no rep count (nothing's earned resting), straight on to the next forest
                RpcLeave();
                yield return new WaitForSeconds(fadeTime + holdBlack);
                DonkaPhiPisa.Junk.MapCarryOver.ServerLeavingMap(); // what's bought at camp, and everyone's health, come along
                NetworkManager.singleton.ServerChangeScene(nextScene);
                yield break;
            }
            // junk still in pockets is handed over as the doors shut, and everyone who made it counts
            DonkaPhiPisa.Junk.VanShop.ServerHandInEveryone(this);
            DonkaPhiPisa.Junk.TeamRep.ServerEarn(_needed == 1 ? "1 pledge made it" : $"{_needed} pledges made it",
                _needed * DonkaPhiPisa.Junk.JunkCatalog.AliveRep);
            RpcLeave();
            yield return new WaitForSeconds(fadeTime + holdBlack);
            // so the Camp's exit sends the team to the other forest next
            DonkaPhiPisa.Levels.LevelExitZone.NoteLeft(gameObject.scene.name);
            // a few seconds in the dark van: the night's rep ticks up, then the next map
            if (!DonkaPhiPisa.Junk.VanRide.ServerBegin(nextScene))
            {
                if (DonkaPhiPisa.Levels.RunEnding.ServerLeftMap()) { } // the second forest: the run's won
                else if (DonkaPhiPisa.Levels.DemoRun.EndsHere) DonkaPhiPisa.Levels.DemoRun.ServerFinish(); // no ride: end the demo straight away
                else NetworkManager.singleton.ServerChangeScene(nextScene);
            }
        }

        [ClientRpc]
        private void RpcLeave()
        {
            StartCoroutine(SlamShut());
            ScreenFader.FadeOut(fadeTime, fadeInOnNextScene: true);
        }

        /// <summary>Everyone's in: the sliding door's shut, it locks, and the engine revs as it pulls away.</summary>
        private IEnumerator SlamShut()
        {
            _slamming = true;
            SetBackDoors(0f);
            yield return CloseSlidingDoor();
            Sfx("VanLock", DoorPoint(), 0.8f);
            if (_engine != null) _engine.pitch = 1.35f; // revs as it pulls away
        }

        // ---------------- HUD ----------------

        /// <summary>The shop timer, and "Waiting for teammates" for a player who's in the van while others aren't yet.</summary>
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
            if (phase != Phase.Shop || staysParked || PauseMenu.IsOpen || VanWakeUp.Asleep || DonkaPhiPisa.Junk.VanRide.IsOpen) return;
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
            Gizmos.color = new Color(0.3f, 1f, 0.45f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, safeRadius); // the safe zone once it's at the exit
        }

        // ---------------- sound (made in code: no sound files) ----------------

        private Vector3 HornPoint() => transform.TransformPoint(new Vector3(0f, 1f, 2.7f));
        private Vector3 DoorPoint() => transform.TransformPoint(new Vector3(1.05f, 1.2f, -0.6f));
        private Vector3 BackPoint() => transform.TransformPoint(new Vector3(0f, 1.3f, -2.95f));

        private static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        /// <summary>Plays a made-in-code sound once at a spot (making and caching the clip under <paramref name="key"/> the first
        /// time).</summary>
        private void PlayAt(System.Func<AudioClip> make, Vector3 at, float volume, float maxDistance, string key, float minDistance = 5f)
        {
            if (!Cache.TryGetValue(key, out AudioClip clip) || clip == null) { clip = make(); Cache[key] = clip; }
            var go = new GameObject(key);
            go.transform.position = at;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = volume;
            src.Play();
            Destroy(go, clip.length + 0.1f);
        }

        /// <summary>
        /// One honk that every player hears loud and clear wherever they are, coming from the van's direction (issue #276),
        /// so it works as a "the van's over here" signal. Close up it's just played at the horn; further away it's played a
        /// short way from your ears in the van's direction, a little quieter the further off you are.
        /// </summary>
        private void PlayHorn(bool longOne)
        {
            Vector3 horn = HornPoint();
            string key = longOne ? "HornLong" : "Horn";
            AudioListener ears = Ears();
            if (ears == null) { PlayAt(() => Horn(longOne), horn, 1f, 400f, key); return; }

            Vector3 me = ears.transform.position;
            Vector3 toVan = horn - me;
            float far = toVan.magnitude;
            if (far < 12f) { PlayAt(() => Horn(longOne), horn, 1f, 60f, key, 10f); return; }
            float volume = Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(12f, 300f, far));
            PlayAt(() => Horn(longOne), me + toVan / far * 8f, volume, 60f, key, 10f); // within minDistance: full volume
        }

        /// <summary>The ears the local player is hearing through right now (their head, or the spectator camera).</summary>
        private static AudioListener Ears()
        {
            foreach (AudioListener l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled) return l;
            return null;
        }

        /// <summary>The recorded honk (Resources/Sounds/Van/VanHorn, VanHornLong for the last one), or a made-up one.</summary>
        private static AudioClip Horn(bool longOne)
        {
            AudioClip recorded = DonkaPhiPisa.Sound.SoundBank.Get(longOne ? "Van/VanHornLong" : "Van/VanHorn");
            return recorded != null ? recorded : MakeHorn(longOne ? 1.1f : 0.35f);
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
