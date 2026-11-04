using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Objectives
{
    /// <summary>
    /// Marks where an objective is in this scene (the keg's drop-off, the bonfire pit...), so the HUD can show the
    /// distance to it. Needed because objectives in an ObjectivePool asset can't point at scene objects.
    /// Put it on the object and set Objective Id to the objective's id.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Objective Target")]
    public class ObjectiveTarget : MonoBehaviour
    {
        [Tooltip("The id of the objective this marks, e.g. \"keg\".")]
        public string objectiveId;

        private static readonly List<ObjectiveTarget> All = new List<ObjectiveTarget>();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public static Transform Find(string id)
        {
            foreach (ObjectiveTarget t in All)
                if (t != null && t.objectiveId == id) return t.transform;
            return null;
        }
    }
}
