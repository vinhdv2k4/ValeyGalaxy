using UnityEngine;

/// <summary>
/// One fruit tree (TerrainFeatures/FruitTree): its sprites by growth stage and season, the fruit
/// on it, the shake (performUseAction/shake), the fall to a stump and the axe (performToolAction).
/// The server decides every change; this only shows it and sends the farmer's actions.
/// </summary>
internal sealed class FruitTreeActor : WorldResource
{
    private const float Pi = Mathf.PI;

    private OnlineFruitTree data;
    private GameLocation map;
    private SpriteRenderer ground, stump, trunk, canopy, young;
    private readonly SpriteRenderer[] fruit = new SpriteRenderer[3];
    private Transform canopyPivot;
    private float shakeRotation, maxShake, shakeTimer, alpha = 1f;
    private bool shakeLeft, falling;
    private int season;

    internal OnlineFruitTree Data => data;

    protected override void EnsureCollider()
    {
        if (GetComponent<Collider2D>() != null) return;
        var box = gameObject.AddComponent<BoxCollider2D>();
        box.size = new Vector2(0.9f, 0.9f);
    }

    private bool Greenhouse => map != null && map.LocationName == GreenhouseSoil.Location;
    private bool Winter => season == 3 && !Greenhouse;
    private int Row => FruitTreeView.Kinds.TryGetValue(data.sapling, out var kind) ? kind.Row : 0;

    private SpriteRenderer Part(string name, Transform parent, Vector3 local, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = order;
        return renderer;
    }

    internal void Show(GameLocation location, OnlineFruitTree tree, bool animate)
    {
        bool fell = animate && data != null && !data.stump && tree.stump && data.growthStage >= 4;
        map = location;
        data = tree;
        requiredToolKind = PlayerItemKind.Axe;
        season = FruitTreeView.SeasonFor(map);
        Texture2D sheet = FruitTreeView.Sheet;
        if (sheet == null) return;
        int baseOrder = WorldSortOrder.GetOrder(transform.position.y - 0.5f);
        Vector3 bottom = new(0f, -0.5f, 0f);
        Vector3 topLeft = new(-0.5f, 0.5f, 0f);
        int row = Row;

        // FruitTree.draw: a tree planted on the greenhouse floor stands on a dirt patch.
        if (tree.greenHouseTileTree && ground == null && StardewUiAtlas.Cursors != null)
        {
            ground = Part("Dirt", transform, topLeft, WorldSortOrder.LayerBuildings + 1);
            ground.sprite = AtlasSprites.FromTop(StardewUiAtlas.Cursors, 669, 1957, 16, 16, new Vector2(0f, 1f));
        }

        if (tree.growthStage < 4)
        {
            if (young == null) young = Part("Young Tree", transform, Vector3.zero, baseOrder);
            // A little sway by column, as Math.Sin(tileX * 200 / 2pi) * -16 clamped to [-8, 64], halved.
            float sway = Mathf.Clamp(Mathf.Sin(tree.x * 200f / (2f * Pi)) * -16f, -8f, 64f) / 2f;
            young.transform.localPosition = new Vector3(sway / 64f, -0.25f - sway / 64f, 0f);
            young.sprite = AtlasSprites.FromTop(sheet, Mathf.Min(tree.growthStage, 3) * 48, row * 80, 48, 80, new Vector2(0.5f, 0f));
            young.flipX = tree.flipped;
            young.sortingOrder = baseOrder;
            SetFruit(0, sheet);
            return;
        }
        if (young != null) { Destroy(young.gameObject); young = null; }

        int column = (12 + season * 3) * 16;
        if (stump == null) stump = Part("Stump", transform, bottom, baseOrder);
        stump.sprite = AtlasSprites.FromTop(sheet, 384, row * 80 + 48, 48, 32, new Vector2(0.5f, 0f));
        stump.flipX = tree.flipped;
        stump.sortingOrder = tree.stump && !falling ? baseOrder : baseOrder - 1;

        if (!tree.stump || falling || fell)
        {
            if (trunk == null) trunk = Part("Trunk", transform, bottom, baseOrder - 2);
            trunk.sprite = AtlasSprites.FromTop(sheet, column, row * 80 + 64, 48, 16, new Vector2(0.5f, 0f));
            trunk.flipX = tree.flipped;
            if (canopyPivot == null)
            {
                canopyPivot = new GameObject("Canopy Pivot").transform;
                canopyPivot.SetParent(transform, false);
                canopyPivot.localPosition = bottom;
            }
            if (canopy == null) canopy = Part("Canopy", canopyPivot, Vector3.zero, baseOrder + 1);
            canopy.sprite = AtlasSprites.FromTop(sheet, column, row * 80, 48, 64, new Vector2(0.5f, -0.25f));
            canopy.flipX = tree.flipped;
            trunk.enabled = !falling && !fell;
        }
        SetFruit(tree.stump ? 0 : tree.fruitsOnTree, sheet);
        Tint();
        if (fell) StartFall();
    }

    /// <summary>FruitTree.draw: up to three fruit, placed by the tree's column.</summary>
    private void SetFruit(int count, Texture2D sheet)
    {
        Texture2D objects = Resources.Load<Texture2D>("Maps/springobjects");
        // A struck tree shows coal (382) where the fruit would be.
        int index = data.lightningDays > 0 ? 382
            : FruitTreeView.Kinds.TryGetValue(data.sapling, out var kind) ? kind.Fruit : 0;
        float x = data.x;
        Vector2[] offsets =
        {
            new(-64f + x * 200f % 64f / 2f, -192f - x % 64f / 3f),
            new(32f, -256f + x * 232f % 64f / 3f),
            new(x * 200f % 64f / 3f, -160f + x * 200f % 64f / 3f),
        };
        int order = WorldSortOrder.GetOrder(transform.position.y - 0.5f) + 2;
        for (int i = 0; i < fruit.Length; i++)
        {
            if (i >= count)
            {
                if (fruit[i] != null) fruit[i].enabled = false;
                continue;
            }
            if (fruit[i] == null) fruit[i] = Part("Fruit", transform, Vector3.zero, order);
            fruit[i].transform.localPosition = new Vector3(-0.5f + offsets[i].x / 64f, 0.5f - offsets[i].y / 64f, 0f);
            fruit[i].sprite = AtlasSprites.Cell(objects, index, pivot: new Vector2(0f, 1f));
            fruit[i].flipX = i == 2;
            fruit[i].sortingOrder = order;
            fruit[i].enabled = true;
        }
    }

    internal void Remove() => Destroy(gameObject);

    // ── Shaking ────────────────────────────────────────────────────────────────────────────

    /// <summary>FruitTree.performUseAction: a rustle and a shake; a mature tree drops its fruit.</summary>
    internal void UseAction(OnlineGameState online, Vector2 standing)
    {
        if (data == null || falling) return;
        if (maxShake == 0f && !data.stump && data.growthStage >= 3 && !Winter) GameAudio.Play("leafrustle");
        ShakeTree(standing, false);
        if (!data.stump && data.growthStage >= 4 && data.fruitsOnTree > 0)
            FruitTreeView.Send(online, "shake", data, null, _ => { });
    }

    private void ShakeTree(Vector2 standing, bool evenIfShaking)
    {
        if ((maxShake == 0f || evenIfShaking) && data.growthStage >= 3 && !data.stump)
        {
            shakeLeft = standing.x > transform.position.x || Mathf.Approximately(standing.x, transform.position.x) && Random.value < 0.5f;
            maxShake = data.growthStage >= 4 ? Pi / 128f : Pi / 64f;
            if (Random.value < 0.66f && !Winter)
            {
                bool mature = data.growthStage >= 4;
                int count = mature ? Random.Range(1, 6) : Random.Range(1, 3);
                // FruitTree.shake: a grown tree's leaves from a tile left to two right, three to four
                // tiles up; a young one's from its tile's left 48 pixels, a tile and a half up.
                for (int i = 0; i < count; i++)
                    SpawnLeaf(mature ? new Vector2(Random.Range(-1f, 2f), Random.Range(3f, 4f)) : new Vector2(Random.Range(0f, 0.75f), 1.5f),
                        mature ? Random.Range(0, 5) / 10f : Random.Range(0, 30) / 10f);
            }
        }
        else if (data.stump) shakeTimer = 0.1f;
    }

    /// <summary>
    /// A Leaf ((24 + season) * 16, treeType * 80, 8x8) <paramref name="fromTileTopLeft"/> tiles right of and
    /// above the tile's top-left corner, falling to the tile's bottom edge (Tree.cs's Leaf physics).
    /// </summary>
    private void SpawnLeaf(Vector2 fromTileTopLeft, float yVelocity)
    {
        Texture2D sheet = FruitTreeView.Sheet;
        if (sheet == null) return;
        Sprite leaf = AtlasSprites.FromTop(sheet, (24 + season) * 16, Row * 80, 8, 8, new Vector2(0.5f, 0.5f));
        FallingTreeLeaf.Spawn(leaf, WorldSortOrder.GetOrder(transform.position.y - 0.5f) + 5,
            transform.position + new Vector3(-0.5f + fromTileTopLeft.x, 0.5f + fromTileTopLeft.y, 0f),
            map != null ? map.transform : null, Random.Range(-10, 10) / 100f, yVelocity, transform.position.y - 0.5f);
    }

    private void StartFall()
    {
        GameAudio.Play("treecrack");
        falling = true;
        Transform farmer = LocationManager.Instance?.LocalFarmer?.transform;
        shakeLeft = farmer != null && farmer.position.x > transform.position.x;
        maxShake = 0f;
        shakeRotation = 0f;
        if (trunk != null) trunk.enabled = false;
    }

    private void Update()
    {
        if (data == null) return;
        float ticks = Time.deltaTime * 60f;
        if (shakeTimer > 0f) shakeTimer -= Time.deltaTime;
        if (falling)
        {
            // FruitTree.tickUpdate while falling: it tips faster and faster until it lies flat.
            shakeRotation += (shakeLeft ? -maxShake * maxShake : maxShake * maxShake) * ticks;
            maxShake += 0.001533981f * ticks;
            if (Random.value < 0.01f * ticks && !Winter) GameAudio.Play("leafrustle");
            if (Mathf.Abs(shakeRotation) > Pi / 2f)
            {
                falling = false;
                maxShake = 0f;
                shakeRotation = 0f;
                GameAudio.Play("treethud");
                // 90-119 leaves over three tiles where the crown landed, a tile above the trunk's tile.
                int leaves = Random.Range(90, 120);
                for (int i = 0; i < leaves; i++)
                    SpawnLeaf(new Vector2(Random.Range(0f, 3f) + (shakeLeft ? -5f : 4f), 1f), Random.Range(10, 40) / 10f);
                if (canopyPivot != null) Destroy(canopyPivot.gameObject);
                if (trunk != null) Destroy(trunk.gameObject);
                canopyPivot = null; canopy = null; trunk = null;
                if (stump != null) stump.sortingOrder = WorldSortOrder.GetOrder(transform.position.y - 0.5f);
            }
        }
        else if (maxShake > 0f)
        {
            float step = (data.growthStage >= 4 ? Pi / 600f : Pi / 200f) * ticks;
            if (shakeLeft) { shakeRotation -= step; if (shakeRotation <= -maxShake) shakeLeft = false; }
            else { shakeRotation += step; if (shakeRotation >= maxShake) shakeLeft = true; }
            maxShake = Mathf.Max(0f, maxShake - (data.growthStage >= 4 ? 0.001022654f : 0.003067962f) * ticks);
            if (maxShake == 0f) shakeRotation = 0f;
        }
        Quaternion tilt = Quaternion.Euler(0f, 0f, -shakeRotation * Mathf.Rad2Deg);
        if (canopyPivot != null) canopyPivot.localRotation = tilt;
        if (young != null) young.transform.localRotation = tilt;
        if (stump != null)
            stump.transform.localPosition = new Vector3(shakeTimer > 0f ? Mathf.Sin(2f * Pi / (shakeTimer * 1000f)) * 2f / 64f : 0f, -0.5f, 0f);
        UpdateAlpha(ticks);
    }

    // FruitTree.tickUpdate: the crown fades while the farmer walks behind it.
    private void UpdateAlpha(float ticks)
    {
        if (canopy == null) return;
        Transform farmer = LocationManager.Instance?.LocalFarmer?.transform;
        bool behind = farmer != null && data.growthStage >= 4 && !data.stump && !falling &&
            Mathf.Abs(farmer.position.x - transform.position.x) < 1.5f &&
            farmer.position.y > transform.position.y + 0.9f && farmer.position.y < transform.position.y + 4.5f;
        alpha = behind ? Mathf.Max(0.4f, alpha - 0.09f * ticks) : Mathf.Min(1f, alpha + 0.05f * ticks);
        canopy.color = WithAlpha(TreeColor, alpha);
        foreach (var item in fruit) if (item != null) item.color = new Color(1f, 1f, 1f, alpha);
    }

    // FruitTree.draw: Color.Gray for the stump, trunk and crown while struck by lightning.
    private Color TreeColor => data != null && data.lightningDays > 0 ? new Color(0.5f, 0.5f, 0.5f, 1f) : Color.white;

    private static Color WithAlpha(Color color, float a) => new(color.r, color.g, color.b, a);

    private void Tint()
    {
        Color color = TreeColor;
        if (stump != null) stump.color = color;
        if (trunk != null) trunk.color = color;
        if (canopy != null) canopy.color = WithAlpha(color, alpha);
    }

    // ── Tools ──────────────────────────────────────────────────────────────────────────────

    public override bool CanHarvest(ItemData tool, PlayerItemKind kind) =>
        data != null && (kind == PlayerItemKind.Axe || kind == PlayerItemKind.Pickaxe && data.growthStage < 3);

    /// <summary>FruitTree.performToolAction: the sounds of the blow, then the server's verdict.</summary>
    public override bool Hit(ItemUseContext context)
    {
        if (data == null || falling) return false;
        PlayerItemKind kind = context.Item != null ? context.Item.kind : PlayerItemKind.Material;
        if (!CanHarvest(context.Item?.itemData, kind)) return false;
        var online = context.Inventory != null ? context.Inventory.GetComponent<OnlineGameState>() : null;
        if (online == null) return false;
        Vector2 standing = context.User != null ? (Vector2)context.User.position : (Vector2)transform.position;
        if (data.growthStage >= 3)
        {
            GameAudio.Play("axchop");
            if (data.growthStage == 3) GameAudio.Play("leafrustle");
            ShakeTree(standing, true);
        }
        else if (data.growthStage >= 1) GameAudio.Play("axchop");
        else { GameAudio.Play("woodyHit"); GameAudio.Play("axchop"); }
        FruitTreeView.Send(online, "chop", data, kind == PlayerItemKind.Pickaxe ? "pickaxe" : "axe", _ => { });
        return true;
    }
}
