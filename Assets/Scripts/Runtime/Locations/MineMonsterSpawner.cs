using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Spawns configured monster prefabs over clear floor tiles in a mine level.
/// Loads the built-in Resources/Monsters prefabs by MineMonsterKind, with an
/// Inspector override available for custom variants.
/// </summary>
public sealed class MineMonsterSpawner : MonoBehaviour
{
    public enum MineMonsterKind
    {
        GreenSlime, RockCrab, Bug, Grub, RockGolem, Bat, FrostBat, DustSpirit,
        Skeleton, Ghost, RedSlime, LavaCrab, MetalHead, ShadowBrute,
        ShadowShaman, SquidKid, Fly, Duggy,
        // The Skull Cavern's own monsters.
        Serpent, Mummy, CarbonGhost, IridiumCrab, BigSlime, PepperRex
    }

    private readonly Dictionary<MineMonsterKind, GameObject> runtimeTemplates = new();

    // MineShaft.ApplyDiggableTileFixes: the mine sheet's dirt tiles 165, 181 and 183 are Diggable.
    // Duggy: Diggable tiles, or TileIndex 0 (the hole a Duggy leaves).
    private static readonly string[] DiggableTiles = { "_mine_165", "_mine_181", "_mine_183", "_mine_0" };
    private GameObject duggyTemplate;

    /// <summary>Whether the floor tile under <paramref name="world"/> is diggable dirt.</summary>
    internal bool IsDiggable(Vector3 world) => back != null && IsDiggable(back.WorldToCell(world));

    private bool IsDiggable(Vector3Int cell)
    {
        string name = back.GetTile(cell)?.name;
        if (name == null) return false;
        foreach (string suffix in DiggableTiles)
            if (name.EndsWith(suffix, StringComparison.Ordinal)) return true;
        return false;
    }

    [Serializable]
    private struct MonsterPrefab
    {
        public MineMonsterKind kind;
        public GameObject prefab;
    }

    [Header("Monster prefabs")]
    [SerializeField] private MonsterPrefab[] monsterPrefabs = Array.Empty<MonsterPrefab>();
    [SerializeField] private Transform monsterParent;

    [Header("Floor population")]
    [SerializeField, Range(0f, 1f)] private float infestedFloorChance = 0.044f;
    [SerializeField] private bool forceInfestedFloor;
    [SerializeField] private int randomSeed = -1;

    [Header("Flying monster event")]
    // performTenMinuteUpdate: every ten game minutes (7 s).
    [SerializeField, Min(1f)] private float eventCheckSeconds = 7f;
    [SerializeField, Range(0f, 1f)] private float flyingEventChance = 0.1f;
    [SerializeField, Range(0f, 1f)] private float fogEventChance = 0.11f;
    [SerializeField, Min(1f)] private float fogDurationSeconds = 35f;
    [SerializeField, Min(0.1f)] private float fogSpawnInterval = 4f;
    [SerializeField, Min(0f)] private float flySpeed = 4f;
    [SerializeField, Min(0.1f)] private float cameraEdgePadding = 1.5f;

    private static readonly Vector3Int[] Neighbors =
    {
        Vector3Int.up, Vector3Int.down, Vector3Int.left, Vector3Int.right
    };

    private readonly Dictionary<MineMonsterKind, GameObject> prefabCache = new();
    private readonly HashSet<MineMonsterKind> missingPrefabWarnings = new();
    private readonly HashSet<Vector3Int> occupiedCells = new();
    private readonly HashSet<Vector3Int> rockCells = new();
    private readonly HashSet<GameObject> spawnedMonsters = new();
    private readonly Collider2D[] movementHits = new Collider2D[16];

    private Tilemap back;
    private Tilemap buildings;
    private Tilemap front;
    private Tilemap collision;
    private GameLocation location;
    private System.Random random;
    private Coroutine flyingEventRoutine;
    private int mineLevel;
    private Vector3 startLadderPos;
    private bool prepared;
    private bool populated;
    private bool infestedFloor;
    private bool slimeArea;
    private bool ghostSpawned;
    private bool fogActive;

    public int MineLevel => mineLevel;
    public bool IsInfestedFloor => infestedFloor;
    public bool IsFogActive => fogActive;
    public IReadOnlyCollection<GameObject> SpawnedMonsters => spawnedMonsters;
    public event Action<bool> FogStateChanged;

    /// <summary>Farmer.FacingDirection: 0 up, 1 right, 2 down, 3 left.</summary>
    private static int FacingIndex(Vector2 facing) =>
        Mathf.Abs(facing.x) > Mathf.Abs(facing.y) ? (facing.x > 0f ? 1 : 3) : (facing.y > 0f ? 0 : 2);

    // MeleeWeapon.getAreaOfEffect for swords and clubs, by facing then swing frame: x, y, width, height
    // in pixels from the farmer's standing point (y down), 64 to a tile. The blade sweeps across
    // the farmer's front as the frames go by.
    private static readonly RectInt[][] SwipeAreas =
    {
        new[] { new RectInt(-92, -92, 64, 64), new RectInt(-80, -136, 64, 96), new RectInt(-44, -148, 64, 112),
                new RectInt(8, -140, 64, 112), new RectInt(24, -112, 64, 96), new RectInt(44, -112, 64, 64) },
        new[] { new RectInt(-20, -148, 64, 64), new RectInt(28, -108, 64, 64), new RectInt(36, -68, 64, 64),
                new RectInt(36, -27, 64, 64), new RectInt(-4, -4, 64, 64), new RectInt(-36, 8, 64, 64) },
        new[] { new RectInt(40, -76, 64, 64), new RectInt(24, -16, 64, 64), new RectInt(8, -12, 64, 64),
                new RectInt(-44, 8, 64, 64), new RectInt(-112, -8, 96, 64), new RectInt(-100, -28, 64, 64) },
        new[] { new RectInt(-32, -140, 64, 64), new RectInt(-96, -120, 64, 64), new RectInt(-104, -68, 64, 64),
                new RectInt(-88, -27, 64, 64), new RectInt(-64, -4, 64, 64), new RectInt(-24, 0, 64, 64) }
    };

    // The dagger's narrower, longer stab (type 1), by facing.
    private static readonly RectInt[] StabAreas =
    {
        new(-17, -122, 57, 106), new(20, -56, 64, 74), new(-25, 8, 53, 48), new(-84, -56, 64, 74)
    };

    // MeleeWeapon.triggerClubFunction: 384 x 384 pixels around the farmer (Position.X - 192,
    // the bounding box's top - 192), measured from the standing point like the areas above.
    internal static readonly RectInt ClubSmashArea = new(-224, -208, 384, 384);

    /// <summary>
    /// MeleeWeapon.DoDamage on one frame of a swing: the area for that frame (<paramref name="frame"/>
    /// 0-5 for swords and clubs, -1 for a dagger's stab), grown by the weapon's addedAreaOfEffect.
    /// A struck monster is invincible 450 / 2 ms (a dagger's 450 / 3). During the dagger's flurry
    /// (<paramref name="daggerHitsLeft"/> 4..1) the stabs while more than one is left set no
    /// invincibility and stun the monster 50 ms instead; the last one sets the dagger's 150 ms.
    /// </summary>
    public static int DamageMonstersInSwingArea(CharacterMotor attacker, MeleeWeaponData weapon,
        NetworkCharacterStats stats, int frame, HashSet<MineMonsterInstance> struck, int daggerHitsLeft = 0)
    {
        if (attacker == null) return 0;
        int direction = FacingIndex(attacker.Facing);
        RectInt area = frame < 0 ? StabAreas[direction] : SwipeAreas[direction][Mathf.Clamp(frame, 0, 5)];
        int grow = weapon != null ? weapon.addedAreaOfEffect : 0;
        if (grow != 0) area = new RectInt(area.x - grow, area.y - grow, area.width + grow * 2, area.height + grow * 2);
        bool dagger = weapon != null && weapon.weaponType == MeleeWeaponType.Dagger;
        bool flurry = dagger && daggerHitsLeft > 1;
        int invincibleMs = flurry ? 0 : 450 / (dagger ? 3 : 2);
        return DamageMonstersInArea(attacker, area, MeleeHit.Swing(weapon, stats != null ? stats.Rings : default),
            stats, struck, invincibleMs, flurry ? 50 : 0);
    }

    /// <summary>
    /// GameLocation.damageMonster: every monster of this mine floor inside <paramref name="area"/>
    /// (pixels from the farmer's standing point, y down) takes <paramref name="hit"/>, once per
    /// <paramref name="struck"/> set, as a monster's invincibility after a hit keeps it from being
    /// hit twice by one swing. A hidden or invincible monster is skipped (it does not count as hit),
    /// and so is one a wall stands in front of (isMonsterDamageApplicable).
    /// </summary>
    internal static int DamageMonstersInArea(CharacterMotor attacker, RectInt area, in MeleeHit hit,
        NetworkCharacterStats stats, HashSet<MineMonsterInstance> struck, int invincibleMs = 225, int stunMs = 0,
        bool ignoreWalls = false)
    {
        GameLocation location = LocationManager.Instance?.CurrentLocation;
        if (attacker == null || location == null || !IsMineLocation(location)) return 0;
        Vector2 standing = attacker.StandingPosition;
        var center = new Vector2(standing.x + (area.x + area.width * 0.5f) / 64f,
            standing.y - (area.y + area.height * 0.5f) / 64f);
        var size = new Vector2(area.width / 64f, area.height / 64f);
        int count = 0;
        foreach (Collider2D collider in Physics2D.OverlapBoxAll(center, size, 0f))
        {
            MineMonsterInstance monster = collider != null ? collider.GetComponentInParent<MineMonsterInstance>() : null;
            if (monster == null || !monster.isActiveAndEnabled || monster.Hidden || monster.IsInvincible ||
                !monster.transform.IsChildOf(location.transform) || struck.Contains(monster)) continue;
            if (!ignoreWalls && !DamageApplicable(location, standing, monster)) continue;
            struck.Add(monster);
            Strike(attacker, monster, hit, stats, invincibleMs, stunMs);
            count++;
        }
        return count;
    }

    /// <summary>
    /// GameLocation.isMonsterDamageApplicable: a monster more than one tile away (not a glider) is reached
    /// only if a walk from the farmer's tile to its tile, one step at a time along the longer axis first
    /// (or along the vertical first), meets no wall (a Buildings tile) and no solid object such as a stone.
    /// </summary>
    internal static bool DamageApplicable(GameLocation location, Vector2 farmer, MineMonsterInstance monster)
    {
        if (monster.IsGlider) return true;
        Tilemap walls = location != null ? location.transform.Find("Buildings")?.GetComponent<Tilemap>() : null;
        if (walls == null) return true;
        Vector3Int a = walls.WorldToCell(farmer), b = walls.WorldToCell(monster.transform.position);
        if (Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) <= 1) return true;
        return ClearWalk(walls, a, b, true) || ClearWalk(walls, a, b, false);
    }

    private static bool ClearWalk(Tilemap walls, Vector3Int from, Vector3Int to, bool horizontalBias)
    {
        int dx = to.x - from.x, dy = to.y - from.y;
        var key = from;
        while (dx != 0 || dy != 0)
        {
            bool stepX = horizontalBias ? Mathf.Abs(dx) >= Mathf.Abs(dy) : Mathf.Abs(dy) < Mathf.Abs(dx);
            if (stepX) { key.x += Math.Sign(dx); dx -= Math.Sign(dx); }
            else { key.y += Math.Sign(dy); dy -= Math.Sign(dy); }
            if (walls.HasTile(key) || SolidObjectAt(walls.GetCellCenterWorld(key))) return false;
        }
        return true;
    }

    /// <summary>A stone, barrel or other world resource standing on the tile (Object.isPassable false).</summary>
    private static bool SolidObjectAt(Vector3 tileCenter)
    {
        foreach (Collider2D collider in Physics2D.OverlapPointAll(tileCenter))
            if (collider != null && !collider.isTrigger && collider.GetComponentInParent<WorldResource>() != null)
                return true;
        return false;
    }

    /// <summary>
    /// GameLocation.damageMonster for one monster: its own roll of <paramref name="hit"/>, thrown
    /// away from the farmer (Utility.getAwayFromPlayerTrajectory) by the hit's knockback; a crit plays
    /// "crit" and, when the blow lands, five sparkles (TAS 362) burst round the monster; the Galaxy Sword
    /// leaves one on every monster it reaches.
    /// </summary>
    internal static void Strike(CharacterMotor attacker, MineMonsterInstance monster, in MeleeHit hit,
        NetworkCharacterStats stats, int invincibleMs = 225, int stunMs = 0)
    {
        if (attacker == null || monster == null) return;
        int[] professions = attacker.GetComponent<OnlineGameState>()?.Snapshot?.professions;
        int amount = CombatMath.WeaponHit(hit, stats != null ? stats.AttackBonus : 0,
            stats != null ? stats.LuckBonus : 0, professions, out bool crit);
        if (crit) GameAudio.Play("crit");
        Vector2 away = (Vector2)monster.transform.position - (Vector2)attacker.StandingPosition;
        if (away.sqrMagnitude < 0.0001f) away = attacker.Facing;
        Vector3 at = monster.transform.position;
        int dealt = monster.TakeDamage(amount, away, false, crit, hit.Precision, hit.Knockback, invincibleMs);
        if (monster != null) monster.StunMs = stunMs;
        if (hit.GalaxySword) SheetAnimationEffect.Sparkle(at, UnityEngine.Random.Range(50, 120) / 1000f);
        if (crit && dealt > 0 && monster != null && monster.Health > 0) CritSparkles(at);
    }

    /// <summary>damageMonster on a crit that does not kill: five sparkles, one big then four small and staggered.</summary>
    private static void CritSparkles(Vector3 at)
    {
        float Interval() => UnityEngine.Random.Range(15, 50) / 1000f;
        Vector3 Jitter(int side) => new Vector3((UnityEngine.Random.Range(-21, 21) + side) / 64f,
            -UnityEngine.Random.Range(-21, 21) / 64f);
        SheetAnimationEffect.Sparkle(at, Interval(), 0f, 0.75f, 0.75f);
        for (int i = 1; i <= 4; i++)
            SheetAnimationEffect.Sparkle(at + Jitter(i % 2 == 1 ? -32 : 32), Interval(), i * 0.05f, 0.5f, 0.75f);
    }

    private static bool IsMineLocation(GameLocation location) =>
        location != null && (MineManager.IsMineFloor(location.LocationName) ||
            string.Equals(location.LocationName, "Mine", System.StringComparison.OrdinalIgnoreCase));

    /// <summary>Initialize deterministic per-level state before resource population.</summary>
    public void PrepareFloor(int level, Vector3 ladderPosition)
    {
        ResolveReferences();
        if (prepared && mineLevel == level)
        {
            startLadderPos = ladderPosition;
            return;
        }

        mineLevel = level;
        startLadderPos = ladderPosition;
        int day = FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : 1;
        int seed = randomSeed >= 0 ? randomSeed : unchecked(level * 73856093 ^ day * 19349663);
        random = new System.Random(seed);
        // MineShaft.loadLevel: 4.4% of the floors whose map is 6-29 (but not 10, 15, 20, 25 or 19) are infested,
        // half with slimes (mine_slime) and half with the floor's monsters; every monster must die.
        int map = MineManager.RoomTemplate(level) % 40;
        infestedFloor = forceInfestedFloor || (!MineMonsterProfile.IsSkullCavern(level) && level <= 120 &&
            map % 5 != 0 && map > 5 && map < 30 && map != 19 && random.NextDouble() < infestedFloorChance);
        slimeArea = infestedFloor && random.NextDouble() < 0.5;
        prepared = true;
    }

    /// <summary>Call after the player has arrived at startLadderPos.</summary>
    public void PopulateFloor()
    {
        if (populated || !prepared || !IsMineLocation(location)) return;
        ResolveReferences();
        if (back == null)
        {
            Debug.LogWarning($"[MineMonsterSpawner] {name}: missing Back Tilemap; cannot populate mine floor.", this);
            return;
        }

        populated = true;
        occupiedCells.Clear();
        rockCells.Clear();
        CacheExistingRocks();

        // Monster spawn chance is zero on floor 1 and elevator/chest floors.
        // adjustLevelChances: the Skull Cavern has no quiet floors but Mr. Qi's (level 220).
        bool skull = MineMonsterProfile.IsSkullCavern(mineLevel);
        float monsterChance = mineLevel is 1 or 220 || !skull && mineLevel % 10 == 0
            ? 0f
            : infestedFloor ? 0.025f : 0.002f + random.Next(200) / 10000f;
        if (monsterChance <= 0f) return;

        var resources = location.GetComponent<MineResourceSpawner>();
        bool prismaticSpawned = false;
        foreach (Vector3Int cell in back.cellBounds.allPositionsWithin)
        {
            if (!IsEligibleCell(cell, startLadderPos)) continue;
            if (random.NextDouble() >= monsterChance) continue;

            MineMonsterKind kind = ChooseMonster(cell);
            // populateLevel: a monster of the stone floor's first pass carries the special item 0.175% of
            // the time; one of the second pass (open ground that is not stone) 1%, and brings no kin.
            bool stone = resources == null || resources.IsStoneSurface(cell);
            MineMonsterInstance monster = TrySpawn(kind, cell, stone ? 0.00175 : 0.01);
            if (monster == null || !stone) continue;

            // populateLevel: while the Wizard's order runs, one slime of the floor may be prismatic.
            if (kind is MineMonsterKind.GreenSlime or MineMonsterKind.RedSlime && !prismaticSpawned &&
                UnityEngine.Random.value <= 0.012f + (FarmDayClock.Instance?.DailyLuck ?? 0f) / 10f && WantsPrismaticSlime())
            {
                prismaticSpawned = true;
                monster.MakePrismatic();
            }
            if (kind == MineMonsterKind.Grub) TrySpawnCluster(kind, cell, 0.4);
            else if (kind == MineMonsterKind.DustSpirit) TrySpawnCluster(kind, cell, 0.6);
        }
        // populateLevel's clearings: the floor's monster on the cleared stone tiles picked for one.
        foreach (Vector3Int cell in MineResourceSpawner.ClearingMonsterCells)
            TrySpawn(ChooseMonster(cell), cell, 0);

        if (infestedFloor)
        {
            // populateLevel: a floor that must be cleared gets a Bat four tiles from the ladder when it has
            // at most one monster; resetLocalState announces it (Mines_Infested / Mines_Overrun).
            if (spawnedMonsters.Count <= 1) SpawnAt(MineMonsterKind.Bat, startLadderPos + new Vector3(4f, -4f, 0f));
            int day = FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : 1;
            HudToast.Show(new System.Random(day).NextDouble() < 0.5
                ? "Tầng này đầy quái vật!" : "Quái vật đã tràn ngập tầng này!");
        }

        if (flyingEventRoutine == null)
            flyingEventRoutine = StartCoroutine(FlyingMonsterEvents());
    }

    private MineMonsterKind ChooseMonster(Vector3Int cell)
    {
        float distance = Vector3.Distance(back.GetCellCenterWorld(cell), startLadderPos);
        if (MineMonsterProfile.IsSkullCavern(mineLevel)) return ChooseSkullCavernMonster(distance);
        // getMonsterForThisLevel on a slime floor: a Big Slime one time in five, else the floor's slime.
        if (slimeArea)
            return random.NextDouble() < 0.2 ? MineMonsterKind.BigSlime : MineMonsterKind.GreenSlime;

        if (mineLevel <= 29)
        {
            if (!infestedFloor && random.NextDouble() < 0.25) return MineMonsterKind.Bug;
            // getMonsterForThisLevel: a Duggy waits under any diggable spawn tile down to floor 30.
            if (IsDiggable(cell)) return MineMonsterKind.Duggy;
            if (random.NextDouble() < 0.15) return MineMonsterKind.RockCrab;
            if (mineLevel < 15) return MineMonsterKind.GreenSlime;
            if (random.NextDouble() < 0.05 && distance > 10f) return MineMonsterKind.Fly;
            return random.NextDouble() < 0.45 ? MineMonsterKind.GreenSlime : MineMonsterKind.Grub;
        }

        if (mineLevel <= 39)
            return distance > 10f && random.NextDouble() < 0.1 ? MineMonsterKind.Bat : MineMonsterKind.RockGolem;

        if (mineLevel <= 79)
        {
            // Above floor 70 the original level selector gives skeletons priority.
            if (mineLevel >= 70 && random.NextDouble() < 0.75) return MineMonsterKind.Skeleton;
            if (random.NextDouble() < 0.3) return MineMonsterKind.DustSpirit;
            if (distance > 10f && random.NextDouble() < 0.3) return MineMonsterKind.FrostBat;
            if (!ghostSpawned && mineLevel >= 50 && distance > 10f && random.NextDouble() < 0.3)
            {
                ghostSpawned = true;
                return MineMonsterKind.Ghost;
            }
            // The fall-through of getMonsterForThisLevel: GreenSlime(level), a Frost Jelly here.
            return MineMonsterKind.GreenSlime;
        }

        // Keep the selector's ordered checks: listed percentages are
        // sequential chances, not mutually exclusive percentages summing to 100.
        // isDarkArea (floors 110-119): a Lava Bat one time in four.
        if (mineLevel is >= 110 and < 120 && random.NextDouble() < 0.25) return MineMonsterKind.Bat;
        if (random.NextDouble() < 0.15) return MineMonsterKind.RedSlime;
        if (random.NextDouble() < 0.15) return MineMonsterKind.MetalHead;
        if (random.NextDouble() < 0.25) return MineMonsterKind.ShadowBrute;
        if (random.NextDouble() < 0.25) return MineMonsterKind.ShadowShaman;
        if (random.NextDouble() < 0.25) return MineMonsterKind.LavaCrab;
        if (mineLevel >= 90 && distance > 8f && random.NextDouble() < 0.2)
            return MineMonsterKind.SquidKid;
        return MineMonsterKind.RedSlime;
    }

    /// <summary>MineShaft.getMonsterForThisLevel for the Skull Cavern (mine area 121).</summary>
    private MineMonsterKind ChooseSkullCavernMonster(float distance)
    {
        if (MineManager.IsDarkSkullFloor(mineLevel))
            return random.NextDouble() < 0.18 && distance > 8f ? MineMonsterKind.CarbonGhost : MineMonsterKind.Mummy;
        if (mineLevel % 20 == 0 && distance > 10f) return MineMonsterKind.Bat;
        if (mineLevel % 16 == 0 && !infestedFloor) return MineMonsterKind.Bug;
        if (random.NextDouble() < 0.33 && distance > 10f) return MineMonsterKind.Serpent;
        if (random.NextDouble() < 0.33 && distance > 10f && mineLevel >= 171) return MineMonsterKind.Bat;
        if (mineLevel >= 126 && distance > 10f && random.NextDouble() < 0.04 && !infestedFloor) return MineMonsterKind.PepperRex;
        if (random.NextDouble() < 0.33 && !infestedFloor) return MineMonsterKind.Bug;
        if (random.NextDouble() < 0.25) return MineMonsterKind.GreenSlime;
        if (mineLevel >= 146 && random.NextDouble() < 0.25) return MineMonsterKind.IridiumCrab;
        return MineMonsterKind.BigSlime;
    }

    /// <summary>Puts a monster down at a world position (a Big Slime's offspring).</summary>
    internal void SpawnAt(MineMonsterKind kind, Vector3 position)
    {
        GameObject prefab = GetPrefab(kind);
        if (prefab == null || back == null) return;
        GameObject monster = Instantiate(prefab, position, Quaternion.identity, monsterParent);
        monster.SetActive(true);
        var marker = (monster.TryGetComponent<MineMonsterInstance>(out var found) ? found : monster.AddComponent<MineMonsterInstance>());
        marker.Initialize(this, mineLevel, kind.ToString(), false, FindPlayer());
        AttachRangedAttack(monster, kind);
        spawnedMonsters.Add(monster);
    }

    /// <summary>
    /// Monsters with no authored prefab: the Skull Cavern's variants reuse their cousin's prefab (the
    /// profile swaps the sheet), the rest are built from their sheets.
    /// </summary>
    private GameObject RuntimeTemplate(MineMonsterKind kind)
    {
        switch (kind)
        {
            case MineMonsterKind.CarbonGhost: return GetPrefab(MineMonsterKind.Ghost);
            case MineMonsterKind.IridiumCrab: return GetPrefab(MineMonsterKind.RockCrab);
            case MineMonsterKind.Duggy: return DuggyTemplate();
        }
        if (runtimeTemplates.TryGetValue(kind, out GameObject cached)) return cached;
        (string sheet, int width, int height, int first, int count, System.Type behaviour) = kind switch
        {
            MineMonsterKind.Serpent => ("Serpent", 32, 32, 0, 10, typeof(SerpentFlight)),
            MineMonsterKind.Mummy => ("Mummy", 16, 32, 0, 16, typeof(MummyCrumble)),
            MineMonsterKind.BigSlime => ("Big Slime", 32, 32, 0, 4, typeof(BigSlimeSplit)),
            MineMonsterKind.PepperRex => ("Pepper Rex", 32, 32, 0, 16, typeof(PepperRexBreath)),
            _ => (null, 0, 0, 0, 0, null)
        };
        if (sheet == null) return null;
        Sprite[] frames = MonsterSheets.Frames(sheet, width, height, kind == MineMonsterKind.Serpent ? 0.5f : 0.2f);
        if (frames == null) return null;
        var template = new GameObject(kind + " Template");
        template.SetActive(false);
        template.transform.SetParent(transform, false);
        template.AddComponent<SpriteRenderer>();
        var instance = template.AddComponent<MineMonsterInstance>();
        // Walkers keep every row (they pick the one they face); fliers loop their animation.
        instance.UseFrames(kind is MineMonsterKind.Mummy or MineMonsterKind.PepperRex ? frames : MonsterSheets.Slice(frames, first, count), 1, 0);
        template.AddComponent(behaviour);
        runtimeTemplates[kind] = template;
        return template;
    }

    private void TrySpawnCluster(MineMonsterKind kind, Vector3Int center, double chancePerNeighbor)
    {
        foreach (Vector3Int direction in Neighbors)
        {
            if (random.NextDouble() >= chancePerNeighbor) continue;
            Vector3Int neighbor = center + direction;
            TrySpawn(kind, neighbor);
        }
    }

    private bool IsEligibleCell(Vector3Int cell, Vector3 referencePosition)
    {
        if (!back.HasTile(cell) || occupiedCells.Contains(cell) || rockCells.Contains(cell)) return false;
        if (buildings != null && buildings.HasTile(cell)) return false;
        if (front != null && front.HasTile(cell)) return false;
        if (collision != null && collision.HasTile(cell)) return false;
        if (Vector3.Distance(back.GetCellCenterWorld(cell), referencePosition) <= 5f) return false;

        // Existing colliders/characters can be placed on maps without a tile collision layer.
        Vector2 center = back.GetCellCenterWorld(cell);
        return Physics2D.OverlapCircle(center, 0.25f) == null;
    }

    /// <summary>
    /// Whether a monster may stand at <paramref name="position"/>: the floor's walls and objects,
    /// other monsters' bodies and the farmer block it (Monster.MovePosition stops at characters
    /// as the farmer stops at it); <paramref name="self"/> never blocks itself.
    /// </summary>
    internal bool CanMonsterOccupy(Vector2 position, Vector2 footprint, Transform self = null)
    {
        Vector3Int cell = back.WorldToCell(position);
        if (!back.HasTile(cell) || (collision != null && collision.HasTile(cell))) return false;
        var filter = new ContactFilter2D { useTriggers = false };
        int count = Physics2D.OverlapBox(position, footprint, 0f, filter, movementHits);
        if (count == movementHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            Transform hit = movementHits[i].transform;
            if (self != null && hit.IsChildOf(self)) continue;
            if (hit.IsChildOf(transform) || hit.GetComponentInParent<CharacterMotor>() != null) return false;
        }
        return true;
    }

    private MineMonsterInstance TrySpawn(MineMonsterKind kind, Vector3Int cell, double specialItemChance = 0.00175)
    {
        if (!IsEligibleCell(cell, startLadderPos)) return null;
        GameObject prefab = GetPrefab(kind);
        if (prefab == null) return null;

        Vector3 position = back.GetCellCenterWorld(cell);
        GameObject monster = Instantiate(prefab, position, Quaternion.identity, monsterParent);
        monster.name = $"{kind}_{mineLevel}_{cell.x}_{cell.y}";
        monster.SetActive(true);
        bool hasSpecialItem = specialItemChance > 0 && random.NextDouble() < specialItemChance;
        MineMonsterInstance marker = monster.GetComponent<MineMonsterInstance>();
        if (marker == null) marker = monster.AddComponent<MineMonsterInstance>();
        marker.Initialize(this, mineLevel, kind.ToString(), hasSpecialItem, FindPlayer());
        AttachRangedAttack(monster, kind);

        occupiedCells.Add(cell);
        spawnedMonsters.Add(monster);
        return marker;
    }

    /// <summary>FarmerTeam.SpecialOrderActive("Wizard2").</summary>
    private static bool WantsPrismaticSlime() =>
        Array.Exists(LocationManager.Instance?.LocalFarmer?.GetComponent<OnlineGameState>()?.Snapshot?.orders?.active ??
            Array.Empty<OnlineSpecialOrder>(), order => order.key == "Wizard2" && !order.complete);

    /// <summary>
    /// Gắn đòn tầm xa cho quái tạo từ prefab (Skeleton ném xương, Shadow Shaman niệm phép), giống
    /// cách các quái tạo bằng code nhận hành vi riêng; gắn vào bản sao chứ không sửa prefab gốc.
    /// </summary>
    private static void AttachRangedAttack(GameObject monster, MineMonsterKind kind)
    {
        System.Type attack = kind switch
        {
            MineMonsterKind.Skeleton => typeof(SkeletonBoneThrow),
            MineMonsterKind.ShadowShaman => typeof(ShadowShamanSpell),
            _ => null
        };
        if (attack != null && monster.GetComponent(attack) == null) monster.AddComponent(attack);
    }

    private GameObject GetPrefab(MineMonsterKind kind)
    {
        if (prefabCache.TryGetValue(kind, out GameObject cached)) return cached;
        GameObject prefab = null;
        foreach (MonsterPrefab entry in monsterPrefabs)
            if (entry.kind == kind && entry.prefab != null) { prefab = entry.prefab; break; }
        if (prefab == null) prefab = Resources.Load<GameObject>($"Monsters/{kind}");
        if (prefab == null) prefab = RuntimeTemplate(kind);

        if (prefab != null) prefabCache[kind] = prefab;
        if (prefab == null && missingPrefabWarnings.Add(kind))
            Debug.LogWarning($"[MineMonsterSpawner] No prefab for {kind}. Assign it in the Inspector or add Resources/Monsters/{kind}.prefab.", this);
        return prefab;
    }

    /// <summary>The Duggy has no authored prefab: an inactive template built from its sheet.</summary>
    private GameObject DuggyTemplate()
    {
        if (duggyTemplate != null) return duggyTemplate;
        Sprite[] frames = DuggyBurrow.Frames();
        if (frames == null) return null;
        duggyTemplate = new GameObject("Duggy Template");
        duggyTemplate.SetActive(false);
        duggyTemplate.transform.SetParent(transform, false);
        duggyTemplate.AddComponent<SpriteRenderer>();
        duggyTemplate.AddComponent<MineMonsterInstance>().UseFrames(frames, DuggyBurrow.Health, 0);
        duggyTemplate.AddComponent<DuggyBurrow>();
        return duggyTemplate;
    }

    private IEnumerator FlyingMonsterEvents()
    {
        while (isActiveAndEnabled && populated)
        {
            yield return new WaitForSeconds(eventCheckSeconds);
            // Not on the fifth floors; 10% of the checks bring the fog (11%, past floor 10, not on an
            // infested floor or in the quarry) or one flying monster.
            if (!isActiveAndEnabled || !populated || mineLevel % 5 == 0 || random.NextDouble() >= flyingEventChance) continue;

            if (mineLevel > 10 && !infestedFloor && mineLevel != 77377 && random.NextDouble() < fogEventChance)
            {
                // updateEvenIfFarmerIsntHere: 30-40 s of fog, a flier every 4 s until the last 5 s.
                SetFogActive(true);
                float until = Time.time + fogDurationSeconds + random.Next(-5, 6);
                while (Time.time < until - 5f && isActiveAndEnabled)
                {
                    yield return new WaitForSeconds(fogSpawnInterval);
                    if (Time.time < until - 5f) SpawnFlyingMonsterFromCameraEdge();
                }
                while (Time.time < until && isActiveAndEnabled) yield return null;
                SetFogActive(false);
            }
            else
            {
                SpawnFlyingMonsterFromCameraEdge();
            }
        }
        SetFogActive(false);
        flyingEventRoutine = null;
    }

    private void SetFogActive(bool value)
    {
        if (fogActive == value) return;
        fogActive = value;
        FogStateChanged?.Invoke(value);
    }

    private void SpawnFlyingMonsterFromCameraEdge()
    {
        CharacterMotor player = FindPlayer();
        if (player == null) return;
        Vector3 spawnPosition = GetCameraEdgePosition(player.transform.position);
        Vector3Int virtualCell = back.WorldToCell(spawnPosition);
        // spawnFlyingMonsterOffScreen: a Bat on dark floors 11-39 ("batScreech"), a Fly on 11-29 (none on
        // floors 1-10 that are not dark), a Bat ("batScreech") on 40-120, in the cavern a Serpent ("serpentDie")
        // below floor 171 and half the time deeper, else a Bat; a quarry Bat ("rockGolemHit").
        bool skull = MineMonsterProfile.IsSkullCavern(mineLevel);
        int area = mineLevel == 77377 ? 77377 : skull ? 121 : mineLevel >= 80 ? 80 : mineLevel >= 40 ? 40
            : mineLevel is > 10 and < 30 ? 10 : 0;
        if (area == 0 && !(mineLevel > 10 && mineLevel % 40 > 30)) return;
        MineMonsterKind kind = area == 10 ? MineMonsterKind.Fly
            : area == 121 && (mineLevel < 171 || random.NextDouble() < 0.5) ? MineMonsterKind.Serpent : MineMonsterKind.Bat;
        if (area == 77377) GameAudio.Play("rockGolemHit");
        else if (kind == MineMonsterKind.Serpent) GameAudio.Play("serpentDie");
        else if (kind == MineMonsterKind.Bat) GameAudio.Play("batScreech");
        // The event deliberately starts outside the level bounds, so it bypasses floor-tile checks.
        GameObject prefab = GetPrefab(kind);
        if (prefab == null) return;

        GameObject monster = Instantiate(prefab, spawnPosition, Quaternion.identity, monsterParent);
        monster.name = $"FlyingMonster_{mineLevel}_{virtualCell.x}_{virtualCell.y}";
        MineMonsterInstance marker = monster.GetComponent<MineMonsterInstance>();
        if (marker == null) marker = monster.AddComponent<MineMonsterInstance>();
        marker.Initialize(this, mineLevel, kind.ToString(), false, player, flySpeed);
        spawnedMonsters.Add(monster);
    }

    private Vector3 GetCameraEdgePosition(Vector3 target)
    {
        Camera camera = Camera.main;
        float halfHeight = camera != null && camera.orthographic ? camera.orthographicSize : 5f;
        float halfWidth = camera != null && camera.orthographic
            ? halfHeight * camera.aspect
            : 5f * (camera != null ? camera.aspect : 1.78f);
        int edge = random.Next(4);
        Vector3 position = target;
        switch (edge)
        {
            case 0: position.x -= halfWidth + cameraEdgePadding; break;
            case 1: position.x += halfWidth + cameraEdgePadding; break;
            case 2: position.y -= halfHeight + cameraEdgePadding; break;
            default: position.y += halfHeight + cameraEdgePadding; break;
        }
        position.z = target.z;
        return position;
    }

    private void CacheExistingRocks()
    {
        if (back == null) return;
        foreach (MineRock rock in GetComponentsInChildren<MineRock>(true))
            rockCells.Add(back.WorldToCell(rock.transform.position));
    }

    private void ResolveReferences()
    {
        if (back == null) back = transform.Find("Back")?.GetComponent<Tilemap>();
        if (buildings == null) buildings = transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (front == null) front = transform.Find("Front")?.GetComponent<Tilemap>();
        if (collision == null) collision = transform.Find("MapCollision")?.GetComponent<Tilemap>();
        if (location == null) location = GetComponent<GameLocation>();
        if (monsterParent == null)
        {
            Transform existing = transform.Find("MineMonsters");
            if (existing != null) monsterParent = existing;
            else
            {
                GameObject root = new("MineMonsters");
                root.transform.SetParent(transform, false);
                monsterParent = root.transform;
            }
        }
    }

    private static CharacterMotor FindPlayer() => LocationManager.Instance?.LocalFarmer;

    private void OnDisable()
    {
        if (flyingEventRoutine != null)
        {
            StopCoroutine(flyingEventRoutine);
            flyingEventRoutine = null;
        }
        SetFogActive(false);
    }

    private void OnDestroy()
    {
        foreach (GameObject monster in spawnedMonsters)
            if (monster != null) Destroy(monster);
        spawnedMonsters.Clear();
    }
}

