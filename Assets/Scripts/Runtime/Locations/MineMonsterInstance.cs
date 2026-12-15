using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Mine monster movement, contact damage, and loot.</summary>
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

    private static readonly Dictionary<string, DropRule[]> LootTables = new(StringComparer.Ordinal)
    {
        // Object IDs and independent drop probabilities.
        ["GreenSlime"] = new[] { new DropRule(766, .75f), new DropRule(766, .05f), new DropRule(153, .1f), new DropRule(66, .015f), new DropRule(92, .15f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["RedSlime"] = new[] { new DropRule(766, .8f), new DropRule(157, .1f), new DropRule(-4, .1f, 1, 3), new DropRule(72, .01f), new DropRule(92, .5f), new DropRule(98, .005f), new DropRule(99, .001f) },
        ["RockCrab"] = new[] { new DropRule(717, .15f), new DropRule(286, .4f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["LavaCrab"] = new[] { new DropRule(717, .25f), new DropRule(287, .4f), new DropRule(98, .005f), new DropRule(99, .001f) },
        ["Bug"] = new[] { new DropRule(684, .76f), new DropRule(157, .02f), new DropRule(114, .005f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["Grub"] = new[] { new DropRule(684, .6f), new DropRule(273, .05f), new DropRule(273, .05f), new DropRule(157, .02f), new DropRule(114, .005f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["RockGolem"] = new[] { new DropRule(390, .9f), new DropRule(80, .1f), new DropRule(382, .1f), new DropRule(380, .1f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["Bat"] = new[] { new DropRule(767, .9f), new DropRule(767, .4f), new DropRule(108, .001f), new DropRule(287, .02f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["FrostBat"] = new[] { new DropRule(767, .9f), new DropRule(767, .55f), new DropRule(108, .001f), new DropRule(287, .02f), new DropRule(97, .005f), new DropRule(99, .001f) },
        ["DustSpirit"] = new[] { new DropRule(382, .5f), new DropRule(433, .01f), new DropRule(336, .001f), new DropRule(84, .02f), new DropRule(414, .02f), new DropRule(97, .005f), new DropRule(99, .001f) },
        ["Skeleton"] = new[] { new DropRule(881, .5f), new DropRule(881, .4f), new DropRule(881, .2f), new DropRule(579, .005f) },
        ["Ghost"] = new[] { new DropRule(768, .95f), new DropRule(768, .1f), new DropRule(156, .08f), new DropRule(338, .08f), new DropRule(-6, .2f, 1, 3), new DropRule(97, .005f), new DropRule(99, .001f) },
        ["MetalHead"] = new[] { new DropRule(768, .65f), new DropRule(378, .1f), new DropRule(378, .1f), new DropRule(380, .1f), new DropRule(380, .1f), new DropRule(382, .1f), new DropRule(98, .005f), new DropRule(99, .001f) },
        ["ShadowBrute"] = new[] { new DropRule(769, .75f), new DropRule(769, .1f), new DropRule(337, .002f), new DropRule(336, .01f), new DropRule(335, .02f), new DropRule(334, .04f), new DropRule(203, .04f), new DropRule(108, .003f), new DropRule(-4, .1f, 1, 3), new DropRule(98, .005f), new DropRule(99, .001f), new DropRule(74, .0005f) },
        ["ShadowShaman"] = new[] { new DropRule(769, .75f), new DropRule(769, .2f), new DropRule(337, .002f), new DropRule(336, .01f), new DropRule(335, .02f), new DropRule(334, .04f), new DropRule(108, .003f), new DropRule(-4, .1f, 1, 3), new DropRule(98, .005f), new DropRule(99, .001f), new DropRule(74, .0005f) },
        ["SquidKid"] = new[] { new DropRule(768, .75f), new DropRule(814, .2f), new DropRule(336, .05f), new DropRule(287, .1f), new DropRule(288, .05f), new DropRule(98, .005f), new DropRule(99, .001f) },
        // Data/Monsters "Duggy": cherry bomb, geode, ...
        ["Duggy"] = new[] { new DropRule(286, .25f), new DropRule(535, .25f), new DropRule(280, .03f), new DropRule(105, .02f), new DropRule(86, .1f), new DropRule(72, .01f), new DropRule(96, .005f), new DropRule(99, .001f) },
        ["Fly"] = new[] { new DropRule(684, .9f), new DropRule(157, .02f), new DropRule(114, .005f), new DropRule(96, .005f), new DropRule(99, .001f) }
    };

    private static readonly Dictionary<int, ItemData> DropItems = new();
    private static readonly Dictionary<Texture2D, (Sprite[] Body, Sprite Face)> SlimeSheets = new();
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
    private MineMonsterSpawner floor;
    private CharacterMotor target;
    private Collider2D targetCollider;
    private NetworkPlayerController targetController;
    private bool flies;
    private float moveSpeed;
    private System.Random lootRandom;
    private bool lootDropped;
    private SpriteRenderer spriteRenderer, slimeFace;
    private Color baseColor = Color.white;
    private int health;
    private int animationFrame;
    private float nextFrameTime;
    private float hurtFlashUntil, hurtFlashStart;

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
        flies = kind is "Bat" or "FrostBat" or "Ghost" or "SquidKid" or "Fly" or "Serpent" or "CarbonGhost";
        if (!flies) AddSolidBody();
        moveSpeed = speed > 0f ? speed : movementSpeed;
        health = startingHealth + Mathf.Max(0, level / 20);
        ApplyProfile(kind, level);
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null) spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        int seed = unchecked(level * 486187739 +
            Mathf.RoundToInt(transform.position.x * 100f) * 16777619 +
            Mathf.RoundToInt(transform.position.y * 100f));
        if (kind is "GreenSlime" or "RedSlime")
        {
            baseColor = SlimeColor(level, hasSpecialItem, new System.Random(seed ^ 9176));
            SetSlimeFrames();
        }
        // The Skull Cavern's purple slimes and big slimes: BlueViolet, each channel shifted up to 20.
        if (Profile.Tint is Color tint)
        {
            var shift = new System.Random(seed ^ 4127);
            baseColor = new Color(Mathf.Clamp01(tint.r + shift.Next(-20, 21) / 255f),
                Mathf.Clamp01(tint.g + shift.Next(-20, 21) / 255f), Mathf.Clamp01(tint.b + shift.Next(-20, 21) / 255f), 1f);
        }
        ApplyWalkCycle(kind);
        if (animationFrames.Length > 0) spriteRenderer.sprite = animationFrames[0];
        spriteRenderer.color = baseColor;
        spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
        nextFrameTime = Time.time + animationFrameSeconds;
        lootRandom = new System.Random(seed);
        lootDropped = false;
    }

    /// <summary>
    /// The facing-down cycle each prefab monster plays: Character.animateInFacingDirection / AnimateDown
    /// runs frames 0-3 at AnimatedSprite.interval 175 ms; Bat.behaviorAtGameTick Animate(0, 4, 80),
    /// Fly Animate(.., 4, 75) and DustSpirit's interval 45. The prefabs carried six frames at 180 ms,
    /// so frames 4-5 (the right-facing row) flashed into the walk.
    /// </summary>
    private void ApplyWalkCycle(string kind)
    {
        // Mummy and Pepper Rex walk with AnimateDown/Right/Up/Left at the default 175 ms.
        if (kind is "Mummy" or "PepperRex") { animationFrameSeconds = 0.175f; return; }
        float? seconds = kind switch
        {
            "Bat" or "FrostBat" => 0.08f,
            "Fly" => 0.075f,
            "DustSpirit" => 0.045f,
            "Bug" or "Ghost" or "CarbonGhost" or "IridiumCrab" or "Grub" or "LavaCrab" or "MetalHead" or "RockCrab" or "RockGolem" or "ShadowBrute"
                or "ShadowShaman" or "Skeleton" or "SquidKid" or "GreenSlime" or "RedSlime" => 0.175f,
            _ => null
        };
        if (seconds == null) return;
        animationFrameSeconds = seconds.Value;
        if (kind is not ("Bat" or "FrostBat" or "DustSpirit" or "GreenSlime" or "RedSlime"))
        {
            // Character.animateInFacingDirection: rows down, right, up, left (Fly: Animate(facing
            // 0 ? 8 : 2 ? 0 : facing * 4)); cut from the whole sheet when it holds them.
            sheetFrames = SheetFrames(animationFrames.Length > 0 ? animationFrames[0] : null);
            directional = sheetFrames != null && sheetFrames.Length >= 16;
        }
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
        if (!directional || SelfDriven) return;
        string state;
        Sprite[] frames;
        if (golemAsleep)
        {
            if (golemWakeStart < 0f)
            {
                if (WithinTiles(3)) { golemWakeStart = Time.time; GameAudio.Play("rockGolemSpawn"); }
                state = "stone"; frames = new[] { sheetFrames[16] };
            }
            else
            {
                int frame = 16 + Mathf.FloorToInt((Time.time - golemWakeStart) / 0.075f);
                if (frame >= 24) { golemAsleep = false; UpdateFrames(); return; }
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
        Move(((Vector2)transform.position - from).normalized * 0.12f);
        if (crabShellHealth <= 0)
        {
            crabShellGone = true;
            GameAudio.Play("stoneCrack");
            RadialDebris.Spawn(transform.position, 14, UnityEngine.Random.Range(2, 7) + UnityEngine.Random.Range(2, 7));
        }
        return true;
    }

    /// <summary>The step this frame: crabs and golems may hold still, a bare crab runs away (RockCrab.behaviorAtGameTick).</summary>
    private Vector2 Step(Vector2 position, Vector2 standing)
    {
        float distance = moveSpeed * Time.fixedDeltaTime;
        if (golemAsleep || CrabHidden) return Vector2.zero;
        if (crab && crabShellGone)
        {
            Vector2 offset = standing - position;
            Vector2 away = Mathf.Abs(offset.y) > 3f ? new Vector2(offset.x > 0f ? -1f : 1f, 0f)
                : new Vector2(0f, offset.y > 0f ? -1f : 1f);
            return away * distance;
        }
        return Vector2.MoveTowards(position, standing, distance) - position;
    }

    /// <summary>Monster.parseMonsterInfo with the floor's constructor adjustments, and the variant's sheet.</summary>
    private void ApplyProfile(string kind, int level)
    {
        Profile = MineMonsterProfile.For(kind, level);
        var data = MonsterData.For(Profile.DataName);
        if (data != null)
        {
            health = Profile.HealthOverride > 0 ? Profile.HealthOverride : data.Health * Profile.HealthMultiplier;
            contactDamage = data.Damage * Profile.DamageMultiplier;
            resilience = data.Resilience;
            missChance = data.MissChance;
            // Serpents dart at their Data/Monsters speed (2 px a tick, about two tiles a second).
            if (kind == "Serpent") moveSpeed = data.Speed * 60f / 64f;
        }
        // GreenSlime: a slime carrying a special item has triple health and double damage.
        if (HasSpecialItem && kind is "GreenSlime" or "RedSlime")
        {
            health *= 3;
            contactDamage *= 2;
        }
        MaxHealth = health;
        deathHandler = GetComponent<IMonsterDeathHandler>();
        if (string.IsNullOrEmpty(Profile.Sheet) || animationFrames.Length == 0) return;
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

    private void SetSlimeFrames()
    {
        if (animationFrames.Length == 0 || animationFrames[0] == null) return;
        Texture2D sheet = animationFrames[0].texture;
        if (sheet == null || sheet.width < 64 || sheet.height < 144) return;
        if (!SlimeSheets.TryGetValue(sheet, out var frames))
        {
            var body = new Sprite[4];
            for (int frame = 0; frame < body.Length; frame++)
                body[frame] = SlimeSprite(16 * frame, 0);
            frames = (body, SlimeSprite(48, 120));
            SlimeSheets.Add(sheet, frames);
        }
        animationFrames = frames.Body;
        // The original draws the face separately in white over the tinted body.
        var face = new GameObject("Slime Face");
        face.transform.SetParent(transform, false);
        slimeFace = face.AddComponent<SpriteRenderer>();
        slimeFace.sprite = frames.Face;
        slimeFace.sharedMaterial = spriteRenderer.sharedMaterial;

        Sprite SlimeSprite(int x, int y) => Sprite.Create(sheet, new Rect(x, sheet.height - y - 24, 16, 24),
            new Vector2(0.5f, 1f / 3f), 16, 0, SpriteMeshType.FullRect);
    }

    /// <summary>
    /// Drops use the project's pooled WorldItemDrop/inventory flow. This is also
    /// called automatically by TakeDamage when the monster reaches zero health.
    /// </summary>
    private int burglarRings;

    public void DropLoot(ItemData specialFloorReward = null)
    {
        if (lootDropped) return;
        lootDropped = true;
        if (HasSpecialItem)
        {
            ItemData reward = specialFloorReward != null ? specialFloorReward : CreateSpecialFloorReward();
            if (reward != null)
                WorldItemDrop.Spawn(reward, 1, transform.position, UnityEngine.Random.insideUnitCircle);
            else
                Debug.LogWarning($"[MineMonsterInstance] Couldn't create the rare reward for mine floor {MineLevel}.", this);
        }
        DropRule[] rules = null;
        // Monster.getExtraDropItems / objectsToDrop: the Data/Monsters drops of the entry it was built from.
        var data = Profile != null ? MonsterData.For(Profile.DataName) : null;
        if (data != null)
        {
            rules = new DropRule[data.Drops.Length];
            for (int i = 0; i < rules.Length; i++) rules[i] = new DropRule(data.Drops[i].ObjectId, data.Drops[i].Chance);
        }
        else if (!LootTables.TryGetValue(MonsterKind ?? string.Empty, out rules)) return;
        // GameLocation.monsterDrop: the Burglar's Ring rolls the Data/Monsters drops a second time.
        int rolls = data != null && burglarRings > 0 ? 2 : 1;
        for (int pass = 0; pass < rolls; pass++)
        foreach (DropRule rule in rules)
        {
            if (lootRandom.NextDouble() >= rule.chance) continue;
            // Negative monster-drop IDs map to special object IDs:
            // -4 is Wood and -6 is Fiber. They are not the positive IDs 4/6.
            int objectId = rule.objectId switch { -4 => 388, -6 => 771, _ => rule.objectId };
            ItemData item = GetDropItem(objectId);
            int count = rule.minCount == rule.maxCount
                ? rule.minCount
                : lootRandom.Next(rule.minCount, rule.maxCount + 1);
            if (item != null) WorldItemDrop.Spawn(item, count, transform.position, UnityEngine.Random.insideUnitCircle);
        }
    }

    public void TakeDamage(int damage, Vector2 knockbackDirection) => TakeDamage(damage, knockbackDirection, false, false);

    /// <summary>
    /// Monster.takeDamage: resilience comes off, the hit can miss; an Armored Bug shrugs off weapons;
    /// a death handler (the Mummy) may refuse to die. Returns what was dealt (-1 for a miss).
    /// </summary>
    internal int TakeDamage(int damage, Vector2 knockbackDirection, bool isBomb, bool crit,
        double addedPrecision = 0, float knockback = 1f)
    {
        if (!isActiveAndEnabled || health <= 0 || Hidden) return 0;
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
        int dealt = CombatMath.MonsterTakes(damage, resilience, missChance, addedPrecision);
        DamageNumbers.Show(transform.position, dealt, crit);
        if (dealt < 0) return -1;
        health -= dealt;
        // GameLocation.damageMonster: setInvincibleCountdown(450 / 2) -> startGlowing(red, rate 0.25).
        hurtFlashStart = Time.time;
        hurtFlashUntil = Time.time + 0.225f;
        if (!SelfDriven) Move(knockbackDirection.normalized * (0.12f * Mathf.Max(0f, knockback)));
        GameAudio.Play("hitEnemy");
        if (health > 0) return dealt;
        if (deathHandler != null && deathHandler.PreventDeath(isBomb))
        {
            health = MaxHealth;
            return dealt;
        }

        GameAudio.Play("monsterdead");
        // GameLocation.damageMonster: slay quests count the kill.
        var online = FindFirstObjectByType<OnlineGameState>();
        online?.ReportMonsterKill(MonsterKind, MineLevel);
        // Ring.onMonsterSlay: the local farmer's rings react to the kill (Hot Java adds drops).
        var killer = online != null ? online.GetComponent<NetworkCharacterStats>() : null;
        burglarRings = killer != null ? killer.RingCount(526) : 0;
        DropLoot();
        if (killer != null)
            foreach (int objectId in killer.OnMonsterSlain(this))
            {
                ItemData extra = GetDropItem(objectId);
                if (extra != null) WorldItemDrop.Spawn(extra, 1, transform.position, UnityEngine.Random.insideUnitCircle);
            }
        deathHandler?.OnDeath();
        MineManager.OnMonsterKilled(transform.position);
        Destroy(gameObject);
        return dealt;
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
            380 => "Iron Ore", 382 => "Coal", 390 => "Stone", 414 => "Crystal Fruit",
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
            if (!SelfDriven && animationFrames != null && animationFrames.Length > 1 && Time.time >= nextFrameTime)
            {
                animationFrame = (animationFrame + 1) % animationFrames.Length;
                spriteRenderer.sprite = animationFrames[animationFrame];
                nextFrameTime = Time.time + animationFrameSeconds;
            }
            spriteRenderer.sortingOrder = WorldSortOrder.GetOrder(transform.position.y);
            if (slimeFace != null)
            {
                slimeFace.sortingOrder = spriteRenderer.sortingOrder + 1;
                slimeFace.transform.localPosition = Vector3.up * (animationFrame % 3 == 0 ? 0f : 1f / 16f);
            }
        }

    }

    private void FixedUpdate()
    {
        if (target == null || health <= 0 || LocationManager.Instance?.IsWarping == true ||
            FarmDayClock.Instance?.IsCutscenePaused == true || FarmDayClock.Instance?.IsChangingDay == true ||
            NpcConversation.IsOpen || FullInventoryMenuUI.IsOpen || MineElevatorUI.IsOpen) return;

        Vector2 standing = target.StandingPosition;
        Vector2 position = transform.position;
        if (!SelfDriven)
        {
            Vector2 step = Step(position, standing);
            Move(step);
            Vector2 moved = (Vector2)transform.position - position;
            moving = moved.sqrMagnitude > 1e-8f;
            if (directional && step.sqrMagnitude > 1e-8f)
            {
                // faceGeneralDirection: the larger axis; a little slack keeps a diagonal chase from flickering.
                bool horizontal = facing is 1 or 3
                    ? Mathf.Abs(step.x) * 1.25f >= Mathf.Abs(step.y) : Mathf.Abs(step.x) > Mathf.Abs(step.y) * 1.25f;
                facing = horizontal ? (step.x > 0f ? 1 : 3) : (step.y > 0f ? 0 : 2);
            }
        }

        if (contactDamage <= 0 || targetCollider == null || !targetCollider.enabled) return;
        Bounds playerBounds = targetCollider.bounds;
        Vector2 offset = transform.position - playerBounds.center;
        // A small margin: the solid bodies stop the two a step apart instead of overlapping.
        Vector2 contact = Footprint * 0.5f + (Vector2)playerBounds.extents + new Vector2(0.08f, 0.08f);
        if (Mathf.Abs(offset.x) > contact.x || Mathf.Abs(offset.y) > contact.y) return;
        targetController?.TakeMineContactDamage(contactDamage, IsSlime, transform.position, this);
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

