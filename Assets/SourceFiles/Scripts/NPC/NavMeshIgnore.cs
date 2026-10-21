using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Colliders under this object are left out of the runtime NavMesh, so NPCs walk straight through them.
    /// For things that block players but not the frat brother (tutorial gates, doors that open later).
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/NavMesh Ignore")]
    public class NavMeshIgnore : MonoBehaviour { }
}
