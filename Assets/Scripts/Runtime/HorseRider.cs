using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// A farmer on a horse (Farmer.mount): the horse drawn under them from Animals/horse, the seated
/// pose (Farmer.showRiding: farmer frames 113 up, 106 sideways, 107 down), the speed bonus, the
/// hooves, and mounting and getting off (Horse.checkAction, Horse.update, Horse.dismount).
/// On the local farmer it also plays the rules; on another farmer's puppet it only draws.
/// Runs after the Animator and before PlayerAppearance, which recolours the frames it picks.
/// </summary>
[DefaultExecutionOrder(-20)]
internal sealed class HorseRider : MonoBehaviour
{
    private const float Px = HorseArt.Px;
    // Horse.update mounting: the farmer jumps (synchronizedJump 6) and is on once the jump is
    // nearly down (yJumpOffset >= -8 falling): about 22 ticks.
    private const float MountSeconds = 22f / 60f;
    private const float DismountSeconds = 24f / 60f;
    // Horse.update/dismount: the farmer moves 4 pixels a tick toward the spot.
    private const float StepPerSecond = 4f * 60f * Px;
    // Farmer.showRiding: yOffset by the walking loop's frame.
    private static readonly float[] Bounce = { 0f, -4f, -4f, 0f, 4f, 4f };
    // Farmer.getMovementSpeed: (2 + 4.6) on a horse against 5 running, the same added speed on both.
    private const float RidingSpeedFactor = 1.6f / 5f;

    private CharacterMotor motor;
    private PlayerAppearance appearance;
    private SpriteRenderer body, arms, pants;
    private Transform hair, shirt;
    private Transform mount;
    private SpriteRenderer horseBody, horseHead, horseHat;
    private readonly HorseAnimator animator = new();
    private readonly Dictionary<(Texture2D, int, int), Sprite> farmerFrames = new();
    private CapsuleCollider2D capsule;
    private Vector2 capsuleSize;
    private CapsuleDirection2D capsuleDirection;
    private bool dismounting;
    private Vector3 dismountHorse;
    private FarmerSpriteCatalog catalog;

    internal bool Mounted { get; private set; }
    /// <summary>Mounting or getting off: the farmer cannot act until it ends.</summary>
    internal bool Busy { get; private set; }
    internal string Hat { get; set; }
    private bool IsLocal => LocationManager.Instance != null && LocationManager.Instance.IsLocalFarmer(motor);

    private void Awake()
    {
        motor = GetComponent<CharacterMotor>();
        appearance = GetComponent<PlayerAppearance>();
        body = transform.Find("Body")?.GetComponent<SpriteRenderer>();
        arms = transform.Find("Arms")?.GetComponent<SpriteRenderer>();
        pants = transform.Find("Pants")?.GetComponent<SpriteRenderer>();
        hair = transform.Find("Hair");
        shirt = transform.Find("Shirt");
        capsule = GetComponent<CapsuleCollider2D>();
        if (capsule != null)
        {
            capsuleSize = capsule.size;
            capsuleDirection = capsule.direction;
        }
        // Another farmer's puppet is a copy of the local farmer: it must not keep a copied horse.
        Transform copied = transform.Find("HorseMount");
        if (copied != null) Destroy(copied.gameObject);
    }

    private void OnDestroy()
    {
        foreach (Sprite sprite in farmerFrames.Values) if (sprite != null) Destroy(sprite);
        farmerFrames.Clear();
    }

    // ── Entry points ─────────────────────────────────────────────────────────────────────────

    internal static void FillPresence(CharacterMotor farmer, out bool riding, out string hat)
    {
        var rider = farmer != null ? farmer.GetComponent<HorseRider>() : null;
        riding = rider != null && rider.Mounted;
        hat = riding ? rider.Hat : null;
    }

    /// <summary>Another farmer's presence says they ride (and the hat their horse wears).</summary>
    internal static void ApplyRemote(GameObject puppet, bool riding, string hat)
    {
        if (puppet == null) return;
        var rider = puppet.GetComponent<HorseRider>();
        if (rider == null)
        {
            if (!riding) return;
            rider = puppet.AddComponent<HorseRider>();
        }
        rider.Hat = string.IsNullOrEmpty(hat) ? null : hat;
        if (rider.Mounted != riding) rider.SetMounted(riding);
    }

    /// <summary>
    /// Game1.pressUseToolButton on a horse acts as the action button; GameLocation.checkAction lets
    /// a rider talk to villagers and use shop counters; doors and other map actions come after
    /// "if (who.isRidingHorse()) mount.checkAction", so they get the farmer off instead.
    /// Not riding, a click on the horse goes to it (HorseWorld).
    /// </summary>
    internal static bool TryHandleUse(CharacterMotor motor, Vector2? pointer, bool secondary, bool interaction,
        PlayerInventory inventory)
    {
        if (motor == null) return false;
        var rider = motor.GetComponent<HorseRider>();
        if (rider != null && rider.Busy) return true;
        if (rider != null && rider.Mounted)
        {
            rider.RidingAction(pointer, secondary, inventory);
            return true;
        }
        return HorseWorld.TryInteract(motor, pointer, inventory) || HorseWorld.TryFlute(motor, inventory);
    }

    /// <summary>
    /// Game1.ShouldDismountOnWarp: from outdoors into a building (and into a festival) the farmer
    /// gets off first, and the horse waits where they stood. Outdoors to outdoors it comes along.
    /// </summary>
    internal static void BeforeWarp(GameLocation source, GameLocation next, bool festival)
    {
        var motor = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        var rider = motor != null ? motor.GetComponent<HorseRider>() : null;
        if (rider == null || !rider.Mounted || source == null || next == null) return;
        if (festival || source.IsOutdoors && !next.IsOutdoors) rider.DismountNow(source);
    }

    private static Vector2Int warpOffset;

    /// <summary>
    /// Farmer.warpFarmer(Warp, warp_collide_direction) on a horse: walking left into a warp lands one
    /// tile further left (Game1.nextFarmerWarpOffsetX = -1), walking up one tile further up.
    /// </summary>
    internal static void NoteWarp(CharacterMotor motor)
    {
        warpOffset = Vector2Int.zero;
        var rider = motor != null ? motor.GetComponent<HorseRider>() : null;
        if (rider == null || !rider.Mounted) return;
        int direction = Direction(motor.Movement.sqrMagnitude > 0.001f ? motor.Movement : motor.Facing);
        warpOffset = direction == 3 ? new Vector2Int(-1, 0) : direction == 0 ? new Vector2Int(0, -1) : Vector2Int.zero;
    }

    /// <summary>Game1.warpFarmer: the offset only counts if the farmer is still on the horse (not a warp indoors).</summary>
    internal static void ApplyWarpOffset(ref int tileX, ref int tileY)
    {
        Vector2Int offset = warpOffset;
        warpOffset = Vector2Int.zero;
        var motor = LocationManager.Instance != null ? LocationManager.Instance.LocalFarmer : null;
        var rider = motor != null ? motor.GetComponent<HorseRider>() : null;
        if (rider == null || !rider.Mounted) return;
        tileX += offset.x;
        tileY += offset.y;
    }

    private void RidingAction(Vector2? pointer, bool secondary, PlayerInventory inventory)
    {
        Vector3 standing = motor.StandingPosition;
        if (NpcConversation.TryOpen(pointer, standing, motor.Facing, motor)) return;
        if ((secondary || !pointer.HasValue) && NpcShop.TryOpen(pointer, standing, motor.Facing, inventory)) return;
        // Building.doAction returns false for a rider, and a map door (Action Warp / Door) is
        // only read after the dismount: a rider pressing on a door just gets off.
        StartCoroutine(Dismount());
    }

    // ── Mounting and getting off ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Horse.checkAction: "dwop", the farmer jumps toward the horse (4 px a tick on each axis) and is
    /// on it when the jump comes down; the horse then faces the way the farmer does.
    /// </summary>
    internal void BeginMount(Vector3 horseStanding, string hat)
    {
        if (Mounted || Busy) return;
        StartCoroutine(MountRoutine(horseStanding, hat));
    }

    private IEnumerator MountRoutine(Vector3 horseStanding, string hat)
    {
        Busy = true;
        motor.SetMovement(Vector2.zero);
        motor.IsMovementEnabled = false;
        // Farmer.faceGeneralDirection toward the horse's middle.
        motor.FaceTowards((Vector2)(horseStanding - motor.StandingPosition));
        GameAudio.Play("dwop");
        FarmerHop.Begin(gameObject, 6f);
        float started = Time.time;
        while (Time.time - started < MountSeconds)
        {
            MoveToward(horseStanding, StepPerSecond * Time.deltaTime);
            yield return null;
        }
        Teleport(horseStanding);
        Hat = hat;
        SetMounted(true);
        motor.IsMovementEnabled = true;
        Busy = false;
    }

    /// <summary>
    /// Horse.checkAction while ridden: the first open tile of 8 looked at (Utility.recursiveFindOpenTileForCharacter);
    /// closer than 2 tiles the farmer hops onto it ("dwop"), otherwise they get off where they are.
    /// The horse follows the farmer to that tile when it fits there, else stays put.
    /// </summary>
    private IEnumerator Dismount()
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        if (map == null) { DismountNow(null); yield break; }
        Vector3 start = motor.StandingPosition;
        Vector2Int from = NpcPathfinder.WorldToTile(start);
        Vector2Int? open = FindOpenTile(map, from);
        if (open == null || Vector2Int.Distance(open.Value, from) >= 2f)
        {
            DismountNow(map);
            yield break;
        }
        Busy = true;
        // Horse.dismount: the farmer ends 4 px above the tile's middle, then 8 px lower.
        Vector3 spot = map.TileCenter(open.Value.x, open.Value.y) + new Vector3(0f, -4f * Px, 0f);
        bool horseFits = HorseFits(map, spot);
        motor.SetMovement(Vector2.zero);
        motor.IsMovementEnabled = false;
        dismounting = true;
        dismountHorse = start;
        Mounted = false;
        ApplyMotorState();
        GameAudio.Play("dwop");
        FarmerHop.Begin(gameObject, 6f);
        float started = Time.time;
        while (Time.time - started < DismountSeconds)
        {
            MoveToward(spot, StepPerSecond * Time.deltaTime);
            if (horseFits) dismountHorse = motor.StandingPosition;
            yield return null;
        }
        Teleport(spot);
        Vector3 horseAt = horseFits ? spot : start;
        dismounting = false;
        motor.IsMovementEnabled = true;
        Busy = false;
        HorseWorld.LeaveHorse(map, horseAt, Direction(motor.Facing));
    }

    /// <summary>Horse.dismount at once (a warp, a cutscene, 2:00): the horse stays where the farmer is.</summary>
    internal void DismountNow(GameLocation map)
    {
        if (!Mounted) return;
        StopAllCoroutines();
        Busy = false;
        dismounting = false;
        Vector3 at = motor.StandingPosition;
        SetMounted(false);
        motor.IsMovementEnabled = true;
        if (map != null) HorseWorld.LeaveHorse(map, at, Direction(motor.Facing));
    }

    /// <summary>The server took the horse back (morning, a demolished stable): no longer riding.</summary>
    internal void Unmount()
    {
        StopAllCoroutines();
        Busy = false;
        dismounting = false;
        if (motor != null) motor.IsMovementEnabled = true;
        SetMounted(false);
    }

    internal void SetMounted(bool riding)
    {
        Mounted = riding;
        if (riding) animator.Face(Direction(motor != null ? motor.Facing : Vector2.down));
        ApplyMotorState();
        if (!riding && mount != null) mount.gameObject.SetActive(false);
    }

    private void MoveToward(Vector3 target, float step)
    {
        Vector3 at = motor.StandingPosition;
        var next = new Vector3(Mathf.MoveTowards(at.x, target.x, step), Mathf.MoveTowards(at.y, target.y, step), 0f);
        Teleport(next);
    }

    private void Teleport(Vector3 standing)
    {
        Vector3 offset = standing - motor.StandingPosition;
        offset.z = 0f;
        transform.position += offset;
        if (motor.body != null) motor.body.position = transform.position;
    }

    // Utility.DirectionsTileVectors in map tiles (y down): up, right, down, left.
    private static readonly Vector2Int[] SearchSteps = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };

    /// <summary>
    /// Utility.recursiveFindOpenTileForCharacter(rider, l, tile, 8): eight tiles taken off the queue
    /// (duplicates count), neighbours queued up, right, down, left unless already looked at.
    /// </summary>
    private Vector2Int? FindOpenTile(GameLocation map, Vector2Int start)
    {
        var looked = new List<Vector2Int>();
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        for (int iteration = 0; iteration < 8 && queue.Count > 0; iteration++)
        {
            Vector2Int tile = queue.Dequeue();
            looked.Add(tile);
            if (TileOpen(map, tile)) return tile;
            foreach (Vector2Int step in SearchSteps)
                if (!looked.Contains(tile + step)) queue.Enqueue(tile + step);
        }
        return null;
    }

    private bool TileOpen(GameLocation map, Vector2Int tile)
    {
        var cell = new Vector3Int(tile.x, -tile.y, 0);
        Tilemap Layer(string name) => map.transform.Find(name)?.GetComponent<Tilemap>();
        Tilemap back = Layer("Back");
        if (back == null || !back.HasTile(cell)) return false;
        if (Layer("Buildings")?.HasTile(cell) == true || Layer("MapCollision")?.HasTile(cell) == true) return false;
        return Clear(map.TileCenter(tile.x, tile.y), new Vector2(0.7f, 0.45f));
    }

    private bool HorseFits(GameLocation map, Vector3 standing) => Clear(standing, new Vector2(1.5f, 0.5f));

    private bool Clear(Vector3 center, Vector2 size)
    {
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(center, size, 0f))
            if (!hit.isTrigger && !hit.transform.IsChildOf(transform)) return false;
        return true;
    }

    // ── Every frame ──────────────────────────────────────────────────────────────────────────

    private void Update()
    {
        if (motor == null) return;
        if (!IsLocal)
        {
            motor.Mounted = Mounted;
            return;
        }
        ApplyMotorState();
        if (!Mounted || Busy) return;
        var manager = LocationManager.Instance;
        // Events hide the horse (Farmer.isRidingHorse is false while eventUp); Game1 gets the farmer
        // off at 2:00 and when passing out.
        if (WorldMultiplayerManager.IsLocalCutscenePlaying ||
            FarmDayClock.Instance != null && FarmDayClock.Instance.TimeOfDay >= 2600)
            DismountNow(manager != null ? manager.CurrentLocation : null);
        else if (manager != null && manager.CurrentLocation != null && !manager.CurrentLocation.IsOutdoors &&
                 !manager.IsWarping)
            DismountNow(null);
    }

    /// <summary>Farmer.getMovementSpeed and Farmer.GetBoundingBox (the horse's 96 x 32 box while riding).</summary>
    private void ApplyMotorState()
    {
        if (motor == null) return;
        motor.Mounted = Mounted;
        motor.MountSpeedBonus = Mounted && IsLocal ? motor.speed * RidingSpeedFactor : 0f;
        if (capsule == null || !IsLocal) return;
        int shape = !Mounted ? 0 : squeezing ? 2 : 1;
        if (!Mounted) { squeezing = false; RestoreFences(); }
        if (shape == appliedShape) return;
        appliedShape = shape;
        switch (shape)
        {
            case 1:
                capsule.direction = CapsuleDirection2D.Horizontal;
                capsule.size = new Vector2(1.5f, 0.5f);
                break;
            case 2:
                // Horse.GetBoundingBox while squeezingThroughGate facing up or down: 36 px off each side.
                capsule.direction = CapsuleDirection2D.Vertical;
                capsule.size = new Vector2(24f * Px, 0.5f);
                break;
            default:
                capsule.direction = capsuleDirection;
                capsule.size = capsuleSize;
                break;
        }
    }

    private int appliedShape;
    private bool squeezing;
    private readonly HashSet<Collider2D> passedFences = new();
    private readonly HashSet<Collider2D> touchedFences = new();

    /// <summary>
    /// Farmer.collideWith on a horse: touching a fence (or gate) calls Horse.squeezeForGate, which
    /// narrows the horse's box to 24 px facing up or down so it fits through a gate; facing right a
    /// fence left of the farmer's tile (facing left, one to the right) does not stop them at all.
    /// </summary>
    private void FixedUpdate()
    {
        if (motor == null || capsule == null || !IsLocal) return;
        if (!Mounted || Busy)
        {
            squeezing = false;
            RestoreFences();
            ApplyMotorState();
            return;
        }
        int direction = Direction(motor.Facing);
        Vector2 standing = motor.StandingPosition;
        Vector2 ahead = motor.Movement * 0.1f;
        int riderTile = Mathf.FloorToInt(standing.x);
        bool fence = false;
        touchedFences.Clear();
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(standing + ahead, new Vector2(1.55f, 0.55f), 0f))
        {
            if (hit.isTrigger || hit.transform.IsChildOf(transform) || ArtisanData.Fence(hit.gameObject.name) == null) continue;
            fence = true;
            int fenceTile = Mathf.FloorToInt(hit.bounds.center.x);
            if (direction == 1 && fenceTile < riderTile || direction == 3 && fenceTile > riderTile)
            {
                Physics2D.IgnoreCollision(capsule, hit, true);
                passedFences.Add(hit);
                touchedFences.Add(hit);
            }
        }
        foreach (Collider2D passed in new List<Collider2D>(passedFences))
        {
            if (touchedFences.Contains(passed)) continue;
            if (passed != null) Physics2D.IgnoreCollision(capsule, passed, false);
            passedFences.Remove(passed);
        }
        squeezing = fence && direction is 0 or 2;
        ApplyMotorState();
    }

    private void RestoreFences()
    {
        foreach (Collider2D passed in passedFences)
            if (passed != null && capsule != null) Physics2D.IgnoreCollision(capsule, passed, false);
        passedFences.Clear();
    }

    private void LateUpdate()
    {
        if (motor == null) return;
        bool show = Mounted || dismounting;
        if (!show)
        {
            if (mount != null && mount.gameObject.activeSelf) mount.gameObject.SetActive(false);
            PoseFlute();
            PoseLoop();
            return;
        }
        EnsureMount();
        if (!mount.gameObject.activeSelf) mount.gameObject.SetActive(true);
        int direction = Direction(motor.Facing);
        bool moving = Mounted && !Busy && motor.Movement.sqrMagnitude > 0.01f;
        if (Mounted)
        {
            if (moving) animator.Walk(direction);
            else if (animator.Playing || animator.Facing != direction) animator.Face(direction);
        }
        if (animator.Tick(Time.deltaTime)) Hoof();
        float yOffset = moving && animator.WalkIndex >= 0 ? Bounce[animator.WalkIndex] : 0f;

        Vector3 standing = dismounting ? dismountHorse : motor.StandingPosition;
        Vector3 local = transform.InverseTransformPoint(standing);
        local.z = 0f;
        horseBody.sprite = HorseArt.Frame(animator.Frame);
        horseBody.flipX = animator.Flip;
        horseBody.transform.localPosition = local + HorseArt.BodyOffset(animator.Flip);

        bool head = Mounted && animator.Facing == 2;
        horseHead.enabled = head;
        if (head)
        {
            horseHead.sprite = HorseArt.Head();
            horseHead.transform.localPosition = local + new Vector3(-8f * Px, (56f + yOffset) * Px, 0f);
        }

        bool hatShown = HorseArt.HatPlacement(animator.Frame, animator.Flip, animator.Facing, Hat,
            Mounted ? yOffset : 0f, out Vector3 hatAt, out int hatDirection);
        Sprite hatSprite = hatShown ? HorseArt.Hat(Hat, hatDirection) : null;
        horseHat.enabled = hatSprite != null;
        if (hatSprite != null)
        {
            horseHat.sprite = hatSprite;
            horseHat.transform.localPosition = local + hatAt;
            // Horse.draw: facing up the hat is behind the rider, otherwise in front.
            horseHat.sortingOrder = Mounted && animator.Facing == 0 ? 10 : 40;
        }

        if (Mounted) PoseFarmer(direction, yOffset);
    }

    /// <summary>
    /// Horse.OnMountFootstep / PerformDefaultHorseFootstep: the Back tile's Type under the rider,
    /// "Stone" stoneStep, "Wood" woodyStep, anything else (no Type too) thudStep.
    /// </summary>
    private void Hoof()
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        string type = map != null ? map.BackSurfaceAt(motor.StandingPosition) : null;
        GameAudio.Play(type == "Stone" ? "stoneStep" : type == "Wood" ? "woodyStep" : "thudStep");
    }

    /// <summary>
    /// Farmer.showRiding: frame 113 up, 106 right (flipped left), 107 down, xOffset -6 (+2 right,
    /// -12 left) and the horse's bounce; Farmer.draw puts the seated farmer's feet on the horse's
    /// middle, 16 px above where a standing farmer's are.
    /// </summary>
    private void PoseFarmer(int direction, float yOffset)
    {
        int frame = direction == 0 ? 113 : direction == 2 ? 107 : 106;
        // Farmer.draw: the sprite's left edge is Position.X - 3 * xOffset; the horse's middle is
        // Position.X + 56, so the farmer's middle sits -6 (up, down), -12 (right) or +12 (left) px from it.
        float dx = (direction == 1 ? -12f : direction == 3 ? 12f : -6f) * Px;
        float baseY = 16f * Px + 0.75f * yOffset * Px;
        float side = direction == 1 ? 1f / 16f : direction == 3 ? -1f / 16f : 0f;
        // FarmerRenderer.featureXOffsetPerFrame / featureYOffsetPerFrame for 106 (-1, -3), 107 and 113 (0, -4).
        PoseFrame(frame, direction == 3, dx, baseY, side, frame == 106 ? -1 : 0, frame == 106 ? -3 : -4);
    }

    private float fluteStarted = -1f;
    // Object.performUseAction (911): frames 98, 99, 100, 99, 98, 99, all flipped.
    private static readonly (int Frame, float Until)[] FluteFrames =
        { (98, 0.4f), (99, 0.6f), (100, 0.8f), (99, 1.0f), (98, 1.4f), (99, 1.6f) };

    /// <summary>The farmer plays the Horse Flute (frames 98-100).</summary>
    internal void PlayFlute() => fluteStarted = Time.time;

    // Event "animate farmerN false true <ms> <frames>": a looping run of FarmerSprite frames.
    private int[] loopFrames;
    private float loopInterval, loopStarted;
    // FarmerRenderer.featureYOffsetPerFrame for the frames events loop (the Flower Dance's 0-4 and 12-14).
    private static readonly Dictionary<int, int> LoopFeatureY = new()
    {
        [0] = 1, [1] = 2, [2] = 2, [3] = 0, [4] = 5, [12] = 0, [13] = 1, [14] = 1
    };

    /// <summary>Loops <paramref name="frames"/>, each for <paramref name="seconds"/>, until <see cref="StopFrames"/>.</summary>
    internal void LoopFrames(int[] frames, float seconds)
    {
        loopFrames = frames != null && frames.Length > 0 ? frames : null;
        loopInterval = Mathf.Max(0.01f, seconds);
        loopStarted = Time.time;
    }

    /// <summary>"showFrame farmerN": one frame held.</summary>
    internal void HoldFrame(int frame) => LoopFrames(new[] { frame }, 1f);

    internal void StopFrames() => loopFrames = null;

    private void PoseLoop()
    {
        if (loopFrames == null) return;
        int frame = loopFrames[Mathf.FloorToInt((Time.time - loopStarted) / loopInterval) % loopFrames.Length];
        PoseFrame(frame, false, 0f, 0f, 0f, 0, LoopFeatureY.TryGetValue(frame, out int y) ? y : 0);
    }

    /// <summary>Another farmer played the Horse Flute: the tune, then the horse's smoke at their tile.</summary>
    internal static void ReplayFlute(GameObject puppet)
    {
        if (puppet == null) return;
        var rider = puppet.GetComponent<HorseRider>();
        if (rider == null) rider = puppet.AddComponent<HorseRider>();
        rider.PlayFlute();
        GameAudio.Play("horse_flute");
        rider.StartCoroutine(rider.RemoteFluteArrival());
    }

    private IEnumerator RemoteFluteArrival()
    {
        yield return new WaitForSeconds(1.5f);
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        if (map != null && motor != null) HorseWorld.ArrivalEffects(map, NpcPathfinder.WorldToTile(motor.StandingPosition));
    }

    private void PoseFlute()
    {
        if (fluteStarted < 0f) return;
        float t = Time.time - fluteStarted;
        int frame = -1;
        foreach (var step in FluteFrames)
            if (t < step.Until) { frame = step.Frame; break; }
        if (frame < 0) { fluteStarted = -1f; return; }
        // FarmerRenderer.featureYOffsetPerFrame: 98 and 100 one pixel, 99 two.
        PoseFrame(frame, true, 0f, 0f, 0f, 0, frame == 99 ? 2 : 1);
    }

    private void PoseFrame(int frame, bool flip, float dx, float baseY, float shirtSide, int featureX, int featureY)
    {
        if (catalog == null) catalog = FarmerSpriteCatalog.Load();
        if (catalog == null || body == null) return;
        Texture2D sheet = appearance != null && appearance.RecoloredBody != null ? appearance.RecoloredBody : catalog.maleBase;
        body.sprite = FarmerFrame(sheet, frame, 0) ?? body.sprite;
        body.flipX = flip;
        if (arms != null)
        {
            arms.sprite = FarmerFrame(sheet, frame, 1) ?? arms.sprite;
            arms.flipX = flip;
        }
        if (pants != null)
        {
            pants.sprite = FarmerFrame(catalog.pants, frame, 2) ?? pants.sprite;
            pants.flipX = flip;
        }
        var at = new Vector3(dx, baseY, 0f);
        body.transform.localPosition = at;
        if (arms != null) arms.transform.localPosition = at;
        if (pants != null) pants.transform.localPosition = at;
        float hx = (flip ? -featureX : featureX) / 16f;
        if (hair != null) hair.localPosition = new Vector3(dx + hx, baseY - (1 + featureY) / 16f, 0f);
        if (shirt != null) shirt.localPosition = new Vector3(dx + hx + shirtSide, baseY - (2 + featureY) / 16f, 0f);
    }

    /// <summary>A 16x32 farmer frame (layer 0 body, 1 arms, 2 pants) named like the Animator's frames.</summary>
    private Sprite FarmerFrame(Texture2D sheet, int frame, int layer)
    {
        if (sheet == null) return null;
        if (farmerFrames.TryGetValue((sheet, frame, layer), out Sprite sprite)) return sprite;
        if (layer == 2)
        {
            // PlayerAppearance re-cuts other pants styles from the body frame's number.
            sprite = FarmerSpriteCatalog.Slice(sheet, frame % 6 * 16, frame / 6 * 32, 16, 32);
            if (sprite != null) sprite.name = "Pants_" + frame.ToString("D3");
        }
        else sprite = catalog.Body(sheet, frame, layer == 1);
        farmerFrames[(sheet, frame, layer)] = sprite;
        return sprite;
    }

    private void EnsureMount()
    {
        if (mount != null) return;
        mount = new GameObject("HorseMount").transform;
        mount.SetParent(transform, false);
        horseBody = Part("Horse", 5);
        horseHead = Part("HorseHead", 35);
        horseHat = Part("HorseHat", 40);
    }

    private SpriteRenderer Part(string name, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(mount, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = order;
        return renderer;
    }

    /// <summary>Character.FacingDirection from a facing vector: 0 up, 1 right, 2 down, 3 left.</summary>
    internal static int Direction(Vector2 facing) =>
        Mathf.Abs(facing.x) > Mathf.Abs(facing.y) ? (facing.x > 0f ? 1 : 3) : (facing.y > 0f ? 0 : 2);
}
