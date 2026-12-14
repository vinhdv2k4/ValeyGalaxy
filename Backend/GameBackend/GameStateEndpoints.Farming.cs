using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>Crops and gathered resources: planting, watering, harvesting and collecting.</summary>
public static partial class GameStateEndpoints
{
    private static void MapFarming(WebApplication app)
    {
        app.MapGet("/api/game/farm/crops", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var state = await Load(db, userId.Value);
            bool raining = DailyEvents.FarmWeather.IsRain(WeatherForDay(userId.Value, state.GameDay));
            var crops = (await db.FarmCropStates.AsNoTracking()
                .Where(c => c.UserId == userId.Value).ToListAsync())
                .Select(c => new FarmCropDto(c.TileX, c.TileY, c.SeedItemId,
                    c.HarvestItemId, c.ReadyUtc, c.RegrowDays, c.ReadyGameDay,
                    c.HasHarvested, c.DaysToGrow, c.GrowthDays,
                    c.RegrowDaysLeft, !c.IsDead && (c.IsWatered || RainedOn(raining, c.TileX, c.TileY)), c.IsDead)).ToArray();
            var soil = PlayerProgress.FromJson(state.ProgressJson).FarmSoil.Values
                .Select(tile => new FarmSoilDto(tile.TileX, tile.TileY,
                    RainedOn(raining, tile.TileX, tile.TileY) || tile.WateredDay == state.GameDay, tile.Fertilizer)).ToArray();
            return Results.Ok(new FarmCropListResponse(crops, soil));
        });

        app.MapPost("/api/game/resources/collect", async (HttpRequest request,
            CollectResourceRequest input, GameDb db, IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc =>
            {
                bool inMine = int.TryParse(input.Location, out int floor) && floor > 0;
                int tileLimit = input.ItemId switch
                {
                    "wood" or "stone" => 24,
                    "fiber" or "object_92" or "hardwood" or "object_709" => 12,
                    "mixed_seeds" or "coal" or "copper_ore" or "iron_ore" or "gold_ore" => 8,
                    "acorn" or "maple_seed" or "pine_cone" => 3,
                    "object_60" or "object_62" or "object_64" or "object_66" or "object_68" or
                    "object_70" or "object_72" or "object_74" or "object_535" or "object_536" or
                    "object_537" or "object_749" when inMine => 1,
                    "object_386" or "object_848" or "object_881" or "object_909" or "object_330" or
                    "object_719" when inMine => 8,
                    "object_335" or "object_769" when inMine => 8,
                    // Data/Monsters drops (MineMonsterInstance.DropLoot): slime, bat wings, bug meat,
                    // essences, bombs, scrolls... Costly ones (bars, gems, battery) are left out.
                    _ when inMine && MonsterLoot.Contains(input.ItemId!) => 4,
                    _ => 0
                };
                if (tileLimit == 0 || input.Amount < 1 || input.Amount > tileLimit ||
                    string.IsNullOrWhiteSpace(input.Location) || input.Location.Length > 64 ||
                    !input.Location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ') ||
                    input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512 ||
                    !catalog.TryGet(input.ItemId!, out var item))
                    return GameErrors.ResourceClaimInvalid;
                if (!WorldSessionEndpoints.IsPlayerNear(userId.Value, input.Location!,
                    input.TileX, input.TileY, 6f)) return "Hãy lại gần hơn.";
                string day = doc.GameDay.ToString(System.Globalization.CultureInfo.InvariantCulture);
                // Mine floors are rebuilt on every visit, so their tiles are counted per visit.
                string claimLocation = inMine && input.Visit != 0
                    ? input.Location + "#" + input.Visit.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : input.Location!;
                int collectedToday = db.ResourceClaims.Where(c => c.UserId == userId.Value && c.Day == day)
                    .Sum(c => (int?)c.Amount) ?? 0;
                if (collectedToday + input.Amount > 1500) return GameErrors.DailyResourceLimit;
                // Mine floors are counted per visit, and the client numbers its visits: cap the
                // visits that count each day and the gems and geodes taken, so new visit numbers
                // cannot be minted for unlimited ore and gems.
                if (inMine && input.Visit != 0)
                {
                    var visitsToday = db.ResourceClaims.Where(c => c.UserId == userId.Value && c.Day == day &&
                        c.Location.Contains("#")).Select(c => c.Location).Distinct().ToList();
                    if (!visitsToday.Contains(claimLocation) && visitsToday.Count >= MaxMineVisitsPerDay)
                        return GameErrors.MineFloorLimit;
                }
                int valuableLimit = MineGems.Contains(input.ItemId!) ? MaxGemsPerDay :
                    MineGeodes.Contains(input.ItemId!) ? MaxGeodesPerDay : 0;
                if (valuableLimit > 0)
                {
                    var group = MineGems.Contains(input.ItemId!) ? MineGems : MineGeodes;
                    int takenToday = db.ResourceClaims.Where(c => c.UserId == userId.Value && c.Day == day &&
                        group.Contains(c.ItemId)).Sum(c => (int?)c.Amount) ?? 0;
                    if (takenToday + input.Amount > valuableLimit)
                        return GameErrors.MineGemLimit;
                }
                var claim = db.ResourceClaims.SingleOrDefault(c => c.UserId == userId.Value &&
                    c.Day == day && c.Location == claimLocation && c.TileX == input.TileX &&
                    c.TileY == input.TileY && c.ItemId == input.ItemId);
                if ((claim?.Amount ?? 0) + input.Amount > tileLimit)
                    return GameErrors.ResourceCollected;
                if (!CanAdd(doc.Inventory, item.Id, input.Amount, item.MaxStack, doc.BagSize))
                    return GameErrors.BagFull;
                Add(doc.Inventory, item.Id, input.Amount, item.MaxStack, doc.BagSize);
                QuestJournal.OnResourceCollected(doc.Progress, item.Id, input.Amount);
                if (inMine && input.ItemId == "copper_ore" && doc.Progress.Milestones.FirstCopperDay == 0)
                    doc.Progress.Milestones.FirstCopperDay = doc.GameDay;
                if (claim == null)
                {
                    int skill = inMine || input.ItemId is "stone" or "coal" or "copper_ore" or
                        "iron_ore" or "gold_ore" ? 3 : 2;
                    GainExperience(doc, skill, skill == 3 ? 5 : 7);
                }
                if (claim == null) db.ResourceClaims.Add(new ResourceClaim { UserId = userId.Value,
                    Day = day, Location = claimLocation, TileX = input.TileX, TileY = input.TileY,
                    ItemId = item.Id, Amount = input.Amount });
                else claim.Amount += input.Amount;
                return null;
            });
        });

        app.MapPost("/api/game/farm/plant", async (HttpRequest request, PlantFarmCropRequest input,
            GameDb db, IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc =>
            {
                if (input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512 ||
                    input.SeedSlot < 0 || input.SeedSlot >= doc.BagSize)
                    return "Ô đất hoặc hạt giống không hợp lệ.";
                string? away = FarmTileAccess(doc, input.TileX, input.TileY, 2.5f, "Hãy đến gần ô đất.");
                if (away != null) return away;
                // Greenhouse.seasonUpdate: under glass every crop grows in every season.
                bool greenhouse = InGreenhouse(input.TileX, input.TileY);
                if (!doc.Progress.FarmSoil.TryGetValue(FarmTileKey(input.TileX, input.TileY), out var soil))
                    return "Hãy cuốc ô đất trước khi gieo hạt.";
                if (UnderGiantCrop(doc, input.TileX, input.TileY)) return "Ô này đang có cây khổng lồ.";
                var landError = FarmExpansionError(db, doc, addingTile: false, greenhouse);
                if (landError != null) return landError;
                var stack = doc.Inventory.Find(s => s.Slot == input.SeedSlot);
                if (stack == null || stack.Amount < 1 || stack.ItemId != input.SeedItemId ||
                    !catalog.TryGet(stack.ItemId, out var seed))
                    return "Hạt giống không còn trong túi.";
                var eventCrop = EventCalendar.Value.FindCrop(stack.ItemId);
                if (seed.Category != "Seeds" && eventCrop == null) return "Hạt giống không còn trong túi.";
                if (!greenhouse && eventCrop != null && eventCrop.season != new DailyEvents.FarmDate(doc.GameDay).Season)
                    return "Cây này không mọc vào mùa này.";
                if (db.FarmCropStates.Any(c => c.UserId == userId.Value &&
                    c.TileX == input.TileX && c.TileY == input.TileY))
                    return "Ô đất này đã được gieo hạt.";
                string cropSeedId = stack.ItemId;
                if (cropSeedId == "mixed_seeds")
                {
                    // Spring low-grade crops are 472..475, with 473 remapped to 472.
                    if (!greenhouse && (doc.GameDay - 1) / 28 % 4 != 0)
                        return "Hạt giống hỗn hợp hiện chỉ gieo được vào mùa xuân.";
                    cropSeedId = Random.Shared.Next(4) switch
                    {
                        2 => "seeds_cauliflower",
                        3 => "seeds_potato",
                        _ => "seeds_parsnip"
                    };
                }
                var crop = eventCrop != null
                    ? (Harvest: eventCrop.harvest, Days: eventCrop.GrowthDays, Regrow: eventCrop.regrow)
                    : cropSeedId switch
                {
                    "seeds_parsnip" => (Harvest: "parsnip", Days: 4, Regrow: 0),
                    "seeds_potato" => (Harvest: "potato", Days: 6, Regrow: 0),
                    "seeds_green_bean" => (Harvest: "green_bean", Days: 10, Regrow: 3),
                    "seeds_cauliflower" => (Harvest: "cauliflower", Days: 12, Regrow: 0),
                    _ => (Harvest: "", Days: 0, Regrow: 0)
                };
                if (crop.Days == 0 || !catalog.TryGet(crop.Harvest, out _))
                    return "Hạt giống này chưa gieo được.";
                // A seed out of its season would only wither at the next season change.
                string season = new DailyEvents.FarmDate(doc.GameDay).Season;
                if (!greenhouse && !GrowsIn(crop.Harvest, season))
                    return "Hạt giống này chỉ trồng được vào " +
                        string.Join(", ", CropSeasons(crop.Harvest)!.Select(SeasonName)) + ".";
                stack.Amount--;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                db.FarmCropStates.Add(new FarmCropState { UserId = userId.Value,
                    TileX = input.TileX, TileY = input.TileY, SeedItemId = seed.Id,
                    HarvestItemId = crop.Harvest, RegrowDays = crop.Regrow,
                    ReadyUtc = DateTime.UtcNow.AddSeconds(crop.Days * 840),
                    ReadyGameDay = doc.GameDay + SpeedUp(crop.Days, soil.Fertilizer, doc.Progress.Professions.Contains(AgriculturistProfession), CropPhases(crop.Harvest)),
                    DaysToGrow = SpeedUp(crop.Days, soil.Fertilizer, doc.Progress.Professions.Contains(AgriculturistProfession), CropPhases(crop.Harvest)), IsWatered = soil.WateredDay == doc.GameDay ||
                        RainedOn(DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay)), input.TileX, input.TileY) });
                return null;
            });
        });

        app.MapPost("/api/game/farm/water", async (HttpRequest request,
            WaterFarmCropRequest input, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc =>
            {
                string? away = FarmTileAccess(doc, input.TileX, input.TileY, 2.5f, "Hãy đến gần ô đất.");
                if (away != null) return away;
                if (RainedOn(DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay)), input.TileX, input.TileY))
                    return "Mưa đã tưới đất hôm nay.";
                var crop = db.FarmCropStates.SingleOrDefault(c => c.UserId == userId.Value &&
                    c.TileX == input.TileX && c.TileY == input.TileY);
                if (crop != null)
                {
                    if (crop.IsWatered) return "Ô đất đã được tưới hôm nay.";
                    crop.IsWatered = true;
                }
                else
                {
                    int key = FarmTileKey(input.TileX, input.TileY);
                    if (!doc.Progress.FarmSoil.TryGetValue(key, out var soil))
                        return "Hãy cuốc ô đất trước khi tưới.";
                    if (soil.WateredDay == doc.GameDay) return "Ô đất đã được tưới hôm nay.";
                    doc.Progress.FarmSoil[key] = soil with { WateredDay = doc.GameDay };
                }
                return null;
            });
        });

        app.MapPost("/api/game/farm/harvest", async (HttpRequest request,
            HarvestFarmCropRequest input, GameDb db, IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc =>
            {
                string? away = FarmTileAccess(doc, input.TileX, input.TileY, 2.5f, "Hãy đến gần ô đất.");
                if (away != null) return away;
                var crop = db.FarmCropStates.SingleOrDefault(c => c.UserId == userId.Value &&
                    c.TileX == input.TileX && c.TileY == input.TileY);
                if (crop is { IsDead: true })
                {
                    // Clearing a withered crop gives nothing back and leaves plain ground: the
                    // tile went untilled when the season changed, so it must be hoed again.
                    doc.Progress.FarmSoil.Remove(FarmTileKey(input.TileX, input.TileY));
                    db.FarmCropStates.Remove(crop);
                    return null;
                }
                if (crop == null ||
                    (crop.DaysToGrow > 0
                        ? (crop.HasHarvested ? crop.RegrowDaysLeft > 0 : crop.GrowthDays < crop.DaysToGrow)
                        : crop.ReadyGameDay > 0 ? doc.GameDay < crop.ReadyGameDay : crop.ReadyUtc > DateTime.UtcNow) ||
                    !catalog.TryGet(crop.HarvestItemId, out var item))
                    return "Cây chưa đến lúc thu hoạch.";
                var soilTile = doc.Progress.FarmSoil.GetValueOrDefault(FarmTileKey(input.TileX, input.TileY));
                string harvested = WithQuality(item.Id, CropQuality(doc, soilTile?.Fertilizer,
                    new Random(HashCode.Combine(doc.UserId, doc.GameDay, input.TileX, input.TileY))));
                if (!catalog.TryGet(harvested, out var harvestedItem)) harvestedItem = item;
                if (!CanAdd(doc.Inventory, harvestedItem.Id, 1, harvestedItem.MaxStack, doc.BagSize))
                    return GameErrors.BagFull;
                Add(doc.Inventory, harvestedItem.Id, 1, harvestedItem.MaxStack, doc.BagSize);
                GainExperience(doc, 0, (int)Math.Round(16d * Math.Log(1d + item.SellPrice * 0.018d)));
                if (crop.RegrowDays > 0)
                {
                    crop.ReadyUtc = DateTime.UtcNow.AddSeconds(crop.RegrowDays * 840);
                    crop.ReadyGameDay = doc.GameDay + crop.RegrowDays;
                    crop.HasHarvested = true;
                    crop.RegrowDaysLeft = crop.RegrowDays;
                    // Crop.harvest leaves the HoeDirt as it is: a crop watered (or sprinkled)
                    // today still counts tonight, so the regrow takes RegrowDays, not one more.
                }
                else
                {
                    doc.Progress.FarmSoil[FarmTileKey(input.TileX, input.TileY)] =
                        new(input.TileX, input.TileY, crop.IsWatered ? doc.GameDay : 0, soilTile?.Fertilizer);
                    db.FarmCropStates.Remove(crop);
                }
                return null;
            });
        });
    }

    // Every Stardrop together reaches the 508 energy cap from 270: the mine's and six more.
    internal const string StardropId = "object_434";
    /// <summary>LevelUpMenu farming profession 5: crops grow 10% faster.</summary>
    private const int AgriculturistProfession = 5;
    internal const int MaxStardropsEaten = 6;

    /// <summary>
    /// The season a farm crop grows in, by its harvest; null for a crop with no season rule.
    /// The four starter crops are spring crops; seasonal shop crops name their own season.
    /// </summary>
    // Data/Crops seasons of the crops that grow in more than one season (1.5), by harvest index.
    private static readonly Dictionary<int, string[]> MultiSeasonCrops = new()
    {
        [270] = ["summer", "fall"],                    // Corn
        [262] = ["summer", "fall"],                    // Wheat
        [421] = ["summer", "fall"],                    // Sunflower
        [433] = ["spring", "summer"],                  // Coffee Bean
        [454] = ["spring", "summer", "fall"],          // Ancient Fruit
        [815] = ["spring", "summer", "fall"],          // Tea Leaves
        [771] = ["spring", "summer", "fall", "winter"], // Fiber
        [889] = ["spring", "summer", "fall", "winter"]  // Qi Fruit
    };

    /// <summary>Every season a crop grows in (Crop.seasonsToGrowIn), or null for a crop with no season rule.</summary>
    internal static string[]? CropSeasons(string harvestItemId)
    {
        foreach (var (index, seasons) in MultiSeasonCrops)
            if (ObjectItemIds.ForIndex(index) == harvestItemId || harvestItemId == "object_" + index) return seasons;
        return CropSeason(harvestItemId) is { } season ? [season] : null;
    }

    /// <summary>Crop.newDay: true while the crop can live in <paramref name="season"/>.</summary>
    internal static bool GrowsIn(string harvestItemId, string season) =>
        CropSeasons(harvestItemId) is not { } seasons || seasons.Contains(season);

    internal static string? CropSeason(string harvestItemId)
    {
        if (harvestItemId is "parsnip" or "potato" or "green_bean" or "cauliflower") return "spring";
        foreach (var crop in EventCalendar.Value.Crops)
            if (crop.harvest == harvestItemId) return crop.season;
        return null;
    }

    private static string SeasonName(string season) => season switch
    {
        "spring" => "mùa xuân",
        "summer" => "mùa hạ",
        "fall" => "mùa thu",
        "winter" => "mùa đông",
        _ => season
    };
}
