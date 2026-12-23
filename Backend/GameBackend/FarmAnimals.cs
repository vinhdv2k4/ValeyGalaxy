public sealed record RanchProduct(Guid Id, string ItemId, string Location, int X, int Y);
public sealed record RanchAnimalRequest(Guid RequestId, string? AnimalId);
public sealed record RanchBuildingRequest(Guid RequestId, string? BuildingId, int Trough);
public sealed record RanchProductRequest(Guid RequestId, string? ProductId);
public sealed record RanchFieldRequest(Guid RequestId, string? AnimalId, int TileX, int TileY);

public static partial class GameStateEndpoints
{
    private const string HayId = "object_178";
    private const string MilkPailId = "tool_MilkPail";
    private const string ShearsId = "tool_Shears";

    private static RanchOffer SpeciesOf(RanchAnimal animal) =>
        RanchStock.Value.Animals.Single(offer => offer.Id == animal.Species);

    /// <summary>Location name of a building's interior, e.g. "Coop2_&lt;id&gt;".</summary>
    private static string RanchRoomName(RanchBuilding home, int day)
    {
        int level = Math.Max(1, home.LevelOn(day));
        return home.Kind + (level > 1 ? level.ToString() : "") + "_" + home.Id;
    }

    private static int Season(int day) => (Math.Max(1, day) - 1) / 28 % 4;

    private static void MapAnimalCare(WebApplication app)
    {
        app.MapPost("/api/game/ranch/pet", async (HttpRequest request, RanchAnimalRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => PetAnimal(doc, input)));
        app.MapPost("/api/game/ranch/harvest", async (HttpRequest request, RanchAnimalRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => HarvestAnimal(doc, input, catalog)));
        app.MapPost("/api/game/ranch/hay", async (HttpRequest request, RanchBuildingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => PutHayInTrough(doc, input)));
        app.MapPost("/api/game/ranch/door", async (HttpRequest request, RanchBuildingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ToggleAnimalDoor(doc, input)));
        app.MapPost("/api/game/ranch/graze", async (HttpRequest request, RanchFieldRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => GrazeAnimal(doc, input)));
        app.MapPost("/api/game/ranch/dig", async (HttpRequest request, RanchFieldRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => DigTruffle(doc, input)));
        app.MapPost("/api/game/ranch/hopper", async (HttpRequest request, RanchBuildingRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => TakeHayFromHopper(doc, input, catalog)));
        app.MapPost("/api/game/ranch/collect", async (HttpRequest request, RanchProductRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => CollectRanchProduct(doc, input, catalog)));
        app.MapPost("/api/game/ranch/sell", async (HttpRequest request, RanchAnimalRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => SellAnimal(doc, input)));
        app.MapPost("/api/game/ranch/breed", async (HttpRequest request, RanchAnimalRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ToggleReproduction(doc, input)));
        app.MapPost("/api/game/ranch/birth", async (HttpRequest request, RanchBirthRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => NameNewborn(doc, input)));
        app.MapPost("/api/game/ranch/rename", async (HttpRequest request, RanchRenameRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => RenameAnimal(doc, input)));
        app.MapPost("/api/game/ranch/rehome", async (HttpRequest request, RanchRehomeRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => MoveAnimalHome(doc, input)));
    }

    /// <summary>
    /// AnimalQueryMenu sell button: FarmAnimal.getSellPrice = price * (friendship / 1000 + 0.3), where
    /// price is the Data/FarmAnimals price (RanchShop.json "price", or "sellPrice" for the animals
    /// Marnie does not sell). The animal leaves its building; what it laid stays.
    /// </summary>
    private static string? SellAnimal(StateDocument doc, RanchAnimalRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!NearAnimal(doc, home)) return "Hãy lại gần vật nuôi.";
        doc.Gain(AnimalSellPrice(animal), MoneyReason.AnimalSale);
        doc.Progress.RanchAnimals.RemoveAt(index);
        if (doc.Progress.PendingBirth?.Parent == animal.Id) doc.Progress.PendingBirth = null;
        return null;
    }

    internal static int AnimalSellPrice(RanchAnimal animal)
    {
        var species = SpeciesOf(animal);
        int price = species.SellPrice > 0 ? species.SellPrice : species.Price;
        return (int)(price * (animal.Friendship / 1000.0 + 0.3));
    }

    /// <summary>
    /// AnimalQueryMenu text box: on closing, the typed name is taken when it is not empty and no
    /// other animal is called that (Utility.areThereAnyOtherAnimalsWithThisName); otherwise the old
    /// name stays. The length and character rules are the purchase naming rules.
    /// </summary>
    private static string? RenameAnimal(StateDocument doc, RanchRenameRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!NearAnimal(doc, home)) return "Hãy lại gần vật nuôi.";
        string name = input.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 18 || !FarmerNames.IsSafeText(name)) return "Tên thú nuôi cần từ 1 đến 18 ký tự.";
        if (doc.Progress.RanchAnimals.Any(other => other.Id != animal.Id && other.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return "Tên này đã được dùng cho một con vật khác.";
        doc.Progress.RanchAnimals[index] = animal with { Name = name };
        return null;
    }

    /// <summary>
    /// AnimalQueryMenu "Move home": a building of the animal's type (buildingType contains
    /// buildingTypeILiveIn: any Coop or any Barn, whatever its level), checked in the original's
    /// order: CantLiveThere, BuildingFull (isFull), AlreadyHome. What it laid stays where it was.
    /// </summary>
    private static string? MoveAnimalHome(StateDocument doc, RanchRehomeRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!NearAnimal(doc, home)) return "Hãy lại gần vật nuôi.";
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy chuồng.";
        var target = doc.Progress.RanchHomes.FirstOrDefault(item => item.Id == id);
        if (target == null) return "Không tìm thấy chuồng.";
        int level = target.LevelOn(doc.GameDay);
        if (target.Kind != animal.Kind || level < 1) return $"{SpeciesOf(animal).Name} không sống được ở đây.";
        if (doc.Progress.RanchAnimals.Count(other => other.Home == target.Id) >= level * 4) return "Chuồng này đã đầy.";
        if (target.Id == animal.Home) return $"Đây đã là nhà của {animal.Name} rồi.";
        doc.Progress.RanchAnimals[index] = animal with { Home = target.Id };
        return null;
    }

    /// <summary>AnimalQueryMenu allowReproductionButton: barn animals that can have babies (not the Ostrich).</summary>
    private static string? ToggleReproduction(StateDocument doc, RanchAnimalRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!NearAnimal(doc, home)) return "Hãy lại gần vật nuôi.";
        if (!CanHavePregnancy(animal)) return "Con vật này không sinh con.";
        doc.Progress.RanchAnimals[index] = animal with { AllowReproduction = !animal.AllowReproduction };
        return null;
    }

    /// <summary>FarmAnimal.CanHavePregnancy: not a coop animal and not the Ostrich.</summary>
    private static bool CanHavePregnancy(RanchAnimal animal) => animal.Kind == "Barn" && animal.Species != "ostrich";

    /// <summary>
    /// Utility.pickPersonalFarmEvent on a night without another farm event: half the time
    /// QuestionEvent(2) looks through the Big and Deluxe Barns that are not full; a barn is picked at
    /// animalsThatLiveHere * 0.0055 and one of its animals at random; a grown one that may reproduce
    /// (not the Ostrich) gives birth. (The other half is SoundInTheNightEvent(2), the wild dogs, which
    /// needs animals left outside at night: none are in this game.) <paramref name="day"/> is the new morning.
    /// </summary>
    private static void AnimalBirthNight(StateDocument doc, int day)
    {
        var progress = doc.Progress;
        if (progress.PendingBirth != null) return;
        var random = new Random(HashCode.Combine(doc.UserId, day, 470124797));
        if (random.NextDouble() >= 0.5) return;
        foreach (var home in progress.RanchHomes)
        {
            int level = home.LevelOn(day);
            if (home.Kind != "Barn" || level < 2) continue;
            var living = progress.RanchAnimals.Where(animal => animal.Home == home.Id).ToList();
            if (living.Count >= level * 4 || random.NextDouble() >= living.Count * 0.0055) continue;
            var parent = living[random.Next(living.Count)];
            if (parent.Age >= SpeciesOf(parent).Mature && parent.AllowReproduction && CanHavePregnancy(parent))
                progress.PendingBirth = new RanchBirth(parent.Id, home.Id, day);
            return;
        }
    }

    /// <summary>
    /// Strings\Events:AnimalBirth, then the NamingMenu: AnimalHouse.addNewHatchedAnimal makes a baby of
    /// the parent's type (a white cow's calf is white) with parentId set.
    /// </summary>
    private static string? NameNewborn(StateDocument doc, RanchBirthRequest input)
    {
        var birth = doc.Progress.PendingBirth;
        if (birth == null) return "Không có vật nuôi mới sinh.";
        var animals = doc.Progress.RanchAnimals;
        var parent = animals.FirstOrDefault(animal => animal.Id == birth.Parent);
        var home = doc.Progress.RanchHomes.FirstOrDefault(item => item.Id == birth.Home);
        if (parent == null || home == null)
        {
            doc.Progress.PendingBirth = null;
            return "Không có vật nuôi mới sinh.";
        }
        string name = input.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 18 || !FarmerNames.IsSafeText(name)) return "Tên thú nuôi cần từ 1 đến 18 ký tự.";
        if (animals.Any(animal => animal.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return "Tên này đã được dùng cho một con vật khác.";
        if (animals.Count(animal => animal.Home == home.Id) >= home.LevelOn(doc.GameDay) * 4) return "Chuồng này đã đầy.";
        animals.Add(new(Guid.NewGuid(), parent.Species, parent.Kind, name, parent.Variant, home.Id, Parent: parent.Id));
        doc.Progress.PendingBirth = null;
        return null;
    }

    private static (int Index, RanchAnimal? Animal, RanchBuilding? Home) FindAnimal(StateDocument doc, string? id)
    {
        if (!Guid.TryParse(id, out Guid animalId)) return (-1, null, null);
        int index = doc.Progress.RanchAnimals.FindIndex(animal => animal.Id == animalId);
        if (index < 0) return (-1, null, null);
        var animal = doc.Progress.RanchAnimals[index];
        return (index, animal, doc.Progress.RanchHomes.FirstOrDefault(home => home.Id == animal.Home));
    }

    private static bool NearAnimal(StateDocument doc, RanchBuilding home) =>
        WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, RanchRoomName(home, doc.GameDay)) ||
        WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, PlaceOf(home.X, home.Y).Location);

    private static string? PetAnimal(StateDocument doc, RanchAnimalRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!NearAnimal(doc, home)) return "Hãy lại gần vật nuôi.";
        if (animal.Petted) return null;
        doc.Progress.RanchAnimals[index] = PettedByHand(doc, animal);
        // FarmAnimal.pet: makeSound and 5 Farming experience.
        GainExperience(doc, 0, 5);
        return null;
    }

    private static string? HarvestAnimal(StateDocument doc, RanchAnimalRequest input, IItemCatalog catalog)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!NearAnimal(doc, home)) return "Hãy lại gần vật nuôi.";
        var species = SpeciesOf(animal);
        string? tool = species.Harvest switch { "pail" => MilkPailId, "shears" => ShearsId, _ => null };
        if (tool == null) return "Con vật này không thu hoạch bằng dụng cụ.";
        if (!doc.Inventory.Any(stack => stack.ItemId == tool && stack.Amount > 0))
            return tool == MilkPailId ? "Bạn cần xô vắt sữa." : "Bạn cần kéo xén lông.";
        if (animal.Produce == null) return "Chưa có gì để thu hoạch.";
        if (!catalog.TryGet(animal.Produce, out var item) ||
            !CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
            return "Túi đồ đã đầy.";
        Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
        CountHomeGrown(doc, item.Id, 1);
        doc.Progress.RanchAnimals[index] = animal with
        {
            Produce = null,
            Friendship = Math.Min(1000, animal.Friendship + 5)
        };
        // MilkPail / Shears.DoFunction: 5 Farming experience for what came off the animal.
        GainExperience(doc, 0, 5);
        return null;
    }

    private static string? PutHayInTrough(StateDocument doc, RanchBuildingRequest input)
    {
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy chuồng.";
        int index = doc.Progress.RanchHomes.FindIndex(home => home.Id == id);
        if (index < 0) return "Không tìm thấy chuồng.";
        var home = doc.Progress.RanchHomes[index];
        if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, RanchRoomName(home, doc.GameDay)))
            return "Hãy vào trong chuồng.";
        int troughs = Math.Max(1, home.LevelOn(doc.GameDay)) * 4;
        if (input.Trough < 0 || input.Trough >= troughs) return "Máng ăn không hợp lệ.";
        var hay = home.Hay ?? [];
        if (hay.Contains(input.Trough)) return "Máng này đã có cỏ khô.";
        if (!TakeItems(doc.Inventory, HayId, 1)) return "Bạn không có cỏ khô.";
        doc.Progress.RanchHomes[index] = home with { Hay = hay.Append(input.Trough).Order().ToArray() };
        return null;
    }

    private static string? ToggleAnimalDoor(StateDocument doc, RanchBuildingRequest input)
    {
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy chuồng.";
        int index = doc.Progress.RanchHomes.FindIndex(home => home.Id == id);
        if (index < 0) return "Không tìm thấy chuồng.";
        var home = doc.Progress.RanchHomes[index];
        if (home.LevelOn(doc.GameDay) < 1) return "Chuồng chưa xây xong.";
        var footprint = FootprintOf(home.Kind);
        int doorX = AnimalDoorTileX(home, doc.GameDay), doorY = home.Y + footprint.AnimalDoorY;
        if (!NearStored(doc, doorX, doorY - 1, 2.5f))
            return "Hãy đứng cạnh cửa cho vật nuôi.";
        doc.Progress.RanchHomes[index] = home with { AnimalDoorOpen = !home.AnimalDoorOpen };
        return null;
    }

    private static bool CanGraze(StateDocument doc, RanchBuilding home) =>
        home.LevelOn(doc.GameDay) >= 1 && home.AnimalDoorOpen && Season(doc.GameDay) != 3 &&
        !DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay));

    /// <summary>An animal outside eats a grass tuft; the tuft regrows like cut grass.</summary>
    private static string? GrazeAnimal(StateDocument doc, RanchFieldRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        if (!CanGraze(doc, home)) return "Vật nuôi không ở ngoài đồng cỏ.";
        if (animal.Grazed) return null;
        // The areas have no grass tufts: on a meadow the animals feed themselves (UpdateRanchAnimals).
        if (input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512 || !OnStarterFarm(input.TileX, input.TileY)) return "Ô cỏ không hợp lệ.";
        // The client sends the vegetation row (one above the map row FarmDebris uses).
        var patch = doc.Progress.FarmDebris.Find(debris =>
            debris.Kind == "grass" && debris.X == input.TileX && debris.Y == input.TileY + 1);
        if (patch != null)
        {
            // FarmAnimal.Eat: Grass.reduceBy(coop 2 / barn 4 blades); the patch goes when none are left.
            patch.Stage -= animal.Kind == "Coop" ? 2 : 4;
            if (patch.Stage <= 0) doc.Progress.FarmDebris.Remove(patch);
        }
        else
        {
            string key = $"Farm:{input.TileX}:{input.TileY}";
            var changes = doc.Progress.NaturalResources;
            if (changes.TryGetValue(key, out var previous) &&
                (previous.Kind != "grass" || previous.Stump || doc.GameDay < previous.RegrowDay))
                return "Ô cỏ này đã bị ăn hết.";
            changes[key] = new("Farm", input.TileX, input.TileY, "grass", false, 0, NextGrowingDay(doc.GameDay, 3));
        }
        // FarmAnimal.Eat: full, happiness 255 and +8 friendship (not in the rain: no grazing then).
        doc.Progress.RanchAnimals[index] = animal with
        {
            Grazed = true,
            Happiness = 255,
            Friendship = Math.Min(1000, animal.Friendship + 8)
        };
        return null;
    }

    /// <summary>A grown pig outside roots up a truffle near its barn.</summary>
    private static string? DigTruffle(StateDocument doc, RanchFieldRequest input)
    {
        var (index, animal, home) = FindAnimal(doc, input.AnimalId);
        if (animal == null || home == null) return "Không tìm thấy vật nuôi.";
        var species = SpeciesOf(animal);
        if (species.Harvest != "dig" || animal.Age < species.Mature) return "Con vật này không đào nấm.";
        if (!CanGraze(doc, home)) return "Vật nuôi không ở ngoài đồng cỏ.";
        // FarmAnimal.behaviors: a pig digs only while it holds the truffle rolled overnight (currentProduce).
        if (animal.Produce == null) return "Hôm nay nó đã đào đủ rồi.";
        var footprint = FootprintOf(home.Kind);
        int doorX = AnimalDoorTileX(home, doc.GameDay);
        int x = input.TileX, y = input.TileY;
        if (x < doorX - 5 || x >= doorX + 6 || y < home.Y + footprint.Height || y >= home.Y + footprint.Height + 7)
            return "Vị trí đào không hợp lệ.";
        var place = PlaceOf(x, y);
        if (doc.Progress.RanchHomes.Any(other => InRanchBuilding(other, x, y) || DoorstepOf(other) == (x, y)) ||
            place.Location != "Farm" && !MapBuildable(doc, (x, y)) ||
            doc.Progress.RanchProducts.Any(product => product.Location == place.Location && product.X == place.X && product.Y == place.Y))
            return "Vị trí đào không hợp lệ.";
        doc.Progress.RanchProducts.Add(new(Guid.NewGuid(), species.Produce, place.Location, place.X, place.Y));
        // FarmAnimal.findTruffle: the pig keeps digging when a roll comes in under friendship / 1500.
        var random = new Random(HashCode.Combine(animal.Id, doc.GameDay, animal.Dug));
        bool more = random.NextDouble() <= animal.Friendship / 1500.0;
        doc.Progress.RanchAnimals[index] = animal with { Dug = animal.Dug + 1, Produce = more ? animal.Produce : null };
        return null;
    }

    /// <summary>Feed hopper: takes enough hay from the silos for the empty troughs.</summary>
    private static string? TakeHayFromHopper(StateDocument doc, RanchBuildingRequest input, IItemCatalog catalog)
    {
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy chuồng.";
        var home = doc.Progress.RanchHomes.FirstOrDefault(item => item.Id == id);
        if (home == null || home.Kind == "Silo") return "Không tìm thấy chuồng.";
        if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, RanchRoomName(home, doc.GameDay)))
            return "Hãy vào trong chuồng.";
        if (HayCapacity(doc) == 0) return "Bạn cần xây Silo để chứa cỏ khô.";
        if (doc.Progress.PiecesOfHay <= 0) return "Silo đã hết cỏ khô.";
        int animals = doc.Progress.RanchAnimals.Count(animal => animal.Home == home.Id);
        int empty = Math.Max(1, home.LevelOn(doc.GameDay)) * 4 - (home.Hay?.Length ?? 0);
        int amount = Math.Min(Math.Min(Math.Max(1, animals), doc.Progress.PiecesOfHay), empty);
        if (amount <= 0) return "Các máng đã đầy cỏ khô.";
        if (!catalog.TryGet(HayId, out var hay) || !CanAdd(doc.Inventory, hay.Id, amount, hay.MaxStack, doc.BagSize))
            return "Túi đồ đã đầy.";
        Add(doc.Inventory, hay.Id, amount, hay.MaxStack, doc.BagSize);
        doc.Progress.PiecesOfHay -= amount;
        return null;
    }

    private static string? CollectRanchProduct(StateDocument doc, RanchProductRequest input, IItemCatalog catalog)
    {
        if (!Guid.TryParse(input.ProductId, out Guid id)) return "Không tìm thấy vật phẩm.";
        var product = doc.Progress.RanchProducts.FirstOrDefault(item => item.Id == id);
        if (product == null) return "Không tìm thấy vật phẩm.";
        bool near = IsFarmland(product.Location)
            ? WorldSessionEndpoints.IsPlayerNear(doc.UserId, product.Location, product.X, product.Y - 1, 2.5f)
            : doc.Progress.RanchHomes.FirstOrDefault(home => home.Id.ToString() == product.Location) is { } home &&
              WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, RanchRoomName(home, doc.GameDay));
        if (!near) return "Hãy lại gần vật phẩm.";
        // GameLocation.checkAction on a spawned object. Outdoors (the pig's truffle, forage): Botanist
        // iridium, else gold at Foraging / 30 and silver at Foraging / 15, 7 Foraging experience, and
        // the Gatherer's 20% second one (7 more). In a coop or barn: the item as laid, 5 Farming.
        bool outdoors = IsFarmland(product.Location);
        string itemId = product.ItemId;
        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, product.X, product.Y * 777));
        if (outdoors)
        {
            int foraging = GameProgression.LevelFromExperience(doc.SkillExperience[2]);
            int quality = HasProfession(doc, 16) ? 4
                : random.NextDouble() < foraging / 30.0 ? 2
                : random.NextDouble() < foraging / 15.0 ? 1 : 0;
            itemId = WithQuality(RecipeIngredients.BaseId(itemId), quality);
        }
        if (!catalog.TryGet(itemId, out var item) ||
            !CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
            return "Túi đồ đã đầy.";
        Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
        CountHomeGrown(doc, item.Id, 1);
        doc.Progress.RanchProducts.Remove(product);
        if (!outdoors)
        {
            GainExperience(doc, 0, 5);
            return null;
        }
        GainExperience(doc, 2, 7);
        if (HasProfession(doc, 13) && random.NextDouble() < 0.2 && CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
        {
            Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
            CountHomeGrown(doc, item.Id, 1);
            GainExperience(doc, 2, 7);
        }
        return null;
    }

    /// <summary>
    /// Overnight update for every animal (FarmAnimal.dayUpdate): grazing or hay, growing up, mood,
    /// friendship and produce. <paramref name="day"/> is the day that just ended.
    /// </summary>
    private static void UpdateRanchAnimals(StateDocument doc, int day, bool rained)
    {
        var progress = doc.Progress;
        var random = new Random(HashCode.Combine(doc.UserId, day));
        bool winter = Season(day) == 3;
        // dayUpdate ends with fullness 250 on a festival day: that night the animals count as fed.
        bool festival = EventCalendar.Value.IsFestivalDay(new DailyEvents.FarmDate(day));
        // Farmer.team.AverageDailyLuck of the morning the animals wake to (LuckLevel buffs: 0 here).
        double luck = LuckOf(doc, day + 1);
        for (int b = 0; b < progress.RanchHomes.Count; b++)
        {
            var home = progress.RanchHomes[b];
            int level = home.LevelOn(day);
            if (level < 1) continue;
            if (home.Kind == "Silo") continue;
            var hay = (home.Hay ?? []).ToList();
            var plan = RanchStock.Value.Plans.Single(plan => plan.Kind == home.Kind && plan.Level == level);
            bool meadow = TraitsAt(doc, home.X, home.Y).Any(trait => trait.FeedsAnimals);
            for (int i = 0; i < progress.RanchAnimals.Count; i++)
            {
                var animal = progress.RanchAnimals[i];
                if (animal.Home != home.Id) continue;
                var species = SpeciesOf(animal);
                // Eat set fullness 255 (and happiness 255, +8 friendship) when it grazed; else one hay.
                bool grazed = (animal.Grazed || meadow) && home.AnimalDoorOpen && !rained && !winter;
                bool fed = grazed || festival;
                if (!fed && hay.Count > 0)
                {
                    hay.RemoveAt(0);
                    fed = true;
                }

                int sinceLay = animal.DaysSinceLay + 1;
                int friendship = animal.Friendship, happiness = animal.Happiness;
                if (!animal.Petted && !animal.AutoPetted)
                {
                    friendship = Math.Max(0, friendship - (10 - friendship / 200));
                    happiness = Math.Max(0, happiness - species.HappinessDrain * 5);
                }
                string? produce = animal.Produce;
                int quality = animal.ProduceQuality;
                int age = animal.Age;
                if (fed)
                {
                    age++;
                    if (age == species.Mature)
                    {
                        // Grown up tonight: a sheep has its first wool, and the first lay can come at once.
                        if (species.Harvest == "shears") produce = WithQuality(species.Produce, quality);
                        sinceLay = 99;
                    }
                    happiness = Math.Min(255, happiness + species.HappinessDrain * 2);
                }
                else
                {
                    happiness = Math.Max(0, happiness - 100);
                    friendship = Math.Max(0, friendship - 20);
                }

                bool lay = fed && sinceLay >= LayInterval(doc, animal, species) && random.NextDouble() < happiness / 70.0;
                string? item = null;
                if (lay && age >= species.Mature)
                {
                    var (picked, full) = PickProduce(animal, species, friendship, happiness, random, luck);
                    // A failed happiness / 150 roll still lays the plain product, with the last quality,
                    // and the days since the last lay keep counting.
                    if (full)
                    {
                        sinceLay = 0;
                        quality = ProduceQuality(friendship, happiness, random, RanchQualityBonus(doc, species));
                    }
                    item = species.Harvest == "dig" ? picked : WithQuality(picked, quality);
                }
                if (lay && species.Harvest is "pail" or "shears" or "dig")
                    produce = item; // harvestType 1: currentProduce takes the new roll (none for a baby)
                else if (item != null && !AutoGrab(doc, home, day, item))
                    DropInRoom(doc, home, plan, item, random);

                int mood = !fed ? 4 : happiness < 30 ? 3 : happiness < 200 ? 2 : 1;
                progress.RanchAnimals[i] = animal with
                {
                    Age = age, Friendship = friendship, Happiness = happiness, Petted = false, AutoPetted = false,
                    DaysSinceLay = Math.Min(sinceLay, 99), Produce = produce, Hungry = !fed, Grazed = false, Dug = 0,
                    DaysOwned = Math.Max(animal.DaysOwned, animal.Age) + 1, Mood = mood, ProduceQuality = quality
                };
            }
            if (level >= 3)
            {
                // AnimalHouse.feedAllAnimals (Deluxe buildings): every empty trough gets hay from the silos.
                for (int trough = 0; trough < level * 4 && progress.PiecesOfHay > 0; trough++)
                {
                    if (hay.Contains(trough)) continue;
                    hay.Add(trough);
                    progress.PiecesOfHay--;
                }
                hay.Sort();
            }
            progress.RanchHomes[b] = home with { Hay = hay.ToArray() };
        }
    }

    /// <summary>
    /// FarmAnimal.dayUpdate once an animal lays: the plain product, and only when random &lt; happiness /
    /// 150 (Full) the deluxe rolls: the Duck Feather at (friendship + mood) / 4750 + luck, the Rabbit's
    /// Foot at / 5000 + luck, others at / 1200 from 200 friendship; mood is happiness * 1.5 over 200,
    /// happiness - 100 up to 100, else 0.
    /// </summary>
    private static (string Item, bool Full) PickProduce(RanchAnimal animal, RanchOffer species, int friendship,
        int happiness, Random random, double luck = 0)
    {
        bool alt = animal.Variant == 1 && species.AltProduce != null;
        string normal = alt ? species.AltProduce! : species.Produce;
        string deluxe = alt ? species.AltDeluxe ?? species.Deluxe : species.Deluxe;
        if (random.NextDouble() >= happiness / 150.0) return (normal, false);
        float mood = happiness > 200 ? happiness * 1.5f : happiness <= 100 ? happiness - 100 : 0f;
        double chance = species.Id switch
        {
            "duck" => (friendship + mood) / 4750.0 + luck,
            "rabbit" => (friendship + mood) / 5000.0 + luck,
            _ => friendship >= 200 ? (friendship + mood) / 1200.0 : 0.0
        };
        return (random.NextDouble() < chance ? deluxe : normal, true);
    }

    private static void DropInRoom(StateDocument doc, RanchBuilding home, RanchPlan plan, string item, Random random)
    {
        string location = home.Id.ToString();
        var taken = doc.Progress.RanchProducts.Where(product => product.Location == location)
            .Select(product => (product.X, product.Y)).ToHashSet();
        int[] area = plan.ProduceArea;
        for (int attempt = 0; attempt < 30; attempt++)
        {
            int x = area[0] + random.Next(area[2]), y = area[1] + random.Next(area[3]);
            if (taken.Contains((x, y))) continue;
            doc.Progress.RanchProducts.Add(new(Guid.NewGuid(), item, location, x, y));
            return;
        }
    }

    private static int ProduceQuality(int friendship, int happiness, Random random, double bonus = 0)
    {
        // FarmAnimal.dayUpdate: Coopmaster (coop) / Shepherd (barn) add 0.33 to the quality chance.
        double chance = friendship / 1000.0 - (1.0 - happiness / 225.0) + bonus;
        if (chance >= 0.95 && random.NextDouble() < chance / 2.0) return 4;
        if (random.NextDouble() < chance / 2.0) return 2;
        return random.NextDouble() < chance ? 1 : 0;
    }

    /// <summary>Quality rides on the item id: "object_176@2" is a gold-star egg.</summary>
    internal static string WithQuality(string itemId, int quality) => quality > 0 ? $"{itemId}@{quality}" : itemId;
}
