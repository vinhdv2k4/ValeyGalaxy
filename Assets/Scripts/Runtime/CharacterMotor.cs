using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public sealed class CharacterMotor : MonoBehaviour
{
    private const float CutsceneWalkInput = 0.5f;
    public Rigidbody2D body;
    private NetworkCharacterStats stats;

    public Vector2 Facing { get; private set; } = Vector2.down;
    public Vector2 Movement => movement;
    public Vector3 StandingPosition => standingCollider == null ? transform.position :
        body != null && !body.simulated ? transform.TransformPoint(standingCollider.offset) : standingCollider.bounds.center;
    public bool IsMovementEnabled { get; set; } = true;

    private Vector2 movement;
    private Collider2D standingCollider;
    private int defaultLayer;
    private int defaultSortingLayer;

    private void Awake()
    {
        body = body == null ? GetComponent<Rigidbody2D>() : body;
        standingCollider = GetComponent<Collider2D>();
        stats = GetComponent<NetworkCharacterStats>();
        defaultLayer = gameObject.layer;
        var group = GetComponent<UnityEngine.Rendering.SortingGroup>();
        defaultSortingLayer = group == null ? 0 : group.sortingLayerID;
        if (GetComponent<PlayerWarpDetector>() == null)
        {
            gameObject.AddComponent<PlayerWarpDetector>();
        }
    }

    public void SetMovement(Vector2 input)
    {
        staged = false;
        movement = IsMovementEnabled && Mathf.Max(Mathf.Abs(input.x), Mathf.Abs(input.y)) > StickDeadZone
            ? Vector2.ClampMagnitude(input, 1f) : Vector2.zero;
        // Farmer.updateMovementAnimation: walking diagonally the farmer looks to the side.
        if (Mathf.Abs(movement.x) > StickDeadZone) Facing = new Vector2(Mathf.Sign(movement.x), 0f);
        else if (movement != Vector2.zero) Facing = new Vector2(0f, Mathf.Sign(movement.y));
    }

    public void FaceTowards(Vector2 direction)
    {
        if (direction.sqrMagnitude <= 0.001f) return;
        Facing = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
            ? new Vector2(Mathf.Sign(direction.x), 0f)
            : new Vector2(0f, Mathf.Sign(direction.y));
    }

    internal void SetCutscenePose(Vector3 pivot, Vector2 direction, bool walking)
    {
        transform.position = pivot;
        if (body != null) body.position = pivot;
        FaceTowards(direction);
        movement = walking ? Facing * CutsceneWalkInput : Vector2.zero;
        staged = true;
    }

    /// <summary>
    /// Farmer.xVelocity / yVelocity: source pixels per 60 Hz tick (Y up), losing 1/16 each tick
    /// and stopping at 0.05. Weapons use it to lunge the farmer forward and settle back.
    /// </summary>
    private Vector2 nudge;
    /// <summary>The thumbstick counts as a direction pressed from here on (Game1.UpdateControlInput).</summary>
    private const float StickDeadZone = 0.25f;
    private const float SourceTicksPerSecond = 60f;
    private const float SourcePixelsPerUnit = 64f;

    internal void Nudge(Vector2 sourceVelocity) => nudge = sourceVelocity;

    /// <summary>On a horse the hooves make the steps (Horse.OnMountFootstep), not the farmer.</summary>
    internal bool Mounted { get; set; }

    /// <summary>
    /// Farmer.temporarySpeedBuff: added to the speed for the next physics step only, then reset
    /// (HoeDirt.doCollisionAction sets -1 while the farmer runs through a growing crop). A rider
    /// ignores it (getMovementSpeed uses the horse's 4.6 instead).
    /// </summary>
    internal float TemporarySpeedBuff { get; set; }

    /// <summary>Farmer.setRunning(false): the run button against the "always run" option.</summary>
    internal bool Walking { get; set; }
    // An event moves the farmer: always at a walk (Event sets running off).
    private bool staged;

    /// <summary>Farmer.running: neither the walk button, an event nor an empty energy bar slows them; a rider always runs.</summary>
    internal bool Running => Mounted || !Walking && !staged && (stats == null || !stats.OnlyWalks);

    /// <summary>The farmer walks or runs now: a frozen one does neither.</summary>
    internal bool Moving => movement != Vector2.zero && (stats == null || !stats.IsFrozen);

    // Farmer.speed is 5 running and 2 walking; a rider's is 2 with 4.6 more.
    private const float RunSpeed = 5f, WalkSpeed = 2f, RiderSpeed = 6.6f;
    private float SpeedUnits => (Mounted ? RiderSpeed : Running ? RunSpeed : WalkSpeed) + (stats == null ? 0 : stats.SpeedBonus);

    /// <summary>Farmer.updateMovementAnimation: how much sooner the walking frames change the faster the farmer goes.</summary>
    internal float FrameIntervalModifier => movement == Vector2.zero ? 1f :
        1f - (Running ? 0.03f : 0.025f) * Mathf.Max(1f, SpeedUnits * 0.066f * 16f) * 1.25f;

    /// <summary>Farmer.getMovementSpeed in tiles per second: 0.066 * 16 pixels a tick for each unit of speed, 0.7 of it on each axis diagonally.</summary>
    private Vector2 WalkVelocity()
    {
        if (!Moving) return Vector2.zero;
        float pixels = Mathf.Max(1f, (SpeedUnits + (Mounted ? 0f : TemporarySpeedBuff)) * 0.066f * 16f);
        Vector2 way = staged ? Facing : new Vector2(
            Mathf.Abs(movement.x) > StickDeadZone ? Mathf.Sign(movement.x) : 0f,
            Mathf.Abs(movement.y) > StickDeadZone ? Mathf.Sign(movement.y) : 0f);
        if (way.x != 0f && way.y != 0f) way *= 0.7f;
        return way * (pixels * SourceTicksPerSecond / SourcePixelsPerUnit);
    }

    private void FixedUpdate()
    {
        Vector2 velocity = WalkVelocity();
        TemporarySpeedBuff = 0f;
        if (nudge != Vector2.zero)
        {
            // The physics body stops the lunge at walls, like isCollidingPosition.
            velocity += nudge * (SourceTicksPerSecond / SourcePixelsPerUnit);
            float ticks = Time.fixedDeltaTime * SourceTicksPerSecond;
            nudge *= Mathf.Pow(15f / 16f, ticks);
            if (Mathf.Abs(nudge.x) <= 0.05f) nudge.x = 0f;
            if (Mathf.Abs(nudge.y) <= 0.05f) nudge.y = 0f;
        }
        if (body != null)
            body.linearVelocity = velocity;
    }

    /// <summary>
    /// FarmerSprite.checkForFootstep: heard as frames 0 and 4 of the running cycle begin, even against a
    /// wall. Walking makes no sound, and on a horse the hooves do (HorseRider).
    /// </summary>
    internal void Footstep()
    {
        // Another farmer's is heard no further than 384 px off the screen (Utility.isOnScreen).
        Camera view = Camera.main;
        if (view != null)
        {
            Vector2 away = StandingPosition - view.transform.position;
            if (Mathf.Abs(away.x) > view.orthographicSize * view.aspect + 6f || Mathf.Abs(away.y) > view.orthographicSize + 6f) return;
        }
        GameLocation location = LocationManager.Instance?.CurrentLocation;
        string step = location == null ? "thudStep" : location.GetFootstepCue(StandingPosition);
        GameAudio.PlayFootstep(step);
        FootstepEffects.Spawn(step, StandingPosition, Facing);
    }

    public void ResetAfterWarp()
    {
        movement = Vector2.zero;
        nudge = Vector2.zero;
        gameObject.layer = defaultLayer;
        if (body != null)
        {
            body.simulated = true;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
        var group = GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (group != null)
        {
            group.sortingLayerID = defaultSortingLayer;
            group.sortingOrder = WorldSortOrder.GetOrder(StandingPosition.y);
        }
    }
}
