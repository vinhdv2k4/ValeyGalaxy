using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// A mine monster (Monsters/Monster and its kinds): stats from Data/Monsters, the original's per-tick
/// movement (walking toward the farmer inside moveTowardPlayerThreshold, wandering outside it, the
/// fliers' turning flight, knockback that slides off by slipperiness), contact damage, hits, death
/// and the report of the kill to the server, which rolls the drops and gives the experience.
/// </summary>
public sealed class MineMonsterInstance : MonoBehaviour
{
    private readonly struct DropRule
    {
        public readonly int objectId;
        public readonly float chance;
        public readonly int minCount;
        public readonly int maxCount;

        public DropRule(int id, float probability, int min = 1, int max = 1)
        {
            objectId = id;
            chance = probability;
            minCount = min;
            maxCount = max;
        }
    }

    private static readonly Dictionary<int, ItemData> DropItems = new();
    private static readonly Dictionary<Texture2D, (Sprite[] Body, Sprite[] Faces)> SlimeSheets = new();
    private static readonly Dictionary<(Texture2D Sheet, Sprite Source), Sprite> VariantFrames = new();
    private static Texture2D springObjects;

    [SerializeField] private Sprite[] animationFrames = Array.Empty<Sprite>();
    [SerializeField, Min(1)] private int startingHealth = 24;
    [SerializeField, Min(0)] private int contactDamage = 5;
    [SerializeField, Min(0f)] private float movementSpeed = 0.8f;
    [SerializeField, Min(0.03f)] private float animationFrameSeconds = 0.18f;

    public int MineLevel { get; private set; }
    /// <summary>A monster that moves and animates itself (the Duggy) keeps only health, loot and contact damage here.</summary>
    internal bool SelfDriven { get; set; }
    internal int ContactDamage { get => contactDamage; set => contactDamage = value; }
    /// <summary>Monster.IsInvisible: underground, out of reach of weapons and bombs.</summary>
    internal bool Hidden { get; set; }
    internal Sprite[] Frames => animationFrames;

    /// <summary>Swaps the cycle of frames played (a walker turning to another row).</summary>
    internal void SetFrames(Sprite[] frames)
    {
        if (frames == null || frames.Length == 0) return;
        animationFrames = frames;
        animationFrame %= frames.Length;
        if (spriteRenderer != null) spriteRenderer.sprite = frames[animationFrame];
    }

    /// <summary>Shows one frame, for a self-driven monster.</summary>
    internal void ShowFrame(Sprite frame)
    {
        if (spriteRenderer != null && frame != null) spriteRenderer.sprite = frame;
    }
    internal CharacterMotor Target => target;
    public string MonsterKind { get; private set; }
    /// <summary>The Data/Monsters entry and floor adjustments this monster was built from.</summary>
    internal MineMonsterProfile Profile { get; private set; }
    internal bool IsSlime => MonsterKind is "GreenSlime" or "RedSlime" or "BigSlime";
    internal int Health => health;
    internal int MaxHealth { get; private set; }
    /// <summary>Tỉ lệ máu còn lại (0-1), để Shadow Shaman chọn con yếu nhất mà hồi.</summary>
    internal float HealthFraction => MaxHealth > 0 ? (float)health / MaxHealth : 1f;

    /// <summary>Hồi máu, không vượt quá máu tối đa.</summary>
    internal void Heal(int amount) => health = Mathf.Min(MaxHealth, health + Mathf.Max(0, amount));
    private int resilience;
    private double missChance;
    private IMonsterDeathHandler deathHandler;
    public bool HasSpecialItem { get; private set; }
    public bool IsRockDisguised => MonsterKind == nameof(MineMonsterSpawner.MineMonsterKind.RockCrab) ||
                                   MonsterKind == nameof(MineMonsterSpawner.MineMonsterKind.LavaCrab) ||
                                   MonsterKind == nameof(MineMonsterSpawner.MineMonsterKind.IridiumCrab);

    private static readonly Vector2 Footprint = new(0.72f, 0.72f);
    // The original runs 60 ticks a second, 64 pixels to a tile.
    private const float Tick = 1f / 60f, Px = 1f / 64f;
    private MineMonsterSpawner floor;
    private CharacterMotor target;
    private Collider2D targetCollider;
    private NetworkPlayerController targetController;
    private bool flies;
    private System.Random lootRandom;
    private bool lootDropped;
    private SpriteRenderer spriteRenderer, slimeFace;
    private Color baseColor = Color.white;
    private int health;
    private int animationFrame;
    private float nextFrameTime;
    private float hurtFlashUntil, hurtFlashStart;

    // ── Monster's movement state (px a tick, y up) ──
    private MonsterData data;
    private int speed, addedSpeed, threshold, slipperiness = 2;
    private double jitteriness;
    private Vector2 velocity;
    private bool walkingTowardPlayer = true, focused;
    private int moveDirection = -1;
    private bool lastStepHorizontal;
    private float tickClock, invincibleUntil, timeBeforeAIMovementAgain;
    // Bat / Fly / Ghost: the turning flight.
    private float rotation, targetRotation, extraVelocity, maxSpeed = 5f;
    private bool turningRight, seenPlayer;
    private int wasHitMs, spawningMs;
    // GreenSlime.
    private int readyToJump = -1, timeSinceLastJumpMs;
    private bool leftDrift, cute;
    // Grub's metamorphosis, Dust Spirit's hops, Squid Kid's fireballs.
    private int metamorphMs = 2000, lastFireballMs;
    private bool pupating, charging;
    private byte voice;
    private Sprite[] hauntedSkullFrames;
    // Character.yJumpOffset / yJumpVelocity (px, negative up) of the Dust Spirit's hops.
    private int yJumpOffset;
    private float yJumpVelocity;
    private bool runningAway;
    private float runningSince;
    // NPC.shakeTimer: the sprite drawn up to a pixel off each way while it runs.
    private float shakeUntil;
    // The drawn sprite sits on its own child so the shake, the hops and the ghost's bob move only the picture.
    private Transform visual;
    private SpriteRenderer shadow, heldObject;
    private float heldObjectBob;
    private UnityEngine.Rendering.Universal.Light2D glow;
    private Color glowColor;
    private static AudioSource flyBuzz;
    private static float flyBuzzVolume;

    /// <summary>NPC.shake(duration).</summary>
    internal void Shake(int milliseconds) => shakeUntil = Mathf.Max(shakeUntil, Time.time + milliseconds / 1000f);

    /// <summary>Skeleton / ShadowShaman.spottedPlayer: seen with a clear line of sight.</summary>
    internal bool Spotted { get; private set; }

    /// <summary>BigSlime.heldObject: the Pink Cake it carries (1% from mine area 40).</summary>
    internal bool HoldsCake { get; private set; }

    /// <summary>The flight's heading (Bat, Fly, Serpent rotation): 0 up, clockwise in radians.</summary>
    internal float FlightRotation => rotation;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null) spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        if (GetComponent<Collider2D>() == null)
        {
            var collider = gameObject.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
            collider.size = Footprint;
        }
        animationFrames ??= Array.Empty<Sprite>();
        for (int i = 0; i < animationFrames.Length; i++)
            animationFrames[i] = NpcSprites.AtWorldScale(animationFrames[i]);
        if (animationFrames != null && animationFrames.Length > 0)
            spriteRenderer.sprite = animationFrames[0];
    }

    /// <summary>
    /// A solid body for monsters that walk: the farmer cannot walk through them (the hit box
    /// stays a trigger). Gliders (bats, ghosts, flies, squid kids, serpents) fly over everything,
    /// as Monster.isGlider lets them, so they keep none.
    /// </summary>
    private void AddSolidBody()
    {
        if (transform.Find("Body") != null) return;
        if (GetComponent<Rigidbody2D>() == null)
        {
            var rigidbody = gameObject.AddComponent<Rigidbody2D>();
            rigidbody.bodyType = RigidbodyType2D.Kinematic;
        }
        var body = new GameObject("Body");
        body.transform.SetParent(transform, false);
        body.layer = gameObject.layer;
        body.AddComponent<BoxCollider2D>().size = Footprint * 0.9f;
    }

    /// <summary>Frames and stats for a monster built in code rather than from a prefab.</summary>
    internal void UseFrames(Sprite[] frames, int health, int damage)
    {
        animationFrames = frames;
        startingHealth = health;
        contactDamage = damage;
    }

    internal void Initialize(MineMonsterSpawner spawner, int level, string kind, bool hasSpecialItem,
        CharacterMotor chaseTarget, float speed = 0f)
    {
        MineLevel = level;
        MonsterKind = kind;
        HasSpecialItem = hasSpecialItem;
        floor = spawner;
        target = chaseTarget;
        targetCollider = target != null ? target.GetComponent<Collider2D>() : null;
        targetController = target != null ? target.GetComponent<NetworkPlayerController>() : null;
        // Monster.isGlider (Data/Monsters), and the Ghost's own.
        flies = kind is "Bat" or "FrostBat" or "Ghost" or "SquidKid" or "Fly" or "Serpent" or "CarbonGhost";
        // Bug.passThroughCharacters and its collidesWithOtherCharacters = false: no body to block the farmer.
        if (!flies && kind != "Bug") AddSolidBody();
        health = startingHealth + Mathf.Max(0, level / 20);
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null) spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        // The Duggy drives its own renderer.
        if (kind != "Duggy") MoveSpriteToChild();
        int seed = unchecked(level * 486187739 +
            Mathf.RoundToInt(transform.position.x * 100f) * 16777619 +
            Mathf.RoundToInt(transform.position.y * 100f));
        var rolls = new System.Random(seed ^ 5381);
        ApplyProfile(kind, level, rolls);
        if (kind is "GreenSlime" or "RedSlime")
        {
            baseColor = SlimeColor(level, hasSpecialItem, new System.Random(seed ^ 9176));
            SetSlimeFrames();
        }
        // The Skull Cavern's purple slimes and big slimes: BlueViolet, each channel shifted up to 20;
        // BigSlime then darkens it to 70-100%.
        if (Profile.Tint is Color tint)
        {
            var shift = new System.Random(seed ^ 4127);
            if (Profile.TintFixed) baseColor = tint;
            else
            {
                baseColor = new Color(Mathf.Clamp01(tint.r + shift.Next(-20, 21) / 255f),
                    Mathf.Clamp01(tint.g + shift.Next(-20, 21) / 255f), Mathf.Clamp01(tint.b + shift.Next(-20, 21) / 255f), 1f);
                if (kind == "BigSlime") baseColor *= shift.Next(7, 11) / 10f;
            }
        }
        ApplyWalkCycle(kind);
        if (animationFrames.Length > 0) spriteRenderer.sprite = animationFrames[0];
        spriteRenderer.color = baseColor;
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
        nextFrameTime = Time.time + animationFrameSeconds;
        lootRandom = new System.Random(seed);
        lootDropped = false;
        InitializeMovement(kind, rolls);
        // spawnFlyingMonsterOffScreen: the fliers coming in from the screen's edge are focusedOnFarmers.
        if (speed > 0f) focused = true;
        // DustSpirit, Ghost: Game1.shadowTexture under them (the others hide theirs or have none drawn here).
        if (kind is "DustSpirit" or "Ghost" or "CarbonGhost") AddShadow();
        if (kind is "Ghost" or "CarbonGhost") AddGhostLight(kind == "CarbonGhost");
        // BigSlime(position, mineArea): heldObject Pink Cake 1% from area 40, drawn bobbing inside it.
        if (kind == "BigSlime" && level >= 40 && rolls.NextDouble() < 0.01) AddHeldCake();
    }

    private bool prismatic;
    private int specialNumber;

    /// <summary>GreenSlime.makePrismatic: the Wizard's order hunts it; the server gives its jelly.</summary>
    internal void MakePrismatic()
    {
        prismatic = true;
        specialNumber = UnityEngine.Random.Range(0, 100);
        health = MaxHealth = 1000;
        contactDamage = 35;
        HasSpecialItem = false;
    }

    private void MoveSpriteToChild()
    {
        if (visual != null) return;
        SpriteRenderer root = spriteRenderer;
        var child = new GameObject("Sprite");
        child.transform.SetParent(transform, false);
        child.layer = gameObject.layer;
        visual = child.transform;
        var drawn = child.AddComponent<SpriteRenderer>();
        drawn.sprite = root.sprite;
        drawn.sharedMaterial = root.sharedMaterial;
        drawn.sortingLayerID = root.sortingLayerID;
        drawn.sortingOrder = root.sortingOrder;
        drawn.color = root.color;
        drawn.flipX = root.flipX;
        root.enabled = false;
        spriteRenderer = drawn;
    }

    private void AddShadow()
    {
        Texture2D texture = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        if (texture == null) return;
        var go = new GameObject("Shadow");
        go.transform.SetParent(transform, false);
        shadow = go.AddComponent<SpriteRenderer>();
        shadow.sprite = AtlasSprites.FromTop(texture, 0, 0, texture.width, texture.height, new Vector2(0.5f, 0.5f));
        shadow.sharedMaterial = spriteRenderer.sharedMaterial;
        shadow.sortingLayerID = spriteRenderer.sortingLayerID;
    }

    /// <summary>
    /// Ghost.updateAnimation: a LightSource that follows it, the cauldron's green light (type 5, White x 0.7),
    /// the Carbon Ghost the sconce (type 4, (80, 30, 0)); a light takes its colour off the darkness.
    /// </summary>
    private void AddGhostLight(bool carbon)
    {
        Sprite mask = LightMasks.For(carbon ? 4 : 5);
        var go = new GameObject("Ghost Light");
        go.transform.SetParent(transform, false);
        go.SetActive(false);
        glow = go.AddComponent<UnityEngine.Rendering.Universal.Light2D>();
        glow.blendStyleIndex = 0;
        glow.overlapOperation = UnityEngine.Rendering.Universal.Light2D.OverlapOperation.Additive;
        if (mask != null)
        {
            glow.lightType = UnityEngine.Rendering.Universal.Light2D.LightType.Sprite;
            glow.lightCookieSprite = mask;
            glow.falloffIntensity = 0f;
        }
        else
        {
            glow.lightType = UnityEngine.Rendering.Universal.Light2D.LightType.Point;
            glow.pointLightOuterRadius = MapLightingData.LightRadius(carbon ? 4 : 5);
            glow.pointLightInnerRadius = glow.pointLightOuterRadius * 0.08f;
            glow.falloffIntensity = 0.75f;
        }
        glow.intensity = 1f;
        glowColor = carbon ? new Color32(80, 30, 0, 255) : new Color(0.7f, 0.7f, 0.7f, 1f);
        go.SetActive(true);
    }

    private void AddHeldCake()
    {
        HoldsCake = true;
        ItemData cake = GetDropItem(221);
        if (cake == null || cake.icon == null) return;
        var go = new GameObject("Held Object");
        go.transform.SetParent(visual != null ? visual : transform, false);
        heldObject = go.AddComponent<SpriteRenderer>();
        heldObject.sprite = cake.icon;
        heldObject.sharedMaterial = spriteRenderer.sharedMaterial;
        heldObject.sortingLayerID = spriteRenderer.sortingLayerID;
    }

    /// <summary>The constructors' movement settings: slipperiness, who walks toward the farmer, the fliers' limits.</summary>
    private void InitializeMovement(string kind, System.Random rolls)
    {
        facing = 2;
        switch (kind)
        {
            case "GreenSlime" or "RedSlime":
                slipperiness = 3;
                leftDrift = rolls.NextDouble() < 0.5;
                break;
            case "BigSlime": slipperiness = 3; break;
            case "Bat" or "FrostBat":
                // Bat(position, mineLevel): slipperiness 20 +- 5; Iridium Bats fly faster, the Haunted Skull fastest.
                slipperiness = 20 + rolls.Next(-5, 6);
                walkingTowardPlayer = false;
                if (MineLevel == 77377) { extraVelocity = 3f; maxSpeed = 8f; }
                else if (MineLevel >= 171) extraVelocity = 1f;
                break;
            case "Fly":
                slipperiness = 24 + rolls.Next(-10, 10);
                walkingTowardPlayer = false;
                spawningMs = 1000;
                break;
            case "Ghost" or "CarbonGhost": slipperiness = 8; walkingTowardPlayer = false; break;
            case "Serpent": slipperiness = 24 + rolls.Next(10); walkingTowardPlayer = false; break;
            case "SquidKid": walkingTowardPlayer = false; break;
            case "RockGolem": slipperiness = 2; jitteriness = 0; walkingTowardPlayer = false; break;
            case "Skeleton": jitteriness = 0; walkingTowardPlayer = false; break;
            case "DustSpirit":
                walkingTowardPlayer = false;
                voice = (byte)rolls.Next(1, 24);
                transform.localScale = Vector3.one * (rolls.Next(75, 101) / 100f);
                break;
            case "Bug":
                // Bug(position, facing, mine): walks straight in its facing; the Armored Bug takes no knockback.
                walkingTowardPlayer = false;
                facing = rolls.Next(4);
                moveDirection = facing;
                if (Profile != null && Profile.Armored) slipperiness = -1;
                break;
            case "Grub":
                leftDrift = rolls.NextDouble() < 0.5;
                facing = rolls.Next(4);
                break;
        }
    }

    /// <summary>
    /// The facing-down cycle each prefab monster plays: Character.animateInFacingDirection / AnimateDown
    /// runs frames 0-3 at Monster.resetAnimationSpeed's interval, 175 - (speed - 2) x 20 ms (Bug 40);
    /// Bat.updateAnimation Animate(0, 4, 80), Fly Animate(.., 4, 75).
    /// </summary>
    private void ApplyWalkCycle(string kind)
    {
        float walk = ((kind == "Bug" ? 40 : 175) - (speed - 2) * 20) / 1000f;
        // Mummy and Pepper Rex walk with AnimateDown/Right/Up/Left.
        if (kind is "Mummy" or "PepperRex") { animationFrameSeconds = walk; return; }
        float? seconds = kind switch
        {
            "Bat" or "FrostBat" => 0.08f,
            "Fly" => 0.075f,
            "DustSpirit" or "Bug" or "Ghost" or "CarbonGhost" or "IridiumCrab" or "Grub" or "LavaCrab" or "MetalHead" or "RockCrab"
                or "RockGolem" or "ShadowBrute" or "ShadowShaman" or "Skeleton" or "SquidKid" or "GreenSlime" or "RedSlime" => walk,
            _ => null
        };
        if (seconds == null) return;
        animationFrameSeconds = Mathf.Max(0.03f, seconds.Value);
        if (kind is not ("Bat" or "FrostBat" or "DustSpirit" or "GreenSlime" or "RedSlime"))
        {
            // Character.animateInFacingDirection: rows down, right, up, left (Fly: Animate(facing
            // 0 ? 8 : 2 ? 0 : facing * 4)); cut from the whole sheet when it holds them.
            sheetFrames = SheetFrames(animationFrames.Length > 0 ? animationFrames[0] : null);
            directional = sheetFrames != null && sheetFrames.Length >= 16;
        }
        else if (kind is "Bat" or "FrostBat") sheetFrames = SheetFrames(animationFrames.Length > 0 ? animationFrames[0] : null);
        crab = IsRockDisguised && directional && sheetFrames.Length >= 20;
        if (crab)
        {
            // RockCrab: 40% wait in their shells until a pickaxe opens them (Iridium Crabs always,
            // and only notice the farmer a tile away); five pickaxe hits break the shell.
            crabWaiter = kind == "IridiumCrab" || UnityEngine.Random.value < 0.4f;
            crabThreshold = kind == "IridiumCrab" ? 1 : 3;
            crabShellHealth = 5;
            crabShellGone = false;
        }
        // RockGolem: a stone (frame 16) until the farmer comes within 3 tiles, then wakes (16-23 at 75 ms).
        golemAsleep = kind == "RockGolem" && directional && sheetFrames.Length >= 24;
        golemWakeStart = -1f;
        facing = 2;
        if (directional) animationFrames = MonsterSheets.Slice(sheetFrames, 0, 4);
        else if (animationFrames.Length > 4) animationFrames = animationFrames[..4];
        if (golemAsleep) animationFrames = new[] { sheetFrames[16] };
        animationFrame = 0;
    }

    private static readonly Dictionary<Texture2D, Sprite[]> CutSheets = new();
    private Sprite[] sheetFrames;
    private bool directional, crab, crabWaiter, crabShellGone, golemAsleep, moving;
    private int facing = 2, crabShellHealth, crabThreshold;
    private float golemWakeStart = -1f;
    private string shownState;

    /// <summary>Every cell of the sheet the first frame comes from, the frame's size and pivot.</summary>
    private static Sprite[] SheetFrames(Sprite first)
    {
        Texture2D sheet = first != null ? first.texture : null;
        if (sheet == null) return null;
        if (CutSheets.TryGetValue(sheet, out var cut)) return cut;
        Rect rect = first.rect;
        int width = Mathf.RoundToInt(rect.width), height = Mathf.RoundToInt(rect.height);
        int columns = sheet.width / Mathf.Max(1, width), rows = sheet.height / Mathf.Max(1, height);
        var pivot = new Vector2(first.pivot.x / rect.width, first.pivot.y / rect.height);
        cut = new Sprite[columns * rows];
        for (int i = 0; i < cut.Length; i++)
            cut[i] = Sprite.Create(sheet, new Rect(i % columns * width, sheet.height - (i / columns + 1) * height, width, height),
                pivot, first.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        CutSheets[sheet] = cut;
        return cut;
    }

    /// <summary>NPC.withinPlayerThreshold: the farmer's tile within <paramref name="tiles"/> on both axes.</summary>
    private bool WithinTiles(int tiles)
    {
        if (target == null) return false;
        Vector2 offset = (Vector2)target.StandingPosition - (Vector2)transform.position;
        return Mathf.Abs(Mathf.Round(offset.x)) <= tiles && Mathf.Abs(Mathf.Round(offset.y)) <= tiles;
    }

    private bool CrabHidden => crab && !crabShellGone && ((crabWaiter && crabShellHealth > 4) || !WithinTiles(crabThreshold));

    /// <summary>Picks the frames for the monster's state and the way it moves.</summary>
    private void UpdateFrames()
    {
        if (SelfDriven) return;
        if (hauntedSkullFrames != null)
        {
            // Bat.drawAboveAllLayers: the skull's facing pair, blinking every 250 ms once it has seen the farmer.
            int pair = Mathf.Abs(velocity.x) > Mathf.Abs(velocity.y) ? (velocity.x > 0f ? 1 : 3) : (velocity.y > 0f ? 0 : 2);
            int index = pair * 2 + (seenPlayer && Time.time * 1000f % 500f < 250f ? 1 : 0);
            if (index < hauntedSkullFrames.Length) spriteRenderer.sprite = hauntedSkullFrames[index];
            return;
        }
        string state;
        Sprite[] frames;
        if (MonsterKind is "Bat" or "FrostBat" && !seenPlayer && sheetFrames != null && sheetFrames.Length > 4)
        {
            // Bat.updateAnimation: frame 4, still, until the farmer comes within six tiles.
            state = "asleep"; frames = new[] { sheetFrames[4] };
        }
        else if (MonsterKind is "Bat" or "FrostBat") { state = "flap"; frames = baseFrames ?? animationFrames; }
        else if (MonsterKind == "Grub" && directional && sheetFrames.Length >= 20 && (pupating || GrubMetamorphosing && metamorphMs <= 0))
        {
            // Grub: Animate(16, 4, 125) into the cocoon, then held on its last frame.
            state = pupating ? "cocoon" : "pupate";
            frames = pupating ? new[] { sheetFrames[19] } : MonsterSheets.Slice(sheetFrames, 16, 4);
        }
        else if (!directional) return;
        else if (golemAsleep)
        {
            if (golemWakeStart < 0f)
            {
                if (WithinTiles(3)) { golemWakeStart = Time.time; GameAudio.Play("rockGolemSpawn"); }
                state = "stone"; frames = new[] { sheetFrames[16] };
            }
            else
            {
                int frame = 16 + Mathf.FloorToInt((Time.time - golemWakeStart) / 0.075f);
                if (frame >= 24)
                {
                    // Awake: moveTowardPlayerThreshold 16, jitteriness 0.01, walking toward the farmer.
                    golemAsleep = false; threshold = 16; jitteriness = 0.01; walkingTowardPlayer = true;
                    UpdateFrames(); return;
                }
                state = "wake" + frame; frames = new[] { sheetFrames[frame] };
            }
        }
        else if (crab && crabShellGone) { state = "bare"; frames = MonsterSheets.Slice(sheetFrames, 16, 4); }
        else if (crab && (CrabHidden || !moving)) { state = "shell" + facing; frames = new[] { sheetFrames[RowStart(facing)] }; }
        else if (crab) { state = "crawl" + facing; frames = MonsterSheets.Slice(sheetFrames, RowStart(facing) + 1, 3); }
        else { state = "walk" + facing; frames = MonsterSheets.Slice(sheetFrames, RowStart(facing), 4); }
        if (state == shownState) return;
        shownState = state;
        SetFrames(frames);
        animationFrame = 0;
        if (spriteRenderer != null) spriteRenderer.sprite = frames[0];
    }

    private Sprite[] baseFrames;

    // AnimateDown 0, AnimateRight 4, AnimateUp 8, AnimateLeft 12.
    private static int RowStart(int facing) => facing switch { 0 => 8, 1 => 4, 3 => 12, _ => 0 };

    /// <summary>
    /// RockCrab.hitWithTool with a pickaxe: "hammer", one shell point off, it stops waiting and is
    /// pushed away; the last point breaks the shell ("stoneCrack" and stone chunks).
    /// </summary>
    internal bool HitShellWithPickaxe(Vector2 from)
    {
        if (!crab || crabShellGone || health <= 0) return false;
        GameAudio.Play("hammer");
        crabShellHealth--;
        crabWaiter = false;
        Shake(500);
        SetTrajectory(((Vector2)transform.position - from).normalized * 16f);
        if (crabShellHealth <= 0)
        {
            crabShellGone = true;
            GameAudio.Play("stoneCrack");
            RadialDebris.Spawn(transform.position, 14, UnityEngine.Random.Range(2, 7) + UnityEngine.Random.Range(2, 7));
        }
        return true;
    }

    /// <summary>Monster.parseMonsterInfo with the floor's constructor adjustments, and the variant's sheet.</summary>
    private void ApplyProfile(string kind, int level, System.Random rolls)
    {
        Profile = MineMonsterProfile.For(kind, level);
        data = MonsterData.For(Profile.DataName);
        if (data != null)
        {
            int baseHealth = data.Health, baseDamage = data.Damage;
            resilience = data.Resilience;
            missChance = data.MissChance;
            // parseMonsterInfo: once a farmer has reached the mines' bottom, mine monsters get half
            // again their resilience, double the miss chance, up to double health and +50% damage.
            if (data.MineMonster && ReachedMineBottom())
            {
                resilience += resilience / 2;
                missChance *= 2;
                baseHealth += rolls.Next(0, baseHealth);
                baseDamage += rolls.Next(0, baseDamage / 2);
            }
            health = Profile.HealthOverride > 0 ? Profile.HealthOverride : baseHealth * Profile.HealthMultiplier;
            contactDamage = baseDamage * Profile.DamageMultiplier;
            health = (int)(health * Profile.HealthScale);
            contactDamage = (int)(contactDamage * Profile.DamageScale);
            speed = data.Speed;
            threshold = data.Threshold;
            jitteriness = data.Jitteriness;
        }
        // GreenSlime: a slime carrying a special item has triple health and double damage; a cute one
        // (49%) a quarter more health and one more damage.
        if (HasSpecialItem && kind is "GreenSlime" or "RedSlime")
        {
            health *= 3;
            contactDamage *= 2;
        }
        if (kind is "GreenSlime" or "RedSlime" && rolls.NextDouble() < 0.49)
        {
            cute = true;
            health += health / 4;
            contactDamage++;
        }
        MaxHealth = health;
        deathHandler = GetComponent<IMonsterDeathHandler>();
        if (string.IsNullOrEmpty(Profile.Sheet) || animationFrames.Length == 0) return;
        if (Profile.Sheet == "Haunted Skull")
        {
            // Characters/Monsters/Haunted Skull: 16x16 cells, two a facing.
            hauntedSkullFrames = MonsterSheets.Frames("Haunted Skull", 16, 16, 0.5f);
            return;
        }
        var sheet = Resources.Load<Texture2D>("Monsters/Sheets/" + Profile.Sheet);
        if (sheet == null) return;
        var frames = new Sprite[animationFrames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            Sprite source = animationFrames[i];
            if (source == null) continue;
            // Shared by every monster of this variant: one set per sheet, not one per spawn (they were never freed).
            if (!VariantFrames.TryGetValue((sheet, source), out var variant))
            {
                variant = Sprite.Create(sheet, source.rect,
                    new Vector2(source.pivot.x / source.rect.width, source.pivot.y / source.rect.height),
                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                VariantFrames.Add((sheet, source), variant);
            }
            frames[i] = variant;
        }
        animationFrames = frames;
    }

    /// <summary>Monster.maxTimesReachedMineBottom() >= 1.</summary>
    private static bool ReachedMineBottom() =>
        (LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.deepestMineFloor ?? 0) >= 120;

    private static Color SlimeColor(int level, bool special, System.Random random)
    {
        // GreenSlime's mine constructor colors the same neutral body sheet by mine band.
        if (level == 77377)
        {
            byte gray = (byte)random.Next(120, 200);
            return new Color32(gray, gray, gray, 255);
        }
        if (special && level % 5 is not (0 or 1))
        {
            if (level < 40) return new Color32(143, 178, 0, 255);
            if (level < 80) return Color.black;
            return new Color32(35, 7, 35, 255);
        }
        byte channel = (byte)random.Next(200, 256);
        byte low = (byte)(channel / random.Next(2, 10));
        byte inverse = (byte)(255 - channel);
        if (level < 40)
            return new Color32(low, channel, random.NextDouble() < 0.01 ? (byte)255 : inverse, 255);
        if (level < 80)
            return new Color32(random.NextDouble() < 0.01 ? (byte)180 : low,
                random.NextDouble() < 0.1 ? (byte)255 : (byte)(255 - channel / 3), channel, 255);
        return new Color32(channel, random.NextDouble() < 0.01 ? (byte)255 : inverse, low, 255);
    }

    private Sprite[] slimeFaces;

    private void SetSlimeFrames()
    {
        if (animationFrames.Length == 0 || animationFrames[0] == null) return;
        Texture2D sheet = animationFrames[0].texture;
        if (sheet == null || sheet.width < 64 || sheet.height < 168) return;
        if (!SlimeSheets.TryGetValue(sheet, out var frames))
        {
            // Body frames 0-3 and the jump's 16-19 (row 4); the faces at (32 | 48, 120 | 144).
            var body = new Sprite[8];
            for (int frame = 0; frame < 4; frame++)
            {
                body[frame] = SlimeSprite(16 * frame, 0);
                body[4 + frame] = SlimeSprite(16 * frame, 96);
            }
            frames = (body, new[] { SlimeSprite(32, 120), SlimeSprite(48, 120), SlimeSprite(32, 144), SlimeSprite(48, 144) });
            SlimeSheets.Add(sheet, frames);
        }
        animationFrames = frames.Body[..4];
        slimeJumpFrames = frames.Body[4..];
        slimeFaces = frames.Faces;
        // The original draws the face separately in white over the tinted body.
        var face = new GameObject("Slime Face");
        face.transform.SetParent(visual != null ? visual : transform, false);
        slimeFace = face.AddComponent<SpriteRenderer>();
        slimeFace.sprite = slimeFaces[0];
        slimeFace.sharedMaterial = spriteRenderer.sharedMaterial;

        Sprite SlimeSprite(int x, int y) => Sprite.Create(sheet, new Rect(x, sheet.height - y - 24, 16, 24),
            new Vector2(0.5f, 1f / 3f), 16, 0, SpriteMeshType.FullRect);
    }

    private Sprite[] slimeJumpFrames;

    /// <summary>
    /// Offline only: the Data/Monsters drops rolled here. Online the server rolls monsterDrop when the
    /// kill is reported, and the items it put in the bag fly to the farmer.
    /// </summary>
    public void DropLoot(ItemData specialFloorReward = null)
    {
        if (lootDropped) return;
        lootDropped = true;
        if (HasSpecialItem)
        {
            // MineShaft.monsterDrop: the special item instead of everything else.
            ItemData reward = specialFloorReward != null ? specialFloorReward : CreateSpecialFloorReward();
            if (reward != null) WorldItemDrop.Spawn(reward, 1, transform.position, UnityEngine.Random.insideUnitCircle);
            return;
        }
        var data = Profile != null ? MonsterData.For(Profile.DataName) : null;
        if (data == null || MineLevel == 77377 && MonsterKind == "Bat") return;
        foreach (var drop in data.Drops)
        {
            if (lootRandom.NextDouble() >= drop.Chance) continue;
            // A negative index is a resource debris of 1-3 (Debris type 4 Coal, 6 Gold Ore...).
            int objectId = drop.ObjectId switch { -4 => 382, -6 => 384, -10 => 386, -12 => 388, -14 => 390, var id => id };
            int count = drop.ObjectId < 0 ? lootRandom.Next(1, 4) : 1;
            ItemData item = GetDropItem(objectId);
            if (item != null) WorldItemDrop.Spawn(item, count, transform.position, UnityEngine.Random.insideUnitCircle);
        }
    }

    public void TakeDamage(int damage, Vector2 knockbackDirection) => TakeDamage(damage, knockbackDirection, false, false);

    /// <summary>Monster.isInvincible: the countdown after a weapon hit or a parry is still running.</summary>
    internal bool IsInvincible => Time.time < invincibleUntil;

    /// <summary>Monster.isGlider: weapons reach it through walls (GameLocation.isMonsterDamageApplicable).</summary>
    internal bool IsGlider => flies;

    /// <summary>
    /// Monster.stunTime, set by every weapon hit: 50 ms for the dagger flurry's early stabs, else 0.
    /// While stunned the monster neither thinks nor moves (Monster.update / MovePosition).
    /// </summary>
    internal int StunMs { set => stunMs = Mathf.Max(0, value); }
    private int stunMs;

    /// <summary>
    /// Monster.handleParried: a monster that was moving takes half the blocked blow back (damageMonster
    /// with no knockback); then its velocity turns round, x2 for a glider and x3.5 for the others, and it
    /// is invincible for 450 ms.
    /// </summary>
    internal void Parried(int damage, CharacterMotor farmer, NetworkCharacterStats stats)
    {
        if (health <= 0) return;
        Vector2 was = velocity;
        if (was != Vector2.zero && farmer != null)
            MineMonsterSpawner.Strike(farmer, this, MeleeHit.Parry(damage), stats, 0);
        if (this == null || health <= 0) return;
        velocity = -was * (flies ? 2f : 3.5f);
        invincibleUntil = Time.time + 0.45f;
        hurtFlashStart = Time.time;
        hurtFlashUntil = invincibleUntil;
    }

    /// <summary>
    /// GameLocation.damageMonster on this monster: nothing while it is invincible from the last weapon
    /// hit; the kind's takeDamage (resilience off, the miss roll, an Armored Bug shrugs off weapons, a
    /// death handler such as the Mummy may refuse to die); the knockback trajectory, the weapon's
    /// invincibility (450 / 2 ms, a dagger's 450 / 3), chunks shed. Returns what was dealt (-1 a miss).
    /// </summary>
    internal int TakeDamage(int damage, Vector2 knockbackDirection, bool isBomb, bool crit,
        double addedPrecision = 0, float knockback = 1f, int invincibleMs = 0, int? shownAmount = null)
    {
        if (!isActiveAndEnabled || health <= 0 || Hidden || Time.time < invincibleUntil) return 0;
        if (Profile != null && Profile.Armored && !isBomb)
        {
            GameAudio.Play("crafting");
            return 0;
        }
        // RockCrab.takeDamage: a bomb blows the shell off; a crab sitting in its shell takes nothing.
        if (crab && isBomb) { crabShellGone = true; crabWaiter = false; }
        if (crab && !crabShellGone && (CrabHidden || !moving))
        {
            GameAudio.Play("crafting");
            DamageNumbers.Show(transform.position, 0, false);
            return 0;
        }
        if (deathHandler != null && !deathHandler.CanBeHurt(isBomb))
        {
            DamageNumbers.Show(transform.position, -1, false);
            return -1;
        }
        // Utility.getAwayFromPlayerTrajectory: each axis (50 +- 20) px, times the weapon's knockback.
        Vector2 away = knockbackDirection.sqrMagnitude > 0.0001f ? knockbackDirection.normalized : Vector2.zero;
        Vector2 trajectory = new Vector2(away.x * (50 + UnityEngine.Random.Range(-20, 20)),
            away.y * (50 + UnityEngine.Random.Range(-20, 20))) * Mathf.Max(0f, knockback);
        // damageMonster: with no knockback modifier the trajectory is the monster's own velocity.
        if (knockback <= 0f) trajectory = velocity;
        if (slipperiness == -1) trajectory = Vector2.zero;
        // Grub.takeDamage: the cocoon takes nothing, "slimeHit" then "crafting", half the push.
        if (MonsterKind == "Grub" && pupating)
        {
            GameAudio.Play("slimeHit");
            GameAudio.Play("crafting");
            SetTrajectory(trajectory / 2f);
            return 0;
        }
        int dealt = CombatMath.MonsterTakes(damage, resilience, missChance, addedPrecision);
        // The Thorns Ring's Debris shows the reflected amount, not what got through.
        DamageNumbers.Show(transform.position, dealt >= 0 && shownAmount.HasValue ? shownAmount.Value : dealt, crit);
        if (invincibleMs > 0) invincibleUntil = Time.time + invincibleMs / 1000f;
        if (dealt < 0) return -1;
        health -= dealt;
        if (invincibleMs > 0)
        {
            // setInvincibleCountdown -> startGlowing(red, rate 0.25).
            hurtFlashStart = Time.time;
            hurtFlashUntil = Time.time + invincibleMs / 1000f;
        }
        OnHit(trajectory);
        if (health > 0)
        {
            // damageMonster: a hit that lands sheds 1-2 chunks.
            if (dealt > 0) ShedChunks(UnityEngine.Random.Range(1, 3), 1f);
            return dealt;
        }
        if (deathHandler != null && deathHandler.PreventDeath(isBomb))
        {
            health = MaxHealth;
            return dealt;
        }
        Die();
        return dealt;
    }

    /// <summary>The kind's takeDamage after the hit lands: its sound, its knockback, what it changes.</summary>
    private void OnHit(Vector2 trajectory)
    {
        bool dying = health <= 0;
        switch (MonsterKind)
        {
            case "GreenSlime" or "RedSlime":
                // GreenSlime.takeDamage: a cute slime may get angry (2.5%): +50% damage, focused on the farmer.
                if (cute && UnityEngine.Random.value < 0.025f)
                {
                    if (!focused)
                    {
                        contactDamage += contactDamage / 2;
                        Shake(1000);
                    }
                    focused = true;
                }
                slipperiness = 3;
                SetTrajectory(trajectory);
                GameAudio.Play("slimeHit");
                readyToJump = -1;
                walkingTowardPlayer = true;
                break;
            case "BigSlime":
                slipperiness = 3;
                SetTrajectory(trajectory);
                GameAudio.Play("hitEnemy");
                break;
            case "Grub":
                GameAudio.Play("slimeHit");
                slipperiness = 4;
                SetTrajectory(trajectory);
                break;
            case "RockGolem":
                // RockGolem.takeDamage: focused, walking toward the farmer; full knockback.
                focused = true;
                walkingTowardPlayer = true;
                SetTrajectory(trajectory);
                if (!dying) GameAudio.Play("rockGolemHit");
                GameAudio.Play("hitEnemy");
                break;
            case "LavaCrab" or "IridiumCrab" or "RockCrab":
                slipperiness = 3;
                SetTrajectory(trajectory);
                GameAudio.Play("hitEnemy");
                break;
            case "Ghost" or "CarbonGhost":
                // Ghost.takeDamage: no hit sound, full knockback, slower afterwards.
                slipperiness = 8;
                SetTrajectory(trajectory);
                addedSpeed = -1;
                break;
            case "SquidKid":
                SetTrajectory(trajectory);
                GameAudio.Play("hitEnemy");
                break;
            case "MetalHead":
                SetTrajectory(trajectory / 3f);
                GameAudio.Play("clank");
                break;
            case "ShadowBrute" or "ShadowShaman":
                GameAudio.Play("shadowHit");
                SetTrajectory(trajectory / 3f);
                GameAudio.Play("hitEnemy");
                break;
            case "Skeleton":
                slipperiness = 3;
                GameAudio.Play("skeletonHit");
                SetTrajectory(trajectory / 3f);
                GameAudio.Play("hitEnemy");
                break;
            case "Serpent":
                SetTrajectory(trajectory / 3f);
                wasHitMs = 500;
                GameAudio.Play("serpentHit");
                addedSpeed = UnityEngine.Random.Range(-1, 1);
                break;
            case "Duggy":
                // Duggy.takeDamage: no knockback.
                GameAudio.Play("hitEnemy");
                break;
            case "Bat" or "FrostBat" or "Fly":
                seenPlayer = true;
                wasHitMs = 500;
                SetTrajectory(trajectory / 3f);
                GameAudio.Play("hitEnemy");
                addedSpeed = UnityEngine.Random.Range(-1, 1);
                break;
            default:
                SetTrajectory(trajectory / 3f);
                GameAudio.Play("hitEnemy");
                break;
        }
    }

    /// <summary>Monster.doSetTrajectory: each axis replaces the velocity when it is stronger.</summary>
    private void SetTrajectory(Vector2 trajectory)
    {
        if (Mathf.Abs(trajectory.x) > Mathf.Abs(velocity.x)) velocity.x = trajectory.x;
        if (Mathf.Abs(trajectory.y) > Mathf.Abs(velocity.y)) velocity.y = trajectory.y;
    }

    /// <summary>
    /// The death branch of damageMonster: the kind's death animation and sound, the kill reported to the
    /// server (slay quests, slayer counts, Combat experience, monsterDrop), the rings' onMonsterSlay,
    /// MineShaft.monsterDrop's ladder.
    /// </summary>
    private void Die()
    {
        Vector3 position = transform.position;
        DeathAnimation();
        var online = LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>() ??
            FindFirstObjectByType<OnlineGameState>();
        int tileX = Mathf.FloorToInt(position.x), tileY = Mathf.FloorToInt(-position.y);
        Color32 color = baseColor;
        int slimeColor = MonsterKind is "GreenSlime" or "RedSlime" ? color.r << 16 | color.g << 8 | color.b : -1;
        bool reported = online != null && online.ReportMonsterKill(prismatic ? "PrismaticSlime" : MonsterKind, MineLevel, tileX, tileY, HasSpecialItem,
            slimeColor, finds => MineFinds.Show(finds, position), HoldsCake);
        if (!reported) DropLoot();
        // Ring.onMonsterSlay: the local farmer's rings react to the kill. Hot Java's coffee joins the
        // drops the server rolls for a reported kill; only offline is it dropped here.
        var killer = online != null ? online.GetComponent<NetworkCharacterStats>() : null;
        if (killer != null)
            foreach (int objectId in killer.OnMonsterSlain(this))
            {
                if (reported) continue;
                ItemData extra = GetDropItem(objectId);
                if (extra != null) WorldItemDrop.Spawn(extra, 1, position, UnityEngine.Random.insideUnitCircle);
            }
        deathHandler?.OnDeath();
        MineManager.OnMonsterKilled(position);
        Destroy(gameObject);
    }

    /// <summary>Monster.deathAnimation: sharedDeathAnimation (chunks) and localDeathAnimation (sound, poofs) by kind.</summary>
    private void DeathAnimation()
    {
        Vector3 at = transform.position;
        void Poof(int row, Color color, float delay = 0f, float frameSeconds = 0.07f, Vector3 offset = default) =>
            SheetAnimationEffect.Play(at + offset, row, 10, frameSeconds, color, false, delay);
        switch (MonsterKind)
        {
            case "GreenSlime" or "RedSlime" or "BigSlime":
                // GreenSlime.takeDamage: "slimedead" and three slime splats in its colour.
                GameAudio.Play("slimedead");
                Color splat = baseColor * 0.66f;
                Poof(44, splat);
                Poof(44, splat, 0f, 0.07f, new Vector3(-0.25f, 0f));
                Poof(44, splat, 0.1f, 0.07f, new Vector3(0f, -0.25f));
                Poof(44, splat, 0.2f, 0.07f, new Vector3(0.25f, 0f));
                break;
            case "Bat" or "FrostBat":
                ShedChunks(UnityEngine.Random.Range(4, 9), 0.75f);
                Poof(44, new Color(0.545f, 0f, 0.545f));
                GameAudio.Play(MineLevel == 77377 ? "rockGolemHit" : "batScreech");
                break;
            case "Fly":
                if (flyBuzz != null) flyBuzz.Stop();
                GameAudio.Play("monsterdead");
                Poof(44, new Color(1f, 0.41f, 0.71f));
                break;
            case "Bug":
                ShedChunks(UnityEngine.Random.Range(4, 9), 0.75f);
                GameAudio.Play("slimedead");
                Poof(44, new Color(0.93f, 0.51f, 0.93f), 0f, 0.07f, new Vector3(0f, 0.5f));
                break;
            case "Grub":
                GameAudio.Play("slimedead");
                Poof(44, new Color(1f, 0.65f, 0f), 0f, 0.05f);
                break;
            case "DustSpirit":
                // DustSpirit: no chunks; "dustMeep" and four dark puffs.
                GameAudio.Play("dustMeep");
                Color dust = new Color32(50, 50, 80, 255);
                Poof(44, dust, 0f, 0.05f);
                for (int i = 1; i <= 3; i++)
                    Poof(44, dust, 0.15f * i, 0.05f, new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-0.5f, 0.5f)));
                break;
            case "RockGolem":
                ShedChunks(UnityEngine.Random.Range(4, 9), 1f);
                Poof(46, Color.gray);
                GameAudio.Play("rockGolemDie");
                break;
            case "MetalHead":
                ShedChunks(UnityEngine.Random.Range(4, 9), 0.75f);
                Poof(46, Color.gray);
                Poof(46, Color.gray, 0.3f, 0.07f, new Vector3(-0.5f, 0f));
                Poof(46, Color.gray, 0.6f, 0.07f, new Vector3(0.5f, 0f));
                GameAudio.Play("monsterdead");
                Poof(44, new Color(0.58f, 0.44f, 0.86f));
                break;
            case "ShadowBrute" or "ShadowShaman":
                Poof(45, Color.white, 0f, 0.05f);
                for (int i = 1; i < 3; i++)
                    foreach (var side in new[] { Vector3.up, Vector3.down, Vector3.right, Vector3.left })
                        SheetAnimationEffect.Play(at + side * i, 6, 10, 0.05f, Color.gray * 0.75f, false, i * 0.159f);
                GameAudio.Play("shadowDie");
                break;
            case "Skeleton":
                Poof(46, Color.white);
                Poof(46, Color.white, 0.1f, 0.07f, new Vector3(-0.25f, 0f));
                Poof(46, Color.white, 0.2f, 0.07f, new Vector3(0.25f, 0f));
                GameAudio.Play("skeletonDie");
                ShedChunks(20, 1f);
                break;
            case "LavaCrab":
                ShedChunks(UnityEngine.Random.Range(4, 9), 0.75f);
                Poof(44, new Color(0.5f, 0f, 0.5f), 0f, 0.05f);
                GameAudio.Play("monsterdead");
                break;
            case "RockCrab" or "IridiumCrab":
                ShedChunks(UnityEngine.Random.Range(4, 9), 0.75f);
                GameAudio.Play("monsterdead");
                break;
            case "Ghost" or "CarbonGhost":
                GameAudio.Play("ghost");
                break;
            case "Duggy":
                GameAudio.Play("monsterdead");
                Poof(44, new Color(0.55f, 0f, 0f));
                break;
            case "Serpent":
            {
                // Serpent.localDeathAnimation: its death frames (0, 64) spinning away from the killer, and
                // five light-green puffs (row 5) trailing after it, each with "cowboy_monsterhit".
                GameAudio.Play("serpentDie");
                Vector2 away = target != null ? ((Vector2)at - (Vector2)target.StandingPosition).normalized : Vector2.zero;
                Color green = new Color(0.565f, 0.933f, 0.565f);
                (Vector3 Offset, float Alpha, float Delay)[] puffs =
                {
                    (new Vector3(-0.5f, 0f), 0.9f, 0.05f), (new Vector3(0.5f, 0f), 0.8f, 0.1f), (new Vector3(0f, 0.5f), 0.7f, 0.15f),
                    (Vector3.zero, 0.6f, 0.2f), (new Vector3(0f, -0.5f), 0.5f, 0.25f)
                };
                for (int i = 0; i < puffs.Length; i++)
                {
                    Vector3 drift = (Vector3)(away * 4f * (1f - i * 0.2f) * 60f / 64f * puffs[i].Delay);
                    SheetAnimationEffect.Play(at + puffs[i].Offset + drift, 5, 10, 0.07f, green * puffs[i].Alpha, false, puffs[i].Delay);
                }
                if (animationFrames != null && animationFrames.Length > 0 && animationFrames[0] != null)
                    SerpentRemains.Spawn(animationFrames[0].texture, at, away * 4f, rotation, transform.lossyScale.x);
                break;
            }
            case "SquidKid":
                break;
            case "PepperRex":
                GameAudio.Play("skeletonDie");
                GameAudio.Play("grunt");
                break;
            default:
                ShedChunks(UnityEngine.Random.Range(4, 9), 0.75f);
                GameAudio.Play("monsterdead");
                break;
        }
    }

    /// <summary>
    /// Monster.shedChunks: createRadialDebris from the monster's own sheet, 8 px squares of the 16 px
    /// cell under its frames (spriteHeight x 4 + 16; the slime's (0, 120), the Skeleton's (0, 128)),
    /// only when the sheet has room below the frames.
    /// </summary>
    private void ShedChunks(int count, float scale)
    {
        Sprite first = animationFrames != null && animationFrames.Length > 0 ? animationFrames[0] : null;
        Texture2D sheet = first != null ? first.texture : null;
        if (sheet == null || count <= 0) return;
        int height = Mathf.RoundToInt(first.rect.height);
        int y = MonsterKind switch
        {
            "GreenSlime" or "RedSlime" => 120,
            "Skeleton" => 128,
            "DustSpirit" => 16,
            "RockCrab" or "LavaCrab" or "IridiumCrab" => 120,
            _ => height * 4 + 16
        };
        if (MonsterKind is not ("GreenSlime" or "RedSlime" or "Skeleton" or "DustSpirit" or "RockCrab" or "LavaCrab" or "IridiumCrab") &&
            sheet.height <= height * 4) return;
        if (y + 16 > sheet.height) return;
        Color tint = MonsterKind is "GreenSlime" or "RedSlime" ? baseColor : Color.white;
        RadialDebris.SpawnFromSheet(transform.position, sheet, new RectInt(0, y, 16, 16), 8, count, tint, scale);
    }

    private ItemData CreateSpecialFloorReward()
    {
        string[] choices = MineLevel switch
        {
            < 20 => new[] { "weapon_16", "weapon_24", "boot_504", "boot_505", "ring_516", "ring_518" },
            < 40 => new[] { "weapon_22", "weapon_24", "boot_504", "boot_505", "ring_516", "ring_518", "weapon_15" },
            < 60 => new[] { "weapon_6", "weapon_26", "weapon_15", "boot_510", "ring_517", "ring_519", "weapon_27" },
            < 80 => new[] { "weapon_26", "weapon_27", "boot_508", "boot_510", "ring_517", "ring_519", "weapon_19" },
            < 100 => new[] { "weapon_48", "weapon_48", "boot_511", "boot_513", "weapon_18", "weapon_28", "weapon_52" },
            < 120 => new[] { "weapon_19", "weapon_50", "boot_511", "boot_513", "weapon_18", "weapon_46", "ring_887" },
            _ => new[] { "weapon_45", "weapon_50", "boot_511", "boot_513", "weapon_18", "weapon_28", "weapon_52", "object_787", "boot_878", "object_856", "ring_859", "ring_887" }
        };

        Vector3Int cell = LocationManager.Instance?.CurrentLocation?.transform.Find("Back")?
            .GetComponent<Tilemap>()?.WorldToCell(transform.position) ?? Vector3Int.zero;
        int day = FarmDayClock.Instance?.Day ?? 1;
        var rewardRandom = new System.Random(unchecked(MineLevel + day + cell.x + -cell.y * 10000));
        string itemId = choices[rewardRandom.Next(choices.Length)];
        if (itemId.StartsWith("object_", StringComparison.Ordinal) &&
            int.TryParse(itemId.Substring(7), out int objectId)) return GetDropItem(objectId);

        NpcCatalog catalog = Resources.Load<NpcCatalog>("NpcCatalog");
        if (itemId.StartsWith("weapon_", StringComparison.Ordinal))
        {
            MeleeWeaponData known = MineTreasure.ResolveWeapon(itemId);
            if (known != null) return known;
            if (!int.TryParse(itemId.Substring(7), out int weaponId)) return null;
            Sprite weaponIcon = ItemData.CreateAtlasSprite(catalog?.weaponsAtlas, weaponId);
            return MeleeWeaponData.Create(itemId, $"Mine Weapon {weaponId}", weaponIcon,
                GetWeaponType(weaponId));
        }

        bool isBoot = itemId.StartsWith("boot_", StringComparison.Ordinal);
        string number = itemId.Substring(5);
        if (!int.TryParse(number, out int gearId)) return null;
        string gearName = GetGearName(gearId, isBoot);
        var item = ScriptableObject.CreateInstance<ItemData>();
        item.itemId = itemId;
        item.displayName = gearName;
        item.description = gearName;
        item.maxStackSize = 1;
        item.kind = PlayerItemKind.Material;
        springObjects ??= Resources.Load<Texture2D>("Maps/springobjects");
        item.icon = ItemData.CreateAtlasSprite(springObjects, gearId);
        return item;
    }

    private static MeleeWeaponType GetWeaponType(int weaponId) => weaponId switch
    {
        15 or 16 or 18 or 19 or 22 or 24 or 26 or 28 or 45 or 46 or 48 or 50 or 52 => MeleeWeaponType.Sword,
        6 => MeleeWeaponType.Dagger,
        _ => MeleeWeaponType.Sword
    };

    internal static string GetGearName(int id, bool boots) => boots ? id switch
    {
        504 => "Sneakers", 505 => "Rubber Boots", 508 => "Combat Boots", 510 => "Thermal Boots",
        511 => "Dark Boots", 512 => "Firewalker Boots", 513 => "Genie Shoes",
        514 => "Space Boots", 878 => "Crystal Shoes", 853 => "Cinderclown Shoes", _ => $"Boots {id}"
    } : id switch
    {
        516 => "Small Glow Ring", 518 => "Small Magnet Ring", 517 => "Glow Ring",
        519 => "Magnet Ring", 527 => "Iridium Band", 888 => "Glowstone Ring",
        887 => "Immunity Band", 859 => "Phoenix Ring", _ => $"Ring {id}"
    };

    private static ItemData GetDropItem(int objectId)
    {
        if (DropItems.TryGetValue(objectId, out ItemData cached)) return cached;
        if (springObjects == null) springObjects = Resources.Load<Texture2D>("Maps/springobjects");

        string name = objectId switch
        {
            4 => "Parsnip", 66 => "Amethyst", 72 => "Diamond", 74 => "Prismatic Shard", 80 => "Quartz",
            84 => "Frozen Tear", 92 => "Sap", 96 => "Dwarf Scroll I", 97 => "Dwarf Scroll II",
            98 => "Dwarf Scroll III", 99 => "Dwarf Scroll IV", 108 => "Rare Disc",
            114 => "Ancient Seed", 153 => "Acorn", 156 => "Ghostfish",
            157 => "White Algae", 203 => "Lucky Lunch", 273 => "Bug Steak", 286 => "Earth Crystal",
            287 => "Cherry Bomb", 288 => "Mega Bomb", 334 => "Copper Bar", 335 => "Iron Bar",
            336 => "Gold Bar", 337 => "Iridium Bar", 338 => "Refined Quartz", 378 => "Copper Ore",
            380 => "Iron Ore", 382 => "Coal", 384 => "Gold Ore", 390 => "Stone", 414 => "Crystal Fruit",
            388 => "Wood", 433 => "Coffee", 579 => "Alamite", 684 => "Bug Meat", 766 => "Slime",
            767 => "Bat Wing", 768 => "Solar Essence", 769 => "Void Essence", 814 => "Squid Ink",
            771 => "Fiber", 881 => "Bone Fragment", _ => ItemNames.Get($"object_{objectId}") ?? $"Object {objectId}"
        };
        string itemId = objectId switch
        {
            382 => "coal", 378 => "copper_ore", 380 => "iron_ore", 390 => "stone",
            388 => "wood", 771 => "fiber",
            _ => $"object_{objectId}"
        };
        ItemData item = objectId switch
        {
            378 => Resources.Load<ItemData>("OnlineItems/Item_CopperOre"),
            380 => Resources.Load<ItemData>("OnlineItems/Item_IronOre"),
            390 => Resources.Load<ItemData>("OnlineItems/Item_Stone"),
            _ => null
        };
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            item.itemId = itemId;
            item.displayName = name;
            item.description = name;
            item.maxStackSize = 999;
            item.kind = PlayerItemKind.Material;
            item.icon = ItemData.CreateAtlasSprite(springObjects, objectId);
        }
        DropItems[objectId] = item;
        return item;
    }

    private void Update()
    {
        if (spriteRenderer != null)
        {
            // GreenSlime.draw: Utility.GetPrismaticColor(348 + specialNumber, 5).
            if (prismatic) baseColor = JunimoColors.Prismatic(348 + specialNumber, 5f);
            if (Time.time >= hurtFlashUntil) spriteRenderer.color = baseColor;
            else
            {
                // Character glow: red drawn over the sprite at a transparency that climbs 0.25 a tick
                // to 1 and back down (8 ticks a cycle); a tint is the closest without a shader.
                float phase = (Time.time - hurtFlashStart) * 60f % 8f;
                float glow = phase <= 4f ? phase / 4f : (8f - phase) / 4f;
                spriteRenderer.color = new Color(baseColor.r, baseColor.g * (1f - glow), baseColor.b * (1f - glow), baseColor.a);
            }
            UpdateFrames();
            bool still = MonsterKind is "Bat" or "FrostBat" && !seenPlayer || pupating || hauntedSkullFrames != null;
            if (!SelfDriven && !still && readyToJump < 0 && animationFrames != null && animationFrames.Length > 1 &&
                Time.time >= nextFrameTime)
            {
                animationFrame = (animationFrame + 1) % animationFrames.Length;
                spriteRenderer.sprite = animationFrames[animationFrame];
                nextFrameTime = Time.time + animationFrameSeconds;
                if (MonsterKind is "Bat" or "FrostBat" && animationFrame % 3 == 0) GameAudio.Play("batFlap");
            }
            if (readyToJump >= 0 && slimeJumpFrames != null)
                // GreenSlime: currentFrame 16 + (800 - readyToJump) / 200 while it gets ready.
                spriteRenderer.sprite = slimeJumpFrames[Mathf.Clamp((800 - readyToJump) / 200, 0, 3)];
            spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
            UpdateDrawing();
            if (slimeFace != null)
            {
                slimeFace.sortingOrder = spriteRenderer.sortingOrder + 1;
                slimeFace.transform.localPosition = Vector3.up * (animationFrame % 3 == 0 ? 0f : 1f / 16f);
                // GreenSlime.draw: face x 32 (+16 getting ready or focused), y 120 (+24 focused or hurt, not jumping).
                int column = readyToJump > 0 || focused ? 1 : 0;
                int row = readyToJump >= 0 || !focused && Time.time >= invincibleUntil ? 0 : 1;
                slimeFace.sprite = slimeFaces[row * 2 + column];
                slimeFace.color = facing == 0 ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            }
        }
    }

    /// <summary>
    /// Where the sprite is drawn off the monster's position: NPC.draw's shake (Next(-1, 2) px each way while
    /// shakeTimer runs), the Dust Spirit's hop (drawn at yJumpOffset twice, squashed by it; the shadow at
    /// yJumpOffset, scaled 4 + yJumpOffset / 64), the Ghost's bob (yOffset = sin(ms of the second) x 20, the
    /// shadow scaled 3 + yOffset / 20), the BigSlime's cake bobbing inside it, the ghost's light.
    /// </summary>
    private void UpdateDrawing()
    {
        if (visual == null) return;
        Vector3 offset = Vector3.zero;
        if (Time.time < shakeUntil)
            offset += new Vector3(UnityEngine.Random.Range(-1, 2), UnityEngine.Random.Range(-1, 2)) * Px;
        Vector3 scale = Vector3.one;
        if (MonsterKind == "DustSpirit")
        {
            offset.y += -2f * yJumpOffset * Px;
            scale = new Vector3(1f + Mathf.Max(-0.1f, (yJumpOffset + 32) / 128f), 1f - Mathf.Max(-0.1f, yJumpOffset / 256f), 1f);
            if (shadow != null)
            {
                shadow.transform.localPosition = new Vector3(0f, -0.25f - yJumpOffset * Px, 0f);
                shadow.transform.localScale = Vector3.one * Mathf.Max(0f, (4f + yJumpOffset / 64f) / 4f);
            }
        }
        float ghostBob = 0f;
        if (MonsterKind is "Ghost" or "CarbonGhost")
        {
            ghostBob = Mathf.Sin(Mathf.Repeat(Time.time * 1000f, 1000f) / 1000f * Mathf.PI * 2f) * 20f;
            offset.y -= ghostBob * Px;
            if (shadow != null)
            {
                shadow.transform.localPosition = new Vector3(0f, -(64f - 21f) * Px, 0f);
                shadow.transform.localScale = Vector3.one * ((3f + ghostBob / 20f) / 4f);
            }
            if (glow != null)
            {
                Color darkness = WorldLightingController.DarknessColor;
                glow.color = new Color(Mathf.Min(darkness.r, glowColor.r), Mathf.Min(darkness.g, glowColor.g),
                    Mathf.Min(darkness.b, glowColor.b), 1f);
                glow.enabled = darkness.maxColorComponent > 0.01f;
                glow.transform.localPosition = new Vector3(0f, -ghostBob * Px, 0f);
            }
        }
        visual.localPosition = offset;
        visual.localScale = scale;
        if (shadow != null) shadow.sortingOrder = spriteRenderer.sortingOrder - 1;
        if (heldObject != null)
        {
            // heldObjectBobTimer: pi / 400 a ms while it moves, pi / 800 standing; drawn at sin(t + 1) x 4 - 16 px.
            heldObjectBob += Time.deltaTime * 1000f * (moving ? 0.00785398f : Mathf.PI / 800f);
            Vector2 center = spriteRenderer.sprite != null ? (Vector2)spriteRenderer.sprite.bounds.center : Vector2.zero;
            heldObject.transform.localPosition = new Vector3(center.x + 4f * Px, center.y - (Mathf.Sin(heldObjectBob + 1f) * 4f) * Px, 0f);
            heldObject.sortingOrder = spriteRenderer.sortingOrder - 1;
        }
    }

    /// <summary>
    /// Fly.updateAnimation: one "flybuzzing" loop for every fly, its volume the loudest a fly asks for
    /// (100 at the farmer, none 16 tiles off), falling 1 a fly each tick; a fly's death stops it.
    /// </summary>
    private void UpdateFlyBuzz()
    {
        if (flyBuzz == null)
        {
            AudioClip clip = GameAudio.Clip("flybuzzing");
            if (clip == null) return;
            var host = new GameObject("Fly Buzz");
            DontDestroyOnLoad(host);
            flyBuzz = host.AddComponent<AudioSource>();
            flyBuzz.clip = clip;
            flyBuzz.loop = true;
            flyBuzz.playOnAwake = false;
            flyBuzzVolume = 0f;
        }
        if (!flyBuzz.isPlaying) { flyBuzzVolume = 0f; flyBuzz.Play(); }
        flyBuzzVolume = Mathf.Max(0f, flyBuzzVolume - 1f);
        float distance = Vector2.Distance(transform.position, target.StandingPosition);
        float wanted = Mathf.Max(0f, 100f - distance / 16f * 100f);
        if (wanted > flyBuzzVolume) flyBuzzVolume = wanted;
        flyBuzz.volume = flyBuzzVolume / 100f * GameAudio.SoundVolume;
    }

    private void OnDestroy()
    {
        // Fly.Removed: the buzz stops with a fly gone (another fly starts it again).
        if (MonsterKind == "Fly" && flyBuzz != null) flyBuzz.Stop();
    }

    private void FixedUpdate()
    {
        // GameLocation.UpdateWhenCurrentLocation: characters move only while Game1.shouldTimePass().
        if (target == null || health <= 0 || LocationManager.Instance?.IsWarping == true ||
            FarmDayClock.Instance?.IsTimeStopped == true) return;

        // The original's logic runs per 1/60 s tick.
        tickClock += Time.fixedDeltaTime;
        int ticks = 0;
        while (tickClock >= Tick && ticks < 4)
        {
            tickClock -= Tick;
            ticks++;
            if (!SelfDriven) RunTick();
            if (this == null || health <= 0) return;
        }
        if (ticks == 4) tickClock = 0f;

        if (contactDamage <= 0 || targetCollider == null || !targetCollider.enabled) return;
        Bounds playerBounds = targetCollider.bounds;
        Vector2 offset = transform.position - playerBounds.center;
        // A small margin: the solid bodies stop the two a step apart instead of overlapping.
        Vector2 contact = Footprint * 0.5f + (Vector2)playerBounds.extents + new Vector2(0.08f, 0.08f);
        if (Mathf.Abs(offset.x) > contact.x || Mathf.Abs(offset.y) > contact.y) return;
        // Farmer.takeDamage: an invincible monster (just hit, or just parried) neither hurts nor is parried.
        if (IsInvincible) return;
        targetController?.TakeMineContactDamage(contactDamage, IsSlime, transform.position, this);
    }

    /// <summary>One tick of Monster.update: behaviorAtGameTick then updateMovement / MovePosition.</summary>
    private void RunTick()
    {
        int ms = Mathf.RoundToInt(Tick * 1000f);
        // Monster.update: a stunned monster skips behaviorAtGameTick, and MovePosition returns at once.
        if (stunMs > 0)
        {
            stunMs = Mathf.Max(0, stunMs - ms);
            moving = false;
            return;
        }
        if (timeBeforeAIMovementAgain > 0f) timeBeforeAIMovementAgain -= ms;
        Vector2 start = transform.position;
        switch (MonsterKind)
        {
            case "Bat" or "FrostBat": BatTick(ms); break;
            case "Fly": FlyTick(ms); break;
            case "Ghost" or "CarbonGhost": GhostTick(); break;
            case "Serpent": SerpentTick(ms); break;
            case "SquidKid": SquidKidTick(ms); break;
            case "Bug": BugTick(); break;
            case "DustSpirit": DustSpiritTick(); break;
            default:
                if (MonsterKind is "GreenSlime" or "RedSlime" && SlimeTick(ms)) break;
                if (MonsterKind == "Grub" && GrubTick(ms)) break;
                if (golemAsleep || CrabHidden) { ApplyVelocity(); break; }
                WalkerTick(ms);
                break;
        }
        if (this == null) return;
        Vector2 moved = (Vector2)transform.position - start;
        moving = moved.sqrMagnitude > 1e-8f;
        if (moving && !flies && directional && MonsterKind != "Bug")
            facing = Mathf.Abs(moved.x) > Mathf.Abs(moved.y) ? (moved.x > 0f ? 1 : 3) : (moved.y > 0f ? 0 : 2);
    }

    // ── Walkers: Monster.updateMovement / defaultMovementBehavior / MovePosition ──

    private void WalkerTick(int ms)
    {
        bool slid = ApplyVelocity();
        if (slid && flies) return;
        if (crab && crabShellGone)
        {
            // RockCrab.behaviorAtGameTick: without its shell it runs from the farmer, sideways when the
            // farmer is more than three tiles above or below, else up or down.
            Vector2 offset = (Vector2)target.StandingPosition - (Vector2)transform.position;
            Walk(Mathf.Abs(offset.y) > 3f ? (offset.x > 0f ? 3 : 1) : (offset.y > 0f ? 2 : 0));
            return;
        }
        if (MonsterKind == "Skeleton" && !Spotted && LineOfSight(transform.position, target.StandingPosition, 8))
        {
            // Skeleton: spotting the farmer (line of sight, 8 tiles), "skeletonStep" and it walks toward them.
            Spotted = true;
            GameAudio.Play("skeletonStep");
            walkingTowardPlayer = true;
            FaceFarmer();
        }
        if (MonsterKind == "ShadowShaman" && ShamanTick()) return;
        // LavaCrab: halts once the farmer is out of reach.
        if (MonsterKind == "LavaCrab" && !WithinTiles(threshold)) { moveDirection = -1; return; }
        if (walkingTowardPlayer && (threshold == -1 || WithinTiles(threshold) || focused) && timeBeforeAIMovementAgain <= 0f)
        {
            // checkHorizontalMovement / checkVerticalMovement: one axis at a time toward the farmer
            // (16 px of slack), the axis not moved along last tick first; blocked both ways it halts.
            Vector2 toFarmer = ((Vector2)target.StandingPosition - (Vector2)transform.position) / Px;
            int horizontal = toFarmer.x > 16f ? 1 : toFarmer.x < -16f ? 3 : -1;
            int vertical = toFarmer.y > 16f ? 0 : toFarmer.y < -16f ? 2 : -1;
            int first = lastStepHorizontal ? vertical : horizontal, second = lastStepHorizontal ? horizontal : vertical;
            if (first >= 0 && Walk(first)) lastStepHorizontal = first is 1 or 3;
            else if (second >= 0 && Walk(second)) lastStepHorizontal = second is 1 or 3;
            else
            {
                moveDirection = -1;
                FaceFarmer();
            }
            return;
        }
        if (MonsterKind == "Grub")
        {
            // Grub.defaultMovementBehavior only wobbles its scale; out of reach it halts.
            moveDirection = -1;
            return;
        }
        // defaultMovementBehavior: jitteriness x 1.8 a tick to pick up, right, down, left or a halt.
        if (UnityEngine.Random.value < jitteriness * 1.8)
        {
            int pick = UnityEngine.Random.Range(0, 6);
            moveDirection = pick < 4 ? pick switch { 0 => 0, 1 => 1, 2 => 2, _ => 3 } : -1;
        }
        if (moveDirection >= 0 && !Walk(moveDirection)) moveDirection = -1;
    }

    /// <summary>
    /// ShadowShaman.behaviorAtGameTick: unspotted it wanders until it sees the farmer ahead of it with a clear
    /// line (8 tiles): it halts, faces them, 30% "shadowpeep". Spotted and in 8 tiles it walks toward them,
    /// under 30 health away from them; out of 8 tiles it loses them. True when the tick is spent.
    /// </summary>
    private bool ShamanTick()
    {
        if (!Spotted)
        {
            walkingTowardPlayer = false;
            if (!CouldSeeFarmer() || !LineOfSight(transform.position, target.StandingPosition, 8)) return false;
            Spotted = true;
            moveDirection = -1;
            FaceFarmer();
            if (UnityEngine.Random.value < 0.3f) GameAudio.Play("shadowpeep");
            return true;
        }
        if (!WithinTiles(8))
        {
            Spotted = false;
            walkingTowardPlayer = false;
            addedSpeed = 0;
            return false;
        }
        if (health < 30)
        {
            Vector2 offset = (Vector2)target.StandingPosition - (Vector2)transform.position;
            Walk(Mathf.Abs(offset.y) > 3f ? (offset.x > 0f ? 3 : 1) : (offset.y > 0f ? 2 : 0));
            return true;
        }
        walkingTowardPlayer = true;
        return false;
    }

    /// <summary>MovePosition in one direction at speed + addedSpeed; false when the way is blocked.</summary>
    private bool Walk(int direction)
    {
        float step = Mathf.Max(0, speed + addedSpeed) * Px;
        if (step <= 0f) return false;
        Vector2 delta = direction switch { 0 => Vector2.up, 1 => Vector2.right, 2 => Vector2.down, _ => Vector2.left } * step;
        Vector2 before = transform.position;
        Move(delta);
        facing = direction;
        return ((Vector2)transform.position - before).sqrMagnitude > 1e-8f;
    }

    private void FaceFarmer()
    {
        if (target == null) return;
        Vector2 to = (Vector2)target.StandingPosition - (Vector2)transform.position;
        facing = Mathf.Abs(to.x) > Mathf.Abs(to.y) ? (to.x > 0f ? 1 : 3) : (to.y > 0f ? 0 : 2);
    }

    /// <summary>
    /// MovePosition's velocity part: the knockback slides it (blocked: it stays, the velocity still
    /// wears off), losing velocity / slipperiness a tick until under 0.05. True while it slides.
    /// </summary>
    private bool ApplyVelocity()
    {
        if (velocity == Vector2.zero) return false;
        Vector2 before = transform.position;
        Move(velocity * Px);
        bool blocked = ((Vector2)transform.position - before).sqrMagnitude < 1e-10f;
        if (slipperiness > 0 && slipperiness < 1000)
        {
            float slip = blocked && (flies || slipperiness >= 8) ? slipperiness * 4f : slipperiness;
            velocity -= velocity / slip;
        }
        if (Mathf.Abs(velocity.x) <= 0.05f) velocity.x = 0f;
        if (Mathf.Abs(velocity.y) <= 0.05f) velocity.y = 0f;
        return true;
    }

    // ── Bat, Fly, Ghost: the turning flight ──

    /// <summary>
    /// The fliers' steering: turn pi/64 a tick toward the farmer, push the velocity along the heading by
    /// <paramref name="push"/> / 6 (+-0.1 jitter), held under <paramref name="cap"/> along each axis.
    /// </summary>
    private void Steer(float push, float cap, bool retarget)
    {
        // Screen coordinates as the original (x right, y down), from the monster to the farmer, negated in x.
        Vector2 to = ((Vector2)target.StandingPosition - (Vector2)transform.position) / Px;
        float num1 = -to.x, num2 = -to.y;
        float num3 = Mathf.Max(1f, Mathf.Abs(num1) + Mathf.Abs(num2));
        float x = num1 / num3, num4 = num2 / num3;
        if (retarget)
        {
            targetRotation = Mathf.Atan2(-num4, x) - Mathf.PI / 2f;
            if (Mathf.Abs(targetRotation) - Mathf.Abs(rotation) > 7f * Mathf.PI / 8f && UnityEngine.Random.value < 0.5f) turningRight = true;
            else if (Mathf.Abs(targetRotation) - Mathf.Abs(rotation) < Mathf.PI / 8f) turningRight = false;
            float turn = Mathf.Sign(targetRotation - rotation) * (Mathf.PI / 64f);
            rotation += turningRight ? -turn : turn;
            rotation %= Mathf.PI * 2f;
        }
        float num6 = Mathf.Cos(rotation + Mathf.PI / 2f), num7 = -Mathf.Sin(rotation + Mathf.PI / 2f);
        float vx = velocity.x, vy = velocity.y;
        vx += -num6 * push / 6f + UnityEngine.Random.Range(-10, 10) / 100f;
        vy += -num7 * push / 6f + UnityEngine.Random.Range(-10, 10) / 100f;
        if (Mathf.Abs(vx) > Mathf.Abs(-num6 * cap)) vx -= -num6 * push / 6f;
        if (Mathf.Abs(vy) > Mathf.Abs(-num7 * cap)) vy -= -num7 * push / 6f;
        velocity = new Vector2(vx, vy);
    }

    private float FarmerDistancePx()
    {
        Vector2 to = ((Vector2)target.StandingPosition - (Vector2)transform.position) / Px;
        return Mathf.Max(1f, Mathf.Abs(to.x) + Mathf.Abs(to.y));
    }

    /// <summary>Bat.behaviorAtGameTick: asleep until the farmer is within six tiles (or it was hit), then the flight.</summary>
    private void BatTick(int ms)
    {
        if (wasHitMs >= 0) wasHitMs -= ms;
        if (!focused && !WithinTiles(6) && !seenPlayer) { velocity = Vector2.zero; return; }
        seenPlayer = true;
        if (Time.time >= invincibleUntil)
        {
            float distance = FarmerDistancePx();
            if (distance < 64f)
                velocity = new Vector2(Mathf.Clamp(velocity.x * 1.05f, -maxSpeed, maxSpeed), Mathf.Clamp(velocity.y * 1.05f, -maxSpeed, maxSpeed));
            bool retarget = wasHitMs <= 0;
            if (retarget) wasHitMs = 0;
            Steer(Mathf.Min(5f, Mathf.Max(1f, 5f - distance / 64f / 2f)) + extraVelocity, maxSpeed, retarget);
        }
        GlideVelocity();
    }

    /// <summary>Fly.updateAnimation: grows in over a second, then flies at the farmer on screen or in reach.</summary>
    private void FlyTick(int ms)
    {
        UpdateFlyBuzz();
        if (wasHitMs >= 0) wasHitMs -= ms;
        if (spawningMs >= 0)
        {
            spawningMs -= ms;
            transform.localScale = Vector3.one * Mathf.Clamp01(1f - spawningMs / 1000f);
        }
        else if ((WithinTiles(threshold) || OnScreen()) && Time.time >= invincibleUntil)
        {
            facing = 0;
            float distance = FarmerDistancePx();
            if (distance < 64f)
                velocity = new Vector2(Mathf.Clamp(velocity.x * 1.1f, -7f, 7f), Mathf.Clamp(velocity.y * 1.1f, -7f, 7f));
            bool retarget = wasHitMs <= 0;
            if (retarget) wasHitMs = 5 + UnityEngine.Random.Range(-1, 2);
            Steer(Mathf.Min(7f, Mathf.Max(2f, 7f - distance / 64f / 2f)), 7f, retarget);
        }
        GlideVelocity();
    }

    /// <summary>Ghost.updateAnimation: always turning toward the farmer with a push of 1.875 (distance taken as 400 px).</summary>
    private void GhostTick()
    {
        Steer(Mathf.Min(4f, Mathf.Max(1f, 5f - 400f / 64f / 2f)), 5f, true);
        GlideVelocity();
    }

    /// <summary>Gliders move by their velocity alone, losing velocity / slipperiness a tick.</summary>
    private void GlideVelocity()
    {
        if (velocity == Vector2.zero) return;
        Move(velocity * Px);
        if (slipperiness > 0 && slipperiness < 1000) velocity -= velocity / slipperiness;
        if (Mathf.Abs(velocity.x) <= 0.05f) velocity.x = 0f;
        if (Mathf.Abs(velocity.y) <= 0.05f) velocity.y = 0f;
    }

    private bool OnScreen()
    {
        Camera camera = Camera.main;
        if (camera == null) return true;
        Vector3 view = camera.WorldToViewportPoint(transform.position);
        return view.x is > -0.25f and < 1.25f && view.y is > -0.25f and < 1.25f;
    }

    /// <summary>
    /// Serpent.updateAnimation: in reach (or focused) and not invincible, the same turning flight as the Fly
    /// (pi/64 a turn every 4-6 ticks, push clamp(7 - d / 128, 2, 7), held under 7, x1.1 within 64 px),
    /// its head drawn along the heading; 500 ms after a hit before it turns again.
    /// </summary>
    private void SerpentTick(int ms)
    {
        if (wasHitMs >= 0) wasHitMs -= ms;
        if ((focused || WithinTiles(threshold)) && Time.time >= invincibleUntil)
        {
            float distance = FarmerDistancePx();
            if (distance < 64f)
                velocity = new Vector2(Mathf.Clamp(velocity.x * 1.1f, -7f, 7f), Mathf.Clamp(velocity.y * 1.1f, -7f, 7f));
            bool retarget = wasHitMs <= 0;
            if (retarget) wasHitMs = 5 + UnityEngine.Random.Range(-1, 2);
            Steer(Mathf.Min(7f, Mathf.Max(2f, 7f - distance / 64f / 2f)), 7f, retarget);
        }
        GlideVelocity();
    }

    /// <summary>
    /// SquidKid.behaviorAtGameTick: in reach with no fireball pending, 1% a tick to fire one (15 damage,
    /// 8 px a tick, "fireball"), then 1.2-3.5 s before the next; meanwhile 2% a tick to dart at the farmer.
    /// </summary>
    private void SquidKidTick(int ms)
    {
        GlideVelocity();
        FaceFarmer();
        lastFireballMs = Mathf.Max(0, lastFireballMs - ms);
        Vector2 to = (Vector2)target.StandingPosition - (Vector2)transform.position;
        if (WithinTiles(threshold) && lastFireballMs == 0 && UnityEngine.Random.value < 0.01f)
        {
            velocity = Vector2.zero;
            MonsterProjectile.Launch(MonsterProjectiles.SquidFireball, transform.position, to, 15, target);
            lastFireballMs = UnityEngine.Random.Range(1200, 3500);
        }
        else if (lastFireballMs != 0 && UnityEngine.Random.value < 0.02f)
        {
            velocity = Vector2.zero;
            if (!WithinTiles(threshold)) return;
            slipperiness = 8;
            SetTrajectory(to.normalized * 8f);
        }
    }

    /// <summary>Bug: crawls straight in its facing; a wall turns it around (Bug.collide), the farmer does not.</summary>
    private void BugTick()
    {
        ApplyVelocity();
        if (moveDirection < 0) moveDirection = facing;
        if (!Walk(moveDirection))
        {
            moveDirection = (moveDirection + 2) % 4;
            facing = moveDirection;
        }
        shownState = null;
    }

    /// <summary>
    /// DustSpirit, tick by tick as Character.update / behaviorAtGameTick / updateAnimation run it: the hop
    /// falls (yJumpVelocity - 0.5 a tick); on the ground 1% a tick it stomps (row-2 dust, the Stone or Twig
    /// on each tile next to it destroyed with no farmer: no drops, no experience) and, not charging, drifts
    /// Next(-20, 21) / 5 sideways; then it hops again (5-7 px a tick, 10% a "dustMeep" at its own pitch).
    /// Seeing the farmer within 8 tiles with a clear line, it runs off (addedSpeed 2) and, out of sight,
    /// charges: velocity toward the farmer, held under 5.
    /// </summary>
    private void DustSpiritTick()
    {
        if (yJumpOffset != 0)
        {
            yJumpVelocity -= 0.5f;
            yJumpOffset -= (int)yJumpVelocity;
            if (yJumpOffset >= 0) { yJumpOffset = 0; yJumpVelocity = 0f; }
        }
        if (yJumpOffset == 0)
        {
            if (UnityEngine.Random.value < 0.01f) Stomp();
            if (!charging) velocity.x = UnityEngine.Random.Range(-20, 21) / 5f;
        }
        if (charging)
        {
            slipperiness = 10;
            Vector2 away = ((Vector2)transform.position - (Vector2)target.StandingPosition).normalized * 50f;
            velocity.x = Mathf.Clamp(velocity.x + -away.x / 150f + (UnityEngine.Random.value < 0.01f ? UnityEngine.Random.Range(-50, 50) / 10f : 0f), -5f, 5f);
            velocity.y = Mathf.Clamp(velocity.y + -away.y / 150f + (UnityEngine.Random.value < 0.01f ? UnityEngine.Random.Range(-50, 50) / 10f : 0f), -5f, 5f);
        }
        else if (!seenPlayer && LineOfSight(transform.position, target.StandingPosition, 8)) seenPlayer = true;
        else if (seenPlayer && !runningAway)
        {
            addedSpeed = 2;
            runningAway = true;
            runningSince = Time.time;
        }
        else if (runningAway)
        {
            // PathFindController to the nearest tile off screen: here straight away from the farmer.
            Vector2 offset = (Vector2)target.StandingPosition - (Vector2)transform.position;
            bool stuck = !Walk(Mathf.Abs(offset.y) > 3f ? (offset.x > 0f ? 3 : 1) : (offset.y > 0f ? 2 : 0));
            if (!OnScreen() || stuck && Time.time - runningSince > 2f) charging = true;
        }
        ApplyVelocity();
        if (yJumpOffset == 0)
        {
            yJumpOffset = -1;
            yJumpVelocity = UnityEngine.Random.Range(50, 70) / 10f;
            if (UnityEngine.Random.value < 0.1f && OnScreen()) GameAudio.PlayPitched("dustMeep", voice * 100 + UnityEngine.Random.Range(-100, 100));
        }
    }

    /// <summary>The Dust Spirit's stomp: TileSheets/animations (0, 128) 4 frames at 40 ms, then the adjacent stones go.</summary>
    private void Stomp()
    {
        SheetAnimationEffect.Play(transform.position + new Vector3(-21f * Px + 0.5f, -0.5f), new RectInt(0, 128, 64, 64), 4, 0.04f, Color.white);
        int x = Mathf.FloorToInt(transform.position.x), y = Mathf.FloorToInt(-transform.position.y);
        // Utility.getAdjacentTileLocations: left, right, up, down.
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
        {
            var center = new Vector2(x + dx + 0.5f, -(y + dy) - 0.5f);
            foreach (Collider2D hit in Physics2D.OverlapPointAll(center))
            {
                var rock = hit != null ? hit.GetComponentInParent<MineRock>() : null;
                if (rock == null) continue;
                int rx = Mathf.FloorToInt(rock.transform.position.x), ry = Mathf.FloorToInt(-rock.transform.position.y);
                if (rx == x + dx && ry == y + dy) rock.Trample();
            }
        }
    }

    /// <summary>
    /// Utility.doesPointHaveLineOfSightInMine: within <paramref name="distance"/> tiles and no Buildings tile on
    /// the Bresenham line between the two tiles.
    /// </summary>
    internal static bool LineOfSight(Vector2 from, Vector2 to, int distance)
    {
        if (Vector2.Distance(from, to) > distance) return false;
        Tilemap buildings = LocationManager.Instance?.CurrentLocation?.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (buildings == null) return true;
        Vector3Int a = buildings.WorldToCell(from), b = buildings.WorldToCell(to);
        int x0 = a.x, y0 = a.y, x1 = b.x, y1 = b.y;
        int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, error = dx + dy;
        while (true)
        {
            if (buildings.HasTile(new Vector3Int(x0, y0, 0))) return false;
            if (x0 == x1 && y0 == y1) return true;
            int twice = 2 * error;
            if (twice >= dy) { error += dy; x0 += sx; }
            if (twice <= dx) { error += dx; y0 += sy; }
        }
    }

    /// <summary>Utility.couldSeePlayerInPeripheralVision: the farmer not behind it (32 px of slack).</summary>
    private bool CouldSeeFarmer()
    {
        Vector2 to = ((Vector2)target.StandingPosition - (Vector2)transform.position) / Px;
        return facing switch { 0 => to.y > -32f, 1 => to.x > -32f, 2 => to.y < 32f, _ => to.x < 32f };
    }

    // ── GreenSlime ──

    /// <summary>
    /// GreenSlime.behaviorAtGameTick: getting ready to jump (800 ms, halted) then the jump at the farmer
    /// (half the away trajectory reversed, slipperiness 10, "slime"); unfocused, 10% a tick it drifts a
    /// step sideways; in reach after 4 s (1 s focused) 1% a tick to get ready (a Frost Jelly 25% of the
    /// time speeds up instead, glowing cyan). True when the tick is spent.
    /// </summary>
    private bool SlimeTick(int ms)
    {
        timeSinceLastJumpMs += ms;
        if (readyToJump != -1)
        {
            ApplyVelocity();
            moveDirection = -1;
            walkingTowardPlayer = false;
            readyToJump -= ms;
            if (readyToJump > 0) return true;
            slipperiness = 10;
            walkingTowardPlayer = true;
            readyToJump = -1;
            invincibleUntil = 0f;
            timeSinceLastJumpMs = 0;
            Vector2 toward = ((Vector2)target.StandingPosition - (Vector2)transform.position).normalized;
            if (OnScreen()) GameAudio.Play("slime");
            SetTrajectory(new Vector2(toward.x * (50 + UnityEngine.Random.Range(-20, 20)), toward.y * (50 + UnityEngine.Random.Range(-20, 20))) / 2f);
            return true;
        }
        if (UnityEngine.Random.value < 0.1f && !focused)
        {
            // leftDrift: a step left (or right / up / down by facing), 8% of the time it switches sides.
            int side = facing is 0 or 2 ? (leftDrift ? 3 : 1) : (leftDrift ? 0 : 2);
            Walk(side);
            if (UnityEngine.Random.value < 0.08f) leftDrift = !leftDrift;
            return false;
        }
        if (WithinTiles(threshold) && timeSinceLastJumpMs > (focused ? 1000 : 4000) && UnityEngine.Random.value < 0.01f)
        {
            if (data != null && data.Name == "Frost Jelly" && UnityEngine.Random.value < 0.25f) addedSpeed = 2;
            else
            {
                addedSpeed = 0;
                readyToJump = 800;
                return true;
            }
        }
        return false;
    }

    // ── Grub ──

    private bool GrubMetamorphosing => health <= MaxHealth / 2 - 2;

    /// <summary>
    /// Grub.behaviorAtGameTick: hurt below half it crawls aside for 2 s, curls up (16-19 at 125 ms) into a
    /// cocoon that takes no damage, and 4.5 s later bursts into a Fly. True when the tick is spent.
    /// </summary>
    private bool GrubTick(int ms)
    {
        if (pupating)
        {
            ApplyVelocity();
            transform.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 1000f * 0.3927f) / 12f);
            metamorphMs -= ms;
            if (metamorphMs > 0) return true;
            // The cocoon's pieces, then a Fly where it was; the grub is gone without a kill.
            ShedChunks(25, 1f);
            floor?.SpawnAt(MineMonsterSpawner.MineMonsterKind.Fly, transform.position);
            health = 0;
            Destroy(gameObject);
            return true;
        }
        if (!GrubMetamorphosing) return false;
        ApplyVelocity();
        metamorphMs -= ms;
        if (metamorphMs <= 0)
        {
            if (metamorphMs <= -500) { pupating = true; metamorphMs = 4500; }
            return true;
        }
        Vector2 to = ((Vector2)target.StandingPosition - (Vector2)transform.position) / Px;
        if (Mathf.Abs(to.y) > 128f) Walk(to.x > 0f ? 3 : 1);
        else if (Mathf.Abs(to.x) > 128f) Walk(to.y > 0f ? 2 : 0);
        return true;
    }

    private void Move(Vector2 delta)
    {
        Vector3 position = transform.position;
        if (flies) position += (Vector3)delta;
        else if (floor != null)
        {
            // Separate the axes so a blocked step can slide along the wall.
            var horizontal = position + new Vector3(delta.x, 0f);
            if (delta.x != 0f && floor.CanMonsterOccupy(horizontal, Footprint, transform)) position = horizontal;
            var vertical = position + new Vector3(0f, delta.y);
            if (delta.y != 0f && floor.CanMonsterOccupy(vertical, Footprint, transform)) position = vertical;
        }
        transform.position = position;
    }
}

/// <summary>
/// Serpent.localDeathAnimation's remains: its death frames (0, 64), four at 200 ms, thrown away from the
/// killer at 4 px a tick, turning (3-4) x pi/64 a tick, growing 0.01 a tick and fading 0.001 a tick; the
/// five puffs' "cowboy_monsterhit" at 50, 100, 150, 200 and 250 ms.
/// </summary>
internal sealed class SerpentRemains : MonoBehaviour
{
    private static readonly System.Collections.Generic.Dictionary<Texture2D, Sprite[]> Cut = new();
    private SpriteRenderer body;
    private Sprite[] frames;
    private Vector2 motion;
    private float started, rotation, spin, scale;
    private int soundsPlayed;

    internal static void Spawn(Texture2D sheet, Vector3 at, Vector2 motionPxPerTick, float rotation, float scale)
    {
        if (sheet == null || sheet.height < 96) return;
        if (!Cut.TryGetValue(sheet, out Sprite[] frames))
        {
            frames = new Sprite[4];
            for (int i = 0; i < 4; i++)
                frames[i] = AtlasSprites.FromTop(sheet, i * 32, 64, 32, 32, new Vector2(0.5f, 0.5f));
            Cut[sheet] = frames;
        }
        var go = new GameObject("Serpent Remains");
        go.transform.position = at;
        var remains = go.AddComponent<SerpentRemains>();
        remains.body = go.AddComponent<SpriteRenderer>();
        remains.body.sortingOrder = WorldSortOrder.GetOrder(at.y) + 20;
        remains.frames = frames;
        remains.motion = motionPxPerTick;
        remains.rotation = rotation + Mathf.PI;
        remains.spin = UnityEngine.Random.Range(3, 5) * Mathf.PI / 64f;
        remains.scale = Mathf.Max(0.01f, scale);
        remains.started = Time.time;
    }

    private void Update()
    {
        float elapsed = Time.time - started;
        while (soundsPlayed < 5 && elapsed >= 0.05f * (soundsPlayed + 1))
        {
            GameAudio.Play("cowboy_monsterhit");
            soundsPlayed++;
        }
        int frame = Mathf.FloorToInt(elapsed / 0.2f);
        if (frame >= frames.Length)
        {
            if (soundsPlayed >= 5) Destroy(gameObject);
            else body.enabled = false;
            return;
        }
        float ticks = elapsed * 60f;
        body.sprite = frames[frame];
        transform.position += (Vector3)(motion * (Time.deltaTime * 60f / 64f));
        transform.rotation = Quaternion.Euler(0f, 0f, -(rotation + spin * ticks) * Mathf.Rad2Deg);
        transform.localScale = Vector3.one * (scale * (1f + 0.01f * ticks / 4f));
        body.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - 0.001f * ticks));
    }
}
