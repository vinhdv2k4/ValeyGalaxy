using System.Collections.Concurrent;

public sealed record MillLoadRequest(Guid RequestId, string? BuildingId, int Slot, string? ItemId);
public sealed record FarmBuildingRequest(Guid RequestId, string? BuildingId);
/// <summary>A Junimo trip; with a tile (farm API row) the Junimo standing there harvests that crop.</summary>
public sealed record JunimoHarvestRequest(Guid RequestId, string? BuildingId, int? TileX = null, int? TileY = null);

/// <summary>
/// The Mill (Buildings/Mill.cs), the Well (Building.CanRefillWateringCan) and the Junimo Hut
/// (Buildings/JunimoHut.cs, Characters/JunimoHarvester.cs). They are farm buildings like the coops
/// (RanchHomes, kinds "Mill", "Well" and "JunimoHut"); the Mill's output box and the hut's chest are
/// chests whose id is the building's id, so the chest menu endpoints work on them.
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string MillKind = "Mill", WellKind = "Well", JunimoHutKind = "JunimoHut";
    private const int MillSlots = 36;
    /// <summary>JunimoHut.cropHarvestRadius.</summary>
    private const int JunimoRadius = 8;
    /// <summary>JunimoHut: at most three Junimos are out at once, each carrying one crop at a time.</summary>
    private const int JunimosPerHut = 3;
    /// <summary>A Junimo takes about two seconds at each crop: at most three harvests per hut every two seconds.</summary>
    private static readonly TimeSpan JunimoTrip = TimeSpan.FromSeconds(2);
    private static readonly ConcurrentDictionary<Guid, (DateTime Start, int Trips)> JunimoTrips = new();

    /// <summary>Mill.doAction: what the Mill takes. Mill.dayUpdate: what it gives back, and how many per item.</summary>
    private static readonly Dictionary<string, (string Output, int Per)> MillRecipes = new(StringComparer.Ordinal)
    {
        ["object_262"] = ("object_246", 1), // Wheat -> Wheat Flour
        ["object_271"] = ("object_423", 1), // Unmilled Rice -> Rice
        ["object_284"] = ("object_245", 3), // Beet -> 3 Sugar
    };

    internal static bool IsBuildingChestLocation(string? location) =>
        location is MillKind or JunimoHutKind or AutoGrabberLocation or MiniFridgeLocation;

    private static void MapMillJunimo(WebApplication app)
    {
        app.MapPost("/api/game/mill/load", async (HttpRequest request, MillLoadRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => LoadMill(doc, input)));
        app.MapPost("/api/game/buildings/chest", async (HttpRequest request, FarmBuildingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => OpenBuildingChest(doc, input)));
        app.MapPost("/api/game/junimo/harvest", async (HttpRequest request, JunimoHarvestRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => JunimoHarvest(doc, db, input, catalog)));
        app.MapPost("/api/game/junimo/toggle", async (HttpRequest request, FarmBuildingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ToggleJunimoHarvest(doc, input)));
    }

    /// <summary>
    /// ItemGrabMenu special button 1 (specialButton_junimotoggle) in the hut's chest menu flips
    /// JunimoHut.noHarvest: the Junimos still come out, but only wander around the hut.
    /// </summary>
    private static string? ToggleJunimoHarvest(StateDocument doc, FarmBuildingRequest input)
    {
        var hut = FinishedBuilding(doc, input.BuildingId, JunimoHutKind);
        if (hut == null) return "Không tìm thấy lều Junimo.";
        if (!NearBuilding(doc, hut)) return "Hãy đến gần công trình.";
        int index = doc.Progress.RanchHomes.IndexOf(hut);
        doc.Progress.RanchHomes[index] = hut with { NoHarvest = !hut.NoHarvest };
        return null;
    }

    private static bool NearBuilding(StateDocument doc, RanchBuilding building)
    {
        var footprint = FootprintOf(building.Kind);
        // Standing next to the building (the box and the hut's door are on its bottom row).
        return WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, "Farm", building.X + footprint.Width / 2f,
            0.5f - (building.Y + footprint.Height - 1), footprint.Width / 2f + 2f);
    }

    private static RanchBuilding? FinishedBuilding(StateDocument doc, string? id, string kind) =>
        Guid.TryParse(id, out Guid guid)
            ? doc.Progress.RanchHomes.FirstOrDefault(home => home.Id == guid && home.Kind == kind && home.LevelOn(doc.GameDay) >= 1)
            : null;

    private static ChestEntry BuildingChest(StateDocument doc, RanchBuilding building)
    {
        var chest = doc.Chests.Find(entry => entry.Id == building.Id);
        if (chest != null) return chest;
        chest = new ChestEntry
        {
            Id = building.Id, Name = building.Kind == MillKind ? "Cối xay" : "Lều Junimo",
            Location = building.Kind, TileX = building.X, TileY = building.Y
        };
        doc.Chests.Add(chest);
        return chest;
    }

    /// <summary>Mill.doAction: the held Wheat, Beet or Unmilled Rice goes into the Mill's hopper (36 slots).</summary>
    private static string? LoadMill(StateDocument doc, MillLoadRequest input)
    {
        var mill = FinishedBuilding(doc, input.BuildingId, MillKind);
        if (mill == null) return "Không tìm thấy cối xay.";
        // Mill.doAction: the hopper is map tile (X+1, Y+1).
        if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, "Farm", mill.X + 1.5f, 0.5f - (mill.Y + 1), 2.5f))
            return "Hãy đến gần cối xay.";
        var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
        if (stack == null || stack.Amount < 1 || stack.ItemId != input.ItemId) return "Vật phẩm không còn trong túi.";
        string baseId = RecipeIngredients.BaseId(stack.ItemId);
        // Strings\Buildings:CantMill
        if (!MillRecipes.ContainsKey(baseId)) return "Chỉ xay được lúa mì, củ cải đường và lúa chưa xay.";
        var hoppers = doc.Progress.MillHoppers ??= new();
        if (!hoppers.TryGetValue(mill.Id, out var hopper)) hoppers[mill.Id] = hopper = new();
        // The flour keeps no quality: the hopper holds the plain item.
        int moved = PutInto(hopper, MillSlots, baseId, stack.Amount, 999);
        if (moved == 0) return "Cối xay đã đầy."; // Strings\Buildings:MillFull
        stack.Amount -= moved;
        if (stack.Amount == 0) doc.Inventory.Remove(stack);
        return null;
    }

    /// <summary>Mill output box (Utility.CollectSingleItemOrShowChestMenu) and JunimoHut.doAction: the chest menu.</summary>
    private static string? OpenBuildingChest(StateDocument doc, FarmBuildingRequest input)
    {
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy công trình.";
        var building = doc.Progress.RanchHomes.FirstOrDefault(home => home.Id == id);
        if (building == null || !IsBuildingChestLocation(building.Kind) || building.LevelOn(doc.GameDay) < 1)
            return "Không tìm thấy công trình.";
        if (!NearBuilding(doc, building)) return "Hãy đến gần công trình.";
        BuildingChest(doc, building);
        return null;
    }

    /// <summary>
    /// Mill.dayUpdate: each hopper stack is milled into the output box (36 slots) if it fits; what does
    /// not fit waits in the hopper, already milled, for a later morning.
    /// </summary>
    private static void MillMorning(StateDocument doc)
    {
        var hoppers = doc.Progress.MillHoppers;
        if (hoppers == null || hoppers.Count == 0) return;
        foreach (var (id, hopper) in hoppers.ToArray())
        {
            var mill = doc.Progress.RanchHomes.FirstOrDefault(home => home.Id == id && home.Kind == MillKind);
            if (mill == null) { hoppers.Remove(id); continue; }
            var output = BuildingChest(doc, mill);
            foreach (var stack in hopper.OrderByDescending(s => s.Slot).ToArray())
            {
                (string item, int amount) = MillRecipes.TryGetValue(stack.ItemId, out var recipe)
                    ? (recipe.Output, stack.Amount * recipe.Per)
                    : (stack.ItemId, stack.Amount);
                int moved = PutInto(output.Slots, MillSlots, item, amount, 999);
                if (moved == amount) hopper.Remove(stack);
                else if (moved > 0 || item != stack.ItemId)
                {
                    stack.ItemId = item;
                    stack.Amount = amount - moved;
                }
            }
            if (hopper.Count == 0) hoppers.Remove(id);
        }
    }

    /// <summary>Items still in a Mill's hopper or a building's chest keep it from being demolished.</summary>
    private static string? FarmBuildingDemolishError(StateDocument doc, Guid id)
    {
        if (doc.Progress.MillHoppers?.TryGetValue(id, out var hopper) == true && hopper.Count > 0 ||
            doc.Chests.Any(chest => chest.Id == id && chest.Slots.Count > 0))
            return "Hãy lấy hết đồ trong công trình trước khi phá.";
        doc.Progress.MillHoppers?.Remove(id);
        doc.Chests.RemoveAll(chest => chest.Id == id);
        return null;
    }

    /// <summary>
    /// JunimoHut.updateWhenFarmNotCurrentLocation / JunimoHarvester: while the farm is visited, up to three
    /// Junimos carry ready crops within 8 tiles of the hut's door into its chest; none go out in rain or
    /// winter. A call without a tile is one trip of all three Junimos (one crop each). As in Crop.harvest with a
    /// Junimo, the farmer earns no experience and the soil stays tilled.
    /// </summary>
    private static string? JunimoHarvest(StateDocument doc, GameDb db, JunimoHarvestRequest input, IItemCatalog catalog)
    {
        var hut = FinishedBuilding(doc, input.BuildingId, JunimoHutKind);
        if (hut == null) return "Không tìm thấy lều Junimo.";
        if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, "Farm")) return "Junimo chỉ làm việc khi có người ở nông trại.";
        if (Season(doc.GameDay) == 3 || DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay)))
            return "Hôm nay các Junimo ở trong lều.";
        var now = DateTime.UtcNow;
        var window = JunimoTrips.GetValueOrDefault(hut.Id);
        if (window.Start > now || now - window.Start >= JunimoTrip) window = (now, 0);
        if (window.Trips >= JunimosPerHut) return "Các Junimo đang bận.";
        JunimoTrips[hut.Id] = (window.Start, window.Trips + 1);
        // JunimoHarvester: with noHarvest set the Junimos never harvest.
        if (hut.NoHarvest) return null;

        // JunimoHut.areThereMatureCropsWithinRadius: map tiles x in [X+1-8, X+1+8], y in [Y+1-8, Y+1+8].
        // Crops are stored by farm API row, one less than the map row.
        int doorX = hut.X + 1, doorRow = hut.Y + 1;
        var ready = db.FarmCropStates.Where(c => c.UserId == doc.UserId && !c.IsDead).AsEnumerable()
            .Where(c => OnStarterFarm(c.TileX, c.TileY) &&
                        Math.Abs(c.TileX - doorX) <= JunimoRadius && Math.Abs(c.TileY + 1 - doorRow) <= JunimoRadius &&
                        (input.TileX == null || c.TileX == input.TileX && c.TileY == input.TileY) &&
                        CropReady(doc, c))
            .OrderBy(c => Math.Abs(c.TileX - doorX) + Math.Abs(c.TileY + 1 - doorRow))
            .Take(JunimosPerHut).ToList();
        if (ready.Count == 0) return null;
        var chest = BuildingChest(doc, hut);
        foreach (var crop in ready)
        {
            if (!catalog.TryGet(crop.HarvestItemId, out var item)) continue;
            var soil = doc.Progress.FarmSoil.GetValueOrDefault(FarmTileKey(crop.TileX, crop.TileY));
            var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, crop.TileX, crop.TileY));
            // Crop.harvest for a JunimoHarvester: the same quality, count, extra crops, double
            // harvest and by-products as the farmer's, all into the hut (no experience).
            var yield = RollCropHarvest(doc, item.Id, soil?.Fertilizer, random);
            if (!catalog.TryGet(yield.First, out var harvestedItem)) harvestedItem = item;
            // JunimoHarvester.tryToAddItemToHut: a full chest keeps the crop in the field.
            if (PutInto(chest.Slots, ChestSize, harvestedItem.Id, 1, Math.Max(1, harvestedItem.MaxStack)) == 0) break;
            CountHomeGrown(doc, harvestedItem.Id, 1);
            if (yield.Extra > 0 && catalog.TryGet(yield.ExtraId, out var extraItem))
                CountHomeGrown(doc, extraItem.Id, PutInto(chest.Slots, ChestSize, extraItem.Id, yield.Extra, Math.Max(1, extraItem.MaxStack)));
            if (yield.Bonus != null) PutInto(chest.Slots, ChestSize, yield.Bonus, 1, 999);
            if (crop.RegrowDays > 0)
            {
                crop.ReadyUtc = DateTime.UtcNow.AddSeconds(crop.RegrowDays * (double)Balance.Day.SecondsPerDay);
                crop.ReadyGameDay = doc.GameDay + crop.RegrowDays;
                crop.HasHarvested = true;
                crop.RegrowDaysLeft = crop.RegrowDays;
                // Crop.harvest leaves the HoeDirt as it is: watered today stays watered tonight.
            }
            else DestroyCrop(db, doc, crop);
        }
        return null;
    }

    /// <summary>HoeDirt.readyForHarvest, as the farmer's own harvest checks it.</summary>
    private static bool CropReady(StateDocument doc, FarmCropState crop) =>
        crop.DaysToGrow > 0
            ? crop.HasHarvested ? crop.RegrowDaysLeft <= 0 : crop.GrowthDays >= crop.DaysToGrow
            : crop.ReadyGameDay > 0 ? doc.GameDay >= crop.ReadyGameDay : crop.ReadyUtc <= DateTime.UtcNow;
}
