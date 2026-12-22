using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Places stones and ore in the standard mines and quarry.
/// </summary>
public sealed class MineResourceSpawner : MonoBehaviour
{
    [SerializeField] private Tilemap back;
    [SerializeField] private Tilemap buildings;
    [SerializeField] private Tilemap front;
    [SerializeField] private Texture2D objectSheet;
    [SerializeField, Min(1)] private int mineLevel = 1;
    [SerializeField] private int seed = 1;
    [SerializeField] private Transform resourceParent;

    private readonly Dictionary<int, Sprite> sprites = new();
    private readonly Dictionary<Tile, Tile> themedTiles = new();
    private bool hasSpawned;
    private Tilemap collision;
    private GameLocation location;
    private MapDoorCatalog catalog;
    private readonly HashSet<Vector3Int> entranceCells = new();
    private readonly HashSet<Vector3Int> occupied = new();
    private readonly List<Vector3Int> brownSpots = new();
    // populateLevel's objects in the order they were laid, and which of them are stones ("Stone").
    private readonly List<Vector3Int> laidCells = new();
    private readonly Dictionary<Vector3Int, GameObject> laidStones = new();
    private bool neverReachedBottom, infestedFloor;
    /// <summary>
    /// populateLevel's clearings with monsters: stone tiles cleared more than 5 tiles from the way up, where
    /// MineMonsterSpawner puts the floor's monster (12% of each, in one clearing in ten).
    /// </summary>
    internal static readonly List<Vector3Int> ClearingMonsterCells = new();
    // MineShaft.mushroomLevelsGeneratedToday: a floor is a mushroom floor at most once a day (its visit).
    private static readonly Dictionary<string, int> MushroomFloors = new();

    /// <summary>Whether a floor that rolled rainbowLights is still free to be today's mushroom floor on this visit.</summary>
    internal static bool IsMushroomFloorToday(int level, int day) =>
        !MushroomFloors.TryGetValue(day + "/" + level, out int visit) || visit == MineManager.FloorVisit;
    private static readonly Vector3Int[] Neighbors = { Vector3Int.right, Vector3Int.left, Vector3Int.down, Vector3Int.up };
    private bool IsQuarry => mineLevel == 77377;
    private bool IsFrost => mineLevel is >= 40 and < 80;
    private bool IsLava => mineLevel is >= 80 and <= 120;
    private bool IsSkull => MineManager.IsSkullCavern(mineLevel);

    public static bool IsMineOrCave(GameLocation loc)
    {
        return MineManager.IsMineFloor(loc?.LocationName);
    }

    /// <summary>
    /// Attaches or invokes MineResourceSpawner on a mine floor or cave to activate minerals and rocks.
    /// </summary>
    public static void SpawnForLocation(GameLocation location, int floor = 1, bool infestedFloor = false)
    {
        if (location == null) return;
        var spawner = location.GetComponent<MineResourceSpawner>();
        if (spawner == null)
        {
            spawner = location.gameObject.AddComponent<MineResourceSpawner>();
        }
        spawner.mineLevel = floor > 0 ? floor : 1;
        spawner.seed = unchecked(floor * 100 + (FarmDayClock.Instance?.Day ?? 1));
        if (infestedFloor && spawner.hasSpawned)
        {
            spawner.ClearResources();
            spawner.hasSpawned = false;
        }
        if (!spawner.hasSpawned) spawner.SpawnFloor(infestedFloor);
    }

    private void Start() { if (!hasSpawned) SpawnFloor(); }

    [ContextMenu("Spawn Mine Resources")]
    public void SpawnFloor() => SpawnFloor(false);

    private void SpawnFloor(bool infested)
    {
        infestedFloor = infested;
        ResolveReferences();
        if (back == null || objectSheet == null) return;
        hasSpawned = true;
        ApplyFloorTerrain();
        ClearResources();
        occupied.Clear();
        if (MineTreasure.TryGetCell(mineLevel, out Vector3Int chestCell))
        {
            occupied.Add(chestCell);
            foreach (Vector3Int direction in Neighbors) occupied.Add(chestCell + direction);
        }
        FindEntranceCells();
        laidCells.Clear();
        laidStones.Clear();
        ClearingMonsterCells.Clear();
        MineManager.StonesLeft = 0;
        if ((!IsSkull || mineLevel == 220) && mineLevel % 10 == 0) return;

        var random = new System.Random(seed);
        double stoneChance = random.Next(10, 30) / 100d;
        random.Next(200); // monsterChance: MineMonsterSpawner rolls the floor's monsters
        // adjustLevelChances: no items on floor 1 or every fifth floor; a floor whose monsters must all die
        // has no stones and 1/1000 items; the quarry twice the stones and 1/10000 items.
        double itemChance = mineLevel == 1 || !IsSkull && mineLevel % 5 == 0 ? 0 : 1 / 400d;
        if (infestedFloor) { stoneChance = 0; itemChance = 0.001; }
        if (IsQuarry) { stoneChance *= 2; itemChance = 0.0001; }
        double dailyLuck = FarmDayClock.Instance?.DailyLuck ?? 0f;
        var snapshot = FindFirstObjectByType<OnlineGameState>()?.Snapshot;
        var skillLevels = snapshot?.skillLevels;
        // Farmer.timesReachedMineBottom == 0: gem nodes keep to the cheaper gems above floor 80.
        neverReachedBottom = (snapshot?.deepestMineFloor ?? 0) < 120;
        int mining = skillLevels != null && skillLevels.Length > 3 ? skillLevels[3] : 0;
        BoundsInt bounds = back.cellBounds;
        brownSpots.Clear();
        if (IsQuarry)
            for (int i = 0; i < bounds.size.x * bounds.size.y / 100; i++)
                brownSpots.Add(RandomCell(bounds, random));
        int day = FarmDayClock.Instance?.Day ?? 1;
        bool rainbow = !IsQuarry && WorldLightingController.MineRainbowLights(mineLevel, day, WorldLightingController.CurrentWorldId);
        if (rainbow)
        {
            rainbow = IsMushroomFloorToday(mineLevel, day);
            if (rainbow) MushroomFloors[day + "/" + mineLevel] = MineManager.FloorVisit;
        }
        bool dark = !IsFrost && (mineLevel % 40 > 30 || mineLevel is >= 110 and < 120 ||
            IsSkull && MineManager.IsDarkSkullFloor(mineLevel));

        // permanentMineChanges: a floor's first visit ever counts its platform barrels; later visits lay
        // no more than are left unbroken.
        var online = FindFirstObjectByType<OnlineGameState>();
        int platformsLeft = online != null ? online.MinePlatformBarrelsLeft(mineLevel) : -1;
        int platformBarrels = 0;
        AddEdgeBarrels(bounds, random, dailyLuck);
        for (int x = bounds.xMin; x < bounds.xMax; x++)
        for (int y = bounds.yMax - 1; y >= bounds.yMin; y--)
        {
            var cell = new Vector3Int(x, y, 0);
            if (!IsClearStoneFloor(cell))
            {
                // A barrel platform (Back tile 257): a barrel 40% of the time.
                if (IsContainerPlatform(cell) && IsOpenTile(cell) && random.NextDouble() < 0.4 &&
                    (platformsLeft < 0 || platformBarrels < platformsLeft))
                {
                    PlaceBarrel(cell, true);
                    platformBarrels++;
                }
                continue;
            }
            if (random.NextDouble() <= stoneChance)
            {
                if (IsFrost && random.NextDouble() < 0.15)
                {
                    PlaceWeed(cell, random.Next(319, 322));
                    continue;
                }
                if (rainbow && random.NextDouble() < 0.55)
                {
                    // A mushroom floor: of the stones it replaces, a quarter are mushrooms (a Purple one in five).
                    if (random.NextDouble() < 0.25) PlaceFloorItem(cell, random.Next(5) == 0 ? 422 : 420);
                    continue;
                }
                var stone = ChooseStone(cell, random, dailyLuck, mining);
                if (stone.Index >= 0)
                {
                    GameObject placed = PlaceStone(cell, stone.Index, stone.Hits);
                    if (placed != null) laidStones[cell] = placed;
                }
            }
            else if (random.NextDouble() <= itemChance) PlaceFloorItem(cell, RandomItemForLevel(random));
            else if (random.NextDouble() <= 0.005 && !dark && !infestedFloor &&
                     IsClearStoneFloor(cell + Vector3Int.right) && IsClearStoneFloor(cell + Vector3Int.down) &&
                     IsClearStoneFloor(cell + Vector3Int.right + Vector3Int.down))
                PlaceBoulder(cell, IsFrost ? (random.NextDouble() < 0.5 ? 756 : 758) : random.NextDouble() < 0.5 ? 752 : 754);
        }
        if (platformsLeft < 0 && online != null) online.RecordMinePlatforms(mineLevel, platformBarrels);
        ClearStonePatches(random);
        MineManager.StonesLeft = laidStones.Count;
        if (infestedFloor) return;
        TryAddAreaUniques(random);

        if (!IsQuarry && mineLevel > 1 && (IsSkull || mineLevel % 5 != 0) && random.NextDouble() < 0.95)
        {
            Vector3Int cell = RandomCell(bounds, random);
            if (IsClearStoneFloor(cell)) MineManager.TryPlaceDownLadder(buildings, cell);
        }
        if (mineLevel > 2 && (IsSkull || mineLevel % 5 != 0) && random.NextDouble() < 0.55 + dailyLuck)
            for (int cluster = 0; cluster == 0 || random.NextDouble() < 0.25 + dailyLuck; cluster++)
            {
                Vector3Int center = RandomCell(bounds, random);
                if (!IsClearStoneFloor(center)) continue;
                // getAppropriateOre: the cavern's clusters are gold, one in fifty iridium.
                var ore = IsSkull ? (random.NextDouble() < 0.02 ? (765, 16) : (764, 8))
                    : IsFrost && random.NextDouble() < 0.8 ? (290, 4)
                    : IsLava && random.NextDouble() < 0.8 ? (764, 8) : (751, 3);
                if (!IsFrost && random.NextDouble() < 0.25) ore = (668, 2);
                GrowOreCluster(center, ore.Item1, ore.Item2, 0.95, random);
            }
    }

    /// <summary>
    /// populateLevel: on half the floors past 1 (not every fifth), Next(5) + daily luck x 20 barrels, each
    /// walked in from a map edge (the top 33%, else the left or right side) to the first clear stone tile;
    /// none on a floor whose monsters must all die.
    /// </summary>
    private void AddEdgeBarrels(BoundsInt bounds, System.Random random, double dailyLuck)
    {
        if (mineLevel <= 1 || mineLevel % 5 == 0 || random.NextDouble() >= 0.5) return;
        int width = bounds.size.x, height = bounds.size.y;
        int count = random.Next(5) + (int)(dailyLuck * 20.0);
        for (int i = 0; i < count; i++)
        {
            Vector2Int point, step;
            if (random.NextDouble() < 0.33) { point = new Vector2Int(random.Next(width), 0); step = new Vector2Int(0, 1); }
            else if (random.NextDouble() < 0.5) { point = new Vector2Int(0, random.Next(height)); step = new Vector2Int(1, 0); }
            else { point = new Vector2Int(width - 1, random.Next(height)); step = new Vector2Int(-1, 0); }
            while (point.x >= 0 && point.x < width && point.y >= 0 && point.y < height)
            {
                point += step;
                // Map rows run down; cell rows run up.
                var cell = new Vector3Int(bounds.xMin + point.x, bounds.yMax - 1 - point.y, 0);
                if (!IsClearStoneFloor(cell)) continue;
                if (!infestedFloor) PlaceBarrel(cell);
                break;
            }
        }
    }

    /// <summary>MineShaft.isContainerPlatform: the Back tile 257.</summary>
    private bool IsContainerPlatform(Vector3Int cell) => TileSpriteIndex.Get(back.GetSprite(cell)) == 257;

    /// <summary>isTileLocationTotallyClearAndPlaceable: nothing built, laid or walled there.</summary>
    private bool IsOpenTile(Vector3Int cell) =>
        !occupied.Contains(cell) && !entranceCells.Contains(cell) && !(buildings != null && buildings.HasTile(cell)) &&
        !(front != null && front.HasTile(cell)) && !(collision != null && collision.HasTile(cell));

    /// <summary>
    /// new BreakableContainer(tile, 118, mine): the area's barrel (118, frost 120, dark 122, desert 124),
    /// the next sprite half the time (Game1.random).
    /// </summary>
    private void PlaceBarrel(Vector3Int cell, bool platform = false)
    {
        int type = IsSkull ? 124 : IsLava ? 122 : IsFrost ? 120 : 118;
        int sprite = type + (UnityEngine.Random.value < 0.5f ? 1 : 0);
        CreateResource(cell, "Mine Barrel " + type).AddComponent<MineBarrel>().Setup(type, sprite, mineLevel, platform);
    }

    /// <summary>A spawned object picked up by hand: the floor's mineral or a mushroom.</summary>
    private void PlaceFloorItem(Vector3Int cell, int index)
    {
        Sprite sprite = GetStoneSprite(index);
        if (sprite == null) return;
        CreateResource(cell, "Mine Item " + index).AddComponent<MineFloorItem>().Setup(sprite, index, mineLevel);
    }

    /// <summary>
    /// MineShaft.getRandomItemForThisLevel: Quartz (80); past floor 80 a Purple Mushroom 5%; past 20 off the
    /// frozen floors a Red Mushroom 10%; a quarter of the rest the area's mineral (Earth Crystal 86, Frozen
    /// Tear 84, Fire Quartz 82; any of them in the Skull Cavern).
    /// </summary>
    private int RandomItemForLevel(System.Random random)
    {
        if (random.NextDouble() < 0.05 && mineLevel > 80) return 422;
        if (random.NextDouble() < 0.1 && mineLevel > 20 && !IsFrost) return 420;
        if (random.NextDouble() >= 0.25) return 80;
        if (IsSkull) return random.NextDouble() < 0.3 ? 86 : random.NextDouble() < 0.3 ? 84 : 82;
        if (IsQuarry) return 80;
        return IsLava ? 82 : IsFrost ? 84 : 86;
    }

    /// <summary>A 2 x 2 mine rock (ResourceClump 752-758), its tile the top-left one.</summary>
    private void PlaceBoulder(Vector3Int cell, int index)
    {
        if (objectSheet == null) return;
        foreach (Vector3Int part in new[] { cell, cell + Vector3Int.right, cell + Vector3Int.down, cell + Vector3Int.right + Vector3Int.down })
            occupied.Add(part);
        var go = new GameObject("Mine Boulder " + index);
        go.transform.SetParent(resourceParent, false);
        go.transform.position = back.GetCellCenterWorld(cell) + new Vector3(0.5f, -0.5f, 0f);
        int columns = objectSheet.width / 16;
        Sprite sprite = AtlasSprites.FromTop(objectSheet, index % columns * 16, index / columns * 16, 32, 32,
            new Vector2(0.5f, 0.5f));
        go.AddComponent<FarmResourceClump>().Setup(index, sprite, null, MineRock.DropItem(390));
    }

    private bool IsClearStoneFloor(Vector3Int cell)
    {
        if (occupied.Contains(cell) || entranceCells.Contains(cell) || buildings != null && buildings.HasTile(cell) ||
            front != null && front.HasTile(cell) || collision != null && collision.HasTile(cell)) return false;
        int index = TileSpriteIndex.Get(back.GetSprite(cell));
        return index >= 0 && index != 77 && catalog?.SurfaceAt(location?.ContentMapName, back,
            back.GetCellCenterWorld(cell), location?.MineSurfaceSheet) == "Stone";
    }

    private void FindEntranceCells()
    {
        entranceCells.Clear();
        if (buildings == null) return;
        foreach (Vector3Int cell in buildings.cellBounds.allPositionsWithin)
        {
            int index = TileSpriteIndex.Get(buildings.GetSprite(cell));
            if (index == 115 || index == 112) entranceCells.Add(cell + Vector3Int.down);
        }
    }

    private (int Index, int Hits) ChooseStone(Vector3Int cell, System.Random random, double dailyLuck, int mining)
    {
        if (IsQuarry)
        {
            bool adjacent = System.Array.Exists(Neighbors, direction => occupied.Contains(cell + direction));
            if (!adjacent && random.NextDouble() < 0.45) return (-1, 0);
            bool brown = false;
            foreach (Vector3Int spot in brownSpots)
            {
                int distance = (spot - cell).sqrMagnitude;
                if (distance < 16) { brown = true; break; }
                if (distance < 36) return (-1, 0);
            }
            int stone = brown ? (random.NextDouble() < 0.5 ? 32 : 38) : (random.NextDouble() < 0.5 ? 34 : 36);
            return random.NextDouble() < 0.01 ? (brown ? 751 : 290, 3) : (stone, 5);
        }

        int index;
        int hits;
        if (IsSkull)
        {
            var ore = ChooseSkullCavernOre(random, out index, out hits);
            if (ore.Index >= 0) return ore;
        }
        else if (IsFrost) { index = random.Next(47, 54); hits = 3; }
        else if (IsLava)
        {
            index = random.NextDouble() >= 0.3 || mineLevel >= 110
                ? random.NextDouble() >= 0.3 ? (random.NextDouble() >= 0.5 ? 762 : 760) : random.Next(55, 58)
                : random.NextDouble() >= 0.5 ? 32 : 38;
            hits = 4;
        }
        else
        {
            index = random.Next(31, 42);
            if (mineLevel >= 30) index = random.NextDouble() < 0.5 ? 34 : 36;
            else if (index >= 33 && index < 38) index = random.NextDouble() < 0.5 ? 32 : 38;
            hits = 1;
        }

        if (!IsSkull && mineLevel != 1 && mineLevel % 5 != 0 && random.NextDouble() < 0.029)
            return IsFrost ? (290, 4) : IsLava ? (764, 8) : (751, 3);

        double luckAndSkill = dailyLuck + mining * 0.005;
        double gemChance = mineLevel > 1 && (IsSkull || mineLevel % 5 != 0) ? 0.0015 : 0;
        if (mineLevel > 50 && random.NextDouble() < 0.00025 + mineLevel / 120000d + 0.00025 * luckAndSkill)
        { index = 2; hits = 10; }
        else if (gemChance > 0 && random.NextDouble() < gemChance * (1 + luckAndSkill) + mineLevel / 24000d)
            return (ChooseGemNode(random), 5);

        if (random.NextDouble() < 0.001 * (0.5 + mining * 0.008 + dailyLuck / 2)) index = 44;
        if (mineLevel > 100 && random.NextDouble() < 0.00005 * (1 + mining * 0.008 + dailyLuck / 2)) index = 46;
        if (!IsFrost && random.NextDouble() < 0.1) return (random.NextDouble() < 0.5 ? 668 : 670, 2);
        return (index + index % 2, hits);
    }

    /// <summary>
    /// chooseStoneType for mine area 121: desert stones (32, 38, 40, 42; five hits), and deeper down a
    /// growing chance of an ore node, iridium most of all.
    /// </summary>
    private (int Index, int Hits) ChooseSkullCavernOre(System.Random random, out int index, out int hits)
    {
        hits = 5;
        index = random.NextDouble() >= 0.5 ? (random.NextDouble() >= 0.5 ? 42 : 40) : (random.NextDouble() >= 0.5 ? 32 : 38);
        int depth = mineLevel - 120;
        double oreChance = 0.02 + depth * 0.0005;
        if (mineLevel >= 130) oreChance += 0.01 * ((Mathf.Min(100, depth) - 10) / 10.0);
        double iridiumBonus = mineLevel >= 130 ? 0.001 * ((depth - 10) / 10.0) : 0.0;
        iridiumBonus = System.Math.Min(iridiumBonus, 0.004);
        if (depth > 100) iridiumBonus += depth / 1000000.0;
        if (random.NextDouble() >= oreChance) return (-1, 0);
        double iridium = Mathf.Min(100, depth) * (0.0003 + iridiumBonus);
        double gold = 0.01 + (mineLevel - Mathf.Min(150, depth)) * 0.0005;
        double iron = System.Math.Min(0.5, 0.1 + (mineLevel - Mathf.Min(200, depth)) * 0.005);
        if (random.NextDouble() < iridium) return (765, 16);
        if (random.NextDouble() < gold) return (764, 8);
        if (random.NextDouble() < iron) return (290, 4);
        return (751, 2);
    }

    private int ChooseGemNode(System.Random random)
    {
        int item = random.Next(59, 70);
        item += item % 2;
        // getRandomGemRichStoneForThisLevel: only until the farmer first reaches the bottom.
        if (neverReachedBottom && mineLevel < 40 && item is not (66 or 68)) item = random.NextDouble() < 0.5 ? 66 : 68;
        else if (neverReachedBottom && mineLevel < 80 && item is 60 or 64)
            item = random.NextDouble() < 0.5 ? (random.NextDouble() < 0.5 ? 66 : 70) : (random.NextDouble() < 0.5 ? 68 : 62);
        return item switch { 60 => 12, 62 => 14, 64 => 4, 66 => 8, 68 => 10, 70 => 6, _ => 40 };
    }

    private void GrowOreCluster(Vector3Int cell, int index, int hits, double growth, System.Random random)
    {
        if (!IsClearStoneFloor(cell)) return;
        if (random.NextDouble() > 0.1)
            PlaceStone(cell, index == 668 ? 668 + random.Next(2) * 2 : index, hits);
        growth -= 0.3;
        if (growth <= 0) return;
        foreach (Vector3Int direction in Neighbors)
            if (random.NextDouble() < growth) GrowOreCluster(cell + direction, index, hits, growth, random);
    }

    private static Vector3Int RandomCell(BoundsInt bounds, System.Random random) =>
        new(random.Next(bounds.xMin, bounds.xMax), random.Next(bounds.yMin, bounds.yMax), 0);

    private GameObject PlaceStone(Vector3Int cell, int index, int hits)
    {
        Sprite sprite = GetStoneSprite(index);
        if (sprite == null) return null;
        GameObject stone = CreateResource(cell, "Mine Stone " + index);
        stone.AddComponent<MineRock>().Setup(sprite, index, mineLevel, hits);
        return stone;
    }

    /// <summary>A mine weed (Object "Weeds" 313-321): fiber and seeds, or the frozen floors' crystals.</summary>
    private void PlaceWeed(Vector3Int cell, int index)
    {
        Sprite sprite = GetStoneSprite(index);
        if (sprite == null) return;
        bool crystal = index is >= 319 and <= 321;
        ItemData fiber = crystal ? null : Resources.Load<ItemData>("OnlineItems/Item_Fiber");
        ItemData mixedSeeds = crystal ? null : Resources.Load<ItemData>("OnlineItems/Item_MixedSeeds");
        CreateResource(cell, "Mine Weed " + index).AddComponent<FarmWeed>().Setup(sprite, fiber, mixedSeeds, index);
    }

    /// <summary>
    /// populateLevel: with more than 35 stones, one patch for every 35 is cleared around a stone picked
    /// among the floor's objects: a square of 3-7 tiles (x - n/2 to below x + n/2) loses its stones.
    /// </summary>
    private void ClearStonePatches(System.Random random)
    {
        if (laidStones.Count <= 35) return;
        int patches = laidStones.Count / 35;
        for (int i = 0; i < patches && laidCells.Count > 0; i++)
        {
            Vector3Int picked = laidCells[random.Next(laidCells.Count)];
            if (!laidStones.ContainsKey(picked)) continue;
            int size = random.Next(3, 8);
            bool monsters = random.NextDouble() < 0.1;
            for (int x = picked.x - size / 2; x < picked.x + size / 2; x++)
            for (int y = picked.y - size / 2; y < picked.y + size / 2; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                if (!laidStones.TryGetValue(cell, out GameObject stone)) continue;
                // getDistanceFromStart > 5, then one stone in eight of a clearing with monsters.
                if (DistanceFromStart(cell) > 5f && monsters && random.NextDouble() < 0.12)
                    ClearingMonsterCells.Add(cell);
                laidStones.Remove(cell);
                laidCells.Remove(cell);
                occupied.Remove(cell);
                stone.SetActive(false);
                Destroy(stone);
            }
        }
    }

    /// <summary>
    /// MineShaft.tryToAddAreaUniques: on floors 11-29 and 80-120 (and one floor in ten of 40-79), but not
    /// on dark floors, 7-23 patches of weeds (313-315 green, 316-318 purple on the lava floors, 319-321
    /// crystals) spread from random tiles: Utility.recursiveObjectPlacement, growth 1, decay 0.10-0.39,
    /// each tile kept 42% of the time, the index plus 0-2.
    /// </summary>
    private void TryAddAreaUniques(System.Random random)
    {
        if (IsQuarry || IsSkull) return;
        bool area10 = mineLevel is > 10 and < 30;
        if (!area10 && !IsLava && !(IsFrost && random.NextDouble() < 0.1)) return;
        bool dark = mineLevel % 40 > 30 || mineLevel is >= 110 and < 120;
        if (dark && !IsFrost) return;
        int patches = random.Next(7, 24);
        int index = IsLava ? 316 : IsFrost ? 319 : 313;
        BoundsInt bounds = back.cellBounds;
        for (int i = 0; i < patches; i++)
            SpreadWeeds(RandomCell(bounds, random), index, 1.0, random.Next(10, 40) / 100.0, random, 0);
    }

    private void SpreadWeeds(Vector3Int cell, int index, double growth, double decay, System.Random random, int depth)
    {
        if (depth > 64 || !IsClearStoneFloor(cell)) return;
        if (random.NextDouble() > 0.58) PlaceWeed(cell, index + random.Next(3));
        growth -= decay;
        foreach (Vector3Int direction in Neighbors)
            if (random.NextDouble() < growth) SpreadWeeds(cell + direction, index, growth, decay, random, depth + 1);
    }

    /// <summary>MineShaft.getDistanceFromStart: from the tile below the way up.</summary>
    private float DistanceFromStart(Vector3Int cell)
    {
        float best = float.MaxValue;
        foreach (Vector3Int start in entranceCells) best = Mathf.Min(best, Vector3Int.Distance(start, cell));
        return best;
    }

    /// <summary>Whether the floor under <paramref name="cell"/> is of the "Stone" type (populateLevel's first pass).</summary>
    internal bool IsStoneSurface(Vector3Int cell)
    {
        if (back == null) return false;
        int index = TileSpriteIndex.Get(back.GetSprite(cell));
        return index >= 0 && index != 77 && catalog?.SurfaceAt(location?.ContentMapName, back,
            back.GetCellCenterWorld(cell), location?.MineSurfaceSheet) == "Stone";
    }

    /// <summary>MineShaft.isTileClearForMineObjects for a slain monster's ladder: open stone floor.</summary>
    internal bool IsClearStoneTile(Vector3Int cell)
    {
        if (back == null || entranceCells.Contains(cell) || buildings != null && buildings.HasTile(cell) ||
            front != null && front.HasTile(cell) || collision != null && collision.HasTile(cell)) return false;
        foreach (Transform child in resourceParent)
            if (child.gameObject.activeSelf && back.WorldToCell(child.position) == cell) return false;
        int index = TileSpriteIndex.Get(back.GetSprite(cell));
        return index >= 0 && index != 77 && catalog?.SurfaceAt(location?.ContentMapName, back,
            back.GetCellCenterWorld(cell), location?.MineSurfaceSheet) == "Stone";
    }

    private GameObject CreateResource(Vector3Int cell, string resourceName)
    {
        occupied.Add(cell);
        laidCells.Add(cell);
        var go = new GameObject(resourceName);
        go.transform.SetParent(resourceParent, false);
        go.transform.position = back.GetCellCenterWorld(cell);
        return go;
    }

    private void ApplyFloorTerrain()
    {
        if (catalog == null || themedTiles.Count != 0) return;
        Texture2D texture = IsSkull ? (MineManager.IsDarkSkullFloor(mineLevel) ? catalog.mineDesertDark : catalog.mineDesert)
            : IsFrost ? (mineLevel >= 70 ? catalog.mineFrostDark : catalog.mineFrost)
            : IsLava ? (mineLevel is >= 110 and < 120 ? catalog.mineLavaDark : catalog.mineLava) : null;
        if (texture == null) return;

        foreach (Tilemap layer in GetComponentsInChildren<Tilemap>(true))
        {
            var tiles = new TileBase[layer.GetUsedTilesCount()];
            int count = layer.GetUsedTilesNonAlloc(tiles);
            for (int i = 0; i < count; i++)
            {
                if (tiles[i] is not Tile tile || tile.sprite == null || tile.sprite.texture == texture ||
                    tile.sprite.texture.name is not ("mine" or "mine_dark")) continue;
                if (!themedTiles.TryGetValue(tile, out Tile variant))
                {
                    Sprite sprite = ItemData.CreateAtlasSprite(texture, TileSpriteIndex.Get(tile.sprite));
                    if (sprite == null) continue;
                    variant = Instantiate(tile);
                    variant.sprite = sprite;
                    themedTiles.Add(tile, variant);
                }
                if (location != null) location.MineSurfaceSheet = tile.sprite.texture.name;
                layer.SwapTile(tile, variant);
            }
        }
    }

    private Sprite GetStoneSprite(int index)
    {
        if (sprites.TryGetValue(index, out Sprite sprite)) return sprite;
        sprite = ItemData.CreateAtlasSprite(objectSheet, index);
        sprites.Add(index, sprite);
        return sprite;
    }

    private void ResolveReferences()
    {
        if (back == null) back = transform.Find("Back")?.GetComponent<Tilemap>();
        if (buildings == null) buildings = transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (front == null) front = transform.Find("Front")?.GetComponent<Tilemap>();
        collision = transform.Find("MapCollision")?.GetComponent<Tilemap>();
        location = GetComponent<GameLocation>();
        catalog = Resources.Load<MapDoorCatalog>("MapDoorCatalog");
        if (resourceParent == null)
        {
            Transform existing = transform.Find("MineResources");
            if (existing != null) resourceParent = existing;
            else
            {
                var root = new GameObject("MineResources");
                root.transform.SetParent(transform, false);
                resourceParent = root.transform;
            }
        }

        if (objectSheet == null) objectSheet = Resources.Load<Texture2D>("Maps/springobjects");
    }

    private void ClearResources()
    {
        if (resourceParent == null) return;
        for (int i = resourceParent.childCount - 1; i >= 0; i--)
        {
            var child = resourceParent.GetChild(i).gameObject;
            child.SetActive(false);
            if (Application.isPlaying) Destroy(child);
            else DestroyImmediate(child);
        }
    }

    private void OnDestroy()
    {
        foreach (Tile tile in themedTiles.Values)
        {
            Destroy(tile.sprite);
            Destroy(tile);
        }
        foreach (Sprite sprite in sprites.Values) if (sprite != null) Destroy(sprite);
        sprites.Clear();
    }
}
