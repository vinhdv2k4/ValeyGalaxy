using UnityEngine;

/// <summary>Farmer.draw: the farmer (FarmerLayers), what they carry over their head, and the tool or weapon they swing.</summary>
public sealed class PlayerAppearance : MonoBehaviour
{
    [SerializeField] private CharacterMotor motor;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private PlayerAnimationController playerAnimation;
    [SerializeField] private SpriteRenderer heldItem;
    [SerializeField] private SpriteRenderer toolSwipe;
    [SerializeField] private Sprite[] swipeDown;
    [SerializeField] private Sprite[] swipeSide;
    [SerializeField] private Sprite[] swipeUp;
    // What the farmer wears until one is created.
    [SerializeField, Range(0, 303)] private int shirtStyleIndex;
    [SerializeField, Range(0, 19)] private int pantsStyleIndex;
    [SerializeField] private bool femalePants;
    private Sprite displayedItem;
    private Vector3 displayPosition;
    private Quaternion displayRotation;
    private Vector3 heldItemScale;
    private float displayScale;
    // How far the item shown moves up in a second.
    private float displayRise, displayedAt;
    private float itemDisplayUntil;
    private FarmerSpriteCatalog catalog;
    private FarmerLayers layers;
    private NetworkCharacterStats stats;
    private OnlineGameState online;
    internal static readonly Vector3 CatchOffsetFromFeet = new(-32f / 64f, 88f / 64f, 0f);

    [SerializeField] private UnityEngine.Rendering.SortingGroup sortingGroup;

    /// <summary>What the farmer looks like, for the menus too.</summary>
    internal FarmerLook Look { get; private set; }
    /// <summary>farmer_base recoloured for this farmer (FarmerRenderer.baseTexture), or null.</summary>
    internal Texture2D RecoloredBody => Look?.Body;

    /// <summary>The hat and boots worn: the local farmer's come from the equipment, another's from their presence.</summary>
    internal string HatId { get; set; }
    internal string BootsId { get; set; }
    /// <summary>FishingRod.upgradeLevel of the rod owned: it colours the rod.</summary>
    internal int RodLevel { get; set; }

    /// <summary>Farmer.temporarilyInvincible: the farmer is not drawn for half of every tenth of a second.</summary>
    internal bool Hidden { get; set; }
    /// <summary>Game1.displayFarmer false: neither the farmer nor what they hold is drawn.</summary>
    internal bool Away { get; set; }
    /// <summary>Farmer.yJumpOffset in screen pixels, 0 on the ground and less in the air.</summary>
    internal float JumpOffset { get; set; }

    private Color glowColor, flashColor;
    private float glowStrength, flashStrength;

    /// <summary>Character.startGlowing: the farmer drawn once more in this colour; 0 ends it.</summary>
    internal void Glow(Color color, float strength) => (glowColor, glowStrength) = (color, strength);
    /// <summary>A glow that goes before the buffs' (the Phoenix Ring, fainting).</summary>
    internal void Flash(Color color, float strength) => (flashColor, flashStrength) = (color, strength);

    private void Awake()
    {
        if (motor == null) motor = GetComponent<CharacterMotor>();
        if (inventory == null) inventory = GetComponent<PlayerInventory>();
        if (playerAnimation == null) playerAnimation = GetComponent<PlayerAnimationController>();
        if (heldItem == null) heldItem = transform.Find("Tool")?.GetComponent<SpriteRenderer>();
        if (heldItem != null) heldItemScale = heldItem.transform.localScale;
        if (toolSwipe == null) toolSwipe = transform.Find("ToolSwipe")?.GetComponent<SpriteRenderer>();
        stats = GetComponent<NetworkCharacterStats>();

        if (sortingGroup == null) sortingGroup = GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (sortingGroup == null) sortingGroup = gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
        layers = new FarmerLayers(transform);
        catalog = FarmerSpriteCatalog.Load();
    }

    /// <summary>
    /// Hides the held item and its swipe: StrengthGame swings with CurrentToolIndex 107, past the
    /// inventory, so the farmer's hands are empty.
    /// </summary>
    internal bool EmptyHanded { get; set; }

    /// <summary>
    /// Farmer.IsCarrying: something that is an Object is in hand (no tool, weapon, ring, boots, hat or
    /// furniture), and the farmer is neither riding nor in an event.
    /// </summary>
    internal bool IsCarrying => inventory != null && !EmptyHanded && (motor == null || !motor.Mounted) &&
        IsCarried(inventory.SelectedItem) && !(online != null && WorldMultiplayerManager.IsLocalCutscenePlaying);

    private static bool IsCarried(InventorySlot item)
    {
        if (item == null || item.amount <= 0 || IsTool(item)) return false;
        string id = item.itemData != null ? item.itemData.itemId : null;
        return id == null || !(id.StartsWith("hat_") || id.StartsWith("boot_") || id.StartsWith("furniture_") || EquipmentSlots.RingIndex(id) != 0);
    }

    private void LateUpdate()
    {
        sortingGroup.sortingOrder = WorldSortOrder.GetOrder(transform.position.y - 0.75f);
        Vector2 facing = motor == null ? Vector2.down : motor.Facing;
        DrawFarmer(HorseRider.Direction(facing));
        int direction = facing.y > 0.5f ? 2 : facing.x < -0.5f ? 3 : facing.x > 0.5f ? 1 : 0;
        InventorySlot item = inventory == null ? null : inventory.SelectedItem;
        DrawHeldItem(item, direction);
        UpdateToolSwipe(item, direction);
    }

    private Vector2 Shake => playerAnimation == null ? Vector2.zero : new Vector2(playerAnimation.Jitter.x, -playerAnimation.Jitter.y) / 64f;

    private void DrawFarmer(int facing)
    {
        if (online == null) online = GetComponent<OnlineGameState>();
        if (online != null)
        {
            HatId = online.Snapshot?.equipment?.hat;
            BootsId = online.Snapshot?.equipment?.boots;
            // The rod a festival lends is a Bamboo Pole.
            RodLevel = inventory != null && inventory.Loan != null ? 0 : online.Snapshot?.fishingRod?.upgradeLevel ?? 0;
        }
        Look ??= new FarmerLook { Shirt = shirtStyleIndex, Pants = pantsStyleIndex, Female = femalePants };
        Look.Shoes = EquipmentEffects.ShoeColor(BootsId);
        if (Look.Repaint()) layers.Forget();
        UpdateEyes();
        bool flashing = flashStrength > 0f;
        layers.Draw(Look, catalog, new FarmerLayers.Pose
        {
            Frame = playerAnimation == null ? FarmerFrames.Standing(facing, false) : playerAnimation.CurrentFrame,
            Facing = facing,
            Offset = Shake + new Vector2(0f, -JumpOffset / 64f) + (playerAnimation == null ? Vector2.zero : playerAnimation.FrameOffset),
            ArmOffset = playerAnimation == null ? Vector2.zero : playerAnimation.ArmOffset,
            Eyes = ShowsEyes ? eyes : 0,
            Hat = FarmerPortrait.HatIndex(HatId),
            Glow = flashing ? flashColor : glowColor,
            GlowStrength = flashing ? flashStrength : glowStrength,
            Hidden = Hidden || Away
        });
    }

    // Farmer.updateCommon: currentEyes (1 closed, 4 half) and blinkTimer.
    private int eyes;
    private float blinkTimer, blinkTicks, stillSince;
    /// <summary>Farmer.timeWentToBed: asleep, the eyes stay closed.</summary>
    internal bool Asleep { get; set; }

    private void UpdateEyes()
    {
        if (motor != null && motor.Moving) stillSince = Time.time;
        for (blinkTicks += Time.deltaTime * 60f; blinkTicks >= 1f; blinkTicks--)
        {
            if (stats != null ? stats.IsExhausted && stats.ExactStamina <= 1f : playerAnimation != null && playerAnimation.SwingsSlowly)
            {
                eyes = 4;
                blinkTimer = -1000f;
            }
            blinkTimer += 16f;
            if (blinkTimer > 2200f && Random.value < 0.01f)
            {
                blinkTimer = -150f;
                eyes = 4;
            }
            else if (blinkTimer > -100f) eyes = blinkTimer < -50f ? 1 : blinkTimer < 0f ? 4 : 0;
        }
        FarmDayClock clock = FarmDayClock.Instance;
        if (!Asleep && (Time.time - stillSince < 3f || clock == null || clock.TimeOfDay < 630 || motor == null ||
            !FarmHouseFurnishings.IsBedRow(LocationManager.Instance?.CurrentLocation, motor.StandingPosition))) return;
        eyes = 1;
        blinkTimer = -10f;
    }

    /// <summary>FarmerRenderer.draw: no lids over a frame of an action, except while the line is in the water, nor after 2:00 out of bed.</summary>
    private bool ShowsEyes => (Asleep || FarmDayClock.Instance == null || FarmDayClock.Instance.TimeOfDay < 2600) &&
        (playerAnimation == null || !playerAnimation.ActiveAction.HasValue || playerAnimation.Fishing == FishingPose.Waiting);

    private void DrawHeldItem(InventorySlot item, int direction)
    {
        if (heldItem == null) return;
        heldItem.enabled = false;
        heldItem.color = Color.white;
        heldItem.flipX = heldItem.flipY = false;
        if (Away) return;
        if (displayedItem != null && Time.time < itemDisplayUntil)
        {
            heldItem.enabled = true;
            heldItem.sprite = displayedItem;
            heldItem.transform.localPosition = displayPosition + Vector3.up * (displayRise * (Time.time - displayedAt));
            heldItem.transform.localRotation = displayRotation;
            heldItem.transform.localScale = heldItemScale * displayScale;
            heldItem.sortingOrder = FarmerLayers.ItemFront;
            return;
        }
        displayedItem = null;
        heldItem.transform.localScale = heldItemScale;
        if (item == null || item.amount <= 0 || EmptyHanded || motor != null && motor.Mounted) return;
        if (!IsTool(item))
        {
            DrawCarried(item, direction);
            return;
        }
        if (playerAnimation == null || !item.hasUseAnimation) return;

        // A club's smash (its special move) raises it with the tool swing.
        bool isClubSmash = item.itemData is MeleeWeaponData { weaponType: MeleeWeaponType.Club }
            && playerAnimation.ActiveAction == FarmerAnimationAction.Tool;
        ToolPose pose;
        if (isClubSmash) pose = MeleeWeaponVisualStrategy.ClubSmashPose(direction, playerAnimation.ActionProgress, item);
        else if (playerAnimation.ActiveAction == FarmerAnimationAction.Block)
            pose = MeleeWeaponVisualStrategy.BlockPose(direction, item);
        else if (item.kind == PlayerItemKind.FishingRod && playerAnimation.ActiveAction == FarmerAnimationAction.Fishing)
        {
            pose = FishingRodVisualStrategy.Pose(direction, playerAnimation.Fishing, playerAnimation.ActionFrameIndex);
            pose.Tint = FishingRodVisualStrategy.ColorOf(RodLevel);
        }
        else if (playerAnimation.ActiveAction == item.ResolvedUseAnimation || item.kind == PlayerItemKind.Sword &&
            playerAnimation.ActiveAction == FarmerAnimationAction.Punch)
        {
            IToolVisualStrategy strategy = ToolVisualStrategyFactory.GetStrategy(item);
            pose = strategy is GenericToolVisualStrategy swinging
                ? swinging.CalculatePose(direction, playerAnimation.ActionProgress, item, playerAnimation.ToolPower)
                : strategy.CalculatePose(direction, playerAnimation.ActionProgress, item);
        }
        else return;

        heldItem.sprite = pose.OverrideSprite;
        heldItem.enabled = !pose.Hide && pose.OverrideSprite != null && !HiddenByFront(item, direction, playerAnimation.ActionFrameIndex);
        // Game1.drawTool: the tool shakes with the farmer and moves with their arms.
        pose.LocalPosition += (Vector3)(Shake + new Vector2(playerAnimation.ArmOffset.x, -playerAnimation.ArmOffset.y) / 64f);
        heldItem.color = pose.Tint ?? Color.white;
        heldItem.transform.localPosition = pose.LocalPosition;
        heldItem.transform.localRotation = pose.LocalRotation;
        heldItem.sortingOrder = pose.SortingOrder <= ToolPose.BehindBody ? FarmerLayers.ToolBehind : FarmerLayers.ToolFront;
        heldItem.flipX = pose.FlipX;
        heldItem.flipY = pose.FlipY;
    }

    /// <summary>
    /// Game1.drawTool: a tool swung at a tile of the Front layer (a cliff's or a roof's edge) goes out of sight.
    /// Weapons are always drawn. Directions as for the tools: 0 down, 1 right, 2 up, 3 left.
    /// </summary>
    private bool HiddenByFront(InventorySlot item, int direction, int frame)
    {
        GameLocation map = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : null;
        if (map == null || motor == null || item.kind == PlayerItemKind.Sword || item.itemData is MeleeWeaponData) return false;
        var front = map.transform.Find("Front")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        if (front == null) return false;
        Vector3 standing = motor.StandingPosition;
        Vector2Int tile = NpcPathfinder.WorldToTile(standing + Vector3.down * 0.25f);
        // Farmer.Position.Y % 64.
        float into = Mathf.Repeat(-standing.y * 64f - 16f, 64f);
        bool Covered(int x, int y) => front.HasTile(new Vector3Int(tile.x + x, -(tile.y + y), 0));
        bool can = item.kind == PlayerItemKind.WateringCan;
        if (direction is 1 or 3)
        {
            if (frame > 2) return !can && (direction == 1 ? Covered(1, -1) : Covered(-1, -1) && into < 32f);
            return can && frame == 1 && Covered(-1, -1) && into < 32f;
        }
        if (frame > 2) return Covered(0, 0) && into is > 16f and < 32f;
        return item.kind == PlayerItemKind.FishingRod && Covered(0, -1);
    }

    /// <summary>
    /// Object.drawWhenHeld: the item's square is 128 px above Farmer.Position and moves with the frame's
    /// featureYOffset; big craftables stand 64 px taller. It does not shake or jump with the farmer.
    /// </summary>
    private void DrawCarried(InventorySlot item, int direction)
    {
        if (!IsCarrying || playerAnimation != null && playerAnimation.ActiveAction.HasValue) return;
        Sprite sprite = item.itemData != null ? item.itemData.GetIcon() : item.inventoryIcon;
        if (sprite == null) sprite = item.inventoryIcon != null ? item.inventoryIcon : item.GetHeldSprite(direction);
        if (sprite == null) return;
        FarmerFrame frame = playerAnimation == null ? FarmerFrames.Standing(2, true) : playerAnimation.CurrentFrame;
        float ppu = sprite.pixelsPerUnit;
        // The bottom left corner: Position + (0, -64), y down.
        var corner = new Vector2(-0.5f + frame.X / 16f, 0.5f - (frame.Y + FarmerFrames.FeatureY(frame.Index)) / 16f);
        heldItem.enabled = true;
        heldItem.sprite = sprite;
        heldItem.transform.localPosition = corner + sprite.pivot / ppu;
        heldItem.transform.localRotation = Quaternion.identity;
        heldItem.sortingOrder = FarmerLayers.ItemFront;
    }

    public static bool IsTool(InventorySlot item)
    {
        if (item == null) return false;
        // Weapons and slingshots are held in the hand when used, never carried over the head.
        if (item.itemData is ToolData || item.itemData is MeleeWeaponData || item.itemData is SlingshotData) return true;
        if (item.itemData != null && item.itemData.itemId is "tool_MilkPail" or "tool_Shears") return true;
        return item.kind == PlayerItemKind.Hoe
            || item.kind == PlayerItemKind.Axe
            || item.kind == PlayerItemKind.Pickaxe
            || item.kind == PlayerItemKind.WateringCan
            || item.kind == PlayerItemKind.Sword
            || item.kind == PlayerItemKind.FishingRod
            || item.kind == PlayerItemKind.Shears
            || item.kind == PlayerItemKind.MilkPail
            || item.kind == PlayerItemKind.Pan;
    }

    // Positions below convert Stardew offsets from who.Position (4x pixels, Y down) to this
    // transform, whose origin is the body centre at Position + (32, -32): ((x - 32) / 64, -(y + 32) / 64).
    // Each value is the centre of the drawn sprite, which is how the swipe sprites are pivoted.

    /// <summary>Farmer.showToolSwipeEffect centres: animations sheet 18 up, 19 down, 15 sideways.</summary>
    private static readonly Vector3[] ToolSwipeCentres =
    {
        new(28f / 64f, 32f / 64f, 0f),   // Down: 128x128 at (-4, -128)
        new(52f / 64f, 36f / 64f, 0f),   // Right: 128x128 at (20, -132)
        new(0f, 68f / 64f, 0f),          // Up: 64x64 at (0, -132)
        new(-60f / 64f, 36f / 64f, 0f)   // Left: 128x128 at (-92, -132), flipped
    };

    /// <summary>Farmer.showSwordSwipe slash centres (Cursors 23x31, or 42x17 facing down, at 4x).</summary>
    private static readonly Vector3[] SwordSlashCentres =
    {
        new(-12f / 64f, -58f / 64f, 0f), // Down: 42x17 at (-64, -8)
        new(30f / 64f, -46f / 64f, 0f),  // Right: at (16, -48)
        new(14f / 64f, 34f / 64f, 0f),   // Up: at (0, -128), rotated 225 degrees
        new(-46f / 64f, -46f / 64f, 0f)  // Left: at (-60, -48), flipped
    };

    private static Sprite swordSlashSide, swordSlashDown;

    private void UpdateToolSwipe(InventorySlot item, int direction)
    {
        if (toolSwipe == null) return;
        toolSwipe.enabled = false;
        toolSwipe.color = Color.white;
        toolSwipe.transform.localRotation = Quaternion.identity;
        if (item == null || item.amount <= 0 || playerAnimation == null || EmptyHanded || Away) return;

        // The tools' swing and a club's smash (never the watering can) fire the swipe as frame 1 starts,
        // the rod's cast (FarmerSprite 295-298) as frame 2 does.
        if (playerAnimation.ActiveAction == FarmerAnimationAction.Tool && item.kind != PlayerItemKind.WateringCan)
            ShowToolSwipe(direction, playerAnimation.SinceFrame(1));
        else if (playerAnimation.ActiveAction == FarmerAnimationAction.Fishing && item.kind == PlayerItemKind.FishingRod)
            ShowToolSwipe(direction, playerAnimation.SinceFrame(2));
        // A dagger stabs (Punch): no slash arc.
        else if (playerAnimation.ActiveAction == FarmerAnimationAction.SwordSwipe) ShowSwordSlash(item, direction);
    }

    /// <summary>
    /// Farmer.showToolSwipeEffect: four frames of 40 ms (50 facing up), so three ticks each; 80 and 100
    /// when exhausted, five and six ticks.
    /// </summary>
    private void ShowToolSwipe(int direction, float seconds)
    {
        if (seconds < 0f) return;
        int ticks = !playerAnimation.SwingsSlowly ? 3 : direction == 2 ? 6 : 5;
        int frame = (int)(seconds * 60f) / ticks;
        if (frame >= 4) return;

        // The sprites are named after their art: "Up" is the tall downward slash (sheet 19) and
        // "Down" the small burst above the head (sheet 18), so facing down uses swipeUp.
        Sprite[] frames = direction == 0 ? swipeUp : direction == 2 ? swipeDown : swipeSide;
        if (frames == null || frames.Length <= frame || frames[frame] == null) return;
        toolSwipe.sprite = frames[frame];
        toolSwipe.enabled = true;
        toolSwipe.flipX = direction == 3;
        // Facing up the burst sits behind the farmer (standingY - 9); otherwise in front.
        SetSwipeOrder(behind: direction == 2);
        toolSwipe.transform.localPosition = ToolSwipeCentres[direction];
    }

    /// <summary>
    /// Farmer.showSwordSwipe: a half-transparent slash from Cursors on the last swing frame
    /// (and as long as it), fading by 0.07 a tick, pink for the Galaxy Sword.
    /// </summary>
    private void ShowSwordSlash(InventorySlot item, int direction)
    {
        float seconds = playerAnimation.SinceFrame(5);
        float alpha = 0.5f - 0.07f * (int)(seconds * 60f);
        if (seconds < 0f || alpha <= 0f) return;
        Texture2D cursors = StardewUiAtlas.Cursors;
        if (cursors == null) return;
        // Source rectangles use a top-left origin; Unity textures start at the bottom.
        swordSlashSide ??= AtlasSprites.Get(cursors, new Rect(518, cursors.height - 274 - 31, 23, 31),
            new Vector2(0.5f, 0.5f), 16f);
        swordSlashDown ??= AtlasSprites.Get(cursors, new Rect(503, cursors.height - 256 - 17, 42, 17),
            new Vector2(0.5f, 0.5f), 16f);

        toolSwipe.sprite = direction == 0 ? swordSlashDown : swordSlashSide;
        toolSwipe.enabled = true;
        toolSwipe.flipX = direction == 3;
        bool galaxy = item.itemData is MeleeWeaponData weapon && weapon.initialParentTileIndex == 4;
        toolSwipe.color = galaxy ? new Color(1f, 105f / 255f, 180f / 255f, alpha) : new Color(1f, 1f, 1f, alpha);
        // XNA rotation is clockwise; facing up the slash turns 3.926991 rad.
        if (direction == 2) toolSwipe.transform.localRotation = Quaternion.Euler(0f, 0f, -225f);
        SetSwipeOrder(behind: direction == 2);
        toolSwipe.transform.localPosition = SwordSlashCentres[direction];
    }

    private void SetSwipeOrder(bool behind) =>
        toolSwipe.sortingOrder = behind ? FarmerLayers.SwipeBehind : FarmerLayers.SwipeFront;

    internal void ShowRewardPose(Sprite itemSprite)
    {
        motor?.SetMovement(Vector2.zero);
        motor?.FaceTowards(Vector2.down);
        playerAnimation?.HoldReward();
        Vector3 feet = motor != null ? motor.StandingPosition : transform.position + Vector3.down * 0.75f;
        // Farmer.showHoldingItem: 2.5 s at Position + (0, -124), a craftable of 32 pixels standing on the same line,
        // a hat at Position + (-8, -124), all rising 0.1 px a tick; a sparkle (row 10) beside it does too.
        Vector2 size = itemSprite == null ? Vector2.one : (Vector2)itemSprite.bounds.size;
        bool hat = size.x > 1f && size.y < 1.5f;
        float bottom = hat ? 60f : 76f;
        DisplayItem(itemSprite, 2.5f, transform.InverseTransformPoint(feet + Vector3.up * (bottom / 64f + size.y / 2f)));
        displayRise = 0.1f * 60f / 64f;
        SheetAnimationEffect.Play(feet + new Vector3(32f, 80f) / 64f, 10, 8, 0.1f, Color.white, risePerTick: 0.1f);
    }

    internal void ShowCatchPose(Sprite fish, int fishId, string itemId = null)
    {
        motor?.FaceTowards(Vector2.down);
        // FishingRod shows frame 84 and draws the fish at 3x instead of 4x.
        playerAnimation?.Play(FarmerAnimationAction.ShowHoldingEdible, broadcast: false);
        if (itemId != null) playerAnimation?.Broadcast(FarmerAnimationAction.ShowHoldingEdible, itemId);
        Vector3 feet = motor != null ? motor.StandingPosition : transform.position + Vector3.down * 0.75f;
        float angle = fishId is 149 or 151 or 798 or 800 ? 0f : -135f;
        DisplayItem(fish, float.PositiveInfinity, transform.InverseTransformPoint(feet + CatchOffsetFromFeet), angle, 0.75f);
    }

    /// <summary>An item held at an offset from the feet (the pulled slingshot), turned by <paramref name="angle"/>.</summary>
    internal void ShowHeldAt(Sprite itemSprite, Vector2 offsetFromFeet, float duration, float angle = 0f)
    {
        Vector3 feet = motor != null ? motor.StandingPosition : transform.position + Vector3.down * 0.75f;
        DisplayItem(itemSprite, duration, transform.InverseTransformPoint(feet + (Vector3)offsetFromFeet), angle);
    }

    internal void ClearDisplayedItem() => displayedItem = null;

    private void DisplayItem(Sprite sprite, float duration, Vector3 position, float angle = 0f, float scale = 1f)
    {
        displayedItem = sprite;
        itemDisplayUntil = Time.time + duration;
        displayPosition = position;
        displayRotation = Quaternion.Euler(0f, 0f, angle);
        displayScale = scale;
        displayRise = 0f;
        displayedAt = Time.time;
    }

    public void ApplyCreatedFarmer(CreatedFarmer farmer)
    {
        if (farmer == null) return;
        Look?.DestroyBody();
        Look = FarmerLook.Of(farmer);
        layers?.Forget();
    }

    /// <summary>The colours of profiles saved before colours were kept as RGB.</summary>
    internal static Color OldHairColor(int index) => HairPalette[Mathf.Clamp(index, 0, HairPalette.Length - 1)];
    internal static Color OldEyeColor(int index) => EyePalette[Mathf.Clamp(index, 0, EyePalette.Length - 1)];

    private static readonly Color[] HairPalette =
    {
        new Color(0.47f, 0.28f, 0.17f), new Color(0.21f, 0.20f, 0.24f),
        new Color(0.88f, 0.70f, 0.29f), new Color(0.72f, 0.28f, 0.20f),
        new Color(0.27f, 0.53f, 0.79f), new Color(0.32f, 0.67f, 0.35f)
    };
    private static readonly Color[] EyePalette =
    {
        new Color(0.36f, 0.22f, 0.13f), new Color(0.24f, 0.45f, 0.78f),
        new Color(0.26f, 0.57f, 0.28f), new Color(0.48f, 0.51f, 0.55f),
        new Color(0.68f, 0.40f, 0.14f), new Color(0.49f, 0.34f, 0.62f)
    };

    private void OnDestroy()
    {
        layers?.Forget();
        Look?.DestroyBody();
    }
}
