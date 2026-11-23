using UnityEngine;

namespace DonkaPhiPisa.Objectives
{
    /// <summary>
    /// A list of objectives a level can pick from at random (e.g. "Forest Objectives"). Make one with
    /// Assets > Create > Donka Phi Pisa > Objective Pool, then point a level's ObjectiveTracker at it with
    /// Selection = Random From Pool. Add a new objective to the game by adding it here (and having some gameplay
    /// call ObjectiveTracker.ServerReport with its Complete On key).
    /// </summary>
    [CreateAssetMenu(menuName = "Donka Phi Pisa/Objective Pool", fileName = "New Objective Pool")]
    public class ObjectivePool : ScriptableObject
    {
        [Tooltip("Every objective this pool can hand out. Ids must be unique. Mark side objectives as Optional.")]
        public ObjectiveDefinition[] objectives = new ObjectiveDefinition[0];
    }
}
