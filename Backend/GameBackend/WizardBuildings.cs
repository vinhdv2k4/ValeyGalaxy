using DailyEvents;

public sealed record WizardBuildRequest(Guid RequestId, string? Kind, int X, int Y);
public sealed record MagicInkRequest(Guid RequestId);
public sealed record TotemUseRequest(Guid RequestId, int Slot, string? ItemId);

/// <summary>
/// The Wizard's magical buildings (WizardHouse "WizardBook" -> CarpenterMenu(magicalConstruction):
/// Junimo Hut, Earth/Water/Desert Obelisk, Gold Clock, built on the spot), the Magic Ink that unlocks
/// the book (WitchHut "MagicInk", mail flag "hasPickedUpMagicInk"), and the totems
/// (Object.performUseAction: Warp Totems Farm/Mountains/Beach/Desert, Rain Totem).
/// Buildings live with the farm's other buildings (RanchHomes) as kinds "JunimoHut",
/// "EarthObelisk", "WaterObelisk", "DesertObelisk" and "GoldClock".
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string EarthObeliskKind = "EarthObelisk", WaterObeliskKind = "WaterObelisk",
        DesertObeliskKind = "DesertObelisk", GoldClockKind = "GoldClock";
    internal const string MagicInkFlag = "hasPickedUpMagicInk";

    /// <summary>CarpenterMenu(true): the Wizard's blueprints. The Island Obelisk needs boat rides to the island, which is not in the game.</summary>
    private static readonly string[] WizardBuildingKinds =
        [JunimoHutKind, EarthObeliskKind, WaterObeliskKind, DesertObeliskKind, GoldClockKind];

    /// <summary>Object ids of the totems Object.performUseAction handles.</summary>
    internal const string RainTotemId = "object_681";
    private static readonly HashSet<string> WarpTotemIds = new(StringComparer.Ordinal)
        { "object_688", "object_689", "object_690", "object_261" };

    private static bool IsWizardBuilding(string? kind) => kind != null && WizardBuildingKinds.Contains(kind);

    /// <summary>Farm.isBuildingConstructed("Gold Clock"): a finished Gold Clock stands on the farm.</summary>
    private static bool HasGoldClock(StateDocument doc) =>
        doc.Progress.RanchHomes.Any(home => home.Kind == GoldClockKind && home.LevelOn(doc.GameDay) >= 1);

    private static bool HasMagicInk(StateDocument doc) => doc.Progress.Milestones.Seen.Contains(MagicInkFlag);

    /// <summary>The WizardHouse book: Buildings tile (2, 13), "Action WizardBook".</summary>
    private static bool AtWizardBook(StateDocument doc) =>
        WorldSessionEndpoints.IsPlayerNear(doc.UserId, "WizardHouse", 2, 13, 2.5f);

    private static void MapWizardBuildings(WebApplication app)
    {
        app.MapPost("/api/game/wizard/build", async (HttpRequest request, WizardBuildRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => BuildMagically(doc, input, db)));
        app.MapPost("/api/game/wizard/magic-ink", async (HttpRequest request, MagicInkRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, PickUpMagicInk));
        app.MapPost("/api/game/totem/use", async (HttpRequest request, TotemUseRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => UseTotem(doc, input)));
    }

    /// <summary>
    /// CarpenterMenu with magicalConstruction: BuildableGameLocation.buildStructure(magicalConstruction:
    /// true) puts the building down finished (daysOfConstructionLeft 0) after taking the gold and the
    /// materials (BluePrint.consumeResources). No builder is needed, so Robin's work does not matter.
    /// </summary>
    private static string? BuildMagically(StateDocument doc, WizardBuildRequest input, GameDb db)
    {
        if (!AtWizardBook(doc)) return "Hãy đứng cạnh cuốn sách của Pháp sư.";
        if (!HasMagicInk(doc)) return "Những trang sách viết bằng thứ mực ma thuật mà bạn không đọc được.";
        if (!IsWizardBuilding(input.Kind)) return "Bản vẽ không hợp lệ.";
        var plan = RanchStock.Value.Plans.SingleOrDefault(plan => plan.Kind == input.Kind && plan.Level == 1);
        if (plan == null) return "Bản vẽ không hợp lệ.";
        string? site = RanchSiteError(doc, db, plan.Kind, input.X, input.Y, Guid.Empty);
        if (site != null) return site;

        if (doc.Money < plan.Price) return $"Bạn cần {plan.Price:N0} G.";
        var materials = plan.Materials ?? [];
        if (materials.Any(material => doc.Inventory.Where(s => SameWizardMaterial(s.ItemId, material.Id))
                .Sum(s => s.Amount) < material.Amount) ||
            doc.Inventory.Where(s => s.ItemId == "wood").Sum(s => s.Amount) < plan.Wood ||
            doc.Inventory.Where(s => s.ItemId == "stone").Sum(s => s.Amount) < plan.Stone)
            return "Bạn chưa đủ vật liệu.";
        TakeItems(doc.Inventory, "wood", plan.Wood);
        TakeItems(doc.Inventory, "stone", plan.Stone);
        foreach (var material in materials)
        {
            int left = material.Amount;
            foreach (var stack in doc.Inventory.Where(s => SameWizardMaterial(s.ItemId, material.Id)).ToArray())
            {
                int taken = Math.Min(left, stack.Amount);
                stack.Amount -= taken;
                left -= taken;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                if (left == 0) break;
            }
        }
        doc.Money -= plan.Price;
        // Finished today: LevelOn(GameDay) is already 1.
        doc.Progress.RanchHomes.Add(new(Guid.NewGuid(), plan.Kind, input.X, input.Y, 0, 1, doc.GameDay));
        ClearGrassUnder(doc, plan.Kind, input.X, input.Y);
        return null;
    }

    /// <summary>BluePrint materials go by object index: "fiber" is object 771, "fish_372" is the Clam.</summary>
    private static bool SameWizardMaterial(string bagItem, string material)
    {
        static string Key(string id)
        {
            string baseId = RecipeIngredients.BaseId(id);
            if (baseId.StartsWith("fish_", StringComparison.Ordinal)) baseId = "object_" + baseId[5..];
            return baseId.StartsWith("object_", StringComparison.Ordinal) ? ObjectItemIds.ForIndex(baseId[7..]) : baseId;
        }
        return Key(bagItem) == Key(material);
    }

    /// <summary>GameLocation.performAction "MagicInk" in the WitchHut (tile 4, 11): picked up once.</summary>
    private static string? PickUpMagicInk(StateDocument doc)
    {
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "WitchHut", 4, 11, 2.5f))
            return "Hãy đến gần lọ mực.";
        if (!doc.Progress.Milestones.Seen.Add(MagicInkFlag)) return "Bạn đã lấy Mực ma thuật rồi.";
        return null;
    }

    /// <summary>
    /// Object.performUseAction for a totem in hand: the totem is used up (Game1.pressActionButton
    /// reduces the stack when it returns true). A Warp Totem only moves the farmer, which the client
    /// does after the animation; the Rain Totem (Object.rainTotem) sets tomorrow's weather to rain
    /// unless tomorrow (dayOfMonth + 1 in this season) is a festival day.
    /// </summary>
    private static string? UseTotem(StateDocument doc, TotemUseRequest input)
    {
        string itemId = input.ItemId ?? "";
        if (itemId != RainTotemId && !WarpTotemIds.Contains(itemId)) return "Vật phẩm này không dùng được.";
        var stack = doc.Inventory.FirstOrDefault(s => s.Slot == input.Slot && s.ItemId == itemId && s.Amount > 0);
        if (stack == null) return "Không tìm thấy vật phẩm trong túi.";
        stack.Amount--;
        if (stack.Amount == 0) doc.Inventory.Remove(stack);
        if (itemId == RainTotemId) RainTotemWeather(doc);
        return null;
    }

    /// <summary>Object.rainTotem: weatherForTomorrow = rain, then Game1.getWeatherModificationsForDate overnight.</summary>
    private static void RainTotemWeather(StateDocument doc)
    {
        var today = new FarmDate(doc.GameDay);
        if (doc.GameDay == int.MaxValue) return;
        int tomorrow = doc.GameDay + 1;
        // Utility.isFestivalDay(dayOfMonth + 1, currentSeason): day 29 of a season is never a festival.
        if (today.DayOfSeason < FarmDate.DaysPerSeason && EventCalendar.Value.IsFestivalDay(new FarmDate(tomorrow)))
            return;
        doc.Progress.WeatherOverrides[tomorrow] = WeatherModificationsForDate(tomorrow, FarmWeather.Rain);
        SyncAdminWeather(doc.UserId, doc.Progress);
    }

    /// <summary>
    /// Admin "Nông trại" tab, ids "wizard_*": Magic Ink on/off, a magical building placed above the
    /// farmer's tile (X, Y map tiles; Name = kind), everything the Wizard's blueprints cost, and totems.
    /// </summary>
    private static string? AdminWizard(StateDocument doc, GameDb db, IItemCatalog catalog, AdminFarmRequest input)
    {
        switch (input.Id)
        {
            case "wizard_ink":
                doc.Progress.Milestones.Seen.Add(MagicInkFlag);
                return null;
            case "wizard_ink_reset":
                doc.Progress.Milestones.Seen.Remove(MagicInkFlag);
                return null;
            case "wizard_build":
            {
                if (!IsWizardBuilding(input.Name)) return "Công trình không hợp lệ.";
                int left = input.X - 1, top = input.Y - 2;
                string? site = RanchSiteError(doc, db, input.Name!, left, top, Guid.Empty);
                if (site != null) return site;
                doc.Progress.RanchHomes.Add(new RanchBuilding(Guid.NewGuid(), input.Name!, left, top, 0, 1, doc.GameDay));
                ClearGrassUnder(doc, input.Name!, left, top);
                return null;
            }
            case "wizard_materials":
            {
                (string Id, int Amount)[] items =
                [
                    ("object_337", 35), ("object_86", 10), ("object_372", 10), ("object_393", 10),
                    ("object_88", 10), ("object_90", 10), ("object_268", 9), ("fiber", 100), ("stone", 200)
                ];
                return AdminGive(doc, catalog, items, money: 12_020_000);
            }
            case "wizard_totems":
                return AdminGive(doc, catalog,
                    [("object_688", 5), ("object_689", 5), ("object_690", 5), ("object_261", 5), (RainTotemId, 5)], money: 0);
            default:
                return "Lệnh nông trại không hợp lệ.";
        }
    }

    private static string? AdminGive(StateDocument doc, IItemCatalog catalog, (string Id, int Amount)[] items, long money)
    {
        var proposed = doc.Inventory.Select(s => new StackEntry { Slot = s.Slot, ItemId = s.ItemId, Amount = s.Amount }).ToList();
        foreach (var (id, amount) in items)
        {
            if (!catalog.TryGet(id, out var item)) return "Thiếu vật phẩm " + id + " trong danh mục.";
            if (!CanAdd(proposed, item.Id, amount, item.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
            Add(proposed, item.Id, amount, item.MaxStack, doc.BagSize);
        }
        doc.Inventory = proposed;
        doc.Money = Math.Min(long.MaxValue - money, doc.Money) + money;
        return null;
    }

    /// <summary>Game1.getWeatherModificationsForDate for an absolute day (stats.DaysPlayed counts from 1).</summary>
    private static int WeatherModificationsForDate(int day, int weather)
    {
        var date = new FarmDate(day);
        if (date.DayOfSeason == 1 || day <= 4) weather = FarmWeather.Clear;
        if (day == 3) weather = FarmWeather.Rain;
        if (date.Season == "summer" && date.DayOfSeason % 13 == 0) weather = FarmWeather.Storm;
        if (EventCalendar.Value.IsFestivalDay(date)) weather = FarmWeather.Festival;
        if (date.Season == "winter" && date.DayOfSeason is >= 14 and <= 16) weather = FarmWeather.Clear;
        return weather;
    }
}
