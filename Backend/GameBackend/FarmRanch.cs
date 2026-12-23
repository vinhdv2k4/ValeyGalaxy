using System.Text.Json;

public sealed record RanchConstruction(int Level, int TargetLevel, int ReadyDay);

public sealed record RanchPaintRegion(bool Custom, int Hue, int Saturation, int Lightness);

public sealed record RanchBuilding(Guid Id, string Kind, int X, int Y, int Level, int TargetLevel, int ReadyDay,
    RanchPaintRegion[]? Paint = null, bool AnimalDoorOpen = false, int[]? Hay = null, bool NoHarvest = false)
{
    public int LevelOn(int day) => day >= ReadyDay ? TargetLevel : Level;
}

public sealed record RanchHomeStatus(Guid Id, string Kind, int X, int Y, int Width, int Height,
    int Level, int TargetLevel, int ReadyDay, int Capacity, RanchPaintRegion[] Paint, bool AnimalDoorOpen, int[] Hay,
    bool HasDoor, bool NoHarvest = false, string Location = "Farm");

public sealed record RanchAnimal(Guid Id, string Species, string Kind, string Name, int Variant, Guid Home = default,
    int Age = 0, int Friendship = 0, int Happiness = 255, bool Petted = false, int DaysSinceLay = 0,
    string? Produce = null, bool Hungry = false, bool Grazed = false, int Dug = 0, bool AutoPetted = false,
    int DaysOwned = 0, int Mood = 0, int ProduceQuality = 0, Guid? Parent = null, bool AllowReproduction = true);

// RanchAnimal mirrors FarmAnimal: DaysOwned (daysOwned, the age the query menu shows), Mood
// (moodMessage: 0 new home, 1 happy, 2 fine, 3 sad, 4 hungry), ProduceQuality (produceQuality, kept
// from the last full roll), Parent (parentId of a barn-born baby), AllowReproduction.

/// <summary>QuestionEvent(2): the parent and its barn, and the morning the birth was found.</summary>
public sealed record RanchBirth(Guid Parent, Guid Home, int Day);
public sealed record RanchBirthRequest(Guid RequestId, string? Name);
public sealed record RanchRenameRequest(Guid RequestId, string? AnimalId, string? Name);
public sealed record RanchRehomeRequest(Guid RequestId, string? AnimalId, string? BuildingId);
public sealed record RanchBuildRequest(Guid RequestId, string? Kind, int Level, string? BuildingId, int X, int Y);
public sealed record RanchMoveRequest(Guid RequestId, string? BuildingId, int X, int Y);
public sealed record RanchDemolishRequest(Guid RequestId, string? BuildingId);
public sealed record RanchPaintRequest(Guid RequestId, string? BuildingId, RanchPaintRegion[]? Regions);
public sealed record RanchBuyRequest(Guid RequestId, string? Species, string? Name, string? Home);

public static partial class GameStateEndpoints
{
    private sealed record RanchOffer(string Id, string Name, string Kind, int Level, int Price, string Produce,
        string Deluxe, string? AltProduce, string? AltDeluxe, int DaysToLay, int Mature, string Harvest, int Variants,
        bool HatchOnly = false, int HappinessDrain = 5, int SellPrice = 0);
    private sealed record RanchMaterial(string Id, int Amount);
    private sealed record RanchPlan(string Kind, int Level, string Name, int Price, int Wood, int Stone, int Days,
        int[] ProduceArea, RanchMaterial[]? Materials);
    private sealed record RanchFootprint(string Kind, int Width, int Height, int DoorX, int AnimalDoorX,
        int AnimalDoorY, int TroughX, int TroughY, int HopperX, int HopperY)
    {
        public bool HasDoor => DoorX >= 0;
    }

    private const int SiloCapacity = 240;
    private static readonly (int X, int Y) NoDoorstep = (-1000, -1000);

    private static int HayCapacity(StateDocument doc) =>
        doc.Progress.RanchHomes.Count(home => home.Kind == "Silo" && home.LevelOn(doc.GameDay) >= 1) * SiloCapacity;
    private sealed record RanchPaintRange(string Name, int Min, int Max);
    private sealed record RanchPaintable(string Building, RanchPaintRange[] Regions);
    private sealed record RanchCatalog(RanchOffer[] Animals, RanchPlan[] Plans, RanchFootprint[] Footprints,
        RanchPaintable[] Paint);
    private static readonly Lazy<RanchCatalog> RanchStock = new(() =>
        JsonSerializer.Deserialize<RanchCatalog>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "ContentData", "RanchShop.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException("RanchShop catalog is missing."));

    private const int FarmWidth = 80, FarmHeight = 65;

    // Map-tile rectangles (x, y, width, height) that no animal building may cover.
    private static readonly (int X, int Y, int W, int H)[] FarmLandmarks =
    {
        (59, 11, 9, 7),   // farmhouse and its porch
        (71, 14, 2, 1),   // shipping bin
        (25, 10, 7, 7),   // greenhouse and its doorstep
    };

    private static RanchFootprint FootprintOf(string kind) => RanchStock.Value.Footprints.Single(f => f.Kind == kind);

    // The tile directly below the door must stay walkable.
    private static (int X, int Y) DoorstepOf(RanchBuilding building)
    {
        var footprint = FootprintOf(building.Kind);
        return footprint.HasDoor ? (building.X + footprint.DoorX, building.Y + footprint.Height) : NoDoorstep;
    }

    private static bool Covers(int x, int y, int w, int h, int tileX, int tileY) =>
        tileX >= x && tileX < x + w && tileY >= y && tileY < y + h;

    private static bool InRanchBuilding(RanchBuilding building, int mapX, int mapY)
    {
        var footprint = FootprintOf(building.Kind);
        return Covers(building.X, building.Y, footprint.Width, footprint.Height, mapX, mapY);
    }

    // Farm API rows are indexed from -worldY, one row above the map's cell index.
    private static bool InBuiltRanchPlot(StateDocument doc, int x, int y) =>
        doc.Progress.RanchHomes.Any(building => InRanchBuilding(building, x, y + 1) ||
            DoorstepOf(building) == (x, y + 1));

    private static bool RanchConstructionPending(StateDocument doc) =>
        doc.Progress.RanchHomes.Any(home => home.ReadyDay > doc.GameDay);

    private static void MapRanch(WebApplication app)
    {
        app.MapPost("/api/game/ranch/build", async (HttpRequest request, RanchBuildRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => OrderAnimalHousing(doc, input, db)));
        app.MapPost("/api/game/ranch/move", async (HttpRequest request, RanchMoveRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => MoveAnimalHousing(doc, input, db)));
        app.MapPost("/api/game/ranch/demolish", async (HttpRequest request, RanchDemolishRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => DemolishAnimalHousing(doc, input)));
        app.MapPost("/api/game/ranch/paint", async (HttpRequest request, RanchPaintRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => PaintAnimalHousing(doc, input)));
        MapAnimalCare(app);
        MapCoopEquipment(app);
        app.MapPost("/api/game/ranch/buy", async (HttpRequest request, RanchBuyRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => BuyRanchAnimal(doc, input)));
    }

    private static string? RanchSiteError(StateDocument doc, GameDb db, string kind, int x, int y, Guid ignore)
    {
        var footprint = FootprintOf(kind);
        (int doorX, int doorY) = footprint.HasDoor ? (x + footprint.DoorX, y + footprint.Height) : NoDoorstep;
        if (LandSlots.SlotAt(x, y) is > 0 and int slot)
        {
            // Another area: it has to be the farmer's, and the whole building with its doorstep inside its border.
            if (LandAt(doc, slot) == null) return NotYourLand;
            if (!LandBuildings.Contains(kind)) return "Công trình này chỉ xây được ở nông trại chính.";
        }
        else if (x < 1 || y < 1 || x + footprint.Width > FarmWidth - 1 || y + footprint.Height > FarmHeight - 2)
            return "Không thể xây ở đây.";

        bool Blocked(int tileX, int tileY) =>
            Covers(x, y, footprint.Width, footprint.Height, tileX, tileY) ||
            footprint.HasDoor && (tileX, tileY) == (doorX, doorY);

        foreach (var mark in FarmLandmarks)
            for (int tx = mark.X; tx < mark.X + mark.W; tx++)
            for (int ty = mark.Y; ty < mark.Y + mark.H; ty++)
                if (Blocked(tx, ty)) return "Không thể xây ở đây.";

        // BuildableGameLocation.isTilePassable: another building's tiles (its doorstep may be built over).
        foreach (var other in doc.Progress.RanchHomes)
        {
            if (other.Id == ignore) continue;
            var otherFootprint = FootprintOf(other.Kind);
            for (int tx = other.X; tx < other.X + otherFootprint.Width; tx++)
            for (int ty = other.Y; ty < other.Y + otherFootprint.Height; ty++)
                if (Blocked(tx, ty)) return "Không thể xây ở đây.";
        }

        // isBuildable on every tile of the building; the tile below the door is buildable or a path.
        // Crops use farm API rows (map row - 1); hoed soil without a crop may be built over.
        var crops = db.FarmCropStates.Where(crop => crop.UserId == doc.UserId)
            .Select(crop => new { crop.TileX, crop.TileY }).AsEnumerable()
            .Select(crop => (crop.TileX, crop.TileY + 1)).ToHashSet();
        for (int ty = y; ty < y + footprint.Height; ty++)
        for (int tx = x; tx < x + footprint.Width; tx++)
        {
            if (!MapBuildable(doc, (tx, ty))) return "Không thể xây ở đây.";
            if (TileOccupiedForBuilding(doc, crops, (tx, ty)) is string occupied) return occupied;
        }
        if (footprint.HasDoor && !(MapBuildable(doc, (doorX, doorY)) && TileOccupiedForBuilding(doc, crops, (doorX, doorY)) == null) &&
            !PathTile(doc, crops, (doorX, doorY)))
            return "Lối vào cửa công trình bị chắn.";
        return null;
    }

    private static string? OrderAnimalHousing(StateDocument doc, RanchBuildRequest input, GameDb db)
    {
        if (!AtMerchantCounter(doc.UserId, "Robin"))
            return "Hãy đứng ở quầy của Robin.";
        var plan = RanchStock.Value.Plans.SingleOrDefault(plan => plan.Kind == input.Kind && plan.Level == input.Level);
        if (plan == null) return "Bản vẽ chuồng không hợp lệ.";
        // CarpenterMenu: the Junimo Hut is one of the Wizard's magical buildings, not Robin's.
        if (IsWizardBuilding(plan.Kind)) return "Robin không xây công trình này.";
        if (StableOrderError(doc, plan.Kind) is { } stableError) return stableError;
        if (ShopClosedReason(doc, "Robin") is string closed) return closed;
        if (RobinBusy(doc)) return "Robin đang thi công công trình khác.";
        if (doc.GameDay > int.MaxValue - plan.Days) return "Ngày hoàn tất công trình không hợp lệ.";

        var homes = doc.Progress.RanchHomes;
        int index = -1;
        if (!string.IsNullOrEmpty(input.BuildingId))
        {
            if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy chuồng cần nâng cấp.";
            index = homes.FindIndex(home => home.Id == id);
            if (index < 0 || homes[index].Kind != plan.Kind) return "Không tìm thấy chuồng cần nâng cấp.";
            if (homes[index].LevelOn(doc.GameDay) != plan.Level - 1) return "Hãy xây chuồng ở cấp liền trước.";
        }
        else
        {
            if (plan.Level != 1) return "Hãy chọn chuồng cần nâng cấp.";
            string? site = RanchSiteError(doc, db, plan.Kind, input.X, input.Y, Guid.Empty);
            if (site != null) return site;
        }

        if (doc.Money < plan.Price) return $"Bạn cần {plan.Price} G.";
        var materials = plan.Materials ?? [];
        if (materials.Any(material => doc.Inventory.Where(s => SameMaterial(s.ItemId, material.Id)).Sum(s => s.Amount) < material.Amount))
            return "Bạn chưa đủ vật liệu.";
        if (doc.Inventory.Where(s => s.ItemId == "wood").Sum(s => s.Amount) < plan.Wood || doc.Inventory.Where(s => s.ItemId == "stone").Sum(s => s.Amount) < plan.Stone)
            return $"Bạn cần {plan.Wood} gỗ và {plan.Stone} đá.";
        TakeItems(doc.Inventory, "wood", plan.Wood);
        TakeItems(doc.Inventory, "stone", plan.Stone);
        foreach (var material in materials) TakeMaterial(doc.Inventory, material.Id, material.Amount);
        doc.Spend(plan.Price, MoneyReason.Building);
        // Building.dayUpdate skips festival days; a pre-fabricated building (0 days) stands at once.
        int readyDay = ConstructionReadyDay(doc.GameDay, plan.Days);
        if (index >= 0)
            homes[index] = homes[index] with { Level = plan.Level - 1, TargetLevel = plan.Level, ReadyDay = readyDay };
        else
            homes.Add(new(Guid.NewGuid(), plan.Kind, input.X, input.Y, 0, 1, readyDay));
        if (index < 0) ClearTerrainUnder(doc, plan.Kind, input.X, input.Y);
        return null;
    }

    private static string? MoveAnimalHousing(StateDocument doc, RanchMoveRequest input, GameDb db)
    {
        // CarpenterMenu(magicalConstruction) moves buildings too, from the Wizard's book.
        if (CarpenterMenuError(doc) is string menuError) return menuError;
        var homes = doc.Progress.RanchHomes;
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy công trình.";
        int index = homes.FindIndex(home => home.Id == id);
        if (index < 0) return "Không tìm thấy công trình.";
        // Only daysOfConstructionLeft stops a move; a building being upgraded may be moved.
        if (homes[index].Level == 0 && homes[index].ReadyDay > doc.GameDay) return "Không thể di chuyển công trình đang thi công.";
        if (homes[index].X == input.X && homes[index].Y == input.Y) return null;
        string? site = RanchSiteError(doc, db, homes[index].Kind, input.X, input.Y, id);
        if (site != null) return site;
        homes[index] = homes[index] with { X = input.X, Y = input.Y };
        ClearGrassUnder(doc, homes[index].Kind, input.X, input.Y);
        return null;
    }

    /// <summary>
    /// GameLocation.carpenters opens the menu (build, move, demolish, paint) only while Robin has nothing
    /// under construction, and her shop shuts for festivals; the Wizard's book opens it any time.
    /// </summary>
    private static string? CarpenterMenuError(StateDocument doc, bool wizard = true)
    {
        // The book is unreadable without the Magic Ink (WizardHouse "WizardBook").
        if (wizard && AtWizardBook(doc)) return HasMagicInk(doc) ? null : "Những trang sách viết bằng thứ mực ma thuật mà bạn không đọc được.";
        if (!AtMerchantCounter(doc.UserId, "Robin")) return "Hãy đứng ở quầy của Robin.";
        if (ShopClosedReason(doc, "Robin") is string closed) return closed;
        return RobinBusy(doc) ? "Robin đang thi công công trình khác." : null;
    }

    private static string? DemolishAnimalHousing(StateDocument doc, RanchDemolishRequest input)
    {
        if (CarpenterMenuError(doc) is string menuError) return menuError;
        var homes = doc.Progress.RanchHomes;
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy công trình.";
        int index = homes.FindIndex(home => home.Id == id);
        if (index < 0) return "Không tìm thấy công trình.";
        if (homes[index].ReadyDay > doc.GameDay) return "Không thể phá công trình đang thi công.";
        if (doc.Progress.RanchAnimals.Any(animal => animal.Home == id))
            return "Không thể phá chuồng khi vẫn còn vật nuôi sống ở đó.";
        if (BuildingContentsError(doc, homes[index]) is string inside) return inside;
        string? stored = FarmBuildingDemolishError(doc, id);
        if (stored != null) return stored;
        ForgetBuilding(doc, homes[index]);
        homes.RemoveAt(index);
        // Farm.piecesOfHay stays as it is; only new hay is held back by the silos left (Farm.tryToAddHay).
        return null;
    }

    private static string? PaintAnimalHousing(StateDocument doc, RanchPaintRequest input)
    {
        // The Wizard's magical menu has no paint button (CarpenterMenu: paintButton only for Robin).
        if (CarpenterMenuError(doc, wizard: false) is string menuError) return menuError;
        var homes = doc.Progress.RanchHomes;
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy công trình.";
        int index = homes.FindIndex(home => home.Id == id);
        if (index < 0) return "Không tìm thấy công trình.";
        var home = homes[index];
        if (home.ReadyDay > doc.GameDay) return "Không thể sơn công trình đang thi công.";
        string? name = RanchStock.Value.Plans.SingleOrDefault(plan => plan.Kind == home.Kind &&
            plan.Level == home.LevelOn(doc.GameDay))?.Name;
        var paintable = RanchStock.Value.Paint.SingleOrDefault(entry => entry.Building == name);
        if (paintable == null) return "Công trình này không sơn được.";
        var regions = input.Regions ?? [];
        if (regions.Length != paintable.Regions.Length) return "Dữ liệu màu sơn không hợp lệ.";
        for (int i = 0; i < regions.Length; i++)
        {
            var region = regions[i];
            if (region == null) return "Dữ liệu màu sơn không hợp lệ.";
            if (!region.Custom) continue;
            if (region.Hue is < 0 or > 360 || region.Saturation is < 0 or > 75 ||
                region.Lightness < paintable.Regions[i].Min || region.Lightness > paintable.Regions[i].Max)
                return "Dữ liệu màu sơn không hợp lệ.";
        }
        homes[index] = home with { Paint = regions.Any(region => region.Custom) ? regions : null };
        return null;
    }

    private static string? BuyRanchAnimal(StateDocument doc, RanchBuyRequest input)
    {
        if (!AtMerchantCounter(doc.UserId, "Marnie"))
            return "Hãy đứng ở quầy của Marnie.";
        if (ShopClosedReason(doc, "Marnie") is string closed) return closed;
        var offer = RanchStock.Value.Animals.SingleOrDefault(offer => offer.Id == input.Species);
        if (offer == null || offer.HatchOnly) return "Loài vật này không có bán.";
        string name = input.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 18 || !FarmerNames.IsSafeText(name))
            return "Tên thú nuôi cần từ 1 đến 18 ký tự.";
        var animals = doc.Progress.RanchAnimals;
        if (animals.Any(animal => animal.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return "Tên này đã được dùng cho một con vật khác.";

        Guid? wanted = Guid.TryParse(input.Home, out Guid homeId) ? homeId : null;
        var homes = doc.Progress.RanchHomes.Where(home => home.Kind == offer.Kind).ToList();
        // Utility.getPurchaseAnimalStock: a coop or barn of the animal's size has to stand; then any one with room takes it
        // (PurchaseAnimalsMenu: buildingType.Contains(buildingTypeILiveIn)).
        if (homes.All(home => home.LevelOn(doc.GameDay) < offer.Level))
            return "Bạn cần " + RanchStock.Value.Plans.Single(plan => plan.Kind == offer.Kind && plan.Level == offer.Level).Name + ".";
        var candidates = homes.Where(home => home.LevelOn(doc.GameDay) >= 1 && (wanted == null || home.Id == wanted)).ToList();
        if (candidates.Count == 0) return offer.Name + " không sống được ở đây.";
        var home = candidates.FirstOrDefault(home =>
            animals.Count(animal => animal.Home == home.Id) < home.LevelOn(doc.GameDay) * 4);
        if (home == null) return "Chuồng này đã đầy.";
        if (doc.Money < offer.Price) return $"Bạn cần {offer.Price} G.";
        doc.Spend(offer.Price, MoneyReason.AnimalPurchase);
        // FarmAnimal(type): white or brown half the time; after Shane's event 3900074 a quarter of the
        // chickens are blue (variant 2).
        int variant = Random.Shared.Next(Math.Max(1, offer.Variants));
        if (offer.Id == "chicken" && doc.Progress.Milestones.Seen.Contains("3900074") && Random.Shared.NextDouble() < 0.25)
            variant = 2;
        animals.Add(new(Guid.NewGuid(), offer.Id, offer.Kind, name, variant, home.Id));
        return null;
    }

    private static RanchHomeStatus[] RanchHomeStatuses(StateDocument doc) => doc.Progress.RanchHomes.Select(home =>
    {
        var footprint = FootprintOf(home.Kind);
        int level = home.LevelOn(doc.GameDay);
        // The game draws by map: the map it stands on and its tile there.
        var place = PlaceOf(home.X, home.Y);
        return new RanchHomeStatus(home.Id, home.Kind, place.X, place.Y, footprint.Width, footprint.Height,
            level, home.TargetLevel, home.ReadyDay, home.Kind is "Coop" or "Barn" ? level * 4 : 0, home.Paint ?? [],
            home.AnimalDoorOpen, home.Hay ?? [], footprint.HasDoor, home.NoHarvest, place.Location);
    }).ToArray();
}
