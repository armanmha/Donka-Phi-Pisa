using UnityEngine;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// One of a map's possible exits (3-4 near the edge; Tools > Donka Phi Pisa > Levels > Suggest Exit Points For
    /// Open Scene picks good spots). Each match the host picks one and the brothers' Pledge Van waits there, dark,
    /// until the night's work is done. The van parks along this object's forward (blue arrow), with its sliding door
    /// on the right (green box: where the team gathers to leave).
    /// </summary>
    public class ExitPoint : MonoBehaviour
    {
        [Tooltip("The scene loaded when the team leaves from here. Must be in File > Build Profiles' scene list.")]
        public string nextScene = "Camp";

        private void OnDrawGizmos()
        {
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            Gizmos.color = new Color(0.85f, 0.82f, 0.7f, 0.8f);
            Gizmos.DrawWireCube(new Vector3(0f, 1.27f, -0.12f), new Vector3(2.05f, 1.7f, 5.7f)); // the van
            Gizmos.color = new Color(0.3f, 1f, 0.45f, 0.6f);
            Gizmos.DrawWireCube(new Vector3(2f, 1f, -0.6f), new Vector3(2f, 2f, 2.4f));        // where to stand to leave
            Gizmos.color = new Color(0.3f, 0.6f, 1f);
            Gizmos.DrawLine(new Vector3(0f, 0.3f, 2.6f), new Vector3(0f, 0.3f, 4.5f));
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
