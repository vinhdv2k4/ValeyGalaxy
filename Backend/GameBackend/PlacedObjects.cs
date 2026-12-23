using System.Text.Json;

/// <summary>
/// An object placed in the world: machines, producers, sprinklers, torches, fences, gates and
/// floors. Machines and producers hold their output until it is collected.
/// </summary>
public sealed record PlacedObject(Guid Id, string ItemId, string Location, int X, int Y,
    string? Output = null, long ReadyAt = 0, int OutputCount = 1, string? Variant = null, bool Open = false);

public sealed record PlaceObjectRequest(Guid RequestId, string? ItemId, string? Location, int X, int Y,
    string? Variant = null, int Minute = 600);
public sealed record ObjectActionRequest(Guid RequestId, string? ObjectId, string? ItemId, int Minute,
    string? Location = null, int X = 0, int Y = 0);

public static partial class GameStateEndpoints
{
    internal sealed record PreserveDefinition(string Name, double Multiplier, int Add);
    internal sealed record SprinklerDefinition(string Id, string Range);
    internal sealed record FenceDefinition(string Id, string Texture, bool Gate);
    internal sealed record FloorDefinition(string Id, int Floor);
    internal sealed record FertilizerTable(Dictionary<string, int> Quality, Dictionary<string, double> Retain,
        Dictionary<string, double> Speed);
    internal sealed record ArtisanCatalog(Dictionary<string, PreserveDefinition> Preserves,
        SprinklerDefinition[] Sprinklers, FenceDefinition[] Fences, FloorDefinition[] Floors, FertilizerTable Fertilizers, Dictionary<string, int> Bombs,
        JsonElement[] Lights);

    internal static readonly Lazy<ArtisanCatalog> Artisan = new(() =>
        JsonSerializer.Deserialize<ArtisanCatalog>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "ContentData", "Artisan.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException("Artisan data is missing."));

    private const int MaxPlacedObjects = 600;
    private const string StaircaseId = "big_craftable_71";
    private static readonly HashSet<string> LightObjects = new(StringComparer.Ordinal) { "object_93" };

    private static long GameMinute(StateDocument doc, int minute) => (long)doc.GameDay * 1440 + minute;

    /// <summary>The clock runs from 6:00 to 26:00.</summary>
    private static bool ValidMinute(int minute) => minute is >= MachineRules.DayStart and <= MachineRules.DayEnd;

    private static bool PlaceableLocation(StateDocument doc, string location) =>
        location is "Farm" or "FarmHouse" or GreenhouseSoil.Location or CaveLocation || LandAt(doc, LandSlots.SlotOf(location)) != null ||
        location == "Cellar" && HouseLevel(doc, doc.GameDay) >= 3 ||
        doc.Progress.RanchHomes.Any(home => HasRoom(home.Kind) && home.LevelOn(doc.GameDay) >= 1 &&
            RanchRoomName(home, doc.GameDay) == location);

    private static bool IsFloor(string itemId) => Artisan.Value.Floors.Any(floor => floor.Id == itemId);

    /// <summary>Items that can be put down: numeric big craftables and a few objects.</summary>
    private static bool IsPlaceable(string itemId)
    {
        if (itemId is "big_craftable_130" or StaircaseId) return false;
        if (itemId.StartsWith("big_craftable_", StringComparison.Ordinal))
            return int.TryParse(itemId.AsSpan("big_craftable_".Length), out _);
        var data = Artisan.Value;
        return IsFloor(itemId) || LightObjects.Contains(itemId) || itemId == CookoutKitId ||
               data.Sprinklers.Any(item => item.Id == itemId) || data.Fences.Any(item => item.Id == itemId);
    }

    private static void MapPlacedObjects(WebApplication app)
    {
        var clock = MachineClock.From(app);
        app.MapPost("/api/game/objects/place", async (HttpRequest request, PlaceObjectRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
                PlaceObject(doc, input with { Minute = ClockMinute(clock, doc, input.Minute, db) }, db, catalog)));
        app.MapPost("/api/game/objects/pickup", async (HttpRequest request, ObjectActionRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
                PickUpObject(doc, input with { Minute = ClockMinute(clock, doc, input.Minute, db) }, catalog)));
        app.MapPost("/api/game/objects/load", async (HttpRequest request, ObjectActionRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
                LoadMachine(doc, input with { Minute = ClockMinute(clock, doc, input.Minute, db) }, catalog)));
        app.MapPost("/api/game/objects/collect", async (HttpRequest request, ObjectActionRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
                CollectMachine(doc, input with { Minute = ClockMinute(clock, doc, input.Minute, db) }, catalog, db)));
        app.MapPost("/api/game/objects/toggle", async (HttpRequest request, ObjectActionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ToggleGate(doc, input)));
        app.MapPost("/api/game/objects/bomb", async (HttpRequest request, ObjectActionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ThrowBomb(doc, input)));
        app.MapPost("/api/game/objects/staircase", async (HttpRequest request, ObjectActionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => UseStaircase(doc, input)));
    }

    private static PlacedObject? FindPlaced(StateDocument doc, string? id) =>
        Guid.TryParse(id, out Guid guid) ? doc.Progress.PlacedObjects.FirstOrDefault(item => item.Id == guid) : null;

    // Presence is checked against the tile centre (farm API rows sit one above the map row).
    private static bool NearObject(StateDocument doc, string location, int x, int y) =>
        WorldSessionEndpoints.IsPlayerNear(doc.UserId, location, x, y - 1, 3f);

    private static string? PlaceObject(StateDocument doc, PlaceObjectRequest input, GameDb db, IItemCatalog catalog)
    {
        string itemId = input.ItemId ?? "";
        string location = input.Location ?? "";
        if (!IsPlaceable(itemId) || !catalog.TryGet(itemId, out _)) return "Vật phẩm này không đặt xuống được.";
        if (!PlaceableLocation(doc, location)) return "Không thể đặt đồ ở đây.";
        if (input.X is < 0 or > 200 || input.Y is < 0 or > 200) return "Ô không hợp lệ.";
        if (!NearObject(doc, location, input.X, input.Y)) return "Hãy lại gần chỗ muốn đặt.";
        if (doc.Progress.PlacedObjects.Count >= MaxPlacedObjects) return "Bạn đã đặt quá nhiều đồ.";
        int x = input.X, y = input.Y;
        bool floor = IsFloor(itemId);
        int machine = MachineIndex(itemId);
        bool tapper = machine is MachineRules.Tapper or MachineRules.HeavyTapper;
        var here = doc.Progress.PlacedObjects.Where(item => item.Location == location && item.X == x && item.Y == y).ToList();
        // Objects may stand on a floor; a floor cannot go under an object.
        if (floor || itemId == CookoutKitId ? here.Count > 0 : here.Any(item => !IsFloor(item.ItemId)))
            return "Ô này đã có đồ vật.";
        if (doc.Chests.Any(chest => chest.Location == location && chest.TileX == x && chest.TileY + 1 == y))
            return "Ô này đã có đồ vật.";
        if (doc.Progress.FruitTrees.Any(tree => tree.Location == location && tree.X == x && tree.Y == y) ||
            location == CaveLocation && CaveTileTaken(doc.Progress.Milestones, x, y))
            return "Ô này đã có đồ vật.";
        // isTileOccupiedForPlacement: an artifact spot is an object too.
        if (doc.Progress.ArtifactSpots.Contains(new ArtifactSpot(location, x, y))) return "Không thể đặt đồ ở đây.";
        if (CoopEquipmentPlaceError(doc, itemId, location) is string coopPlaceError) return coopPlaceError;
        if (MiniFridgePlaceError(doc, itemId, location) is string fridgePlaceError) return fridgePlaceError;
        if (tapper)
        {
            if (location != "Farm" || input.Variant is not ("oak" or "maple" or "pine"))
                return "Hãy đặt máy chiết nhựa lên một cây trưởng thành.";
            if (doc.Progress.NaturalResources.TryGetValue($"Farm:{x}:{y - 1}", out var tree) &&
                (tree.Kind != "tree" || tree.Stump || doc.GameDay < tree.RegrowDay))
                return "Cây này đã bị chặt.";
        }
        else if (location == "Farm")
        {
            if (InBuiltRanchPlot(doc, x, y - 1) ||
                FarmLandmarks.Any(mark => Covers(mark.X, mark.Y, mark.W, mark.H, x, y)) ||
                doc.Progress.FarmSoil.Values.Any(tile => tile.TileX == x && tile.TileY + 1 == y) ||
                doc.Progress.FarmDebris.Any(debris => debris.X == x && debris.Y == y) ||
                db.FarmCropStates.Any(crop => crop.UserId == doc.UserId && crop.TileX == x && crop.TileY + 1 == y))
                return "Không thể đặt đồ ở đây.";
        }
        else if (location == GreenhouseSoil.Location || LandSlots.IsLand(location))
        {
            // The beds' and the land areas' soil and crops are stored beside the farm's.
            var (soilX, soilY) = StoredCropTile(location, x, y);
            if (location != GreenhouseSoil.Location &&
                    (LandGround(doc, soilX, soilY + 1) is not (LandCatalog.Soil or LandCatalog.Floor) || InBuiltRanchPlot(doc, soilX, soilY)) ||
                doc.Progress.FarmSoil.Values.Any(tile => tile.TileX == soilX && tile.TileY == soilY) ||
                db.FarmCropStates.Any(crop => crop.UserId == doc.UserId && crop.TileX == soilX && crop.TileY == soilY))
                return "Không thể đặt đồ ở đây.";
        }
        if (!TakeItems(doc.Inventory, itemId, 1)) return "Bạn không còn vật phẩm này.";
        // Object.placementAction case 926: the Cookout Kit becomes a fire (278).
        var placed = new PlacedObject(Guid.NewGuid(), itemId == CookoutKitId ? CookoutFireId : itemId, location, x, y,
            Variant: tapper ? input.Variant : null);
        placed = StartProducing(placed, doc.GameDay, Random.Shared);
        doc.Progress.PlacedObjects.Add(placed);
        PlaceScarecrowCount(doc, placed);
        return null;
    }

    private static string? ToggleGate(StateDocument doc, ObjectActionRequest input)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        // Torch.checkForAction: the campfire and the braziers (143-151) are lit and put out the same way.
        bool brazier = placed != null && MachineIndex(placed.ItemId) is >= 143 and <= 151;
        if (placed == null || !brazier && !Artisan.Value.Fences.Any(fence => fence.Id == placed.ItemId && fence.Gate))
            return "Không tìm thấy cổng.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần cổng.";
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        doc.Progress.PlacedObjects[index] = placed with { Open = !placed.Open };
        return null;
    }

    private static string? ThrowBomb(StateDocument doc, ObjectActionRequest input)
    {
        string bomb = input.ItemId ?? "";
        if (!Artisan.Value.Bombs.ContainsKey(bomb)) return "Đây không phải bom.";
        if (string.IsNullOrWhiteSpace(input.Location) || input.Location.Length > 64) return "Vị trí không hợp lệ.";
        if (!NearObject(doc, input.Location, input.X, input.Y)) return "Hãy lại gần chỗ đặt bom.";
        if (!TakeItems(doc.Inventory, bomb, 1)) return "Bạn không còn bom.";
        ExplodeFruitTrees(doc, input.Location, input.X, input.Y, Artisan.Value.Bombs[bomb]);
        ExplodePlacedObjects(doc, input.Location, input.X, input.Y, Artisan.Value.Bombs[bomb]);
        return null;
    }

    private static string? UseStaircase(StateDocument doc, ObjectActionRequest input)
    {
        // MineShaft.shouldCreateLadderOnThisLevel: anywhere but at the mine's bottom and in the quarry's cave.
        if (!int.TryParse(input.Location, out int floor) || floor is not (>= 1 and < 120) && !IsSkullCavernFloor(floor))
            return "Chỉ dùng cầu thang trong hầm mỏ.";
        if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, input.Location!)) return "Hãy vào hầm mỏ.";
        if (!TakeItems(doc.Inventory, StaircaseId, 1)) return "Bạn không còn cầu thang.";
        return null;
    }

    // ── Sprinklers ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tiles watered each morning by the sprinklers of the farm, the Greenhouse and the land areas (Object.DayUpdate),
    /// as stored tiles.
    /// </summary>
    private static HashSet<(int X, int Y)> SprinklerTiles(StateDocument doc)
    {
        var tiles = new HashSet<(int X, int Y)>();
        foreach (var placed in doc.Progress.PlacedObjects)
        {
            if (!FruitTreeMap(placed.Location)) continue;
            var center = StoredTile(placed.Location, placed.X, placed.Y);
            var sprinkler = Artisan.Value.Sprinklers.FirstOrDefault(item => item.Id == placed.ItemId);
            if (sprinkler == null) continue;
            int reach = sprinkler.Range switch { "square1" => 1, "square2" => 2, _ => 1 };
            for (int dx = -reach; dx <= reach; dx++)
            for (int dy = -reach; dy <= reach; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                if (sprinkler.Range == "plus" && dx != 0 && dy != 0) continue;
                tiles.Add((center.X + dx, center.Y + dy));
            }
        }
        return tiles;
    }
}
