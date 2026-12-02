using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DonkaPhiPisa.Characters;
using DonkaPhiPisa.Networking;
using Mirror;

/// <summary>
/// Plays the emote picked on the emote wheel, for everyone to see, on whichever model the player is wearing.
///
/// Emotes play on the model's own Animator, separate from the player's main Animator (on "Robot") that does
/// idle / walk / run. <see cref="animator"/> is the one set up with the emotes (on the suit model); its emote list
/// is handed to whichever model is active, so every model can emote (the clips are humanoid, so they fit any of the
/// Mixamo bodies).
///
/// Two Animators can't drive the same skeleton at once: they fight, and the emote one's empty default pose drags
/// the body half into the floor. So model Animators stay off, and for the length of an emote the two swap: the
/// main one pauses, the emote plays, then the main one takes back over (early, if the player starts moving),
/// easing between the poses so it doesn't snap.
/// </summary>
public class PlayerEmotes : NetworkBehaviour
{
    [Tooltip("An Animator set up with the emotes (Emote_0, Emote_1...). Its emote list is used for every model.")]
    [SerializeField] private Animator animator;
    [SerializeField] private int emoteCount = 6;
    [SerializeField] private float cooldown = 0.5f;
    [Tooltip("Longest an emote holds the body, in seconds (some emote clips loop).")]
    [SerializeField] private float maxEmoteLength = 8f;
    [Tooltip("Seconds to ease the body into an emote and back out to idle (the two Animators can't crossfade each other).")]
    [SerializeField] private float poseBlendTime = 0.3f;

    private double _lastEmoteTime;
    private PlayerModelSelector _selector;
    private Animator _main;
    private RuntimeAnimatorController _emotes;
    private Animator _active; // the model Animator playing the current emote
    private Coroutine _playing;
    private Transform _body; // "Robot": the part that actually walks around (this object, the prefab's root, stays at spawn)

    /// <summary>The walking body (where the player really is), found once.</summary>
    private Transform Body
    {
        get
        {
            if (_body == null)
            {
                StarterAssets.FirstPersonController fpc = GetComponentInChildren<StarterAssets.FirstPersonController>(true);
                _body = fpc != null ? fpc.transform : transform;
            }
            return _body;
        }
    }

    // easing between the two Animators: a snapshot of the skeleton taken at the swap, faded out over poseBlendTime
    private Animator _bonesOf;
    private Transform[] _bones;
    private Vector3[] _fromPosition;
    private Quaternion[] _fromRotation;
    private float _blendStart = -1f;

    private void Awake()
    {
        // the player's main Animator (idle / walk / run), on the object that picks the model
        _selector = GetComponentInChildren<PlayerModelSelector>(true);
        _main = _selector != null ? _selector.GetComponent<Animator>() : null;
        _emotes = animator != null ? animator.runtimeAnimatorController : null;

        // every model's own Animator stays off until an emote plays, so none fights the main one for the skeleton
        if (_selector != null && _selector.models != null)
            foreach (GameObject model in _selector.models)
                if (model != null && model.TryGetComponent(out Animator own) && own != _main) own.enabled = false;
        if (animator != null && animator != _main) animator.enabled = false;
    }

    /// <summary>The Animator on the model this player is wearing, given the emotes. Null if it can't emote.</summary>
    private Animator EmoteAnimator()
    {
        GameObject model = _selector != null ? _selector.CurrentModel : null;
        Animator target = model != null ? model.GetComponent<Animator>() : animator;
        if (target == null || target == _main || _emotes == null || !target.gameObject.activeInHierarchy) return null;

        if (target.runtimeAnimatorController != _emotes) target.runtimeAnimatorController = _emotes;
        if (target.avatar == null && _selector != null && _selector.avatars != null &&
            _selector.modelIndex >= 0 && _selector.modelIndex < _selector.avatars.Length)
            target.avatar = _selector.avatars[_selector.modelIndex];
        return target;
    }

    /// <summary>Every game: says the emote's voice line and plays emote <paramref name="index"/> on this player's model,
    /// cutting off any emote already playing. Logs why if the model can't emote.</summary>
    [ClientRpc]
    private void RpcPlayEmote(int index)
    {
        SayEmote(index);
        Animator target = EmoteAnimator();
        if (target == null)
        {
            GameObject model = _selector != null ? _selector.CurrentModel : null;
            Debug.LogWarning($"[Emote] {(model != null ? model.name : "this player")} can't emote: " +
                             (model == null ? "no model chosen" : model.GetComponent<Animator>() == null ? "its model has no Animator"
                                 : _emotes == null ? "no emote list (PlayerEmotes' Animator has no controller)" : "its model is switched off"));
            return;
        }
        string state = "Emote_" + index;
        // (not asking HasState here: a model Animator that has never been switched on answers "no" until it has
        // run once, so PlayEmote checks a frame in instead)

        if (_playing != null)
        {
            StopCoroutine(_playing);
            StopEmote();
        }
        _playing = StartCoroutine(PlayEmote(target, state));
    }

    // the emote wheel's names, in its order (EmoteWheel.emotes): each has its recordings in Resources/Sounds/Voice/Emotes/<name>
    private static readonly string[] EmoteVoices = { "Wave", "Laugh", "Cheer", "Dance", "Sigh", "Scared" };

    /// <summary>
    /// Every game: the emote's voice line from this player's head (unless the listener muted them in the Tab list).
    /// Said by the walking body, not this root object, which stays where the player spawned (issue #280: the line used
    /// to play back at the spawn, so only players standing there heard it).
    /// </summary>
    private void SayEmote(int index)
    {
        try
        {
            if (index < 0 || index >= EmoteVoices.Length) return;
            if (DonkaPhiPisa.Voice.VoiceMutes.IsMuted(netIdentity)) return;
            DonkaPhiPisa.Sound.VoiceLines.On(Body.gameObject)?.Say("Voice/Emotes/" + EmoteVoices[index], priority: 1);
        }
        catch (System.Exception e) { Debug.LogException(e); } // never let a sound break the RPC (Mirror would drop the connection)
    }

    /// <summary>Hands the skeleton to the model's Animator and plays the emote until it ends, hits the time limit or the player moves,
    /// then gives it back to the main Animator.</summary>
    private IEnumerator PlayEmote(Animator target, string state)
    {
        // hand the skeleton to the model's Animator, easing in from wherever the body is now
        BeginPoseBlend(target);
        if (_main != null) _main.enabled = false;
        _active = target;
        target.enabled = true;
        // Set it up right now rather than on its next update: an Animator that was off starts up into its default
        // state on that update and drops a Play() asked for before it, and one that has never run (or whose model
        // was moved) isn't hooked up to the skeleton yet.
        target.Rebind();
        target.Update(0f);
        target.Play(state, 0, 0f); // straight in: blending would start from the emote Animator's empty pose
        target.Update(0f);

        if (!target.GetCurrentAnimatorStateInfo(0).IsName(state))
        {
            // the model's Animator didn't take the emote: hand straight back (the pose blend hides the one frame)
            Debug.LogWarning($"[Emote] {target.name} couldn't play {state} (controller: " +
                             $"{(target.runtimeAnimatorController != null ? target.runtimeAnimatorController.name : "none")}, " +
                             $"avatar: {(target.avatar != null ? target.avatar.name : "none")}, human: {target.isHuman}).");
            StopEmote();
            yield break;
        }

        Vector3 start = Body.position;
        for (float t = 0f; t < maxEmoteLength; t += Time.deltaTime)
        {
            // hand back the moment the emote finishes or starts leaving: the emote controller's states lead back
            // into its empty "Idle", whose pose sinks the body, and that must never show
            AnimatorStateInfo info = target.GetCurrentAnimatorStateInfo(0);
            if (target.IsInTransition(0) || !info.IsName(state) || (!info.loop && info.normalizedTime >= 1f)) break;

            // walking away cancels the emote
            Vector3 moved = Body.position - start;
            moved.y = 0f;
            if (moved.sqrMagnitude > 0.05f * 0.05f) break;
            yield return null;
        }

        StopEmote();
    }

    /// <summary>Gives the skeleton back to the main Animator, easing out of the emote's last pose.</summary>
    private void StopEmote()
    {
        if (_active != null)
        {
            BeginPoseBlend(_active);
            _active.enabled = false;
            _active = null;
        }
        if (_main != null) _main.enabled = true;
        _playing = null;
    }

    /// <summary>Remembers the skeleton's current pose; LateUpdate fades from it to whatever is animating now.</summary>
    private void BeginPoseBlend(Animator body)
    {
        if (body == null || poseBlendTime <= 0f) return;
        if (_bonesOf != body)
        {
            // the skin's bones only (not things attached to them, like a held flashlight)
            var bones = new HashSet<Transform>();
            foreach (SkinnedMeshRenderer skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (Transform bone in skin.bones)
                    if (bone != null) bones.Add(bone);
            _bones = new Transform[bones.Count];
            bones.CopyTo(_bones);
            _fromPosition = new Vector3[_bones.Length];
            _fromRotation = new Quaternion[_bones.Length];
            _bonesOf = body;
        }
        for (int i = 0; i < _bones.Length; i++)
        {
            _fromPosition[i] = _bones[i].localPosition;
            _fromRotation[i] = _bones[i].localRotation;
        }
        _blendStart = Time.time;
    }

    private void LateUpdate()
    {
        // after this frame's animation: mix the remembered pose back in, less and less
        if (_blendStart < 0f || _bones == null) return;
        float w = (Time.time - _blendStart) / poseBlendTime;
        if (w >= 1f)
        {
            _blendStart = -1f;
            return;
        }
        w = w * w * (3f - 2f * w); // ease in and out
        for (int i = 0; i < _bones.Length; i++)
        {
            Transform bone = _bones[i];
            if (bone == null) continue;
            bone.localRotation = Quaternion.Slerp(_fromRotation[i], bone.localRotation, w);
            bone.localPosition = Vector3.Lerp(_fromPosition[i], bone.localPosition, w);
        }
    }

    private void OnDisable()
    {
        if (_playing != null) StopCoroutine(_playing);
        StopEmote();
    }

    /// <summary>Server: a player picked an emote on the wheel; plays it for everyone if it's a real emote and the cooldown is up.</summary>
    [Command]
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
        // not while riding a donkey or climbing a rope: the body is posed by those, and an emote would fight them
        StarterAssets.FirstPersonController fpc = GetComponentInChildren<StarterAssets.FirstPersonController>();
        if (fpc != null && fpc.IsRiding) return;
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
