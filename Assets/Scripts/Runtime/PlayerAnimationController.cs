using UnityEngine;

public enum FarmerAnimationAction
{
    Grab, CarryWalk, CarryRun, Tool, ToolChoose, SeedThrow,
    Eat, Sick, SwordSwipe, Punch, Harvest, Shear, Milk,
    Tired, Tired2, PassOutTired, Drink, Fishing, FishingDone,
    Pan, ShowHoldingEdible, Cheer, Watering, ReceiveReward,
    // Appended: assets store these as numbers.
    Slingshot,
    HorseFlute,
    // The animated ones of Farmer.EMOTES (FarmerEmotes gives the frames).
    Emote,
    // MeleeWeapon.animateSpecialMove, 234-259: one frame of the swing held.
    Block
}

/// <summary>What the farmer does with the rod (FishingRod.tickUpdate and setTimingCastAnimation).</summary>
internal enum FishingPose { None, Charging, BobberOut, Waiting, Reeling, ReelingHard, Pulling }

/// <summary>
/// FarmerSprite: which frame of the farmer sheet shows now. One-shot actions play the frames of
/// <see cref="FarmerFrames"/>, otherwise the farmer stands, walks or runs; PlayerAppearance draws the result.
/// Runs before HorseRider and PlayerAppearance.
/// </summary>
[DefaultExecutionOrder(-30)]
public sealed class PlayerAnimationController : MonoBehaviour
{
    [SerializeField] private CharacterMotor motor;

    private PlayerAppearance appearance;
    private NetworkCharacterStats stats;
    private FarmerFrame[] frames;
    private float startedAt;
    // A single frame held until StopAction, and how far the held item's own pose is.
    private FarmerFrame heldFrame;
    private float? heldProgress;
    private FarmerFrame[] loop;
    private float loopStartedAt;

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

    /// <summary>True while a single frame is held (a charging tool, a dagger stab, a sword's block).</summary>
    public bool IsHoldingPose => heldProgress.HasValue;

    /// <summary>FarmerSprite.currentAnimationIndex of the action playing.</summary>
    internal int ActionFrameIndex => heldProgress.HasValue || frames == null ? 0 : FarmerFrames.IndexAt(frames, Time.time - startedAt);

    /// <summary>
    /// Which frame of the action shows, as a part of all of them (1.5 of 5 is 0.3): each lasts its own time,
    /// so this is no measure of time. ToolAnimationTimeline turns it back into the frame.
    /// </summary>
    public float ActionProgress
    {
        get
        {
            if (heldProgress.HasValue) return heldProgress.Value;
            if (frames == null) return 0f;
            float elapsed = Time.time - startedAt;
            int index = FarmerFrames.IndexAt(frames, elapsed);
            float part = (elapsed - FarmerFrames.StartOf(frames, index)) * 60f / frames[index].Ticks;
            return (index + Mathf.Clamp(part, 0f, 0.999f)) / frames.Length;
        }
    }

    /// <summary>Seconds from the action's start to its frame <paramref name="index"/>, as it plays now.</summary>
    internal float FrameStart(int index) => frames == null ? 0f : FarmerFrames.StartOf(frames, index);

    /// <summary>Seconds since frame <paramref name="index"/> of the action began; below 0 before it, and while a frame is held.</summary>
    internal float SinceFrame(int index) =>
        !ActiveAction.HasValue || heldProgress.HasValue || frames == null ? -1f : Time.time - startedAt - FrameStart(index);

    /// <summary>FarmerSprite.animateOnce: with Stamina at 0 or less every frame of a tool's swing lasts twice as long.</summary>
    internal bool IsSlowed { get; private set; }

    /// <summary>Farmer.toolPower while charging the Hoe or Watering Can (0 when not charging).</summary>
    public int ToolPower { get; set; }

    /// <summary>Farmer.jitterStrength; the farmer shakes until it is 0 again.</summary>
    internal float JitterStrength { get; set; }
    /// <summary>Farmer.jitter in screen pixels.</summary>
    internal Vector2 Jitter { get; private set; }
    /// <summary>Farmer.armOffset in screen pixels, y down.</summary>
    internal Vector2 ArmOffset { get; private set; }

    /// <summary>The frame to draw, and where from its usual place (a rider sits higher), in world units.</summary>
    internal FarmerFrame CurrentFrame { get; private set; }
    internal Vector2 FrameOffset { get; private set; }

    private void Awake()
    {
        motor = motor == null ? GetComponent<CharacterMotor>() : motor;
        appearance = GetComponent<PlayerAppearance>();
        stats = GetComponent<NetworkCharacterStats>();
        // The prefab's Animator would write the same sprites its own way.
        if (TryGetComponent(out Animator animator)) animator.enabled = false;
        CurrentFrame = FarmerFrames.Standing(2, false);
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
        FarmerFrame[] list = FarmerFrames.Of(action, Direction);
        IsSlowed = action is FarmerAnimationAction.Tool or FarmerAnimationAction.Watering && SwingsSlowly;
        // 160, 168, 176, 184: the fourth frame lasts 30 ms longer for each level the tool was charged.
        if (action == FarmerAnimationAction.Tool && ToolPower > 0) list = FarmerFrames.With(list, 3, list[3].Milliseconds + ToolPower * 30);
        if (IsSlowed)
        {
            list = (FarmerFrame[])list.Clone();
            for (int i = 0; i < list.Length; i++) list[i] = list[i].Lasting(list[i].Milliseconds * 2);
        }
        return Play(action, list, broadcast);
    }

    /// <summary>Stamina is 0 or less; another farmer's is told by the server.</summary>
    internal bool SwingsSlowly { get => slowed ?? (stats != null && stats.ExactStamina <= 0f); set => slowed = value; }
    private bool? slowed;

    /// <summary>Plays frames of the caller's own as an action, and returns how long they last.</summary>
    internal float Play(FarmerAnimationAction action, FarmerFrame[] list, bool broadcast = true)
    {
        frames = list;
        heldProgress = null;
        startedAt = Time.time;
        ActiveAction = action;
        fishing = FishingPose.None;
        ArmOffset = Vector2.zero;
        if (broadcast) Broadcast(action, null);
        return FarmerFrames.Seconds(list);
    }

    /// <summary>
    /// Holds the first frame of a use animation, as FarmerSprite pauses on it while a tool
    /// charges (Game1.toolHold); the swing plays from the start once the button is released.
    /// </summary>
    internal void HoldUseStart(FarmerAnimationAction action) => HoldFrame(action, FarmerFrames.Of(action, Direction)[0]);

    /// <summary>Holds one frame until <see cref="StopAction"/>; the held item's pose may follow frames of its own.</summary>
    internal void HoldFrame(FarmerAnimationAction action, FarmerFrame frame, float progress = 0f)
    {
        heldFrame = frame;
        heldProgress = progress;
        frames = null;
        startedAt = Time.time;
        ActiveAction = action;
        fishing = FishingPose.None;
        ArmOffset = Vector2.zero;
    }

    /// <summary>
    /// Farmer.toolPowerIncrease: a charging tool is raised further (frame 72, 74 or 76, the next one at the
    /// second level), the can stays as it is, and the farmer shakes harder with each level.
    /// </summary>
    internal void RaiseToolPower(int power, bool wateringCan)
    {
        ToolPower = power;
        chargeJitter = power > 0;
        JitterStrength = power switch { <= 0 => 0f, 1 => 0.25f, 2 => 0.5f, 3 => 1f, 4 => 2f, _ => 3f };
        if (wateringCan || power <= 0 || !heldProgress.HasValue) return;
        int raised = Direction switch { 0 => 76, 2 => 74, _ => 72 };
        heldFrame = new FarmerFrame(raised + (power > 1 ? 1 : 0), heldFrame.Milliseconds, heldFrame.Y, heldFrame.SecondaryArm, heldFrame.Flip);
    }

    private bool chargeJitter;

    // Farmer.holdUpItemThenMessage: frame 57.
    internal void HoldReward() => HoldFrame(FarmerAnimationAction.ReceiveReward, new FarmerFrame(57));

    private FishingPose fishing;
    /// <summary>What the farmer does with the rod now.</summary>
    internal FishingPose Fishing => ActiveAction == FarmerAnimationAction.Fishing ? fishing : FishingPose.None;

    /// <summary>FishingRod: the farmer's frame while the cast is charged, the bobber flies, the line is out, and the catch is reeled in.</summary>
    internal void HoldFishing(FishingPose pose)
    {
        int direction = Direction;
        int frame = pose switch
        {
            FishingPose.Charging => direction == 0 ? 76 : direction == 2 ? 66 : 48,
            FishingPose.BobberOut => direction == 0 ? 39 : direction == 2 ? 28 : 89,
            FishingPose.Reeling => direction == 0 ? 36 : direction == 2 ? 66 : 48,
            FishingPose.ReelingHard => direction == 0 ? 76 : direction == 2 ? 75 : 72,
            FishingPose.Pulling => direction == 0 ? 76 : direction == 2 ? 74 : 72,
            _ => direction == 0 ? 44 : direction == 2 ? 70 : 89
        };
        HoldFrame(FarmerAnimationAction.Fishing, new FarmerFrame(frame, flip: direction == 3));
        fishing = pose;
        if (pose == FishingPose.ReelingHard) JitterStrength = 1f;
        else if (pose != FishingPose.Charging) JitterStrength = 0f;
    }

    private Vector2 FishingArms()
    {
        float sway = Mathf.Round(Mathf.Sin(Time.time * 4f) * 100f) / 100f;
        return fishing switch
        {
            FishingPose.Charging => new Vector2(0f, 2f * sway),
            FishingPose.BobberOut => new Vector2(0f, sway),
            FishingPose.Waiting => new Vector2(0f, sway + (Direction is 1 or 3 ? 1f : -1f)),
            FishingPose.Reeling or FishingPose.ReelingHard => new Vector2(Random.Range(-10, 11) / 10f, Random.Range(-10, 11) / 10f),
            _ => Vector2.zero
        };
    }

    /// <summary>The held frame for other clients: the action, the frame or the rod's state, and the tool's power. Null when none is held.</summary>
    internal string HeldPose => ActiveAction == FarmerAnimationAction.ShowHoldingEdible ? "ShowHoldingEdible.84" :
        // Farmer.holdUpItemThenMessage is not told to the others.
        !heldProgress.HasValue || ActiveAction == FarmerAnimationAction.ReceiveReward ? null : fishing != FishingPose.None ? "Fishing." + fishing :
        ActiveAction + "." + heldFrame.Index + (heldFrame.SecondaryArm ? "s" : "") + "." + ToolPower;

    /// <summary>Where the bobber is, or the slingshot's aim, while a pose is held; the others draw it.</summary>
    internal Vector2 HeldPoint { get => ActiveAction.HasValue ? heldPoint : Vector2.zero; set => heldPoint = value; }
    private Vector2 heldPoint;

    /// <summary>Holds what <see cref="HeldPose"/> says of another farmer; null lets go of it.</summary>
    internal void ApplyHeldPose(string pose)
    {
        if (pose == appliedPose && Direction == appliedDirection) return;
        bool held = appliedPose != null && heldProgress.HasValue;
        appliedPose = pose;
        appliedDirection = Direction;
        string[] parts = pose?.Split('.');
        if (parts == null || parts.Length < 2 || !System.Enum.TryParse(parts[0], out FarmerAnimationAction action))
        {
            if (held) StopAction();
            return;
        }
        if (action == FarmerAnimationAction.Fishing && System.Enum.TryParse(parts[1], out FishingPose state))
        {
            HoldFishing(state);
            return;
        }
        bool secondary = parts[1].EndsWith("s");
        if (!int.TryParse(secondary ? parts[1].Substring(0, parts[1].Length - 1) : parts[1], out int frame) || frame < 0 || frame > 125) return;
        HoldFrame(action, new FarmerFrame(frame, secondaryArm: secondary, flip: Direction == 3));
        RaiseToolPower(parts.Length > 2 && int.TryParse(parts[2], out int power) ? Mathf.Clamp(power, 0, 5) : 0, true);
    }

    private string appliedPose;
    private int appliedDirection = -1;

    /// <summary>Event "animate" and "showFrame": the frames go round until <see cref="StopFrames"/>.</summary>
    internal void LoopFrames(params FarmerFrame[] list)
    {
        loop = list != null && list.Length > 0 ? list : null;
        loopStartedAt = Time.time;
    }

    internal void StopFrames() => loop = null;

    /// <summary>Draws this frame instead, until the next update (Farmer.showRiding).</summary>
    internal void Show(FarmerFrame frame, Vector2 offset)
    {
        CurrentFrame = frame;
        FrameOffset = offset;
    }

    public void StopAction()
    {
        frames = null;
        heldProgress = null;
        ActiveAction = null;
        fishing = FishingPose.None;
        IsSlowed = false;
        ArmOffset = Vector2.zero;
        JitterStrength = 0f;
        heldPoint = Vector2.zero;
    }

    // The walking cycle: FarmerSprite.animate keeps the index and the timer when the animation changes.
    private FarmerFrame[] cycle;
    private int step;
    private float stepTimer, stepInterval, tickRemainder;

    private void LateUpdate()
    {
        tickRemainder += Time.deltaTime * 60f;
        int ticks = (int)tickRemainder;
        tickRemainder -= ticks;

        // The cast and a caught fish held up wait for what comes next.
        if (ActiveAction.HasValue && !heldProgress.HasValue && Time.time - startedAt >= FarmerFrames.Seconds(frames) &&
            ActiveAction is not (FarmerAnimationAction.Fishing or FarmerAnimationAction.ShowHoldingEdible))
            StopAction();

        // Hoe.DoFunction and WateringCan.DoFunction, on the third frame: stopJittering.
        if (chargeJitter && ActiveAction is FarmerAnimationAction.Tool or FarmerAnimationAction.Watering && ActionFrameIndex >= 2)
        {
            chargeJitter = false;
            JitterStrength = 0f;
        }
        // Farmer.updateCommon: a new place every tick.
        if (JitterStrength <= 0f) Jitter = Vector2.zero;
        else if (ticks > 0) Jitter = new Vector2(Shake(), Shake());
        if (fishing != FishingPose.None && ticks > 0) ArmOffset = FishingArms();

        FrameOffset = Vector2.zero;
        FarmerFrame walking = Walk(ticks);
        if (loop != null)
        {
            float length = FarmerFrames.Seconds(loop);
            CurrentFrame = loop[FarmerFrames.IndexAt(loop, (Time.time - loopStartedAt) % length)];
        }
        else CurrentFrame = heldProgress.HasValue ? heldFrame : ActiveAction.HasValue ? frames[ActionFrameIndex] : walking;
    }

    private float Shake() => Random.Range(-(int)(JitterStrength * 100f), (int)((JitterStrength + 1f) * 100f)) / 100f;

    private FarmerFrame Walk(int ticks)
    {
        bool carrying = appearance != null && appearance.IsCarrying;
        if (motor == null || !motor.Moving || motor.Mounted || ActiveAction.HasValue)
        {
            cycle = null;
            step = 0;
            stepTimer = 0f;
            return FarmerFrames.Standing(Direction, carrying);
        }
        bool running = motor.Running;
        FarmerFrame[] wanted = running ? FarmerFrames.Run(Direction, carrying) : FarmerFrames.Walk(Direction, carrying);
        if (wanted != cycle)
        {
            cycle = wanted;
            step %= cycle.Length;
            stepInterval = cycle[0].Milliseconds;
        }
        for (; ticks > 0; ticks--)
        {
            stepTimer += 16f;
            if (stepTimer <= stepInterval * motor.FrameIntervalModifier) continue;
            stepTimer = 0f;
            step = (step + 1) % cycle.Length;
            stepInterval = cycle[step].Milliseconds;
            if (running && step % 4 == 0) motor.Footstep();
        }
        return cycle[step];
    }

    /// <summary>Farmer.FacingDirection: 0 up, 1 right, 2 down, 3 left.</summary>
    private int Direction => HorseRider.Direction(motor == null ? Vector2.down : motor.Facing);
}
