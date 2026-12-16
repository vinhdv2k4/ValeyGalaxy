using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Interactive world tree (Oak, Maple, Pine).
/// Supports growth stages, axe chopping, shaking physics, tree tipping/falling animation,
/// stump persistence, and wood log drops.
/// </summary>
public sealed class FarmTree : WorldResource
{
    /// <summary>
    /// Tree.treeType: 1 draws tree1 (the original's oak: Acorn, Oak Resin), 2 draws tree2 (maple: Maple Seed,
    /// Maple Syrup), 3 the pine. The names here are swapped against the sheets; use the numbers.
    /// </summary>
    public enum TreeType { Maple = 1, Oak = 2, Pine = 3 }

    [Header("Tree Components")]
    [SerializeField] private TreeType treeType = TreeType.Maple;
    [SerializeField] private SpriteRenderer trunkRenderer;
    [SerializeField] private SpriteRenderer canopyRenderer;
    [SerializeField] private Transform canopyPivot;
    [SerializeField] private Sprite stumpSprite;
    [SerializeField] private bool isStump;

    [Header("Tree Drop Settings")]
    [SerializeField] private ItemData seedDropItem;
    [SerializeField] private int fallenWoodCount = 12;
    [SerializeField] private int stumpWoodCount = 5;

    private bool isFalling;
    private bool isSapling;
    // Tree.growthStage of a young tree: 0 seed, 1 sprout, 2 sapling, 3-4 bush.
    private int saplingStage = 2;
    private PlayerItemKind lastHitKind;
    private bool breakingStump;
    private float fallDirection = 1f;
    // Tree.tickUpdate state: shakeRotation in XNA radians (clockwise positive), maxShake, shakeLeft.
    private float shakeRotation, maxShake;
    private bool shakeLeft;
    private Sprite[] leafSprites;
    // Spring sprites the seasonal ones are cut from (Tree.loadTexture picks tree{n}_{season}).
    private Sprite springCanopy, springStump, springSapling;
    private SpriteRenderer saplingRenderer;
    // A young tree sways from the bottom middle of its sprite (Tree.draw origin (8, 16) or (8, 32)).
    private Transform saplingPivot;
    private int shownSeason = -1;
    // The day this tree last asked the server for its seed (Tree.shake; hasSeed is gone once shaken).
    private int seedAskedDay = -1;

    public TreeType Type => treeType;
    public bool IsStump => isStump;
    public bool IsMature => !isStump && !isSapling && !isFalling;

    protected override void Awake()
    {
        base.Awake();
        requiredToolKind = PlayerItemKind.Axe;
        maxHealth = isStump ? 5 : 10;
        health = maxHealth;
        minDropAmount = 1;
        maxDropAmount = 2;
    }

    protected override void EnsureCollider()
    {
        if (GetComponent<Collider2D>() == null)
        {
            var box = gameObject.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.8f, 0.6f);
            box.offset = new Vector2(0f, 0f);
        }
    }

    public void Setup(TreeType type, Sprite fullTree, Sprite stump, ItemData wood, ItemData seed,
        bool stumpOnly = false)
    {
        EnsureCollider();
        requiredToolKind = PlayerItemKind.Axe;
        treeType = type;
        isStump = stumpOnly;
        stumpSprite = stump;
        springCanopy = fullTree;
        springStump = stump;
        shownSeason = -1;
        if (fullTree != null) CutLeaves(fullTree.texture);
        dropItem = wood;
        seedDropItem = seed;
        maxHealth = isStump ? 5 : 10;
        health = maxHealth;

        int baseOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);

        if (trunkRenderer == null)
        {
            var trunkObj = new GameObject("Trunk");
            trunkObj.transform.SetParent(transform, false);
            trunkObj.transform.localPosition = Vector3.zero;
            trunkRenderer = trunkObj.AddComponent<SpriteRenderer>();
        }
        trunkRenderer.sprite = stumpSprite;
        trunkRenderer.sortingOrder = baseOrder;
        trunkRenderer.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        // The stump sprite draws the root base touching the ground.
        trunkRenderer.enabled = true;

        if (canopyRenderer == null && fullTree != null)
        {
            var pivotObj = new GameObject("CanopyPivot");
            pivotObj.transform.SetParent(transform, false);
            pivotObj.transform.localPosition = Vector3.zero;
            canopyPivot = pivotObj.transform;

            var canopyObj = new GameObject("Canopy");
            canopyObj.transform.SetParent(canopyPivot, false);
            canopyObj.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            canopyRenderer = canopyObj.AddComponent<SpriteRenderer>();
        }

        if (canopyRenderer != null)
        {
            canopyRenderer.sprite = fullTree;
            canopyRenderer.sortingOrder = baseOrder + 1;
            canopyRenderer.gameObject.SetActive(!isStump);
        }
    }

    internal void SetupSapling(TreeType type, Sprite sprite, int stage = 2)
    {
        treeType = type;
        isSapling = true;
        saplingStage = Mathf.Clamp(stage, 0, 4);
        // A bush (stage 3-4) has the tree's 10 health; a seed, sprout or sapling goes in one blow.
        health = maxHealth = saplingStage >= 3 ? 10 : 1;
        // The sprite sits on the tile as before; it hangs from a pivot at the tile's bottom middle.
        var pivot = new GameObject("SaplingPivot").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(0f, -0.5f, 0f);
        var visualObject = new GameObject("Sapling");
        visualObject.transform.SetParent(pivot, false);
        visualObject.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        var visual = visualObject.AddComponent<SpriteRenderer>();
        visual.sprite = sprite;
        visual.sortingOrder = WorldSortOrder.GetOrder(transform.position.y, -0.5f);
        saplingPivot = pivot;
        saplingRenderer = visual;
        springSapling = sprite;
        if (sprite != null) CutLeaves(sprite.texture);
        shownSeason = -1;
    }

    private void CutLeaves(Texture2D sheet)
    {
        if (sheet == null) return;
        leafSprites = new Sprite[4];
        for (int i = 0; i < leafSprites.Length; i++)
        {
            int x = 16 + (i % 2) * 8;
            int y = sheet.height - 112 - (i / 2 + 1) * 8;
            leafSprites[i] = AtlasSprites.Get(sheet, new Rect(x, y, 8, 8),
                new Vector2(0.5f, 0.5f), 16f);
        }
    }

    /// <summary>
    /// Tree.loadTexture: the sheet of the location's season (bare and snowy in winter, a pine keeps
    /// its spring sheet in summer); the Desert always uses the spring sheet.
    /// </summary>
    private void ApplySeason()
    {
        string here = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation?.LocationName : null;
        int season = here == "Desert" ? 0 : SeasonalTextures.CurrentSeason;
        if (season == shownSeason) return;
        shownSeason = season;
        if (springCanopy != null)
        {
            Texture2D sheet = SeasonalTextures.TreeSheet(springCanopy.texture, season);
            if (canopyRenderer != null) canopyRenderer.sprite = SeasonalTextures.Remap(springCanopy, sheet);
            CutLeaves(sheet);
        }
        if (springStump != null)
        {
            stumpSprite = SeasonalTextures.Remap(springStump, SeasonalTextures.TreeSheet(springStump.texture, season));
            if (trunkRenderer != null) trunkRenderer.sprite = stumpSprite;
        }
        if (saplingRenderer != null && springSapling != null)
        {
            Texture2D sheet = SeasonalTextures.TreeSheet(springSapling.texture, season);
            saplingRenderer.sprite = SeasonalTextures.Remap(springSapling, sheet);
            CutLeaves(sheet);
        }
    }

    private Transform playerTransform;

    private void LateUpdate()
    {
        ApplySeason();
        if (isStump || canopyRenderer == null) return;

        if (playerTransform == null)
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) playerTransform = player.transform;
        }

        if (playerTransform != null)
        {
            Vector3 pPos = playerTransform.position;
            Vector3 tPos = transform.position;
            // When player walks behind canopy (north of trunk) and under the foliage
            bool behindCanopy = pPos.y > tPos.y - 0.2f && pPos.y < tPos.y + 3.2f
                && Mathf.Abs(pPos.x - tPos.x) < 1.4f;
            Color cur = canopyRenderer.color;
            float targetAlpha = behindCanopy ? 0.45f : 1f;
            cur.a = Mathf.MoveTowards(cur.a, targetAlpha, Time.deltaTime * 5f);
            canopyRenderer.color = cur;
        }
    }

    /// <summary>
    /// Tree.performToolAction: a grown tree, a stump and a bush only take the axe; a sprout or
    /// sapling goes to an axe, pickaxe, hoe or any blade, a seed to an axe, pickaxe or hoe.
    /// </summary>
    public override bool CanHarvest(ItemData tool, PlayerItemKind kind)
    {
        if (!isSapling || saplingStage >= 3) return kind == PlayerItemKind.Axe || tool != null && tool.kind == PlayerItemKind.Axe;
        return kind is PlayerItemKind.Axe or PlayerItemKind.Pickaxe or PlayerItemKind.Hoe ||
               kind == PlayerItemKind.Sword && saplingStage >= 1;
    }

    // Axe damage per level: Basic 1, Copper 1.25, Steel 1.67, Gold 2.5, Iridium 5;
    // a bush (stage 3-4) 2, 2.5, 3.34, 5, 10.
    protected override float ToolDamage(ItemData tool) => isSapling ? saplingStage < 3 ? 1f : UpgradeLevel(tool) switch
    {
        1 => 2.5f,
        2 => 3.34f,
        3 => 5f,
        4 => 10f,
        _ => 2f
    } : UpgradeLevel(tool) switch
    {
        1 => 1.25f,
        2 => 1.67f,
        3 => 2.5f,
        4 => 5f,
        _ => 1f
    };

    public override bool Hit(ItemUseContext context)
    {
        if (isFalling || isBroken) return false;

        ItemData tool = context.Item?.itemData;
        PlayerItemKind kind = context.Item != null ? context.Item.kind : PlayerItemKind.Material;
        if (!CanHarvest(tool, kind)) return false;
        lastHitStats = context.User == null ? null : context.User.GetComponent<NetworkCharacterStats>();
        lastHitKind = kind;
        if (!isStump && PlacedObjectsView.HasTapper(transform.position))
        {
            Shake(0.03f, 0.15f);
            NpcConversation.ShowNotice("Hãy gỡ máy chiết nhựa khỏi cây trước khi chặt.");
            return true;
        }

        int previousHealth = health;
        int damage = CalculateDamage(tool);
        health -= damage;

        Vector2 standing = context.Farming != null ? context.Farming.StandingPosition
            : context.User != null ? (Vector2)context.User.position : (Vector2)transform.position;
        if (!isStump && !isSapling)
        {
            // Tree.performToolAction on a grown tree: "axchop", then shake(doEvenIfStillShaking).
            GameAudio.Play("axchop");
            ShakeTree(standing, true);
        }
        else if (isSapling)
        {
            bool axe = kind == PlayerItemKind.Axe;
            if (saplingStage >= 3)
            {
                // A bush: "axchop", "leafrustle" and upgradeLevel * 2..4 chips (CHUNKS, not wood), then
                // shake(doEvenIfStillShaking).
                GameAudio.Play("axchop");
                GameAudio.Play("leafrustle");
                int level = Mathf.Max(0, UpgradeLevel(tool));
                if (level > 0) RadialDebris.Spawn(transform.position, 12, Random.Range(level * 2, level * 4));
                ShakeTree(standing, true);
            }
            else if (saplingStage >= 1)
            {
                // A sprout: an axe adds "axchop" and 10-20 chips; every blow "cut".
                if (axe)
                {
                    GameAudio.Play("axchop");
                    RadialDebris.Spawn(transform.position, 12, Random.Range(10, 20));
                }
                GameAudio.Play("cut");
            }
            else
            {
                GameAudio.Play("woodyHit");
                GameAudio.Play("axchop");
            }
        }
        else
        {
            // A stump: shake() only jiggles it (shakeTimer 100 ms).
            GameAudio.Play("axchop");
            ShakeTree(standing, true);
        }

        // Tree.performTreeFall: shakeLeft when the farmer stands right of the trunk's centre; it falls
        // away from the farmer.
        fallDirection = standing.x > transform.position.x ? -1f : 1f;

        if (health <= 0)
        {
            if (isSapling)
            {
                FinishRemoval(context.User, false, previousHealth, () => BreakSapling(context.Facing));
            }
            else if (isStump)
            {
                FinishRemoval(context.User, false, previousHealth, () =>
                {
                    if (!isActiveAndEnabled) { OnBreak(context.Facing); return; }
                    breakingStump = true;
                    StartCoroutine(BreakStumpAfterShake(context.Facing));
                });
            }
            else
            {
                FinishRemoval(context.User, true, previousHealth, () =>
                {
                    if (isActiveAndEnabled) StartCoroutine(FallAndDrop(context.Facing));
                    else FinishFall(context.Facing);
                });
            }
        }

        return true;
    }

    /// <summary>Tree.growthStage: a grown tree (and its stump) is 5.</summary>
    private int GrowthStage => isSapling ? saplingStage : 5;

    protected override IEnumerator DoShake(float intensity, float duration)
    {
        Transform shakenPart = isStump ? trunkRenderer?.transform : isSapling ? saplingPivot : canopyPivot;
        if (shakenPart == null)
        {
            shakeCoroutine = null;
            yield break;
        }

        if (!isStump)
        {
            // Tree.tickUpdate: shakeRotation steps pi/600 a tick (pi/200 below stage 5) toward
            // +-maxShake and turns back, while maxShake drops 0.001022654 a tick (0.003067962).
            maxShake = intensity;
            bool grown = GrowthStage >= 5;
            float step = grown ? Mathf.PI / 600f : Mathf.PI / 200f, decay = grown ? 0.001022654f : 0.003067962f;
            float ticks = 0f;
            while (maxShake > 0f && shakenPart != null && !isFalling)
            {
                ticks += Time.deltaTime * 60f;
                for (; ticks >= 1f && maxShake > 0f; ticks -= 1f)
                {
                    if (shakeLeft)
                    {
                        shakeRotation -= step;
                        if (shakeRotation <= -maxShake) shakeLeft = false;
                    }
                    else
                    {
                        shakeRotation += step;
                        if (shakeRotation >= maxShake) shakeLeft = true;
                    }
                    maxShake = Mathf.Max(0f, maxShake - decay);
                }
                shakenPart.localRotation = Quaternion.Euler(0f, 0f, -shakeRotation * Mathf.Rad2Deg);
                yield return null;
            }
            if (shakenPart != null && !isFalling) shakenPart.localRotation = Quaternion.identity;
            shakeRotation = 0f;
            shakeCoroutine = null;
            yield break;
        }

        // A stump: Tree.draw moves it sideways by sin(2 pi / shakeTimer) * 3 pixels while shakeTimer
        // counts its 100 ms down.
        Vector3 startPosition = new Vector3(0f, 0.5f, 0f);
        float timer = duration * 1000f;
        while (timer > 0f && shakenPart != null && !isFalling)
        {
            timer -= Time.deltaTime * 1000f;
            float offset = timer > 0f ? Mathf.Sin(2f * Mathf.PI / timer) * intensity : 0f;
            shakenPart.localPosition = startPosition + new Vector3(offset, 0f, 0f);
            yield return null;
        }
        if (shakenPart != null && !isFalling) shakenPart.localPosition = startPosition;
        shakeCoroutine = null;
    }

    private IEnumerator BreakStumpAfterShake(Vector2 hitDirection)
    {
        yield return new WaitForSeconds(0.18f);
        OnBreak(hitDirection);
    }

    /// <summary>
    /// A squirrel climbing a grown tree runs Tree.performUseAction -> Tree.shake; the squirrel plays
    /// the rustle and asks for the seed and butterflies itself (CritterKinds), so only the sway and
    /// the leaves here. shakeLeft follows the farmer (Game1.player), as in the original.
    /// </summary>
    internal void ShakeFromUse()
    {
        if (!IsMature) return;
        Transform farmer = LocationManager.Instance?.LocalFarmer?.transform;
        ShakeTree(farmer != null ? (Vector2)farmer.position : (Vector2)transform.position, false, byFarmer: false);
    }

    /// <summary>
    /// The action button on the tile in front of the farmer (GameLocation.checkAction ->
    /// Tree.performUseAction): a wild tree there rustles and shakes.
    /// </summary>
    internal static bool TryUseAction(Vector2? pointer, Vector2 standing, Vector2 facing)
    {
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        if (map == null) return false;
        Vector2 target = pointer ?? standing + (facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down);
        Vector3 local = map.transform.InverseTransformPoint(target);
        var tile = new Vector2Int(Mathf.FloorToInt(local.x), -Mathf.FloorToInt(local.y));
        Vector3 centre = map.TileCenter(tile.x, tile.y);
        // Within reach: the tile next to the farmer, as for the other action-button targets.
        if (((Vector2)centre - standing).sqrMagnitude > 1.9f * 1.9f) return false;
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(centre, new Vector2(0.6f, 0.6f), 0f))
        {
            var tree = hit.GetComponentInParent<FarmTree>();
            if (tree == null) continue;
            tree.UseAction(standing);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Tree.performUseAction: an untapped tree rustles ("leafrustle") when it is not already swaying,
    /// is not a stump, is a bush or bigger, and has its leaves (not winter, except a pine or the
    /// Desert); then Tree.shake.
    /// </summary>
    private void UseAction(Vector2 standing)
    {
        if (isFalling || isBroken) return;
        if (!isStump && PlacedObjectsView.HasTapper(transform.position)) return;
        string here = LocationManager.Instance?.CurrentLocation?.LocationName;
        bool leafless = here != "Desert" && SeasonalTextures.CurrentSeason == 3 && treeType != TreeType.Pine;
        if (maxShake == 0f && !isStump && GrowthStage >= 3 && !leafless) GameAudio.Play("leafrustle");
        ShakeTree(standing, false);
    }

    /// <summary>
    /// Tree.shake. A bush or grown tree that is not swaying (or any, for a blow) leans away from the
    /// farmer (shakeLeft when they stand right of the trunk's centre, a coin flip in the same column)
    /// and sways to pi / 128 (pi / 64 for a bush). A grown tree then drops 1-5 leaves 66% of the time,
    /// 1% butterflies in spring and summer, and today's seed if it has one (the server decides); a
    /// bush drops 1-2 leaves 66% of the time. A stump only jiggles for 100 ms.
    /// </summary>
    private void ShakeTree(Vector2 standing, bool evenIfShaking, bool byFarmer = true)
    {
        int stage = GrowthStage;
        if ((maxShake == 0f || evenIfShaking) && stage >= 3 && !isStump)
        {
            float centre = transform.position.x;
            shakeLeft = standing.x > centre || Mathf.Abs(standing.x - centre) < 0.5f && Random.value < 0.5f;
            Shake(stage >= 5 ? Mathf.PI / 128f : Mathf.PI / 64f, 0f);
            if (stage >= 5)
            {
                if (Random.value < 0.66f)
                {
                    int count = Random.Range(1, 6);
                    for (int i = 0; i < count; i++)
                        SpawnLeaf(new Vector2(Random.Range(-1f, 2f), Random.Range(3f, 4f)), Random.Range(0, 5) / 10f);
                }
                if (!byFarmer) return;
                AmbientCritters.CritterWorld.ShakeTreeButterfliesAt(transform.position);
                AskForSeed();
            }
            else if (Random.value < 0.66f)
            {
                int count = Random.Range(1, 3);
                for (int i = 0; i < count; i++)
                    SpawnLeaf(new Vector2(Random.Range(0f, 0.75f), 0.5f), Random.Range(0, 30) / 10f);
            }
        }
        else if (isStump) Shake(3f / 64f, 0.1f);
    }

    /// <summary>
    /// Tree.shake with hasSeed: the seed falls by the tree. Whether this tree has one today is the
    /// server's (CritterShakes.cs, /api/game/trees/shake), asked once a day per tree.
    /// </summary>
    private void AskForSeed()
    {
        var online = LocationManager.LocalFarmerComponent<OnlineGameState>();
        GameLocation map = LocationManager.Instance?.CurrentLocation;
        if (online == null || map == null) return;
        int day = FarmDayClock.Instance != null ? FarmDayClock.Instance.Day : online.Snapshot?.gameDay ?? 0;
        if (seedAskedDay == day) return;
        seedAskedDay = day;
        // The tile the way vegetation is keyed on the server (FarmResourceSpawner.RegisterVegetation).
        Vector3 at = transform.position;
        online.TreeShake(map.LocationName, Mathf.FloorToInt(at.x), Mathf.FloorToInt(-at.y), (int)treeType);
    }

    /// <summary>
    /// A Leaf of the tree's sheet (16 + type % 2 * 8, 112 + type / 2 * 8, 8x8) at <paramref name="fromTileTopLeft"/>
    /// tiles right of and above the tile's top-left corner, falling to the tile's bottom edge.
    /// </summary>
    private void SpawnLeaf(Vector2 fromTileTopLeft, float yVelocity)
    {
        SpriteRenderer drawn = canopyRenderer != null ? canopyRenderer : saplingRenderer != null ? saplingRenderer : trunkRenderer;
        if (leafSprites == null || drawn == null) return;
        Vector3 corner = transform.position + new Vector3(-0.5f, 0.5f, 0f);
        FallingTreeLeaf.Spawn(leafSprites[Random.Range(0, leafSprites.Length)], drawn.sortingOrder + 2,
            corner + (Vector3)fromTileTopLeft, LocationManager.Instance?.CurrentLocation?.transform,
            Random.Range(-10, 10) / 100f, yVelocity, transform.position.y - 0.5f);
    }

    private IEnumerator FallAndDrop(Vector2 hitDirection)
    {
        isFalling = true;
        GameAudio.Play("treecrack");
        if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
        shakeCoroutine = null;
        if (trunkRenderer != null) trunkRenderer.enabled = true;

        if (canopyPivot != null)
        {
            // Tree.tickUpdate while falling: shakeRotation += +-maxShake^2 and maxShake += 0.001533981
            // each tick, until it passes pi / 2.
            bool left = fallDirection < 0f;
            float ticks = 0f;
            while (Mathf.Abs(shakeRotation) <= Mathf.PI / 2f && canopyPivot != null)
            {
                ticks += Time.deltaTime * 60f;
                for (; ticks >= 1f && Mathf.Abs(shakeRotation) <= Mathf.PI / 2f; ticks -= 1f)
                {
                    shakeRotation += left ? -maxShake * maxShake : maxShake * maxShake;
                    maxShake += 0.001533981f;
                    if (Random.value < 0.01f) GameAudio.Play("leafrustle");
                }
                canopyPivot.localRotation = Quaternion.Euler(0f, 0f,
                    -Mathf.Clamp(shakeRotation, -Mathf.PI / 2f, Mathf.PI / 2f) * Mathf.Rad2Deg);
                yield return null;
            }
            shakeRotation = maxShake = 0f;

            GameAudio.Play("treethud");
            // Tree.tickUpdate when the fall ends: 90-119 leaves over three tiles where the crown landed
            // (4 tiles right of the trunk, or 5 left), a tile above the trunk's tile.
            int leaves = Random.Range(90, 120);
            for (int i = 0; i < leaves; i++)
                SpawnLeaf(new Vector2(Random.Range(0f, 3f) + (left ? -5f : 4f), 1f), Random.Range(10, 40) / 10f);
        }

        FinishFall(hitDirection);
    }

    /// <summary>
    /// Tree.extraWoodCalculator: one more wood each for Random &lt; DailyLuck, two rolls of
    /// Foraging / 12.5 and one of LuckLevel / 25.
    /// </summary>
    private int ExtraWood()
    {
        int extra = 0;
        if (Random.value < DailyLuck) extra++;
        if (Random.value < HitterForagingLevel / 12.5f) extra++;
        if (Random.value < HitterForagingLevel / 12.5f) extra++;
        if (Random.value < HitterLuckLevel / 25f) extra++;
        return extra;
    }

    private float ForesterBonus => HitterHasProfession(12) ? 1.25f : 1f;

    private void FinishFall(Vector2 hitDirection)
    {
        // Tree.tickUpdate when the fall ends, 4 tiles out: createRadialDebris of
        // (Forester 1.25 x) (12 + extraWood) wood, then as many plain chunks.
        Vector3 impactPos = transform.position + new Vector3(fallDirection * 4f, 0f, 0f);
        int wood = (int)(ForesterBonus * (fallenWoodCount + ExtraWood()));
        RadialDebris.Spawn(impactPos, 12, wood);
        if (dropItem != null)
            for (int i = 0; i < wood; i++)
                SpawnResourceDrop(dropItem, impactPos, hitDirection + Random.insideUnitCircle * 0.8f);
        // Five sap, Hardwood while the Lumberjack (14) rolls under 0.5, and with Foraging 1+ a 75%
        // chance of one or two of the tree's seeds (308 + treeType); Tree.cs tests getEffectiveSkillLevel(2).
        SpawnResourceDrops("object_92", 5, impactPos, hitDirection);
        int hardwood = 0;
        while (HitterHasProfession(14) && Random.value < 0.5f) hardwood++;
        SpawnResourceDrops("object_709", hardwood, impactPos, hitDirection);
        if (HitterEffectiveForaging >= 1 && Random.value < 0.75f)
            SpawnResourceDrops(SeedId, Random.Range(1, 3), impactPos, hitDirection);
        BecomeStump();
    }

    private string SeedId => seedDropItem != null ? seedDropItem.itemId : "object_" + (308 + (int)treeType);

    /// <summary>
    /// performBushDestroy (stage 3-4): createDebris(12, Forester 1.25 x 4) wood and 20-30 chips;
    /// performSproutDestroy (1-2): 10-20 chips, an axe one wood at Foraging / 10, sprite 17;
    /// performSeedDestroy (0): sprite 17 and, with Foraging 1+, the seed back.
    /// </summary>
    private void BreakSapling(Vector2 hitDirection)
    {
        Vector3 at = transform.position;
        if (saplingStage >= 3)
        {
            int wood = (int)(ForesterBonus * 4f);
            if (dropItem != null)
                for (int i = 0; i < wood; i++)
                    SpawnResourceDrop(dropItem, at, hitDirection + Random.insideUnitCircle * 0.5f);
            RadialDebris.Spawn(at, 12, Random.Range(20, 30));
        }
        else if (saplingStage >= 1)
        {
            RadialDebris.Spawn(at, 12, Random.Range(10, 20));
            if (lastHitKind == PlayerItemKind.Axe && dropItem != null && Random.value < HitterForagingLevel / 10f)
                SpawnResourceDrop(dropItem, at, hitDirection);
            SheetAnimationEffect.Play(at, 17, 8, 0.1f, Color.white);
        }
        else
        {
            SheetAnimationEffect.Play(at, 17, 8, 0.1f, Color.white);
            if (HitterEffectiveForaging >= 1) SpawnResourceDrops(SeedId, 1, at, hitDirection);
        }
        Destroy(gameObject);
    }

    private void BecomeStump()
    {
        if (canopyPivot != null) Destroy(canopyPivot.gameObject);
        canopyPivot = null;
        canopyRenderer = null;
        isStump = true;
        isFalling = false;
        isBroken = false;
        maxHealth = 5;
        health = maxHealth;

        if (stumpSprite != null && trunkRenderer != null)
        {
            trunkRenderer.sprite = stumpSprite;
        }
    }

    private void OnDisable()
    {
        if (isFalling) BecomeStump();
        else if (breakingStump) Destroy(gameObject);
    }



    protected override void OnBreak(Vector2 hitDirection)
    {
        GameAudio.Play("stumpCrack");
        // Tree.performTreeFall on a stump: 30-40 wood chunks.
        RadialDebris.Spawn(transform.position, 12, Random.Range(30, 40));
        // Tree.performTreeFall on a stump: (Forester 1.25 x) (5 + extraWood) wood and one sap.
        int wood = (int)(ForesterBonus * (stumpWoodCount + ExtraWood()));
        if (dropItem != null)
        {
            for (int i = 0; i < wood; i++)
            {
                Vector2 pop = hitDirection + Random.insideUnitCircle * 0.5f;
                SpawnResourceDrop(dropItem, transform.position, pop);
            }
        }
        SpawnResourceDrops("object_92", 1, transform.position, hitDirection);

        Destroy(gameObject);
    }
}

/// <summary>
/// Tree.leaves / Leaf: each tick it drops 3 - yVelocity pixels (so a fast one first rises), yVelocity
/// loses 0.01 down to 0 and it turns by its rotationRate; it is gone at the tree tile's bottom edge.
/// </summary>
public sealed class FallingTreeLeaf : MonoBehaviour
{
    private const int InitialPoolSize = 8;
    private const int MaxRetainedLeaves = 128;
    private static readonly System.Collections.Generic.Stack<FallingTreeLeaf> Available = new();
    private static GameObject poolRoot;

    private float rotationRate, yVelocity, groundY, ticks, rotation;
    private SpriteRenderer spriteRenderer;
    private bool isPooled;

    public static FallingTreeLeaf Spawn(Sprite sprite, int sortingOrder, Vector3 position, Transform owner,
        float rotationRate, float yVelocity, float groundY)
    {
        EnsurePool();
        FallingTreeLeaf leaf = null;
        while (Available.Count > 0 && leaf == null) leaf = Available.Pop();
        leaf ??= CreateLeaf();
        leaf.transform.SetParent(owner, false);
        leaf.transform.position = position;
        leaf.transform.rotation = Quaternion.identity;
        leaf.transform.localScale = Vector3.one;
        leaf.spriteRenderer.sprite = sprite;
        leaf.spriteRenderer.sortingOrder = sortingOrder;
        leaf.rotationRate = rotationRate;
        leaf.yVelocity = yVelocity;
        leaf.groundY = groundY;
        leaf.ticks = 0f;
        leaf.rotation = 0f;
        leaf.isPooled = false;
        leaf.gameObject.SetActive(true);
        return leaf;
    }

    private void Update()
    {
        ticks += Time.deltaTime * 60f;
        Vector3 position = transform.position;
        for (; ticks >= 1f; ticks -= 1f)
        {
            position.y -= (3f - yVelocity) / 64f;
            yVelocity = Mathf.Max(0f, yVelocity - 0.01f);
            rotation += rotationRate;
            if (position.y <= groundY) { Recycle(); return; }
        }
        transform.position = position;
        // XNA turns clockwise for a positive angle.
        transform.rotation = Quaternion.Euler(0f, 0f, -rotation * Mathf.Rad2Deg);
    }

    private void Recycle()
    {
        if (isPooled) return;
        isPooled = true;
        gameObject.SetActive(false);
        spriteRenderer.sprite = null;
        EnsurePool();
        transform.SetParent(poolRoot.transform, false);
        if (Available.Count < MaxRetainedLeaves) Available.Push(this);
        else Destroy(gameObject);
    }

    private static void EnsurePool()
    {
        if (poolRoot != null) return;
        Available.Clear();
        poolRoot = new GameObject("Falling Tree Leaf Pool");
        for (int i = 0; i < InitialPoolSize; i++) Available.Push(CreateLeaf());
    }

    private static FallingTreeLeaf CreateLeaf()
    {
        var go = new GameObject("Pooled Falling Leaf");
        go.SetActive(false);
        go.transform.SetParent(poolRoot.transform, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        FallingTreeLeaf leaf = go.AddComponent<FallingTreeLeaf>();
        leaf.spriteRenderer = renderer;
        leaf.isPooled = true;
        return leaf;
    }
}
