using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class PlayerFarmingInteractor : MonoBehaviour
{
    public InputController inputSourceBehaviour;
    public CropPlot selectedCrop;
    [Min(0.1f)] public float interactionRadius = 1.2f;
    public LayerMask plotLayer;
    [SerializeField] private Tilemap farmGround;
    [SerializeField] private Tilemap farmBuildings;
    [SerializeField] private Texture2D hoeDirtAtlas;
    internal Texture2D HoeDirtAtlas => hoeDirtAtlas;
    [SerializeField] private Texture2D wateringAtlas;
    [SerializeField] private FarmingVfx waterEffectPrefab;
    [SerializeField, Min(1)] private int waterCapacity = 40;
    [SerializeField, Min(0)] private int waterLeft = 40;
    private readonly System.Collections.Generic.Queue<FarmingVfx> waterEffects = new();
    private WaterDetector waterDetector;
    private GameLocation activeMap;
    public int WaterLeft => waterLeft;
    public int WaterCapacity => waterCapacity;
    public event System.Action<int, int> WaterChanged;
    private readonly System.Collections.Generic.Dictionary<Vector3Int, CropPlot> plots = new();
    private readonly System.Collections.Generic.HashSet<CropPlot> pendingHarvests = new();
    private Vector2? pointerTarget;
    private bool soilChangePending;
    internal Vector3 StandingPosition
    {
        get
        {
            var bodyCollider = GetComponent<Collider2D>();
            return bodyCollider != null ? bodyCollider.bounds.center : transform.position;
        }
    }

    public void SetPointerTarget(Vector2? target) => pointerTarget = target;
    /// <summary>The tile the mouse picked for the action in progress, if it was aimed with the mouse.</summary>
    internal Vector2? PointerTarget => pointerTarget;

    public bool IsFarmingAllowed()
    {
        GameLocation location = LocationManager.Instance != null ? LocationManager.Instance.CurrentLocation : activeMap;
        if (location == null) return false;
        // Farming happens on the Farm and the farmer's land areas, and in the Greenhouse once the Junimos have repaired it.
        // Disallow in Town, Town-*, Mountain, Beach, Forest, etc.
        if (IsGreenhouse(location)) return CommunityRewardScenes.IsRevealed(CommunityRewardScenes.Greenhouse);
        return LandSlots.IsFarmland(location.LocationName);
    }

    private static bool IsGreenhouse(GameLocation location) =>
        location != null && location.LocationName == GreenhouseSoil.Location;

    /// <summary>
    /// Whether this map tile can be hoed: anywhere outdoors on the Farm, the soil inside the fence of a land
    /// area, only the dirt beds in the Greenhouse (cell is the Unity cell: tile (x, -y)).
    /// </summary>
    private bool TillableHere(Vector3Int cell) =>
        IsGreenhouse(activeMap) ? GreenhouseSoil.IsBed(cell.x, -cell.y) : activeMap != null && activeMap.IsOutdoors && LandAreaMap.CanTill(activeMap, cell.x, -cell.y);

    /// <summary>Charge level for the next Hoe or Watering Can use.</summary>
    internal int ChargePower { get; set; }

    private int TakeChargePower()
    {
        int power = ChargePower;
        ChargePower = 0;
        return Mathf.Clamp(power, 0, 4);
    }

    private CropPlot PlotAt(Vector3Int cell)
    {
        if (plots.TryGetValue(cell, out var existing) && existing != null) return existing;
        var center = farmGround.GetCellCenterWorld(cell);
        foreach (var hit in Physics2D.OverlapPointAll(center,
                     plotLayer.value == 0 ? Physics2D.DefaultRaycastLayers : plotLayer.value))
        {
            var found = hit.GetComponentInParent<CropPlot>();
            if (found != null) { plots[cell] = found; return found; }
        }
        return null;
    }

    private System.Collections.Generic.List<Vector2Int> AreaTiles(Vector3Int targetCell, Vector2 facing, int power) =>
        ToolArea.TilesAffected(new Vector2Int(targetCell.x, -targetCell.y), power, ToolArea.FacingDirection(facing));

    /// <summary>The tiles a charge of this power covers from the tile being aimed at.</summary>
    internal System.Collections.Generic.List<Vector2Int> ChargedTiles(Vector2 facing, int power) =>
        power > 0 && TryGetTargetCell(facing, out var cell, out _) ? AreaTiles(cell, facing, power) : null;

    /// <summary>
    /// Character.GetToolLocation: the tile under the mouse when it is next to the farmer, else the one in front.
    /// Only a watering can works on the farmer's own tile.
    /// </summary>
    internal bool TryGetToolTile(Vector2 facing, Vector2? pointer, bool ownTile, out Vector2Int tile)
    {
        Vector2? aimed = pointerTarget;
        pointerTarget = pointer;
        bool found = TryGetTargetCell(facing, out var cell, out _);
        if (found && pointer.HasValue && !ownTile && cell == farmGround.WorldToCell(StandingPosition)) found = false;
        pointerTarget = null;
        if (!found) found = TryGetTargetCell(facing, out cell, out _);
        pointerTarget = aimed;
        tile = new Vector2Int(cell.x, -cell.y);
        return found;
    }

    private bool CanTillCell(Vector3Int cell)
    {
        if (!TillableHere(cell) || !farmGround.HasTile(cell) || farmBuildings != null && farmBuildings.HasTile(cell)) return false;
        if (PlotAt(cell) != null) return false;
        foreach (var hit in Physics2D.OverlapBoxAll(farmGround.GetCellCenterWorld(cell),
                     (Vector2)farmGround.layoutGrid.cellSize * 0.7f, 0f))
            if (hit.GetComponentInParent<WorldResource>() != null) return false;
        return true;
    }

    private bool TryHoeArea(Vector3Int targetCell, Vector2 facing, int power)
    {
        if (soilChangePending || activeMap == null) return false;
        var online = GetComponent<OnlineGameState>();
        if (online == null) return false;
        var tiles = AreaTiles(targetCell, facing, power)
            .FindAll(tile => tile.x >= 0 && tile.y >= 0 && CanTillCell(new Vector3Int(tile.x, -tile.y, 0)));
        if (tiles.Count == 0) return false;
        soilChangePending = true;
        // The dirt flies as the blade lands; farther tiles of a charged swing follow a moment later.
        GameAudio.Play("hoeHit");
        Vector2Int first = tiles[0];
        foreach (Vector2Int tile in tiles)
            SheetAnimationEffect.DirtKick(farmGround.GetCellCenterWorld(new Vector3Int(tile.x, -tile.y, 0)),
                tiles.Count > 2 ? Vector2Int.Distance(first, tile) * 0.03f : 0f);
        online.ChangeFarmSoilArea(power, tiles, error =>
        {
            soilChangePending = false;
            if (error != null) NpcConversation.ShowNotice(error);
        });
        return true;
    }

    /// <summary>
    /// Hoe.DoFunction: objects on the swing's tiles get performToolAction first; the hoe is a heavy
    /// hitter, so weeds there are cut (Object.cutWeed) instead of the tile being tilled.
    /// </summary>
    private bool CutWeeds(Vector2 facing, System.Collections.Generic.IEnumerable<Vector2Int> tiles)
    {
        if (farmGround == null) return false;
        var inventory = GetComponent<PlayerInventory>();
        var context = new ItemUseContext(transform, facing, inventory?.SelectedItem, inventory, this);
        bool cut = false;
        foreach (Vector2Int tile in tiles)
            foreach (var hit in Physics2D.OverlapBoxAll(farmGround.GetCellCenterWorld(new Vector3Int(tile.x, -tile.y, 0)),
                         (Vector2)farmGround.layoutGrid.cellSize * 0.7f, 0f))
                if (hit.GetComponentInParent<FarmWeed>() is { IsBroken: false } weed)
                    cut |= weed.Hit(context);
        return cut;
    }

    public bool TryHoe(Vector2 facing)
    {
        int power = TakeChargePower();
        // Object.performToolAction: the hoe knocks machines, sprinklers and the like loose as well.
        var inventory = GetComponent<PlayerInventory>();
        if (PlacedObjectsView.TryPickUp(new ItemUseContext(transform, facing, inventory?.SelectedItem, inventory, this)) && power == 0)
            return true;
        if (TryGetTargetCell(facing, out var weedCell, out _))
        {
            bool cut = CutWeeds(facing, AreaTiles(weedCell, facing, power));
            if (cut && power == 0) return true;
        }
        if (power > 0)
            return IsFarmingAllowed() && TryGetTargetCell(facing, out var areaCell, out _) &&
                TryHoeArea(areaCell, facing, power);
        if (!IsFarmingAllowed() || !TryGetTargetCell(facing, out var cell, out var center) ||
            !TillableHere(cell) || !farmGround.HasTile(cell) ||
            (farmBuildings != null && farmBuildings.HasTile(cell)) || FindPlot(facing) != null)
            return false;
        foreach (var hit in Physics2D.OverlapBoxAll(center, (Vector2)farmGround.layoutGrid.cellSize * 0.7f, 0f))
            if (hit.GetComponentInParent<WorldResource>() != null) return false;
        return ChangeSoil(center, clear: false);
    }

    private bool TryDestroyCrop(Vector2 facing)
    {
        if (soilChangePending || !IsFarmingAllowed()) return false;
        var plot = FindPlot(facing);
        var online = GetComponent<OnlineGameState>();
        if (plot == null || !plot.IsPlanted || online == null || pendingHarvests.Contains(plot)) return false;
        soilChangePending = true;
        online.ChangeFarmSoil(Mathf.FloorToInt(plot.transform.position.x), Mathf.FloorToInt(-plot.transform.position.y),
            true, error =>
            {
                soilChangePending = false;
                if (error == null) { if (plot != null) plot.ClearPlantedCrop(showDestroy: true); }
                else NpcConversation.ShowNotice(error);
            });
        return true;
    }

    /// <summary>
    /// HoeDirt.canPlantThisSeedHere: a trellis crop (raisedSeeds) is not sown on a tile the farmer's
    /// bounding box touches.
    /// </summary>
    internal bool StandsOn(CropPlot plot)
    {
        if (plot == null) return false;
        var body = GetComponent<Collider2D>();
        Vector2 center = plot.transform.position;
        var tile = new Rect(Mathf.Floor(center.x), Mathf.Floor(center.y), 1f, 1f);
        if (body == null) return tile.Contains(StandingPosition);
        var bounds = body.bounds;
        return bounds.min.x < tile.xMax && bounds.max.x > tile.xMin && bounds.min.y < tile.yMax && bounds.max.y > tile.yMin;
    }

    internal bool TryClearSoil(Vector2 facing)
    {
        if (!IsFarmingAllowed()) return false;
        var plot = FindPlot(facing);
        return plot != null && plot.IsTilled && !plot.IsPlanted && ChangeSoil(plot.transform.position, clear: true);
    }

    private bool ChangeSoil(Vector3 center, bool clear)
    {
        if (soilChangePending) return false;
        var online = GetComponent<OnlineGameState>();
        if (online == null) return false;
        soilChangePending = true;
        if (!clear)
        {
            GameAudio.Play("hoeHit");
            SheetAnimationEffect.DirtKick(center);
        }
        online.ChangeFarmSoil(Mathf.FloorToInt(center.x), Mathf.FloorToInt(-center.y), clear, error =>
        {
            soilChangePending = false;
            // Pickaxe.DoFunction on bare soil (no object): "woodyHit" and the dirt puff (row 12, 80 ms).
            if (error == null) { if (clear) { GameAudio.Play("woodyHit"); SheetAnimationEffect.Play(center, 12, 8, 0.08f, Color.white); } }
            else NpcConversation.ShowNotice(error);
        });
        return true;
    }
    public bool TryPlant(Vector2 facing, ItemData seed)
    {
        if (!IsFarmingAllowed()) return false;
        var plot = FindPlot(facing);
        if (plot == null || !plot.TryPlant(seed)) return false;
        return true;
    }
    public ItemData HarvestItemAt(Vector2 facing) => FindPlot(facing)?.HarvestItem;
    public CropPlot PlantTarget(Vector2 facing) => IsFarmingAllowed() ? FindPlot(facing) : null;

    public void RestoreServerCrops(StartupApiClient.FarmCropsResponse response,
                                   System.Func<string, ItemData> resolveItem)
    {
        activeMap = LocationManager.Instance?.CurrentLocation;
        if (activeMap == null || !OnlineGameState.IsCropMap(activeMap.LocationName)) return;
        // The Farm shows its fields; the Greenhouse its beds and a land area its soil, stored shifted (GreenhouseSoil, LandSlots).
        bool greenhouse = IsGreenhouse(activeMap);
        int land = LandSlots.SlotOf(activeMap.LocationName);
        bool Here(int storedX, int storedY, out int x, out int y)
        {
            bool inside = GreenhouseSoil.IsStored(storedX, storedY);
            x = inside ? GreenhouseSoil.ToMapX(storedX) : storedX - LandSlots.OffsetX(land);
            y = inside ? GreenhouseSoil.ToMapY(storedY) : storedY - LandSlots.OffsetY(land);
            return inside == greenhouse && (inside || LandSlots.SlotAt(storedX, storedY) == land);
        }
        farmGround = activeMap.transform.Find("Back")?.GetComponent<Tilemap>();
        farmBuildings = activeMap.transform.Find("Buildings")?.GetComponent<Tilemap>();
        if (farmGround == null || response?.crops == null || resolveItem == null) return;
        plots.Clear();
        var existingPlots = activeMap.GetComponentsInChildren<CropPlot>(true);
        foreach (CropPlot existing in existingPlots)
            plots[farmGround.WorldToCell(existing.transform.position)] = existing;
        var restoredCells = new System.Collections.Generic.HashSet<Vector3Int>();
        foreach (var record in response.crops)
        {
            if (record == null || record.tileX is < 0 or > 512 || record.tileY is < 0 or > 512 ||
                !Here(record.tileX, record.tileY, out int recordX, out int recordY)) continue;
            var seed = resolveItem(record.seedItemId);
            var definition = seed?.cropDefinition;
            if (seed?.mixedSeedCrops != null && seed.mixedSeedCrops.Length > 0)
                definition = System.Array.Find(seed.mixedSeedCrops,
                    crop => crop != null && crop.harvestItem?.itemId == record.harvestItemId);
            // Mixed Seeds grow any low-grade crop of the season (Crop.getRandomLowGradeCropForThisSeason).
            if (seed != null && definition == null && DailyEventAssets.CropForHarvest(record.harvestItemId) is { } grown)
                definition = resolveItem(grown.seed)?.cropDefinition;
            if (seed == null || definition == null) continue;
            DailyEventAssets.Complete(definition, record.harvestItemId);
            var plot = RestorePlot(recordX, recordY);
            if (plot == null) continue;
            if (plot.IsPlanted && !plot.MatchesPlant(seed, definition))
                plot.ClearPlantedCrop();
            if (!plot.IsPlanted) plot.TryPlant(seed, definition);
            if (record.daysToGrow > 0)
            {
                int gameDay = GetComponent<OnlineGameState>()?.Snapshot?.gameDay ??
                    FarmDayClock.Instance?.Day ?? 1;
                bool legacyUtcGrowth = record.readyGameDay == 0;
                int growthDays = legacyUtcGrowth
                    ? Mathf.Min(record.growthDays, Mathf.Max(0, gameDay - 1))
                    : record.growthDays;
                int regrowDaysLeft = legacyUtcGrowth && record.hasHarvested
                    ? record.regrowDays : record.regrowDaysLeft;
                plot.RestoreServerGrowth(growthDays, record.daysToGrow,
                    regrowDaysLeft, record.hasHarvested, record.isWatered);
            }
            else
                // Legacy records have no count of watered game days. Wall-clock
                // readyUtc and readyGameDay can falsely mark them as ripe.
                plot.RestoreServerGrowth(0, definition.TotalGrowthDays,
                    0, false, record.isWatered);
            plot.SetDead(record.isDead);
        }
        var fertilizers = new System.Collections.Generic.Dictionary<Vector3Int, string>();
        foreach (var soil in response.soil ?? System.Array.Empty<StartupApiClient.FarmSoilRecord>())
            if (soil != null && !string.IsNullOrEmpty(soil.fertilizer) && Here(soil.tileX, soil.tileY, out int fx, out int fy))
                fertilizers[farmGround.WorldToCell(new Vector3(fx + 0.5f, -fy - 0.5f, 0f))] = soil.fertilizer;
        foreach (var soil in response.soil ?? System.Array.Empty<StartupApiClient.FarmSoilRecord>())
        {
            if (soil == null || !Here(soil.tileX, soil.tileY, out int soilX, out int soilY)) continue;
            var plot = RestorePlot(soilX, soilY);
            if (plot == null) continue;
            if (plot.IsPlanted) plot.ClearPlantedCrop();
            plot.RestoreSoilWater(soil.isWatered);
        }
        foreach (CropPlot existing in existingPlots)
        {
            Vector3Int cell = farmGround.WorldToCell(existing.transform.position);
            if (restoredCells.Contains(cell)) continue;
            plots.Remove(cell);
            existing.gameObject.SetActive(false);
            Destroy(existing.gameObject);
        }
        foreach (Vector3Int cell in plots.Keys) UpdateNeighborSprites(cell);
        foreach (var pair in plots)
            if (pair.Value != null) pair.Value.SetFertilizer(fertilizers.TryGetValue(pair.Key, out string fertilizer) ? fertilizer : null);

        CropPlot RestorePlot(int tileX, int tileY)
        {
            Vector3 world = new(tileX + 0.5f, -tileY - 0.5f, 0f);
            Vector3Int cell = farmGround.WorldToCell(world);
            if (!farmGround.HasTile(cell) || !restoredCells.Add(cell)) return null;
            if (!plots.TryGetValue(cell, out var plot)) plots[cell] = plot = SpawnPlot(cell);
            if (!plot.IsTilled) plot.TryHoe();
            return plot;
        }
    }
    public bool TryHarvest(Vector2 facing, PlayerInventory inventory, bool usingScythe = false)
        => usingScythe ? HarvestInSwing(facing) : RequestHarvest(facing, false, null);

    /// <summary>
    /// HoeDirt.performToolAction for the scythe: every ripe scythe crop (harvestMethod 1) on the
    /// swing's tiles is cut, one server call after another.
    /// </summary>
    private bool HarvestInSwing(Vector2 facing)
    {
        if (!IsFarmingAllowed()) return false;
        var tiles = SwingTiles(facing);
        var mask = plotLayer.value == 0 ? Physics2D.DefaultRaycastLayers : plotLayer.value;
        var ripe = new System.Collections.Generic.Queue<CropPlot>();
        var seen = new System.Collections.Generic.HashSet<CropPlot>();
        foreach (var collider in Physics2D.OverlapCircleAll(StandingPosition, SwingReach, mask))
        {
            var plot = collider.GetComponentInParent<CropPlot>();
            if (plot == null || !seen.Add(plot) || plot.IsDead || !plot.IsReadyToHarvest || !plot.HarvestRequiresScythe ||
                pendingHarvests.Contains(plot) || !InSwing(tiles, plot.transform.position)) continue;
            ripe.Enqueue(plot);
        }
        if (ripe.Count == 0) return false;
        HarvestNext(ripe);
        return true;
    }

    private void HarvestNext(System.Collections.Generic.Queue<CropPlot> ripe)
    {
        while (ripe.Count > 0)
        {
            var plot = ripe.Dequeue();
            if (plot != null && RequestHarvest(plot, true, _ => HarvestNext(ripe))) return;
        }
    }

    public bool RequestHarvest(Vector2 facing, bool usingScythe, System.Action<bool> done)
    {
        if (!IsFarmingAllowed()) return false;
        return RequestHarvest(FindPlot(facing), usingScythe, done);
    }

    private bool RequestHarvest(CropPlot plot, bool usingScythe, System.Action<bool> done)
    {
        // HoeDirt.performToolAction: only the scythe cuts a withered crop down (it gives nothing back).
        bool clearingDead = plot != null && plot.IsDead && usingScythe;
        if (plot == null || pendingHarvests.Contains(plot) || plot.IsDead && !clearingDead) return false;
        if (!clearingDead)
        {
            if (!plot.IsReadyToHarvest) return false;
            // performUseAction: a scythe crop (harvestMethod 1) by hand only says it needs the scythe;
            // the scythe in turn only cuts harvestMethod 1 crops.
            if (plot.HarvestRequiresScythe != usingScythe)
            {
                if (!usingScythe) NpcConversation.ShowNotice("Cây này phải thu hoạch bằng liềm.");
                return false;
            }
        }
        var online = GetComponent<OnlineGameState>();
        if (online == null) { NpcConversation.ShowNotice("Đăng nhập để thu hoạch."); return false; }
        pendingHarvests.Add(plot);
        int tileX = Mathf.FloorToInt(plot.transform.position.x);
        int tileY = Mathf.FloorToInt(-plot.transform.position.y);
        System.Action<string> finished = error =>
        {
            pendingHarvests.Remove(plot);
            bool success = string.IsNullOrEmpty(error) && plot != null;
            if (success && clearingDead) plot.ClearPlantedCrop(showDestroy: true);
            else if (success) success = plot.TryHarvestVisual(usingScythe);
            if (!string.IsNullOrEmpty(error)) NpcConversation.ShowNotice(error);
            done?.Invoke(success);
        };
        if (clearingDead) online.ClearDeadCrop(tileX, tileY, finished);
        else online.HarvestFarmCrop(tileX, tileY, finished);
        return true;
    }
    /// <summary>Refills to 40/55/70/85/100 by upgrade level.</summary>
    internal void SyncWateringCan(ToolData can)
    {
        int capacity = ToolArea.WaterCapacity(can != null ? can.upgradeLevel : 0);
        if (capacity == waterCapacity) return;
        waterCapacity = capacity;
        waterLeft = Mathf.Min(waterLeft, waterCapacity);
        WaterChanged?.Invoke(waterLeft, waterCapacity);
    }

    // Waters the charged area's tilled soil (the water and the splashes are already spent).
    private void WaterArea(System.Collections.Generic.List<Vector2Int> tiles, int power)
    {
        var online = GetComponent<OnlineGameState>();
        if (online == null || !IsFarmingAllowed()) return;
        var wet = new System.Collections.Generic.List<CropPlot>();
        foreach (var tile in tiles)
        {
            var plot = PlotAt(new Vector3Int(tile.x, -tile.y, 0));
            if (plot != null && plot.IsTilled && !plot.IsWatered) wet.Add(plot);
        }
        if (wet.Count == 0) return;
        online.WaterFarmArea(power, tiles, error =>
        {
            if (!string.IsNullOrEmpty(error)) { NpcConversation.ShowNotice(error); return; }
            foreach (var plot in wet)
            {
                if (plot == null || !plot.TryWater()) continue;
                if (farmGround != null) UpdateNeighborSprites(farmGround.WorldToCell(plot.transform.position));
            }
        });
    }

    /// <summary>
    /// WateringCan.DoFunction: at water the can refills (40/55/70/85/100) with "slosh" and "glug" 250 ms
    /// later. Otherwise any swing with water left pours power + 1 water wherever it lands, splashing
    /// every tile of the area (200 ms, +10 ms a tile) and wetting the soil, the pet's bowl among them.
    /// The "wateringCan" sound plays for every swing with water (Tool.endUsing).
    /// </summary>
    public bool TryUseWateringCan(Vector2 facing)
    {
        int power = TakeChargePower();
        if (IsRefillTarget(facing))
        {
            waterLeft = Mathf.Max(1, waterCapacity);
            WaterChanged?.Invoke(waterLeft, waterCapacity);
            GameAudio.Play("slosh");
            StartCoroutine(PlayDelayedAudio("glug", 0.25f));
            // WateringCan.DoFunction: the farmer shakes until the animation ends.
            if (TryGetComponent(out PlayerAnimationController farmer)) farmer.JitterStrength = 0.5f;
            return true;
        }
        if (waterLeft <= 0) return false;
        waterLeft = Mathf.Max(0, waterLeft - (power + 1));
        WaterChanged?.Invoke(waterLeft, waterCapacity);
        GameAudio.Play("wateringCan");
        if (!TryGetTargetCell(facing, out var cell, out _))
        {
            PlayWaterEffect(facing);
            return true;
        }
        var tiles = AreaTiles(cell, facing, power).FindAll(tile =>
            tile.x >= 0 && tile.y >= 0 && farmGround.HasTile(new Vector3Int(tile.x, -tile.y, 0)));
        for (int i = 0; i < tiles.Count; i++)
            PlayEffect(waterEffectPrefab, waterEffects,
                farmGround.GetCellCenterWorld(new Vector3Int(tiles[i].x, -tiles[i].y, 0)), 0.2f + i * 0.01f);
        // Farm.performToolAction: water on the pet's bowl fills it.
        var director = GetComponent<CutsceneDirector>();
        if (director != null)
            foreach (var tile in tiles)
                if (director.TryWaterPetBowl(tile.x, tile.y, null)) break;
        if (power > 0)
        {
            WaterArea(tiles, power);
            return true;
        }
        if (!IsFarmingAllowed()) return true;
        CropPlot targetPlot = FindPlot(facing);
        if (targetPlot == null || !targetPlot.IsTilled || targetPlot.IsWatered) return true;
        var online = GetComponent<OnlineGameState>();
        if (online == null) return true;
        int tileX = Mathf.FloorToInt(targetPlot.transform.position.x);
        int tileY = Mathf.FloorToInt(-targetPlot.transform.position.y);
        online.WaterFarmCrop(tileX, tileY, error =>
        {
            if (!string.IsNullOrEmpty(error))
            {
                NpcConversation.ShowNotice(error);
                return;
            }
            if (targetPlot == null || !targetPlot.TryWater()) return;
            if (farmGround != null)
                UpdateNeighborSprites(farmGround.WorldToCell(targetPlot.transform.position));
        });
        return true;
    }

    private System.Collections.IEnumerator PlayDelayedAudio(string cue, float delay)
    {
        yield return new WaitForSeconds(delay);
        GameAudio.Play(cue);
    }

    public bool CanUseWateringCan(Vector2 facing) => waterLeft > 0 || IsRefillTarget(facing);

    internal bool IsRefillTarget(Vector2 facing)
    {
        if (!TryGetTargetCell(facing, out var cell, out var center)) return false;
        // Building.CanRefillWateringCan: a finished Well on the farm.
        if (LocationManager.Instance?.CurrentLocation?.LocationName == "Farm" &&
            (FarmMillJunimoView.IsWellTile(cell.x, -cell.y) || FishPondView.IsPondTile(cell.x, -cell.y))) return true;
        if (FarmhouseKitchen.IsSink(cell.x, -cell.y)) return true;
        if (waterDetector == null) waterDetector = (TryGetComponent<WaterDetector>(out var found) ? found : gameObject.AddComponent<WaterDetector>());
        return waterDetector.IsWater(center);
    }

    public void PlayWaterEffect(Vector2 facing)
    {
        Vector3 destination = TryGetTargetCell(facing, out _, out var center)
            ? center : StandingPosition + (Vector3)(facing.normalized * 0.8f);
        PlayEffect(waterEffectPrefab, waterEffects, destination);
    }

    private void PlayEffect(FarmingVfx prefab, System.Collections.Generic.Queue<FarmingVfx> pool, Vector3 position,
        float delay = 0.2f)
    {
        if (prefab == null || wateringAtlas == null) return;
        FarmingVfx effect = pool.Count > 0 ? pool.Dequeue() : Instantiate(prefab);
        effect.transform.position = position;
        effect.gameObject.SetActive(true);
        effect.Play(wateringAtlas, () =>
        {
            effect.gameObject.SetActive(false);
            pool.Enqueue(effect);
        }, delay);
    }

    public bool TryHitResource(Vector2 facing, ItemUseContext context)
    {
        // FishPond.performToolAction: an axe or pickaxe knocks a pond's sign off.
        if (context.Item != null && context.Item.kind is PlayerItemKind.Axe or PlayerItemKind.Pickaxe &&
            TryGetTargetCell(facing, out var pondCell, out _) && FishPondView.TryHitSign(pondCell.x, -pondCell.y))
            return true;
        var resource = FindResource(facing, context);
        if (resource != null)
        {
            return resource.Hit(context);
        }
        // HoeDirt.performToolAction: a heavy hitter (axe, pickaxe) destroys the crop on the soil.
        if (context.Item != null && context.Item.kind is PlayerItemKind.Axe or PlayerItemKind.Pickaxe &&
            TryDestroyCrop(facing)) return true;
        // RockCrab.hitWithTool: a pickaxe knocks pieces off a crab's shell.
        if (context.Item != null && context.Item.kind == PlayerItemKind.Pickaxe)
        {
            Vector2 dir = facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down;
            Vector2 at = pointerTarget ?? (Vector2)StandingPosition + dir;
            foreach (var hit in Physics2D.OverlapCircleAll(at, 0.6f))
            {
                var monster = hit.GetComponentInParent<MineMonsterInstance>();
                if (monster != null && monster.HitShellWithPickaxe(StandingPosition)) return true;
            }
        }
        // A pickaxe that hits nothing: PickaxeTool plays "woodyHit" itself (once).
        return false;
    }

    // Farthest a swing reaches from the standing point (MeleeWeapon.getAreaOfEffect), in tiles.
    private const float SwingReach = 4f;

    /// <summary>The map tiles this swing of the selected blade reaches (ToolArea.MeleeSwingTiles).</summary>
    private System.Collections.Generic.HashSet<Vector2Int> SwingTiles(Vector2 facing)
    {
        bool dagger = GetComponent<PlayerInventory>()?.SelectedItem?.itemData is MeleeWeaponData { weaponType: MeleeWeaponType.Dagger };
        return ToolArea.MeleeSwingTiles(StandingPosition, ToolArea.FacingDirection(facing), dagger);
    }

    private static bool InSwing(System.Collections.Generic.HashSet<Vector2Int> tiles, Vector3 position) =>
        tiles.Contains(NpcPathfinder.WorldToTile(position));

    /// <summary>MeleeWeapon.DoDamage: terrain features and objects on the swing's tiles take the hit.</summary>
    public bool HitResourcesInArc(Vector2 facing, ItemUseContext context)
    {
        var tiles = SwingTiles(facing);
        bool hitAny = false;
        var visited = new System.Collections.Generic.HashSet<WorldResource>();
        foreach (var collider in Physics2D.OverlapCircleAll(StandingPosition, SwingReach))
        {
            var resource = collider.GetComponentInParent<WorldResource>();
            if (resource == null || resource.IsBroken || !visited.Add(resource)) continue;
            if (!InSwing(tiles, resource.transform.position)) continue;
            hitAny |= resource.Hit(context);
        }
        return hitAny;
    }

    /// <summary>
    /// HoeDirt.performToolAction for a blade: every withered crop in the swing's reach is cut down
    /// (destroyCrop), leaving plain ground that must be hoed again. Returns whether one was cut.
    /// </summary>
    public bool ClearDeadCropsInArc(Vector2 facing)
    {
        // Only `MeleeWeapon when isScythe()` reaches the crop branch; swords pass over the field.
        if (!IsFarmingAllowed() || !(GetComponent<PlayerInventory>()?.SelectedItem?.itemData is MeleeWeaponData blade &&
                                     blade.IsScythe())) return false;
        var online = GetComponent<OnlineGameState>();
        if (online == null) return false;
        var tiles = SwingTiles(facing);
        var mask = plotLayer.value == 0 ? Physics2D.DefaultRaycastLayers : plotLayer.value;
        var cut = new System.Collections.Generic.Queue<CropPlot>();
        foreach (var collider in Physics2D.OverlapCircleAll(StandingPosition, SwingReach, mask))
        {
            var plot = collider.GetComponentInParent<CropPlot>();
            if (plot == null || !plot.IsDead || pendingHarvests.Contains(plot)) continue;
            if (!InSwing(tiles, plot.transform.position)) continue;
            pendingHarvests.Add(plot);
            cut.Enqueue(plot);
        }
        if (cut.Count == 0) return false;
        GameAudio.Play("cut");
        // One swing can reach several tiles; the server takes them one after another.
        ClearNextDeadCrop(online, cut);
        return true;
    }

    private void ClearNextDeadCrop(OnlineGameState online, System.Collections.Generic.Queue<CropPlot> cut)
    {
        if (cut.Count == 0) return;
        var plot = cut.Dequeue();
        if (plot == null) { ClearNextDeadCrop(online, cut); return; }
        int tileX = Mathf.FloorToInt(plot.transform.position.x);
        int tileY = Mathf.FloorToInt(-plot.transform.position.y);
        online.ClearDeadCrop(tileX, tileY, error =>
        {
            pendingHarvests.Remove(plot);
            if (plot != null && string.IsNullOrEmpty(error)) plot.ClearPlantedCrop(showDestroy: true);
            ClearNextDeadCrop(online, cut);
        });
    }

    public WorldResource FindResource(Vector2 facing)
        => FindResource(facing, null);

    private WorldResource FindResource(Vector2 facing, ItemUseContext? context)
    {
        if (pointerTarget.HasValue &&
            ((Vector2)StandingPosition - pointerTarget.Value).sqrMagnitude <= interactionRadius * interactionRadius * 2f)
        {
            foreach (var hit in Physics2D.OverlapPointAll(pointerTarget.Value))
            {
                var pointed = hit.GetComponentInParent<WorldResource>();
                if (pointed != null && !pointed.IsBroken && (!context.HasValue ||
                    pointed.CanHarvest(context.Value.Item?.itemData, context.Value.Item?.kind ?? PlayerItemKind.Material)))
                    return pointed;
            }
        }
        Vector2 dir = facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down;
        Vector2 center = (Vector2)StandingPosition + dir * (interactionRadius * 0.5f);
        var hits = Physics2D.OverlapCircleAll(center, interactionRadius);
        WorldResource nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (var hit in hits)
        {
            var res = hit.GetComponentInParent<WorldResource>();
            if (res == null || res.IsBroken) continue;
            if (context.HasValue)
            {
                InventorySlot slot = context.Value.Item;
                PlayerItemKind kind = slot != null ? slot.kind : PlayerItemKind.Material;
                if (!res.CanHarvest(slot?.itemData, kind)) continue;
            }
            Vector2 target = hit.ClosestPoint(center);
            if (Vector2.Dot((Vector2)hit.bounds.center - (Vector2)StandingPosition, dir) < -0.1f) continue;
            float distance = (target - center).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = res;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private CropPlot FindPlot(Vector2 facing)
    {
        if (TryGetTargetCell(facing, out var cell, out _))
        {
            if (plots.TryGetValue(cell, out var existing) && existing != null) return existing;
            var cellCenter = farmGround.GetCellCenterWorld(cell);
            var cellHits = Physics2D.OverlapPointAll(cellCenter, plotLayer.value == 0 ? Physics2D.DefaultRaycastLayers : plotLayer.value);
            foreach (var hit in cellHits)
            {
                var found = hit.GetComponentInParent<CropPlot>();
                if (found != null) { plots[cell] = found; return found; }
            }
            return null;
        }
        if (pointerTarget.HasValue || farmGround != null) return null;
        if (selectedCrop != null && IsInRange(selectedCrop.transform.position)) return selectedCrop;

        var center = (Vector2)transform.position + facing.normalized * (interactionRadius * 0.5f);
        var mask = plotLayer.value == 0 ? Physics2D.DefaultRaycastLayers : plotLayer.value;
        var hits = Physics2D.OverlapCircleAll(center, interactionRadius, mask);
        CropPlot nearest = null;
        var nearestDistance = float.MaxValue;
        foreach (var hit in hits)
        {
            var plot = hit.GetComponent<CropPlot>();
            if (plot == null) continue;
            var distance = ((Vector2)plot.transform.position - (Vector2)transform.position).sqrMagnitude;
            if (distance >= nearestDistance) continue;
            nearest = plot;
            nearestDistance = distance;
        }
        return nearest;
    }

    private CropPlot SpawnPlot(Vector3Int cell)
    {
        var go = new GameObject($"CropPlot_{cell.x}_{cell.y}");
        go.transform.SetParent(activeMap.transform, false);
        go.transform.position = farmGround.GetCellCenterWorld(cell);
        var collider = go.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = (Vector2)farmGround.layoutGrid.cellSize * 0.9f;
        var plot = go.AddComponent<CropPlot>();
        plot.InitializeVisuals(farmGround.layoutGrid.cellSize, hoeDirtAtlas);
        return plot;
    }

    private void UpdateNeighborSprites(Vector3Int cell)
    {
        var offsets = new[] { Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left, Vector3Int.zero };
        foreach (var offset in offsets)
        {
            var position = cell + offset;
            if (!plots.TryGetValue(position, out var plot) || plot == null) continue;
            int mask = 0;
            int waterMask = 0;
            if (plots.ContainsKey(position + Vector3Int.up)) mask |= 1;
            if (plots.ContainsKey(position + Vector3Int.right)) mask |= 2;
            if (plots.ContainsKey(position + Vector3Int.down)) mask |= 4;
            if (plots.ContainsKey(position + Vector3Int.left)) mask |= 8;
            if (plots.TryGetValue(position + Vector3Int.up, out var north) && north != null && north.IsWatered) waterMask |= 1;
            if (plots.TryGetValue(position + Vector3Int.right, out var east) && east != null && east.IsWatered) waterMask |= 2;
            if (plots.TryGetValue(position + Vector3Int.down, out var south) && south != null && south.IsWatered) waterMask |= 4;
            if (plots.TryGetValue(position + Vector3Int.left, out var west) && west != null && west.IsWatered) waterMask |= 8;
            plot.SetNeighbors(mask, waterMask);
        }
    }

    private bool TryGetTargetCell(Vector2 facing, out Vector3Int cell, out Vector3 center)
    {
        GameLocation location = LocationManager.Instance?.CurrentLocation;
        if (location != activeMap)
        {
            activeMap = location;
            plots.Clear();
            farmGround = location == null ? null : location.transform.Find("Back")?.GetComponent<Tilemap>();
            farmBuildings = location == null ? null : location.transform.Find("Buildings")?.GetComponent<Tilemap>();
        }
        cell = default;
        center = default;
        if (farmGround == null) return false;
        Vector2 direction = facing.sqrMagnitude > 0.001f ? facing.normalized : Vector2.down;
        Vector3 target = StandingPosition + (Vector3)(direction * farmGround.layoutGrid.cellSize.x);
        if (pointerTarget.HasValue)
        {
            if (!IsInAdjacentCell(pointerTarget.Value)) return false;
            target = pointerTarget.Value;
        }
        cell = farmGround.WorldToCell(target);
        center = farmGround.GetCellCenterWorld(cell);
        return IsInAdjacentCell(center);
    }

    private bool IsInAdjacentCell(Vector2 position)
    {
        if (farmGround == null) return false;
        var from = farmGround.WorldToCell(StandingPosition);
        var to = farmGround.WorldToCell(position);
        return Mathf.Abs(from.x - to.x) <= 1 && Mathf.Abs(from.y - to.y) <= 1;
    }

    private bool IsInRange(Vector3 target) => ((Vector2)(target - transform.position)).sqrMagnitude <= interactionRadius * interactionRadius;
}
