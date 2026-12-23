using Microsoft.EntityFrameworkCore;

public static partial class GameStateEndpoints
{
    /// <summary>What a rented parcel of the old TV channel still adds until its seven days are over.</summary>
    private const int TilesPerOldRental = 15;
    private const string RentDue = "Hãy thanh toán tiền thuê trại trong hộp thư để tiếp tục cuốc và gieo đất.";

    private static bool ValidFarmTile(int x, int y) => x is >= 0 and <= 512 && y is >= 0 and <= 512;
    private static int FarmTileKey(int x, int y) => y * 513 + x;

    /// <summary>A stored crop or soil tile inside the Greenhouse (see GreenhouseSoil).</summary>
    internal static bool InGreenhouse(int x, int y) => GreenhouseSoil.IsStored(x, y);

    /// <summary>
    /// Whether the farmer may work a stored crop tile: on the Farm, on the soil of an area they hold, or on the
    /// Greenhouse's beds once the Pantry's reward has repaired it; and standing within reach of it on that map.
    /// </summary>
    private static string? FarmTileAccess(StateDocument doc, int x, int y, float reach, string farAway)
    {
        if (!ValidFarmTile(x, y)) return farAway;
        // Soil rows sit one above the map row.
        if (InGreenhouse(x, y))
        {
            if (!GreenhouseSoil.IsBed(GreenhouseSoil.ToMapX(x), GreenhouseSoil.ToMapY(y) + 1)) return "Chỉ trồng được trên luống đất của nhà kính.";
            if (!doc.Progress.Milestones.RewardArrived("pantry", doc.GameDay)) return "Nhà kính chưa được sửa.";
        }
        else if (LandSlots.SlotAt(x, y) is > 0 and int slot)
        {
            if (LandAt(doc, slot) == null) return NotYourLand;
            if (LandGround(doc, x, y + 1) != LandCatalog.Soil) return "Ô này nằm ngoài phần đất trồng của khu đất.";
        }
        return NearStored(doc, x, y, reach) ? null : farAway;
    }

    /// <summary>Rain waters the farm's soil, never the greenhouse's.</summary>
    private static bool RainedOn(bool raining, int x, int y) => raining && !InGreenhouse(x, y);

    /// <summary>Speed-Gro shortens growth by 10/25/33%, rounded up as in the original.</summary>
    /// HoeDirt.applySpeedIncreases also adds 10% for the Agriculturist profession (5). With the crop's
    /// phases known, the days come off phase by phase as in the original (at most three passes, the
    /// first phase keeping one day); otherwise off the total.
    private static int SpeedUp(int days, string? fertilizer, bool agriculturist = false, int[]? phases = null)
    {
        float speed = GrowthSpeed(fertilizer, agriculturist);
        if (speed <= 0f) return days;
        if (phases == null || phases.Sum() != days)
            return Math.Max(1, days - (int)Math.Ceiling((double)days * (double)speed));
        return Math.Max(1, EffectiveDays(SpeedUpPhases(phases, speed)));
    }

    /// <summary>Harvest quality from Farming level and fertilizer, using the original chances.</summary>
    /// <param name="landGold">Added by the land the crop grew on.</param>
    private static int CropQuality(StateDocument doc, string? fertilizer, Random random, double landGold = 0)
    {
        int farming = GameProgression.LevelFromExperience(doc.SkillExperience[0]);
        int fert = fertilizer != null && Artisan.Value.Fertilizers.Quality.TryGetValue(fertilizer, out int level) ? level : 0;
        double gold = 0.2 * (farming / 10.0) + 0.2 * fert * ((farming + 2.0) / 12.0) + 0.01 + landGold;
        double silver = Math.Min(0.75, gold * 2.0);
        if (fert >= 3 && random.NextDouble() < gold / 2.0) return 4;
        if (random.NextDouble() < gold) return 2;
        if (random.NextDouble() < silver || fert >= 3) return 1;
        return 0;
    }

    private static int FarmTilesUsed(GameDb db, Guid owner, PlayerProgress progress)
    {
        // The greenhouse's beds are the Pantry's reward and an area's soil is all the farmer's: neither counts here.
        var keys = progress.FarmSoil.Values.Where(tile => OnStarterFarm(tile.TileX, tile.TileY))
            .Select(tile => FarmTileKey(tile.TileX, tile.TileY)).ToHashSet();
        foreach (var crop in db.FarmCropStates.AsNoTracking().Where(c => c.UserId == owner)
            .Select(c => new { c.TileX, c.TileY }))
            if (OnStarterFarm(crop.TileX, crop.TileY)) keys.Add(FarmTileKey(crop.TileX, crop.TileY));
        return keys.Count;
    }

    internal static int FarmTileLimit(GameDb db, Guid owner, DateTime now) =>
        LandCatalog.Table.StarterTiles + TilesPerOldRental * db.TvLandHoldings
            .Where(h => h.OwnerId == owner && !h.IsPermanent && h.ExpiresAtUtc > now)
            .Select(h => h.ParcelId).Distinct().Count();

    internal static int FarmTilesUsed(GameDb db, PlayerState state) =>
        FarmTilesUsed(db, state.UserId, PlayerProgress.FromJson(state.ProgressJson));

    /// <summary>The starter farm's limit of tiles and its rent. An area held for good has neither.</summary>
    private static string? FarmExpansionError(GameDb db, StateDocument doc, bool addingTile, int x, int y)
    {
        if (LandSlots.SlotAt(x, y) > 0) return null;
        if (doc.RentDebt > 0) return RentDue;
        if (InGreenhouse(x, y)) return null;
        int limit = FarmTileLimit(db, doc.UserId, DateTime.UtcNow);
        int used = FarmTilesUsed(db, doc.UserId, doc.Progress);
        return used > limit || addingTile && used == limit
            ? $"Đã dùng {used}/{limit} ô. Dọn ô trống bằng cuốc chim hoặc mở khóa khu đất mới trên TV."
            : null;
    }

    private static void MapFarmLand(WebApplication app)
    {
        // Fertilizer, retaining soil and speed-gro go on tilled soil; speed-gro also on a fresh seed.
        app.MapPost("/api/game/farm/fertilize", async (HttpRequest request, FertilizeRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                // Pierre sells "basic_fertilizer", crafting makes "object_368": the same fertilizer.
                string held = input.ItemId ?? "";
                string item = FertilizerKey(held);
                var table = Artisan.Value.Fertilizers;
                bool speed = table.Speed.ContainsKey(item);
                if (!table.Quality.ContainsKey(item) && !table.Retain.ContainsKey(item) && !speed)
                    return "Đây không phải phân bón.";
                string? away = FarmTileAccess(doc, input.TileX, input.TileY, 2.5f, "Hãy đến gần ô đất.");
                if (away != null) return away;
                int key = FarmTileKey(input.TileX, input.TileY);
                if (!doc.Progress.FarmSoil.TryGetValue(key, out var soil)) return "Hãy cuốc đất trước khi bón phân.";
                if (soil.Fertilizer != null) return "Ô đất này đã được bón.";
                var crop = db.FarmCropStates.SingleOrDefault(c => c.UserId == doc.UserId &&
                    c.TileX == input.TileX && c.TileY == input.TileY);
                // HoeDirt.plant(isFertilizer): Basic and Quality Fertilizer only while the crop is still
                // a seed (currentPhase 0); every other fertilizer goes on whatever grows there.
                if (crop != null && item is "object_368" or "object_369" && !CropIsSeed(crop))
                    return "Phân bón này chỉ bón được khi hạt chưa nảy mầm.";
                if (!TakeItems(doc.Inventory, held, 1)) return "Bạn không còn phân bón này.";
                doc.Progress.FarmSoil[key] = soil with { Fertilizer = item };
                var phases = crop == null ? null : CropPhases(crop.HarvestItemId);
                if (crop != null && speed && !crop.HasHarvested && crop.DaysToGrow > 0 && phases != null)
                {
                    // HoeDirt.applySpeedIncreases: ResetPhaseDays, then fertilizer and Agriculturist
                    // together, once, on the crop's own days (not on days already shortened). A crop
                    // already growing keeps its phase and its day in it.
                    (crop.DaysToGrow, crop.GrowthDays) = SpeedUpGrowingCrop(phases, crop.DaysToGrow, crop.GrowthDays,
                        item, doc.Progress.Professions.Contains(AgriculturistProfession));
                    crop.ReadyGameDay = doc.GameDay + crop.DaysToGrow - crop.GrowthDays;
                }
                return null;
            }));

        app.MapPost("/api/game/farm/soil", async (HttpRequest request, FarmSoilRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                string? away = FarmTileAccess(doc, input.TileX, input.TileY, 2.5f, "Hãy đến gần ô đất trên nông trại.");
                if (away != null) return away;

                int key = FarmTileKey(input.TileX, input.TileY);
                bool greenhouse = InGreenhouse(input.TileX, input.TileY);
                var standing = db.FarmCropStates.SingleOrDefault(c => c.UserId == doc.UserId &&
                    c.TileX == input.TileX && c.TileY == input.TileY);
                bool hasCrop = standing != null;
                if (input.Clear)
                {
                    // HoeDirt.performToolAction: a heavy tool (pickaxe, axe) destroys the crop and
                    // leaves the soil; the next pickaxe hit on the empty soil removes it.
                    if (standing != null) DestroyCrop(db, doc, standing);
                    else doc.Progress.FarmSoil.Remove(key);
                    return null;
                }

                if (hasCrop || doc.Progress.FarmSoil.ContainsKey(key)) return null;
                if (!greenhouse && InBuiltRanchPlot(doc, input.TileX, input.TileY)) return "Ô này thuộc khu chuồng trại.";
                // Soil rows sit one above the map row; debris on that tile has to be cleared first.
                if (!greenhouse && doc.Progress.FarmDebris.Any(debris => debris.X == input.TileX && debris.Y == input.TileY + 1))
                    return "Hãy dọn vật cản trên ô này trước.";
                if (ObjectOnSoil(doc, input.TileX, input.TileY)) return "Ô này đang có đồ vật.";
                // Object.performToolAction: an artifact spot is dug up even when no more land may be tilled.
                bool spot = !greenhouse && DigUpArtifactSpot(doc, "Farm", input.TileX, input.TileY + 1, catalog);
                var error = FarmExpansionError(db, doc, addingTile: true, input.TileX, input.TileY);
                if (error != null) return spot ? null : error;
                doc.Progress.FarmSoil.Add(key, new(input.TileX, input.TileY));
                if (!spot) DigUpBuriedItem(doc, input.TileX, input.TileY);
                return null;
            }));

        // Charged Hoe: Copper 3 tiles in a line, Steel 5, Gold 3x3, Iridium 6x3.
        app.MapPost("/api/game/farm/soil-area", async (HttpRequest request, FarmAreaRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                string? invalid = ValidateArea(doc, input, ToolTier(doc, "hoe", "Hoe"));
                if (invalid != null) return invalid;
                int tilled = 0;
                string? limit = null;
                foreach (var tile in input.Tiles!)
                {
                    int key = FarmTileKey(tile.TileX, tile.TileY);
                    bool greenhouse = InGreenhouse(tile.TileX, tile.TileY);
                    if (doc.Progress.FarmSoil.ContainsKey(key) || ObjectOnSoil(doc, tile.TileX, tile.TileY) || !greenhouse && InBuiltRanchPlot(doc, tile.TileX, tile.TileY) ||
                        db.FarmCropStates.Any(c => c.UserId == doc.UserId && c.TileX == tile.TileX && c.TileY == tile.TileY))
                        continue;
                    bool spot = !greenhouse && DigUpArtifactSpot(doc, "Farm", tile.TileX, tile.TileY + 1, catalog);
                    if (spot) tilled++;
                    limit = FarmExpansionError(db, doc, addingTile: true, tile.TileX, tile.TileY);
                    if (limit != null) continue;
                    doc.Progress.FarmSoil.Add(key, new(tile.TileX, tile.TileY));
                    if (spot) continue;
                    DigUpBuriedItem(doc, tile.TileX, tile.TileY);
                    tilled++;
                }
                return tilled == 0 && limit != null ? limit : null;
            }));

        // A charged Watering Can covers the same tiles; untilled tiles just get wet.
        app.MapPost("/api/game/farm/water-area", async (HttpRequest request, FarmAreaRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                string? invalid = ValidateArea(doc, input, ToolTier(doc, "watering_can", "WateringCan"));
                if (invalid != null) return invalid;
                // One swing stays on one map (ValidateArea), so its first tile says indoors or out.
                var first = input.Tiles![0];
                if (RainedOn(DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay)), first.TileX, first.TileY))
                    return "Mưa đã tưới đất hôm nay.";
                foreach (var tile in input.Tiles!)
                {
                    var crop = db.FarmCropStates.SingleOrDefault(c => c.UserId == doc.UserId &&
                        c.TileX == tile.TileX && c.TileY == tile.TileY);
                    if (crop != null) { crop.IsWatered = true; continue; }
                    int key = FarmTileKey(tile.TileX, tile.TileY);
                    if (doc.Progress.FarmSoil.TryGetValue(key, out var soil) && soil.WateredDay != doc.GameDay)
                        doc.Progress.FarmSoil[key] = soil with { WateredDay = doc.GameDay };
                }
                return null;
            }));

        app.MapPost("/api/game/farm/pay-rent", async (HttpRequest request, FarmRentPaymentRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Farm", 68, 16, 2.5f) &&
                    !WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Farm", 85, 20, 2.5f))
                    return "Hãy đến hộp thư để thanh toán tiền thuê trại.";
                if (doc.RentDebt <= 0) return "Không có hóa đơn tiền thuê chưa thanh toán.";
                if (doc.Money <= 0) return "Không đủ vàng để thanh toán.";
                long paid = Math.Min(doc.Money, doc.RentDebt);
                doc.Spend(paid, MoneyReason.Rent);
                doc.RentDebt -= paid;
                return null;
            }));
    }
}

public static partial class GameStateEndpoints
{
    private static readonly string[] ToolTiers = { "", "Copper", "Steel", "Gold", "Iridium" };

    /// <summary>Best upgrade level of a tool the player is carrying, or -1 without one.</summary>
    private static int ToolTier(StateDocument doc, string basicId, string toolType)
    {
        int best = -1;
        foreach (var stack in doc.Inventory)
        {
            if (stack.ItemId == basicId) best = Math.Max(best, 0);
            for (int tier = 1; tier < ToolTiers.Length; tier++)
                if (stack.ItemId == "tool_" + ToolTiers[tier] + toolType) best = Math.Max(best, tier);
        }
        return best;
    }

    /// <summary>
    /// GameLocation.checkForBuriedItem after Hoe.DoFunction tills a tile (++Stats.DirtHoed follows): outdoors,
    /// a 3% chance of Clay (330), dropped on the tile to be picked up. The farm skips the winter roots,
    /// and the Greenhouse is indoors.
    /// </summary>
    private static void DigUpBuriedItem(StateDocument doc, int x, int y)
    {
        int hoed = doc.Progress.DirtHoed++;
        if (InGreenhouse(x, y) || !HoeFindsClay(doc.UserId, doc.GameDay, x, y, hoed)) return;
        // Soil rows sit one above the map row.
        var place = PlaceOf(x, y + 1);
        Drop(doc, place.Location, place.X, place.Y, "object_330", 1);
    }

    /// <summary>checkForBuriedItem's roll: Random(x * 2000 + y * 77 + id / 2 + DaysPlayed + DirtHoed) &lt; 0.03.</summary>
    public static bool HoeFindsClay(Guid userId, int day, int x, int y, int dirtHoed) =>
        new Random(unchecked(x * 2000 + y * 77 + userId.GetHashCode() / 2 + day + dirtHoed)).NextDouble() < 0.03;

    // Tile count and farthest forward offset for each charge level.
    private static readonly int[] AreaTileCount = { 1, 3, 5, 9, 18 };
    private static readonly int[] AreaForwardReach = { 0, 2, 4, 2, 5 };

    private static string? ValidateArea(StateDocument doc, FarmAreaRequest input, int toolTier)
    {
        if (toolTier < 0) return "Bạn không mang dụng cụ phù hợp.";
        if (input.Power < 0 || input.Power > toolTier) return "Dụng cụ chưa được nâng cấp đủ để gồng lực này.";
        if (input.Tiles == null || input.Tiles.Length == 0 || input.Tiles.Length > AreaTileCount[input.Power])
            return "Vùng tác động không hợp lệ.";
        if (input.Tiles.Select(t => (t.TileX, t.TileY)).Distinct().Count() != input.Tiles.Length)
            return "Vùng tác động không hợp lệ.";
        float reach = 2.5f + AreaForwardReach[input.Power];
        string map = PlaceOf(input.Tiles[0].TileX, input.Tiles[0].TileY).Location;
        foreach (var tile in input.Tiles)
        {
            if (PlaceOf(tile.TileX, tile.TileY).Location != map) return "Vùng tác động không hợp lệ.";
            string? away = FarmTileAccess(doc, tile.TileX, tile.TileY, reach, "Hãy đến gần ô đất trên nông trại.");
            if (away != null) return away;
        }
        return null;
    }
}

public sealed record FarmTileRef(int TileX, int TileY);
public sealed record FarmAreaRequest(Guid RequestId, int Power, FarmTileRef[]? Tiles);
public sealed record FarmSoilTile(int TileX, int TileY, int WateredDay = 0, string? Fertilizer = null);
public sealed record FarmSoilDto(int TileX, int TileY, bool IsWatered, string? Fertilizer = null);
public sealed record FertilizeRequest(Guid RequestId, int TileX, int TileY, string? ItemId);
public sealed record FarmSoilRequest(Guid RequestId, int TileX, int TileY, bool Clear);
public sealed record FarmRentPaymentRequest(Guid RequestId);
