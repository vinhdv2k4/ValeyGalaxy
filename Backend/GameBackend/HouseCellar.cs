using System.Globalization;

/// <summary>
/// Robin's three house upgrades (GameLocation.houseUpgradeAccept, Farmer.dayupdate,
/// FarmHouse.moveObjectsForHouseUpgrade / setMapForUpgradeLevel), the cellar and its casks (Cask.cs).
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string CaskId = "big_craftable_163";

    /// <summary>GameLocation.houseUpgradeAccept: gold and material for upgrade 1, 2 and 3; 3 days each.</summary>
    internal static readonly (int Price, string? Material, int Amount, string MaterialName)[] HouseUpgradeCosts =
    {
        (10_000, "wood", 450, "Gỗ"),
        (50_000, "object_709", 150, "Gỗ cứng"),
        (100_000, null, 0, "")
    };
    internal const int HouseUpgradeDays = 3;

    /// <summary>
    /// Farmer.houseUpgradeLevel on <paramref name="day"/>: the upgrades finished before the last order
    /// (HouseLevelBase) plus that order once its day has come. Old saves have only HouseUpgradeDay (level 1).
    /// </summary>
    private static int HouseLevel(StateDocument doc, int day) => Math.Clamp(doc.Progress.HouseLevelBase +
        (doc.Progress.HouseUpgradeDay > 0 && day >= doc.Progress.HouseUpgradeDay ? 1 : 0), 0, 3);

    private static bool HouseUpgraded(StateDocument doc, int day) => HouseLevel(doc, day) >= 1;

    private static bool HouseUpgradePending(StateDocument doc) => doc.Progress.HouseUpgradeDay > doc.GameDay;

    private static void MapHouseCellar(WebApplication app)
    {
        app.MapPost("/api/game/objects/cask-fill", async (HttpRequest request, ObjectActionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => FillCask(doc, input)));
        app.MapPost("/api/game/objects/cask-take", async (HttpRequest request, ObjectActionRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
            {
                var placed = FindPlaced(doc, input.ObjectId);
                if (placed == null || placed.ItemId != CaskId) return "Không tìm thấy thùng ủ.";
                if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần thùng ủ.";
                if (placed.Output == null) return "Thùng ủ đang trống.";
                return TakeFromCask(doc, placed, catalog, RecipeIngredients.Quality(placed.Output) < 4);
            }));
    }

    /// <summary>GameLocation.houseUpgradeAccept (one upgrade at a time, none while Robin builds).</summary>
    private static string? OrderHouseUpgrade(StateDocument doc)
    {
        if (HouseUpgradePending(doc)) return "Robin đang nâng cấp nhà của bạn.";
        int level = HouseLevel(doc, doc.GameDay);
        if (level >= 3) return "Nhà đã được nâng cấp tối đa.";
        if (RanchConstructionPending(doc)) return "Robin đang thi công chuồng trại.";
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "ScienceHouse", 8, 19, 2.5f))
            return "Hãy đứng ở quầy của Robin.";
        if (ShopClosedReason(doc, "Robin") is string closed) return closed;
        if (doc.GameDay > int.MaxValue - HouseUpgradeDays) return "Ngày không hợp lệ.";
        var cost = HouseUpgradeCosts[level];
        if (doc.Money < cost.Price) return $"Bạn cần {cost.Price:N0}g.";
        if (cost.Material != null && !TakeItems(doc.Inventory, cost.Material, cost.Amount))
            return $"Bạn cần {cost.Amount} {cost.MaterialName}.";
        doc.Spend(cost.Price, MoneyReason.House);
        doc.Progress.HouseLevelBase = level;
        doc.Progress.HouseUpgradeDay = doc.GameDay + HouseUpgradeDays;
        return null;
    }

    /// <summary>The morning hook: a finished upgrade moves the house's contents; casks age a day.</summary>
    private static void HouseCellarMorning(StateDocument doc, int endedDay, int day)
    {
        int before = HouseLevel(doc, endedDay), after = HouseLevel(doc, day);
        for (int level = before + 1; level <= after; level++) FinishHouseUpgrade(doc, level);
        CaskMorning(doc);
    }

    /// <summary>Farmer.dayupdate when daysUntilHouseUpgrade reaches 0, for the level just reached.</summary>
    private static void FinishHouseUpgrade(StateDocument doc, int level)
    {
        ShiftHouseForUpgrade(doc, level);
        if (level < 3) return;
        // setMapForUpgradeLevel(3): the cellar opens and the Cask recipe is learned.
        doc.Progress.LearnedShopRecipes.Add("Cask");
        SetUpAgingBoards(doc);
    }

    /// <summary>
    /// FarmHouse.moveObjectsForHouseUpgrade: 0->1 shiftObjects(6, 0) (the kitchen is added on the left);
    /// 1->2 shiftObjects(3, 9) on the 1.5 map, which in this project's FarmHouse2 map (the same rooms
    /// drawn 15 right and 10 down) is (18, 19); 2->3 only adds the cellar.
    /// </summary>
    private static (int X, int Y) HouseUpgradeShift(int level) => level switch
    {
        1 => (6, 0),
        2 => (18, 19),
        _ => (0, 0)
    };

    private static void ShiftHouseForUpgrade(StateDocument doc, int level)
    {
        var (dx, dy) = HouseUpgradeShift(level);
        if (dx == 0 && dy == 0) return;
        var placed = doc.Progress.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
            if (placed[i].Location == "FarmHouse")
                placed[i] = placed[i] with { X = placed[i].X + dx, Y = placed[i].Y + dy };
        foreach (var chest in doc.Chests)
            if (chest.Location == "FarmHouse")
            {
                chest.TileX += dx;
                chest.TileY += dy;
            }
    }

    /// <summary>Cellar.setUpAgingBoards: three rows of casks at x 6-16 on rows 8, 10 and 12.</summary>
    private static void SetUpAgingBoards(StateDocument doc)
    {
        var placed = doc.Progress.PlacedObjects;
        foreach (int y in new[] { 8, 10, 12 })
        for (int x = 6; x < 17; x++)
            if (!placed.Any(item => item.Location == "Cellar" && item.X == x && item.Y == y))
                placed.Add(new PlacedObject(Guid.NewGuid(), CaskId, "Cellar", x, y));
    }

    // ── Casks ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Cask.GetAgingMultiplierForItem.</summary>
    internal static float CaskAgingRate(string itemId)
    {
        string baseId = RecipeIngredients.BaseId(itemId);
        int preserve = baseId.IndexOf('#');
        if (preserve > 0) baseId = baseId[..preserve];
        return baseId switch
        {
            "object_303" => 1.66f, // Pale Ale
            "object_346" => 2f,    // Beer
            "object_348" => 1f,    // Wine
            "object_424" => 4f,    // Cheese
            "object_426" => 4f,    // Goat Cheese
            "object_459" => 2f,    // Mead
            _ => 0f
        };
    }

    /// <summary>Cask.GetDaysForQuality.</summary>
    internal static float CaskDaysForQuality(int quality) => quality switch
    {
        1 => 42f,
        2 => 28f,
        4 => 0f,
        _ => 56f
    };

    /// <summary>Cask.GetNextQuality.</summary>
    internal static int CaskNextQuality(int quality) => quality switch
    {
        4 or 2 => 4,
        1 => 2,
        _ => 1
    };

    private static float CaskDaysLeft(PlacedObject cask) =>
        float.TryParse(cask.Variant, NumberStyles.Float, CultureInfo.InvariantCulture, out float days) ? days : 56f;

    private static string CaskDays(float days) => days.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Cask.performObjectDropInAction: one item, only in the cellar, never iridium already.</summary>
    private static string? FillCask(StateDocument doc, ObjectActionRequest input)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null || placed.ItemId != CaskId) return "Không tìm thấy thùng ủ.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần thùng ủ.";
        if (placed.Output != null) return "Thùng ủ đang ủ một món khác.";
        // Cask.IsValidCaskLocation (Strings\Objects:CaskNoCellar).
        if (placed.Location != "Cellar") return "Thùng chỉ ủ được trong hầm rượu.";
        string held = input.ItemId ?? "";
        float rate = CaskAgingRate(held);
        if (rate <= 0f) return "Thùng ủ không nhận vật phẩm này.";
        int quality = RecipeIngredients.Quality(held);
        if (quality >= 4) return "Vật phẩm này đã đạt chất lượng cao nhất.";
        if (!TakeItems(doc.Inventory, held, 1)) return "Bạn không còn vật phẩm này.";
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        doc.Progress.PlacedObjects[index] = placed with
        {
            Output = held, ReadyAt = long.MaxValue, OutputCount = 1, Variant = CaskDays(CaskDaysForQuality(quality))
        };
        return null;
    }

    /// <summary>
    /// Cask.DayUpdate: daysToMature drops by the item's aging rate; checkForMaturity raises the
    /// quality one step once daysToMature reaches the next quality's threshold; iridium is ready.
    /// </summary>
    private static void CaskMorning(StateDocument doc)
    {
        var placed = doc.Progress.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
        {
            var cask = placed[i];
            if (cask.ItemId != CaskId || cask.Output == null) continue;
            int quality = RecipeIngredients.Quality(cask.Output);
            if (quality >= 4) continue;
            float days = CaskDaysLeft(cask) - CaskAgingRate(cask.Output);
            string output = cask.Output;
            long readyAt = cask.ReadyAt;
            int next = CaskNextQuality(quality);
            if (days <= CaskDaysForQuality(next))
            {
                output = WithQuality(RecipeIngredients.BaseId(cask.Output), next);
                // minutesUntilReady = 1: ready to take out ten minutes into the morning.
                if (next == 4) readyAt = MachineRules.ReadyAtMorning(doc.GameDay, 0) + 10;
            }
            placed[i] = cask with { Output = output, ReadyAt = readyAt, Variant = CaskDays(days) };
        }
    }

    /// <summary>
    /// Taking the item out: when it is iridium (checkForAction), or early with a pickaxe/axe
    /// (performToolAction) at the quality it has reached, when <paramref name="knocked"/> out: then what the bag cannot
    /// take falls on the ground. The cask stays empty.
    /// </summary>
    private static string? TakeFromCask(StateDocument doc, PlacedObject cask, IItemCatalog catalog, bool knocked = false)
    {
        string? held = cask.Output;
        if (held == null) return "Thùng ủ đang trống.";
        if (!catalog.TryGet(held, out var item)) return "Không tìm thấy thùng ủ.";
        if (knocked) GiveOrDrop(doc, catalog, cask.Location, cask.X, cask.Y, item.Id, 1);
        else if (!CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize)) return GameErrors.BagFull;
        else Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
        int index = doc.Progress.PlacedObjects.IndexOf(cask);
        doc.Progress.PlacedObjects[index] = cask with { Output = null, ReadyAt = 0, OutputCount = 1, Variant = null };
        return null;
    }
}
