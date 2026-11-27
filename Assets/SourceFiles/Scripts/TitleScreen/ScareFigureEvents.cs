using UnityEngine;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The shared walk and run animations call OnFootstep (the player uses it for footstep sounds). The title screen's
    /// scare figure doesn't make footstep sounds, but without something to receive the call Unity logs an error every
    /// step. TitleScareLoop adds this to the figure so the calls land somewhere and do nothing.
    /// </summary>
    [AddComponentMenu("")]
    public class ScareFigureEvents : MonoBehaviour
    {
        public void OnFootstep(AnimationEvent animationEvent) { }
    }
}
