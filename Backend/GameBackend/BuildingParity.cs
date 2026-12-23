/// <summary>
/// What Robin's carpenter menu and the farm (BuildableGameLocation) check when a building is placed,
/// moved or demolished, and how long construction takes (Building.dayUpdate).
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string ShedKind = "Shed", ShippingBinKind = "ShippingBin";

    /// <summary>
    /// Building.dayUpdate: daysOfConstructionLeft and daysUntilUpgrade count down on every new day that is
    /// not a festival day, so the building is ready on the morning the count reaches 0.
    /// </summary>
    internal static int ConstructionReadyDay(int orderDay, int days)
    {
        int day = orderDay;
        for (int left = days; left > 0 && day < int.MaxValue;)
        {
            day++;
            if (!IsFestival(day)) left--;
        }
        return day;
    }

    /// <summary>Kinds that have an interior the farmer walks into (Coop, Barn and Shed, by level).</summary>
    private static bool HasRoom(string kind) => kind is "Coop" or "Barn" or ShedKind;

    /// <summary>Barn.upgrade: the Big Barn moves the animal door one tile right (kept by the Deluxe Barn).</summary>
    private static int AnimalDoorTileX(RanchBuilding home, int day) =>
        home.X + FootprintOf(home.Kind).AnimalDoorX + (home.Kind == "Barn" && home.LevelOn(day) >= 2 ? 1 : 0);

    /// <summary>Robin is building or upgrading something (GameLocation.carpenters: isThereABuildingUnderConstruction).</summary>
    private static bool RobinBusy(StateDocument doc) =>
        RanchConstructionPending(doc) || doc.Progress.HouseUpgradeDay > doc.GameDay;

    /// <summary>
    /// The map part of BuildableGameLocation.isBuildable (Back tile without Passable, no Buildings tile,
    /// no NoFurniture, Buildable or Diggable). Map rows.
    /// </summary>
    private static bool MapBuildable(StateDocument doc, (int X, int Y) tile)
    {
        if (LandSlots.SlotAt(tile.X, tile.Y) > 0)
            return LandGround(doc, tile.X, tile.Y) is LandCatalog.Soil or LandCatalog.Floor;
        var build = FarmDebrisTiles.Value.Build;
        return build.Count == 0 || build.Contains(tile);
    }

    private static bool MapMarkerCleared(StateDocument doc, (int X, int Y) tile, bool tree)
    {
        // Natural resource rows sit one above the map row.
        if (!doc.Progress.NaturalResources.TryGetValue($"Farm:{tile.X}:{tile.Y - 1}", out var change)) return false;
        return tree ? change.Kind == "tree" && !change.Stump && doc.GameDay < change.SaplingDay
            : doc.GameDay < change.RegrowDay;
    }

    /// <summary>
    /// GameLocation.isTileOccupiedForPlacement plus isTilePassable's terrain part on the farm (map rows):
    /// objects (floors are passable), fruit trees, crops, chests, the map's and the month's debris (a tree
    /// seed and grass are passable), resource clumps, meteorites, giant crops and bushes.
    /// </summary>
    private static string? TileOccupiedForBuilding(StateDocument doc, HashSet<(int X, int Y)> crops, (int X, int Y) tile)
    {
        const string items = "Hãy dọn cây trồng, đồ vật và rương ở chỗ này trước.";
        const string debris = "Hãy dọn cỏ dại, đá, cành cây và cây ở chỗ này trước.";
        // Objects, chests and trees are kept by the map's own tiles; crops, buildings and debris by the stored tile.
        var (location, x, y) = PlaceOf(tile.X, tile.Y);
        var progress = doc.Progress;
        if (crops.Contains(tile) ||
            doc.Chests.Any(chest => chest.Location == location && chest.TileX == x && chest.TileY + 1 == y) ||
            progress.PlacedObjects.Any(placed => placed.Location == location && placed.X == x && placed.Y == y && !IsFloor(placed.ItemId)) ||
            progress.FruitTrees.Any(tree => tree.Location == location && tree.X == x && tree.Y == y))
            return items;
        // The rest is only ever found on the starter farm.
        if (location != "Farm") return null;
        if (Pests(doc).GiantCrops.Any(giant => x >= giant.X && x < giant.X + 3 && y - 1 >= giant.Y && y - 1 < giant.Y + 3))
            return items;
        if (progress.FarmDebris.Any(entry => entry.Kind == "meteorite"
                ? x - entry.X is 0 or 1 && y - entry.Y is 0 or 1
                : entry.X == x && entry.Y == y && entry.Kind != "grass" && !(entry.Kind == "tree" && entry.Stage == 0 && !entry.Stump)))
            return debris;
        var sets = FarmDebrisTiles.Value;
        if (sets.MapBush.Contains(tile)) return "Bụi cây ở đây chắn lối, không thể xây.";
        if (sets.MapTree.Contains(tile) && !MapMarkerCleared(doc, tile, true) ||
            sets.MapSmall.Contains(tile) && !MapMarkerCleared(doc, tile, false))
            return debris;
        for (int dx = 0; dx <= 1; dx++)
        for (int dy = 0; dy <= 1; dy++)
            if (sets.MapClump.Contains((x - dx, y - dy)) && !MapMarkerCleared(doc, (x - dx, y - dy), false))
                return debris;
        return null;
    }

    /// <summary>BuildableGameLocation.isPath: a passable terrain feature (floor, grass, soil without a crop).</summary>
    private static bool PathTile(StateDocument doc, HashSet<(int X, int Y)> crops, (int X, int Y) tile)
    {
        var (x, y) = tile;
        if (TileOccupiedForBuilding(doc, crops, tile) != null) return false;
        var place = PlaceOf(x, y);
        return doc.Progress.PlacedObjects.Any(placed => placed.Location == place.Location && placed.X == place.X && placed.Y == place.Y) ||
               doc.Progress.FarmSoil.Values.Any(soil => soil.TileX == x && soil.TileY + 1 == y) ||
               doc.Progress.FarmDebris.Any(entry => entry.X == x && entry.Y == y);
    }

    /// <summary>
    /// BuildableGameLocation.buildStructure on a new building: the terrain features under it (soil, floors,
    /// grass, tree seeds) are removed. Moving a building keeps them (only the grass goes, as before).
    /// </summary>
    private static void ClearTerrainUnder(StateDocument doc, string kind, int x, int y)
    {
        var footprint = FootprintOf(kind);
        bool Under(int tileX, int tileY) => Covers(x, y, footprint.Width, footprint.Height, tileX, tileY);
        foreach (int key in doc.Progress.FarmSoil.Where(pair => Under(pair.Value.TileX, pair.Value.TileY + 1))
                     .Select(pair => pair.Key).ToList())
            doc.Progress.FarmSoil.Remove(key);
        doc.Progress.PlacedObjects.RemoveAll(placed => IsFloor(placed.ItemId) && IsFarmland(placed.Location) &&
            StoredTile(placed.Location, placed.X, placed.Y) is var floor && Under(floor.X, floor.Y));
        doc.Progress.FarmDebris.RemoveAll(entry => entry.Kind == "tree" && Under(entry.X, entry.Y));
        ClearGrassUnder(doc, kind, x, y);
    }

    /// <summary>
    /// What is still inside a building. CarpenterMenu demolishes with everything in it (only quest items
    /// are kept); here nothing may be lost, so the farmer has to empty it first.
    /// </summary>
    private static string? BuildingContentsError(StateDocument doc, RanchBuilding home)
    {
        const string stored = "Hãy lấy hết đồ trong công trình trước khi phá.";
        string suffix = "_" + home.Id;
        string id = home.Id.ToString();
        var progress = doc.Progress;
        var inside = progress.PlacedObjects.Where(placed => placed.Location.EndsWith(suffix, StringComparison.Ordinal)).ToList();
        // The Big Coop's own incubator comes and goes with the building.
        bool BuiltIn(PlacedObject placed) => home.Kind == "Coop" && placed.ItemId == IncubatorId &&
            placed.X == CoopIncubatorX && placed.Y == CoopIncubatorY && placed.Output == null;
        if (inside.Any(placed => !BuiltIn(placed)) ||
            progress.RanchProducts.Any(product => product.Location == id) ||
            progress.FishPonds?.TryGetValue(home.Id, out var pond) == true &&
                (pond.Population > 0 || pond.Output != null || pond.Sign != null))
            return stored;
        return null;
    }

    /// <summary>Removes what belongs to a demolished building (built-in incubator, pond, troughs).</summary>
    private static void ForgetBuilding(StateDocument doc, RanchBuilding home)
    {
        string suffix = "_" + home.Id;
        doc.Progress.PlacedObjects.RemoveAll(placed => placed.Location.EndsWith(suffix, StringComparison.Ordinal));
        doc.Progress.FishPonds?.Remove(home.Id);
    }

    /// <summary>A finished Shipping Bin building the farmer stands by (ShippingBin.doAction).</summary>
    private static bool AtBuiltShippingBin(StateDocument doc) =>
        doc.Progress.RanchHomes.Any(home => home.Kind == ShippingBinKind && home.LevelOn(doc.GameDay) >= 1 &&
            WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, "Farm", home.X + 1f, -home.Y - 0.5f, 4.5f));
}
