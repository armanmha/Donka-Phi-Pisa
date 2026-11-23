using UnityEngine;
using DonkaPhiPisa.Networking;
using Mirror;

public class PlayerEmotes : NetworkBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private int emoteCount = 6;
    [SerializeField] private float blendTime = 0.15f;
    [SerializeField] private float cooldown = 0.5f;

    private double _lastEmoteTime;


    private void RpcPlayEmote(int index)
    {
        if (animator == null)
        {
            return;
        }
        string state = "Emote_" + index;
        if (!animator.HasState(0, Animator.StringToHash(state)))
        {
            return;
        }
        animator.CrossFadeInFixedTime(state, blendTime);
    }

    private void CmdEmote(int index)
    {
        if (index < 0 || index >= emoteCount)
        {
            return;
        }
        if (NetworkTime.time - _lastEmoteTime < cooldown)
        {
            return;
        }
        _lastEmoteTime = NetworkTime.time;

        RpcPlayEmote(index);

    }
    private void OnWheelSelected(int index, string name)
    {
        CmdEmote(index);
    }
    public override void OnStartLocalPlayer()
    {
        EmoteWheel.EmoteSelected += OnWheelSelected;

    }

    private void OnDestroy()
    {
        EmoteWheel.EmoteSelected -= OnWheelSelected;
    }

}
