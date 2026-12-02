using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Server only: a Pledge Rope that was thrown (hold G). Added to the flying coil by PlayerInventory.CmdThrowSelected.
    ///
    /// The rope pays out from the thrower's hand to the coil as it flies (a PledgeRope from the thrower to the coil,
    /// so it drapes over and wraps round whatever it crosses). Once the coil comes to rest, it either:
    ///   - CATCHES: it landed on top of something high enough (a ledge, a wall top, a roof), or the rope went over
    ///     something high (a beam, a branch) with the coil hanging down the other side. The rope is then fixed at the top
    ///     and hangs (and swings) from the edge it goes over, for anyone to climb (PledgeRope.ServerLatch). Loud thunk.
    ///   - MISSES: anything else. It's reeled back into the thrower's inventory.
    /// The rope's length is also how far it can go: past it, the line yanks the coil back.
    /// </summary>
    [AddComponentMenu("")] // added at runtime
    public class PledgeRopeThrow : MonoBehaviour
    {
        /// <summary>How much rope there is to throw (m). Also the furthest it reaches.</summary>
        public static float ThrowLength = 10f;
        /// <summary>It only catches somewhere at least this high above the thrower's feet (m): a rope thrown onto the floor isn't a climb.</summary>
        public static float MinCatchHeight = 1.2f;

        private PledgeRope _rope;
        private Rigidbody _body;
        private NetworkIdentity _thrower;
        private float _thrownAt, _stillFor;
        private Vector3 _restNormal;   // the last surface it touched (pointing up = resting on top of something)
        private bool _touched;
        private bool _done;

        /// <summary>Server: <paramref name="coil"/> (a thrown Pledge Rope) just left <paramref name="thrower"/>'s hand.</summary>
        public static void ServerOnThrown(GameObject coil, GameObject thrower)
        {
            NetworkIdentity who = thrower != null ? thrower.GetComponentInParent<NetworkIdentity>() : null;
            NetworkIdentity coilId = coil != null ? coil.GetComponent<NetworkIdentity>() : null;
            GameObject prefab = Resources.Load<GameObject>(PledgeRope.LinkResource);
            if (who == null || coilId == null || prefab == null) return;

            // the line from the hand to the coil
            GameObject go = Instantiate(prefab);
            PledgeRope rope = go.GetComponent<PledgeRope>();
            rope.endA = who;
            rope.endB = coilId;
            rope.endBWasSet = true;
            rope.anchor = new Vector3(0f, 0.04f, 0f); // the middle of the coil
            rope.thrown = true;
            rope.length = ThrowLength;
            NetworkServer.Spawn(go);

            PledgeRopeThrow tracker = coil.AddComponent<PledgeRopeThrow>();
            tracker._rope = rope;
            tracker._thrower = who;
            tracker._body = coil.GetComponent<Rigidbody>();
            tracker._thrownAt = Time.time;
        }

        private void OnCollisionEnter(Collision collision) => Touch(collision);
        private void OnCollisionStay(Collision collision) => Touch(collision);

        private void Touch(Collision collision)
        {
            if (_thrower != null && collision.transform.IsChildOf(_thrower.transform)) return;
            _touched = true;
            _restNormal = collision.GetContact(0).normal;
        }

        /// <summary>
        /// Server: waits for the coil to come to rest (or 6 s), then decides once: caught on top of something high, caught
        /// over a high beam with the coil hanging down, or a miss.
        /// </summary>
        private void FixedUpdate()
        {
            if (_done || !NetworkServer.active) return;
            if (_rope == null) { Destroy(this); return; } // the line broke (thrower left): it's just a coil on the ground now

            float speed = _body != null ? _body.linearVelocity.magnitude : 0f;
            _stillFor = _touched && speed < 0.3f ? _stillFor + Time.fixedDeltaTime : 0f;
            if (_stillFor < 0.35f && Time.time - _thrownAt < 6f) return;

            _done = true;
            Vector3 feet = _thrower != null ? Feet(_thrower) : transform.position;
            Vector3 coil = _body != null ? _body.worldCenterOfMass : transform.position;

            // caught on top of something high: a ledge, a wall top, a roof
            if (_restNormal.y > 0.7f && coil.y - feet.y >= MinCatchHeight) { Catch(coil, feet, false); return; }

            // went over something high (a beam, a branch) and hangs down the other side: it catches on that
            int highest = -1;
            for (int i = 0; i < _rope.View.Count; i++)
                if (highest < 0 || _rope.BendAt(i).y > _rope.BendAt(highest).y) highest = i;
            if (highest >= 0)
            {
                Vector3 top = _rope.BendAt(highest);
                if (top.y - feet.y >= MinCatchHeight && coil.y < top.y - 0.4f) { Catch(top, feet, true); return; }
            }

            Miss();
        }

        private void Catch(Vector3 top, Vector3 feet, bool overBeam)
        {
            _rope.ServerLatch(top, feet + Vector3.up * 0.05f, overBeam);
            NoiseEvents.ServerMake(top, 14f, _thrower != null ? _thrower.gameObject : null); // the thunk carries
            Message("The rope caught! Press E on it to climb.");
            NetworkServer.Destroy(gameObject); // the coil is now the hanging rope
        }

        /// <summary>
        /// Didn't catch: removes the line and puts the rope back in the thrower's inventory; if it won't fit, the coil stays as a pickup.
        /// </summary>
        private void Miss()
        {
            // reel it back in
            NetworkServer.Destroy(_rope.gameObject);
            ItemData item = ItemDatabase.Get(PledgeRope.ItemId);
            PlayerInventory inventory = _thrower != null ? _thrower.GetComponentInChildren<PlayerInventory>() : null;
            if (item != null && inventory != null && inventory.TryAdd(item, 1) == 0)
            {
                inventory.TargetShowMessage("Missed. You reel the rope back in.");
                NetworkServer.Destroy(gameObject);
                return;
            }
            Destroy(this); // nowhere to put it: it stays where it fell, as a normal pickup
        }

        private void Message(string text)
        {
            PlayerInventory inventory = _thrower != null ? _thrower.GetComponentInChildren<PlayerInventory>() : null;
            if (inventory != null) inventory.TargetShowMessage(text);
        }

        private static Vector3 Feet(NetworkIdentity player)
        {
            var fpc = player.GetComponentInChildren<StarterAssets.FirstPersonController>(true);
            return fpc != null ? fpc.transform.position : player.transform.position;
        }
    }
}
