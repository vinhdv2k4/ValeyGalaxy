using System.Collections;
using UnityEngine;

public enum FarmerAnimationAction
{
    Grab, CarryWalk, CarryRun, Tool, ToolChoose, SeedThrow,
    Eat, Sick, SwordSwipe, Punch, Harvest, Shear, Milk,
    Tired, Tired2, PassOutTired, Drink, Fishing, FishingDone,
    Pan, ShowHoldingEdible, Cheer, Watering, ReceiveReward,
    // Appended: assets store these as numbers.
    Slingshot,
    // Not an Animator clip: the Horse Flute, replayed by HorseRider for other farmers.
    HorseFlute
}

[RequireComponent(typeof(Animator))]
public sealed class PlayerAnimationController : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private CharacterMotor motor;

    private Coroutine returnRoutine;
    private float actionStartedAt;
    private float actionDuration;
    private float? heldPoseProgress;
    // How long the last frame stays after the clip ends (ReturnToIdleAfter).
    private float holdAfterClip;
    private int carryStateHash;
    private bool carryIdle;

    public FarmerAnimationAction? ActiveAction { get; private set; }
    /// <summary>
    /// Counts one-shot actions like Farmer.fireToolEvent / beginUsingToolEvent: world presence
    /// sends the counter, and other clients replay the action once whenever it changes.
    /// </summary>
    public int ActionSequence { get; private set; }
    public FarmerAnimationAction LastAction { get; private set; }
    public Vector2 LastActionFacing { get; private set; } = Vector2.down;
    /// <summary>The item the last action used (the food eaten), replayed with it by other clients.</summary>
    public string LastActionItemId { get; private set; }
    /// <summary>Seconds since the current action started, and how long it lasts.</summary>
    public float ActionElapsed => Time.time - actionStartedAt;
    /// <summary>When the current action returns to idle (a held pose waits to be stopped).</summary>
    public float ActionEndsAt => heldPoseProgress.HasValue ? float.PositiveInfinity : actionStartedAt + actionDuration + chargePause + holdAfterClip;
    /// <summary>
    /// FarmerSprite 160/168/176/184: a charged swing holds its fourth frame (69, 51 or 63) 30 ms longer
    /// per Farmer.toolPower level. The clip is fixed, so the Animator stops for that long when the
    /// frame starts (230 ms into the swing facing down, 180 ms otherwise).
    /// </summary>
    public float ChargePauseSeconds => chargePause;
    private float chargePause, chargePauseAt;
    // Clip time: wall time since the start without the charge pause.
    private float ClipElapsed
    {
        get
        {
            float elapsed = Time.time - actionStartedAt;
            if (chargePause <= 0f || elapsed < chargePauseAt) return elapsed;
            return elapsed < chargePauseAt + chargePause ? chargePauseAt : elapsed - chargePause;
        }
    }
    /// <summary>True while a single frame is held (a charging tool, a dagger stab, a sword's block).</summary>
    public bool IsHoldingPose => heldPoseProgress.HasValue;
    public float ActionProgress => heldPoseProgress ?? (actionDuration <= 0f ? 0f : Mathf.Clamp01(ClipElapsed / actionDuration));

    private void Update()
    {
        if (chargePause <= 0f || heldPoseProgress.HasValue || ActiveAction != FarmerAnimationAction.Tool) return;
        float elapsed = Time.time - actionStartedAt;
        animator.speed = elapsed >= chargePauseAt && elapsed < chargePauseAt + chargePause ? 0f : 1f / slowdown;
    }

    // FarmerSprite.animateOnce: with Stamina <= 0 while using a tool every frame lasts twice as long.
    private float slowdown = 1f;
    private NetworkCharacterStats stats;

    private float SlowdownFor(FarmerAnimationAction action)
    {
        if (action is not (FarmerAnimationAction.Tool or FarmerAnimationAction.Watering)) return 1f;
        stats ??= GetComponent<NetworkCharacterStats>();
        return stats != null && stats.ExactStamina <= 0f ? 2f : 1f;
    }

    private void Awake()
    {
        animator = animator == null ? GetComponent<Animator>() : animator;
        motor = motor == null ? GetComponent<CharacterMotor>() : motor;
    }

    /// <summary>
    /// Counts an action for other clients to replay, without playing it here: a sequence such as
    /// eating plays its own steps locally (each with <c>broadcast: false</c>) and is sent as one.
    /// </summary>
    public void Broadcast(FarmerAnimationAction action, string itemId)
    {
        ActionSequence++;
        LastAction = action;
        LastActionItemId = itemId;
        LastActionFacing = motor == null ? Vector2.down : motor.Facing;
    }

    public float Play(FarmerAnimationAction action, bool broadcast = true)
    {
        string state = action.ToString();
        if (IsDirectional(action)) state += "_" + GetDirection();
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash))
        {
            Debug.LogWarning("Missing player animation state: " + state, this);
            return 0f;
        }

        if (returnRoutine != null) StopCoroutine(returnRoutine);
        heldPoseProgress = null;
        slowdown = SlowdownFor(action);
        animator.speed = 1f / slowdown;
        animator.Play(hash, 0, 0f);

        float duration = 0f;
        foreach (var clip in animator.runtimeAnimatorController.animationClips)
            if (clip.name == "Farmer_" + state) { duration = clip.length * slowdown; break; }
        ActiveAction = action;
        carryStateHash = action == FarmerAnimationAction.CarryWalk || action == FarmerAnimationAction.CarryRun ? hash : 0;
        carryIdle = false;
        actionStartedAt = Time.time;
        actionDuration = duration;
        holdAfterClip = 0f;
        chargePause = action == FarmerAnimationAction.Tool && ToolPower > 0 && duration > 0f ? ToolPower * 0.03f * slowdown : 0f;
        chargePauseAt = (GetDirection() == "Down" ? 0.23f : 0.18f) * slowdown;
        duration += chargePause;
        // Carrying is locomotion, not an action others must replay.
        if (carryStateHash == 0 && broadcast)
        {
            ActionSequence++;
            LastAction = action;
            LastActionItemId = null;
            LastActionFacing = motor == null ? Vector2.down : motor.Facing;
        }
        if (action != FarmerAnimationAction.CarryWalk && action != FarmerAnimationAction.CarryRun && action != FarmerAnimationAction.ShowHoldingEdible && action != FarmerAnimationAction.Fishing)
            returnRoutine = StartCoroutine(ReturnToIdle(duration));
        return duration;
    }

    public void UpdateCarryLocomotion(Vector2 movement, bool carrying)
    {
        bool isPlayingCarry = ActiveAction == FarmerAnimationAction.CarryWalk
            || ActiveAction == FarmerAnimationAction.CarryRun;
        if (ActiveAction.HasValue && !isPlayingCarry) return;

        if (!carrying)
        {
            if (isPlayingCarry) StopAction();
            return;
        }

        if (movement.sqrMagnitude <= 0.01f)
        {
            // The original farmer holds the first carry-run frame while standing still.
            int idleHash = Animator.StringToHash("CarryRun_" + GetDirection());
            if (carryIdle && carryStateHash == idleHash) return;
            Play(FarmerAnimationAction.CarryRun);
            animator.Update(0f);
            animator.speed = 0f;
            carryIdle = true;
            return;
        }

        FarmerAnimationAction action = movement.sqrMagnitude > 0.8f
            ? FarmerAnimationAction.CarryRun : FarmerAnimationAction.CarryWalk;
        int stateHash = Animator.StringToHash(action + "_" + GetDirection());
        if (!carryIdle && ActiveAction == action && carryStateHash == stateHash) return;
        Play(action);
    }

    public void HoldFishingCast(bool waiting = false) =>
        HoldPose(FarmerAnimationAction.Fishing, "Fishing_" + GetDirection(), waiting ? 0.98f : 0f);

    // Falls back to the end of the cast until the FishingReel clips are generated.
    internal void HoldFishingReel()
    {
        string state = "FishingReel_" + GetDirection();
        if (animator != null && animator.HasState(0, Animator.StringToHash(state)))
            HoldPose(FarmerAnimationAction.Fishing, state, 0f);
        else HoldFishingCast(true);
    }

    internal void HoldFishingPull() =>
        HoldPose(FarmerAnimationAction.FishingDone, "FishingDone_" + GetDirection(), 0f);

    /// <summary>Farmer.toolPower while charging the Hoe or Watering Can (0 when not charging).</summary>
    public int ToolPower { get; set; }

    /// <summary>
    /// Holds the first frame of a use animation, as FarmerSprite pauses on it while a tool
    /// charges (Game1.toolHold); the swing plays from the start once the button is released.
    /// </summary>
    internal void HoldUseStart(FarmerAnimationAction action) =>
        HoldPose(action, IsDirectional(action) ? action + "_" + GetDirection() : action.ToString(), 0f);

    /// <summary>
    /// Holds the pose an action's clip shows <paramref name="seconds"/> into it, for swings built from
    /// single frames (the dagger's two stab frames are frames of the sword swipe).
    /// </summary>
    /// <summary>True when the Animator has the action's clip for the way the farmer faces.</summary>
    internal bool HasActionState(FarmerAnimationAction action)
    {
        string state = IsDirectional(action) ? action + "_" + GetDirection() : action.ToString();
        return animator != null && animator.HasState(0, Animator.StringToHash(state));
    }

    internal void HoldActionFrame(FarmerAnimationAction action, float seconds, float? poseProgress = null,
        bool primaryArm = false)
    {
        string state = IsDirectional(action) ? action + "_" + GetDirection() : action.ToString();
        float length = 0f;
        foreach (var clip in animator.runtimeAnimatorController.animationClips)
            if (clip.name == "Farmer_" + state) { length = clip.length; break; }
        HoldPose(action, state, length > 0f ? Mathf.Clamp01(seconds / length) : 0f);
        // The held item's pose may follow its own frames (a dagger's two stab frames).
        if (poseProgress.HasValue) heldPoseProgress = poseProgress.Value;
        heldPrimaryArm = primaryArm;
    }

    /// <summary>
    /// True while a held frame is drawn with the farmer's primary arm where its clip has the
    /// secondary one (FarmerSprite.AnimationFrame.secondaryArm false: a dagger stabbing sideways).
    /// </summary>
    public bool HoldsPrimaryArm => heldPoseProgress.HasValue && heldPrimaryArm;
    private bool heldPrimaryArm;

    /// <summary>
    /// Holds the playing action on its clip's last frame until <paramref name="seconds"/> from its
    /// start (a slow weapon's last swing frame); the clip's own progress is left as it is.
    /// </summary>
    internal void ReturnToIdleAfter(float seconds)
    {
        if (!ActiveAction.HasValue || heldPoseProgress.HasValue) return;
        if (returnRoutine != null) StopCoroutine(returnRoutine);
        float remaining = Mathf.Max(0.05f, actionStartedAt + seconds - Time.time);
        holdAfterClip = Mathf.Max(0f, seconds - actionDuration);
        returnRoutine = StartCoroutine(ReturnToIdle(remaining));
    }

    // Harvest_Down ends on farmer frame 57, used by Farmer.holdUpItemThenMessage.
    internal void HoldReward() => HoldPose(FarmerAnimationAction.ReceiveReward, "Harvest_Down", 1f);

    private void HoldPose(FarmerAnimationAction action, string state, float normalizedTime)
    {
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash)) return;
        if (returnRoutine != null) StopCoroutine(returnRoutine);
        returnRoutine = null;
        heldPrimaryArm = false;
        animator.speed = 1f;
        animator.Play(hash, 0, normalizedTime);
        animator.Update(0f);
        animator.speed = 0f;
        heldPoseProgress = normalizedTime;
        ActiveAction = action;
        actionStartedAt = Time.time;
        actionDuration = 0f;
        chargePause = 0f;
    }

    public void StopAction()
    {
        if (returnRoutine != null) StopCoroutine(returnRoutine);
        returnRoutine = null;
        heldPoseProgress = null;
        ActiveAction = null;
        chargePause = 0f;
        carryStateHash = 0;
        carryIdle = false;
        animator.speed = 1f;
        animator.Play("Idle", 0, 0f);
    }

    private IEnumerator ReturnToIdle(float duration)
    {
        yield return new WaitForSeconds(Mathf.Max(duration, 0.05f));
        returnRoutine = null;
        ActiveAction = null;
        animator.speed = 1f;
        animator.Play("Idle", 0, 0f);
    }

    private string GetDirection()
    {
        Vector2 facing = motor == null ? Vector2.down : motor.Facing;
        if (Mathf.Abs(facing.x) > Mathf.Abs(facing.y))
            return facing.x > 0f ? "Right" : "Left";
        return facing.y > 0f ? "Up" : "Down";
    }

    private static bool IsDirectional(FarmerAnimationAction action)
    {
        switch (action)
        {
            case FarmerAnimationAction.Grab:
            case FarmerAnimationAction.CarryWalk:
            case FarmerAnimationAction.CarryRun:
            case FarmerAnimationAction.Tool:
            case FarmerAnimationAction.ToolChoose:
            case FarmerAnimationAction.SeedThrow:
            case FarmerAnimationAction.SwordSwipe:
            case FarmerAnimationAction.Punch:
            case FarmerAnimationAction.Harvest:
            case FarmerAnimationAction.Shear:
            case FarmerAnimationAction.Milk:
            case FarmerAnimationAction.Fishing:
            case FarmerAnimationAction.Watering:
            case FarmerAnimationAction.FishingDone:
            case FarmerAnimationAction.Slingshot:
                return true;
            default:
                return false;
        }
    }
}
