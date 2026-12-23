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
                    // Tree seeds (308 + treeType, 1-2 from a fallen tree, 1 from a sapling or a shake),
                    // a Mahogany Seed from a large stump (10%).
                    "object_309" or "object_310" or "object_311" => 3,
                    "object_292" => 1,
                    // GameLocation.OnStoneDestroyed: a farm stone's geode (3.5%).
                    "object_535" or "object_536" or "object_537" when !inMine => 1,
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
                if (inMine && input.ItemId == "copper_ore" && doc.Progress.Milestones.FirstCopperDay == 0)
                    doc.Progress.Milestones.FirstCopperDay = doc.GameDay;
                // Picking a drop up gives no experience in the original: clearing the tree, stump or
                // stone does (resources/clear, ClearingExperience; mine stones: /api/game/mine/stone).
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
                var landError = FarmExpansionError(db, doc, addingTile: false, input.TileX, input.TileY);
                if (landError != null) return landError;
                var stack = doc.Inventory.Find(s => s.Slot == input.SeedSlot);
                if (stack == null || stack.Amount < 1 || stack.ItemId != input.SeedItemId ||
                    !catalog.TryGet(stack.ItemId, out var seed))
                    return "Hạt giống không còn trong túi.";
                if (db.FarmCropStates.Any(c => c.UserId == userId.Value &&
                    c.TileX == input.TileX && c.TileY == input.TileY))
                    return "Ô đất này đã được gieo hạt.";
                string season = new DailyEvents.FarmDate(doc.GameDay).Season;
                // new Crop(770): Mixed Seeds become a low-grade crop of the world's season, drawn
                // again on every try (the seed is only used up when the crop takes).
                string cropSeedId = stack.ItemId == "mixed_seeds" || ObjectItemIds.IndexOf(stack.ItemId) == 770
                    ? MixedSeedCrop(season, Random.Shared) ?? "" : stack.ItemId;
                var crop = CropForSeed(cropSeedId);
                if (crop == null || !catalog.TryGet(crop.harvest, out _))
                    return seed.Category == "Seeds" ? "Hạt giống này chưa gieo được." : "Hạt giống không còn trong túi.";
                // HoeDirt.plant: outdoors only a crop of the current season takes (Greenhouse.seasonUpdate:
                // under glass every crop grows in every season).
                if (!greenhouse && !crop.Seasons.Contains(season))
                    return "Hạt giống này chỉ trồng được vào " + string.Join(", ", crop.Seasons.Select(SeasonName)) + ".";
                stack.Amount--;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                // HoeDirt.applySpeedIncreases at planting: the soil's Speed-Gro and the Agriculturist profession.
                int days = SpeedUp(crop.GrowthDays, soil.Fertilizer,
                    doc.Progress.Professions.Contains(AgriculturistProfession), crop.phases);
                db.FarmCropStates.Add(new FarmCropState { UserId = userId.Value,
                    TileX = input.TileX, TileY = input.TileY, SeedItemId = seed.Id,
                    HarvestItemId = crop.harvest, RegrowDays = crop.regrow,
                    ReadyUtc = DateTime.UtcNow.AddSeconds(crop.GrowthDays * (double)Balance.Day.SecondsPerDay),
                    ReadyGameDay = doc.GameDay + days, DaysToGrow = days,
                    IsWatered = soil.WateredDay == doc.GameDay ||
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
                    // HoeDirt.performToolAction (scythe) on a withered crop: destroyCrop. Nothing comes
                    // back; the tilled soil stays (its fertilizer already went at the season change).
                    DestroyCrop(db, doc, crop);
                    return null;
                }
                if (crop == null ||
                    (crop.DaysToGrow > 0
                        ? (crop.HasHarvested ? crop.RegrowDaysLeft > 0 : crop.GrowthDays < crop.DaysToGrow)
                        : crop.ReadyGameDay > 0 ? doc.GameDay < crop.ReadyGameDay : crop.ReadyUtc > DateTime.UtcNow) ||
                    !catalog.TryGet(crop.HarvestItemId, out var item))
                    return "Cây chưa đến lúc thu hoạch.";
                var soilTile = doc.Progress.FarmSoil.GetValueOrDefault(FarmTileKey(input.TileX, input.TileY));
                // Crop.harvest: Random(x * 7 + y * 11 + daysPlayed + gameId), one per tile and day.
                var yield = RollCropHarvest(doc, item.Id, soilTile?.Fertilizer,
                    new Random(HashCode.Combine(doc.UserId, doc.GameDay, input.TileX, input.TileY)),
                    LandGoldChance(doc, input.TileX, input.TileY));
                if (!catalog.TryGet(yield.First, out var harvestedItem)) harvestedItem = item;
                bool scythe = CropForHarvest(item.Id)?.method == 1;
                // By hand the crop must fit in the bag; the scythe throws it on the ground (Debris).
                if (!scythe && !CanAdd(doc.Inventory, harvestedItem.Id, 1, harvestedItem.MaxStack, doc.BagSize))
                    return GameErrors.BagFull;
                // Ground drops use map rows, one below the crop rows (as a giant crop's).
                var (dropMap, dropX, dropY) = PlaceOf(input.TileX, input.TileY + 1);
                GiveOrDrop(doc, catalog, dropMap, dropX, dropY, harvestedItem.Id, 1);
                CountHomeGrown(doc, harvestedItem.Id, 1);
                // Crop.harvest plays "dwoop" instead of "harvest" when the luck roll doubles the crop.
                doc.HarvestDoubled = yield.Doubled;
                // The extra crops and by-products are Debris: into the bag what fits, the rest on the ground.
                GiveOrDrop(doc, catalog, dropMap, dropX, dropY, yield.ExtraId, yield.Extra);
                CountHomeGrown(doc, yield.ExtraId, yield.Extra);
                if (yield.Bonus != null) GiveOrDrop(doc, catalog, dropMap, dropX, dropY, yield.Bonus, 1);
                // Rich soil: now and then one more of the crop.
                if (TraitsAt(doc, input.TileX, input.TileY).Any(trait => Random.Shared.Next(100) < trait.ExtraCropPercent))
                {
                    GiveOrDrop(doc, catalog, dropMap, dropX, dropY, item.Id, 1);
                    CountHomeGrown(doc, item.Id, 1);
                }
                int price = catalog.TryGet(yield.ExperienceItem, out var experienceItem) ? experienceItem.SellPrice : item.SellPrice;
                GainExperience(doc, 0, (int)Math.Round(16d * Math.Log(1d + price * 0.018d)));
                if (crop.RegrowDays > 0)
                {
                    crop.ReadyUtc = DateTime.UtcNow.AddSeconds(crop.RegrowDays * (double)Balance.Day.SecondsPerDay);
                    crop.ReadyGameDay = doc.GameDay + crop.RegrowDays;
                    crop.HasHarvested = true;
                    crop.RegrowDaysLeft = crop.RegrowDays;
                    // Crop.harvest leaves the HoeDirt as it is: a crop watered (or sprinkled)
                    // today still counts tonight, so the regrow takes RegrowDays, not one more.
                }
                else DestroyCrop(db, doc, crop);
                return null;
            });
        });
    }

    // Every Stardrop together reaches the 508 energy cap from 270: the mine's and six more.
    internal const string StardropId = "object_434";
    /// <summary>LevelUpMenu farming profession 5: crops grow 10% faster.</summary>
    private const int AgriculturistProfession = 5;
    internal const int MaxStardropsEaten = 6;

    private static string SeasonName(string season) => season switch
    {
        "spring" => "mùa xuân",
        "summer" => "mùa hạ",
        "fall" => "mùa thu",
        "winter" => "mùa đông",
        _ => season
    };
}
