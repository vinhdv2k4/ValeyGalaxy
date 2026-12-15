public sealed record IncubateRequest(Guid RequestId, string? ObjectId, string? ItemId, int Minute);
public sealed record HatchRequest(Guid RequestId, string? ObjectId, string? Name, int Minute);
public sealed record HopperFillRequest(Guid RequestId, string? BuildingId, int Amount);

/// <summary>
/// Coop and barn equipment (Stardew Valley 1.5):
/// the Incubator the Big Coop comes with (Coop.upgrade, big craftable 101) and the Ostrich Incubator
/// (254, barns only), with hatching and naming (Object.performObjectDropInAction, AnimalHouse
/// .resetSharedState / addNewHatchedAnimal); the Auto-Grabber (165, Object.DayUpdate and
/// FarmAnimal.dayUpdate); the Heater (104, FarmAnimal.updatePerTenMinutes in winter); the Auto-Petter
/// (272, Object.DayUpdate -> FarmAnimal.pet(auto)); hay dropped into the Feed Hopper going to the silos
/// (Feed Hopper drop-in -> Farm.tryToAddHay); placed equipment following a building upgrade
/// (Coop.upgrade / Barn.upgrade moveObject); and the egg / wool rules of the Mayonnaise Machine and Loom.
/// An incubator keeps its egg in Variant and the hatch minute in ReadyAt; an Auto-Grabber's items
/// are a chest whose id is the grabber's id (Location "AutoGrabber"), opened with the chest menu.
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string IncubatorId = "big_craftable_101", OstrichIncubatorId = "big_craftable_254",
        HeaterId = "big_craftable_104", AutoGrabberId = "big_craftable_165", AutoPetterId = "big_craftable_272";
    internal const string AutoGrabberLocation = "AutoGrabber";
    private const string MayonnaiseMachineId = "big_craftable_24", LoomId = "big_craftable_17";
    /// <summary>Coop.upgrade: the Big Coop's incubator stands on tile (2, 3).</summary>
    private const int CoopIncubatorX = 2, CoopIncubatorY = 3;
    /// <summary>Object.performObjectDropInAction: 9000 minutes (Dinosaur Egg twice), Ostrich Egg 15000.</summary>
    private const int IncubatorMinutes = 9000, OstrichIncubatorMinutes = 15000;
    private const int CoopmasterProfession = 2, ShepherdProfession = 3;
    /// <summary>FarmAnimal.updatePerTenMinutes: indoor animals over 150 happiness feel a winter evening.</summary>
    private const int WinterEveningMood = 150;
    /// <summary>The winter ticks start at 18:00 (minutes of the day); bedtime when the client sent none: midnight.</summary>
    private const int EveningStart = 18 * 60, DefaultBedTime = 2400;

    /// <summary>AnimalHouse.addNewHatchedAnimal: the animal each egg hatches into.</summary>
    private static readonly Dictionary<string, string> HatchSpecies = new(StringComparer.Ordinal)
    {
        ["object_107"] = "dinosaur", ["object_174"] = "chicken", ["object_176"] = "chicken",
        ["object_180"] = "chicken", ["object_182"] = "chicken", ["object_289"] = "ostrich",
        ["object_305"] = "void_chicken", ["object_442"] = "duck", ["object_928"] = "golden_chicken",
    };

    private static void MapCoopEquipment(WebApplication app)
    {
        app.MapPost("/api/game/ranch/incubate", async (HttpRequest request, IncubateRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => LoadIncubator(doc, input)));
        app.MapPost("/api/game/ranch/hatch", async (HttpRequest request, HatchRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => HatchEgg(doc, input)));
        app.MapPost("/api/game/ranch/hopper-fill", async (HttpRequest request, HopperFillRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => FillHopper(doc, input)));
        app.MapPost("/api/game/ranch/grabber", async (HttpRequest request, ObjectActionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => OpenAutoGrabber(doc, input)));
    }

    private static bool IsIncubator(string itemId) => itemId is IncubatorId or OstrichIncubatorId;

    /// <summary>The animal building whose interior is <paramref name="location"/> today.</summary>
    private static RanchBuilding? RanchHomeAt(StateDocument doc, string location) =>
        doc.Progress.RanchHomes.FirstOrDefault(home => home.Kind is "Coop" or "Barn" && home.LevelOn(doc.GameDay) >= 1 &&
                                                       RanchRoomName(home, doc.GameDay) == location);

    /// <summary>The Big Coop's own incubator (fragility 2: it cannot be removed).</summary>
    private static bool IsBuiltInIncubator(StateDocument doc, PlacedObject placed) =>
        placed.ItemId == IncubatorId && placed.X == CoopIncubatorX && placed.Y == CoopIncubatorY &&
        RanchHomeAt(doc, placed.Location)?.Kind == "Coop";

    private static bool HasProfession(StateDocument doc, int profession) => doc.Progress.Professions.Contains(profession);

    /// <summary>Coopmaster for coop animals, Shepherd for barn animals.</summary>
    private static bool AnimalProfession(StateDocument doc, RanchOffer species) =>
        species.Kind == "Coop" ? HasProfession(doc, CoopmasterProfession) : HasProfession(doc, ShepherdProfession);

    // ── Incubators ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Object.performObjectDropInAction "Incubator": any egg (category -5) but the Ostrich Egg, or a
    /// Dinosaur Egg, 9000 minutes (18000 for the Dinosaur Egg); "Ostrich Incubator": only the Ostrich
    /// Egg, 15000 minutes. Coopmaster halves both.
    /// </summary>
    private static string? LoadIncubator(StateDocument doc, IncubateRequest input)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null || !IsIncubator(placed.ItemId)) return "Không tìm thấy máy ấp.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần máy ấp.";
        if (!ValidMinute(input.Minute)) return "Thời gian không hợp lệ.";
        if (placed.Variant != null) return "Máy ấp đang có trứng.";
        string held = input.ItemId ?? "";
        string egg = RecipeIngredients.BaseId(held);
        bool ostrich = placed.ItemId == OstrichIncubatorId;
        if (!HatchSpecies.ContainsKey(egg) || ostrich != (egg == "object_289"))
            return ostrich ? "Máy ấp đà điểu chỉ nhận trứng đà điểu." : "Máy ấp không nhận vật phẩm này.";
        if (!TakeItems(doc.Inventory, held, 1)) return "Bạn không còn vật phẩm này.";
        int minutes = ostrich ? OstrichIncubatorMinutes : IncubatorMinutes * (egg == "object_107" ? 2 : 1);
        if (HasProfession(doc, CoopmasterProfession)) minutes /= 2;
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        doc.Progress.PlacedObjects[index] = placed with { Variant = egg, ReadyAt = GameMinute(doc, input.Minute) + minutes };
        return null;
    }

    /// <summary>
    /// AnimalHouse.resetSharedState + addNewHatchedAnimal: a ready egg hatches when the building has room;
    /// the baby gets the name the farmer typed and lives in the building of the incubator.
    /// </summary>
    private static string? HatchEgg(StateDocument doc, HatchRequest input)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null || !IsIncubator(placed.ItemId) || placed.Variant == null) return "Máy ấp không có trứng.";
        var home = RanchHomeAt(doc, placed.Location);
        if (home == null) return "Máy ấp phải ở trong chuồng mới nở được.";
        if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, placed.Location)) return "Hãy vào trong chuồng.";
        if (!ValidMinute(input.Minute)) return "Thời gian không hợp lệ.";
        if (GameMinute(doc, input.Minute) < placed.ReadyAt) return "Trứng chưa nở.";
        var animals = doc.Progress.RanchAnimals;
        if (animals.Count(animal => animal.Home == home.Id) >= home.LevelOn(doc.GameDay) * 4)
            return "Chuồng đã đầy, trứng chưa thể nở."; // Strings\Locations:AnimalHouse_Incubator_HouseFull
        string name = input.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 18 || !FarmerNames.IsSafeText(name)) return "Tên thú nuôi cần từ 1 đến 18 ký tự.";
        if (animals.Any(animal => animal.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return "Tên này đã được dùng cho một con vật khác.";
        var species = RanchStock.Value.Animals.Single(offer => offer.Id == HatchSpecies[placed.Variant]);
        var random = new Random(HashCode.Combine(placed.Id, doc.GameDay, input.Minute));
        animals.Add(new(Guid.NewGuid(), species.Id, species.Kind, name, HatchVariant(doc, placed.Variant, random), home.Id));
        int index = doc.Progress.PlacedObjects.IndexOf(placed);
        doc.Progress.PlacedObjects[index] = placed with { Variant = null, ReadyAt = 0 };
        return null;
    }

    /// <summary>
    /// FarmAnimal(type): a chicken from a white egg is brown half the time, one from a brown egg is
    /// brown, and after Shane's event 3900074 a quarter of them are blue (variant 2).
    /// </summary>
    private static int HatchVariant(StateDocument doc, string egg, Random random)
    {
        if (HatchSpecies[egg] != "chicken") return 0;
        int variant = egg is "object_180" or "object_182" || random.NextDouble() < 0.5 ? 1 : 0;
        if (doc.Progress.Milestones.Seen.Contains("3900074") && random.NextDouble() < 0.25) variant = 2;
        return variant;
    }

    /// <summary>
    /// Removing equipment with a tool: the Big Coop's incubator never comes off; an Ostrich Incubator
    /// drops its egg and comes off; an Auto-Grabber that still holds items only shakes.
    /// </summary>
    private static string? CoopEquipmentPickUpError(StateDocument doc, ref PlacedObject placed, IItemCatalog catalog)
    {
        if (IsBuiltInIncubator(doc, placed)) return "Máy ấp này gắn liền với chuồng.";
        if (IsIncubator(placed.ItemId) && placed.Variant != null)
        {
            if (!catalog.TryGet(placed.Variant, out var egg) || !CanAdd(doc.Inventory, egg.Id, 1, egg.MaxStack, doc.BagSize))
                return "Túi đồ đã đầy.";
            Add(doc.Inventory, egg.Id, 1, egg.MaxStack, doc.BagSize);
            int index = doc.Progress.PlacedObjects.IndexOf(placed);
            placed = placed with { Variant = null, ReadyAt = 0 };
            doc.Progress.PlacedObjects[index] = placed;
        }
        if (placed.ItemId == AutoGrabberId)
        {
            Guid id = placed.Id;
            if (doc.Chests.Any(chest => chest.Id == id && chest.Slots.Count > 0)) return "Hãy lấy hết đồ trong máy tự gom trước.";
            doc.Chests.RemoveAll(chest => chest.Id == id);
        }
        return null;
    }

    /// <summary>Object.placementAction case 254: the Ostrich Incubator must go in a barn.</summary>
    private static string? CoopEquipmentPlaceError(StateDocument doc, string itemId, string location) =>
        itemId == OstrichIncubatorId && RanchHomeAt(doc, location)?.Kind != "Barn"
            ? "Phải đặt trong chuồng bò." // Strings\StringsFromCSFiles:MustBePlacedInBarn
            : null;

    // ── Auto-Grabber ─────────────────────────────────────────────────────────────────────────

    private static ChestEntry AutoGrabberChest(StateDocument doc, PlacedObject grabber)
    {
        var chest = doc.Chests.Find(entry => entry.Id == grabber.Id);
        if (chest != null) return chest;
        chest = new ChestEntry
            { Id = grabber.Id, Name = "Máy tự gom", Location = AutoGrabberLocation, TileX = grabber.X, TileY = grabber.Y };
        doc.Chests.Add(chest);
        return chest;
    }

    /// <summary>Object.checkForAction case 165: opens the grabber's items in the chest menu.</summary>
    private static string? OpenAutoGrabber(StateDocument doc, ObjectActionRequest input)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null || placed.ItemId != AutoGrabberId) return "Không tìm thấy máy tự gom.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần máy tự gom.";
        AutoGrabberChest(doc, placed);
        return null;
    }

    /// <summary>
    /// FarmAnimal.dayUpdate: a product laid overnight goes into the first Auto-Grabber of the animal's
    /// building with room (Chest.addItem) instead of onto the floor. Products already lying on the
    /// floor stay there. <paramref name="day"/> is the day that is ending.
    /// </summary>
    private static bool AutoGrab(StateDocument doc, RanchBuilding home, int day, string item)
    {
        string room = RanchRoomName(home, day);
        foreach (var grabber in doc.Progress.PlacedObjects.Where(placed => placed.ItemId == AutoGrabberId && placed.Location == room))
            if (PutInto(AutoGrabberChest(doc, grabber).Slots, ChestSize, item, 1, 999) == 1) return true;
        return false;
    }

    /// <summary>
    /// Object.DayUpdate case 165, after the animals' night: the milk and wool waiting on cows, goats
    /// and sheep go into the grabber (harvestType 1, never truffles). Whatever no longer fits in its
    /// 36 slots stays on the animal.
    /// </summary>
    private static void AutoGrabberMorning(StateDocument doc, IItemCatalog catalog)
    {
        var progress = doc.Progress;
        foreach (var grabber in progress.PlacedObjects.Where(placed => placed.ItemId == AutoGrabberId).ToList())
        {
            var home = RanchHomeAt(doc, grabber.Location);
            if (home == null) continue;
            var chest = AutoGrabberChest(doc, grabber);
            bool Store(string itemId)
            {
                if (!catalog.TryGet(itemId, out var item)) return false;
                return PutInto(chest.Slots, ChestSize, item.Id, 1, Math.Max(1, item.MaxStack)) == 1;
            }
            for (int i = 0; i < progress.RanchAnimals.Count; i++)
            {
                var animal = progress.RanchAnimals[i];
                if (animal.Home != home.Id || animal.Produce == null) continue;
                if (SpeciesOf(animal).Harvest is not ("pail" or "shears")) continue;
                if (Store(animal.Produce)) progress.RanchAnimals[i] = animal with { Produce = null };
            }
        }
    }

    // ── Heater, Auto-Petter ──────────────────────────────────────────────────────────────────

    private static bool RoomHas(StateDocument doc, RanchBuilding home, int day, string itemId)
    {
        string room = RanchRoomName(home, day);
        return doc.Progress.PlacedObjects.Any(placed => placed.ItemId == itemId && placed.Location == room);
    }

    /// <summary>
    /// FarmAnimal.updatePerTenMinutes on a winter day: at every ten-minute tick from 18:00 until the
    /// farmer goes to bed (<paramref name="bedTime"/>, hhmm as on the clock; 0 = not sent, taken as
    /// midnight), an animal indoors with happiness over 150 loses its species' happinessDrain, or gains
    /// it when the building has a Heater (numberOfObjectsWithName("Heater") &gt; 0). Runs before the
    /// animals' night update (<paramref name="day"/> is the day that is ending).
    /// happinessDrain comes from RanchShop.json, rebuilt from 1.5 Data/FarmAnimals (the xnb is not in
    /// the project): chicken/void/golden 7, duck 8, rabbit 5, cow/goat/sheep/pig 5 — fairly confident;
    /// dinosaur 8 and ostrich 5 — low confidence (from memory of the 1.5 data, not verified).
    /// </summary>
    private static void HeaterEvening(StateDocument doc, int day, int bedTime = 0, bool forceWinter = false)
    {
        if (!forceWinter && Season(day) != 3) return;
        int ticks = EveningTicks(bedTime);
        var progress = doc.Progress;
        foreach (var home in progress.RanchHomes.Where(home => home.Kind is "Coop" or "Barn" && home.LevelOn(day) >= 1))
        {
            bool heated = RoomHas(doc, home, day, HeaterId);
            for (int i = 0; i < progress.RanchAnimals.Count; i++)
            {
                var animal = progress.RanchAnimals[i];
                if (animal.Home != home.Id) continue;
                int drain = SpeciesOf(animal).HappinessDrain, happiness = animal.Happiness;
                for (int tick = 0; tick < ticks && happiness > WinterEveningMood; tick++)
                    happiness = Math.Clamp(happiness + (heated ? drain : -drain), 0, 255);
                progress.RanchAnimals[i] = animal with { Happiness = happiness };
            }
        }
    }

    /// <summary>Ten-minute ticks from 18:00 up to and including the bedtime (6:00..26:00 clock).</summary>
    private static int EveningTicks(int bedTime)
    {
        if (bedTime is < 600 or > 2600) bedTime = DefaultBedTime;
        int minutes = bedTime / 100 * 60 + bedTime % 100;
        return minutes < EveningStart ? 0 : (minutes - EveningStart) / 10 + 1;
    }

    /// <summary>
    /// Object.DayUpdate case 272: the Auto-Petter pets every animal of its building at dawn
    /// (FarmAnimal.pet with is_auto_pet: +8 friendship and the mood a petting gives). The farmer can
    /// still pet them that day for the other 7 points.
    /// </summary>
    private static void AutoPetterMorning(StateDocument doc)
    {
        var progress = doc.Progress;
        foreach (var home in progress.RanchHomes.Where(home => home.Kind is "Coop" or "Barn" && home.LevelOn(doc.GameDay) >= 1))
        {
            if (!RoomHas(doc, home, doc.GameDay, AutoPetterId)) continue;
            for (int i = 0; i < progress.RanchAnimals.Count; i++)
            {
                var animal = progress.RanchAnimals[i];
                if (animal.Home != home.Id || animal.AutoPetted) continue;
                progress.RanchAnimals[i] = animal with
                {
                    AutoPetted = true,
                    Friendship = Math.Min(1000, animal.Friendship + 8),
                    Happiness = Math.Min(255, animal.Happiness + PetMood(animal))
                };
            }
        }
    }

    /// <summary>
    /// FarmAnimal.pet by hand: +15 friendship (+7 after the Auto-Petter), and Coopmaster / Shepherd
    /// add 15 more friendship and another helping of mood.
    /// </summary>
    private static RanchAnimal PettedByHand(StateDocument doc, RanchAnimal animal)
    {
        int friendship = animal.Friendship + (animal.AutoPetted ? 7 : 15);
        int happiness = animal.Happiness + PetMood(animal);
        if (AnimalProfession(doc, SpeciesOf(animal)))
        {
            friendship += 15;
            happiness += PetMood(animal);
        }
        return animal with { Petted = true, Friendship = Math.Min(1000, friendship), Happiness = Math.Min(255, happiness) };
    }

    /// <summary>FarmAnimal.pet: happiness += Math.Max(5, 40 - happinessDrain).</summary>
    private static int PetMood(RanchAnimal animal) => Math.Max(5, 40 - SpeciesOf(animal).HappinessDrain);

    /// <summary>
    /// FarmAnimal.dayUpdate: days between products. FarmAnimal.pet (by hand or the Auto-Petter) sets a
    /// sheep at 900+ friendship to 2 days for the coming night only (reloadData puts the data value
    /// back); a Shepherd's sheep needs one day less.
    /// </summary>
    private static int LayInterval(StateDocument doc, RanchAnimal animal, RanchOffer species)
    {
        if (species.Id != "sheep") return species.DaysToLay;
        bool petted = animal.Petted || animal.AutoPetted;
        int days = petted && animal.Friendship >= 900 ? 2 : species.DaysToLay;
        return HasProfession(doc, ShepherdProfession) ? days - 1 : days;
    }

    private static double RanchQualityBonus(StateDocument doc, RanchOffer species) =>
        AnimalProfession(doc, species) ? 0.33 : 0.0;

    // ── Feed Hopper ──────────────────────────────────────────────────────────────────────────

    /// <summary>Feed Hopper drop-in with hay: Farm.tryToAddHay puts what fits into the silos.</summary>
    private static string? FillHopper(StateDocument doc, HopperFillRequest input)
    {
        if (!Guid.TryParse(input.BuildingId, out Guid id)) return "Không tìm thấy chuồng.";
        var home = doc.Progress.RanchHomes.FirstOrDefault(item => item.Id == id && item.Kind is "Coop" or "Barn");
        if (home == null) return "Không tìm thấy chuồng.";
        if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, RanchRoomName(home, doc.GameDay)))
            return "Hãy vào trong chuồng.";
        int capacity = HayCapacity(doc);
        if (capacity == 0) return "Bạn cần xây Silo để chứa cỏ khô."; // Strings\Buildings:NeedSilo
        int held = doc.Inventory.Where(stack => stack.ItemId == HayId).Sum(stack => stack.Amount);
        int amount = Math.Min(Math.Min(input.Amount, held), capacity - doc.Progress.PiecesOfHay);
        if (held <= 0 || input.Amount <= 0) return "Bạn không có cỏ khô.";
        if (amount <= 0) return "Silo đã đầy.";
        TakeItems(doc.Inventory, HayId, amount);
        doc.Progress.PiecesOfHay += amount;
        return null;
    }

    // ── Mayonnaise Machine, Loom ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Object.performObjectDropInAction: an Ostrich Egg makes 10 mayonnaise of the egg's quality, a
    /// Golden Egg 3 gold mayonnaise (the rule's count), and the Loom weaves a second cloth 10% / 25% /
    /// 50% of the time from silver / gold / iridium wool.
    /// </summary>
    private static (string Output, int Count) AnimalMachineOutput(string machine, string held, string output, int count,
        Random random)
    {
        int quality = ItemQualityOf(held);
        if (machine == MayonnaiseMachineId && RecipeIngredients.BaseId(held) == "object_289")
            return (WithQuality(RecipeIngredients.BaseId(output), quality), count);
        if (machine == LoomId)
        {
            double extra = quality switch { 1 => 0.1, 2 => 0.25, 4 => 0.5, _ => 0.0 };
            return (output, random.NextDouble() < extra ? 2 : 1);
        }
        return (output, count);
    }

    private static int ItemQualityOf(string itemId)
    {
        int at = itemId.LastIndexOf('@');
        return at > 0 && int.TryParse(itemId.AsSpan(at + 1), out int quality) ? quality : 0;
    }

    // ── Buildings ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Morning: equipment follows an upgraded building into its new interior (Coop.upgrade /
    /// Barn.upgrade moveObject), the Big Coop gets its incubator, Auto-Grabbers gather the night's
    /// products and Auto-Petters pet the animals.
    /// </summary>
    private static void CoopEquipmentMorning(StateDocument doc, IItemCatalog catalog)
    {
        MoveEquipmentIntoUpgrades(doc);
        AddCoopIncubators(doc);
        AutoGrabberMorning(doc, catalog);
        AutoPetterMorning(doc);
    }

    private static void AddCoopIncubators(StateDocument doc)
    {
        foreach (var home in doc.Progress.RanchHomes.Where(home => home.Kind == "Coop" && home.LevelOn(doc.GameDay) >= 2))
        {
            string room = RanchRoomName(home, doc.GameDay);
            var objects = doc.Progress.PlacedObjects;
            if (objects.Any(placed => placed.ItemId == IncubatorId && placed.Location == room &&
                                      placed.X == CoopIncubatorX && placed.Y == CoopIncubatorY)) continue;
            // Coop.upgrade moved what stood there to (14, 8) first.
            MoveObject(objects, room, CoopIncubatorX, CoopIncubatorY, 14, 8);
            objects.Add(new PlacedObject(Guid.NewGuid(), IncubatorId, room, CoopIncubatorX, CoopIncubatorY));
        }
    }

    /// <summary>GameLocation.moveObject: only when something stands there and the target is free.</summary>
    private static void MoveObject(List<PlacedObject> objects, string room, int x, int y, int toX, int toY)
    {
        int index = objects.FindIndex(placed => placed.Location == room && placed.X == x && placed.Y == y && !IsFloor(placed.ItemId));
        if (index < 0 || objects.Any(placed => placed.Location == room && placed.X == toX && placed.Y == toY)) return;
        objects[index] = objects[index] with { X = toX, Y = toY };
    }

    /// <summary>
    /// A building's interior is named after its level ("Coop2_&lt;id&gt;"): on the morning an upgrade
    /// is finished, what was placed in the old interior moves into the new one with the moves of
    /// Coop.upgrade / Barn.upgrade.
    /// </summary>
    private static void MoveEquipmentIntoUpgrades(StateDocument doc)
    {
        var objects = doc.Progress.PlacedObjects;
        foreach (var home in doc.Progress.RanchHomes.Where(home => home.Kind is "Coop" or "Barn"))
        {
            int level = home.LevelOn(doc.GameDay);
            if (level < 2) continue;
            string room = RanchRoomName(home, doc.GameDay);
            for (int old = 1; old < level; old++)
            {
                string oldRoom = home.Kind + (old > 1 ? old.ToString() : "") + "_" + home.Id;
                if (!objects.Any(placed => placed.Location == oldRoom)) continue;
                for (int i = 0; i < objects.Count; i++)
                    if (objects[i].Location == oldRoom) objects[i] = objects[i] with { Location = room };
                for (int step = old + 1; step <= level; step++) UpgradeMoves(objects, room, home.Kind, step);
            }
        }
    }

    // ── Admin ("Nông trại" tab) ──────────────────────────────────────────────────────────────

    /// <summary>Admin commands for coop and barn equipment (AdminFarm "coop_*").</summary>
    private static string? AdminCoopEquipment(StateDocument doc, GameDb db, IItemCatalog catalog, AdminFarmRequest input)
    {
        switch (input.Id)
        {
            case "coop_build":
            {
                // A finished Coop / Barn of the chosen level whose door is just above the farmer.
                if (input.Name is not ("Coop" or "Barn")) return "Chọn chuồng gà hoặc chuồng bò.";
                int level = Math.Clamp(input.Points, 1, 3);
                var footprint = FootprintOf(input.Name);
                int left = input.X - footprint.DoorX, top = input.Y - footprint.Height - 1;
                if (RanchSiteError(doc, db, input.Name, left, top, Guid.Empty) is string site) return site;
                doc.Progress.RanchHomes.Add(new RanchBuilding(Guid.NewGuid(), input.Name, left, top, level, level, doc.GameDay));
                ClearGrassUnder(doc, input.Name, left, top);
                AddCoopIncubators(doc);
                return null;
            }
            case "coop_upgrade":
            {
                // Every coop and barn one level up now, with the morning moves and the Big Coop's incubator.
                var homes = doc.Progress.RanchHomes;
                bool any = false;
                for (int i = 0; i < homes.Count; i++)
                {
                    var home = homes[i];
                    int level = home.LevelOn(doc.GameDay);
                    if (home.Kind is not ("Coop" or "Barn") || level < 1 || level >= 3) continue;
                    homes[i] = home with { Level = level, TargetLevel = level + 1, ReadyDay = doc.GameDay };
                    any = true;
                }
                if (!any) return "Không có chuồng gà/chuồng bò nào nâng cấp được.";
                MoveEquipmentIntoUpgrades(doc);
                AddCoopIncubators(doc);
                return null;
            }
            case "coop_hatch_now":
            {
                var objects = doc.Progress.PlacedObjects;
                int count = 0;
                for (int i = 0; i < objects.Count; i++)
                    if (IsIncubator(objects[i].ItemId) && objects[i].Variant != null)
                    {
                        objects[i] = objects[i] with { ReadyAt = GameMinute(doc, 360) };
                        count++;
                    }
                return count == 0 ? "Không có máy ấp nào đang ấp trứng." : null;
            }
            case "coop_morning":
                AutoGrabberMorning(doc, catalog);
                AutoPetterMorning(doc);
                return null;
            case "coop_winter_night":
                HeaterEvening(doc, doc.GameDay, forceWinter: true);
                return null;
            case "coop_produce":
            {
                // Every grown animal has something ready: eggs and the like on the floor, milk and wool waiting.
                var progress = doc.Progress;
                var random = new Random(Environment.TickCount);
                for (int i = 0; i < progress.RanchAnimals.Count; i++)
                {
                    var animal = progress.RanchAnimals[i];
                    var species = SpeciesOf(animal);
                    var home = progress.RanchHomes.FirstOrDefault(item => item.Id == animal.Home);
                    if (home == null || home.LevelOn(doc.GameDay) < 1) continue;
                    animal = animal with { Age = Math.Max(animal.Age, species.Mature) };
                    string item = PickProduce(animal, species, animal.Friendship, animal.Happiness, random).Item;
                    if (species.Harvest is "pail" or "shears") animal = animal with { Produce = animal.Produce ?? item };
                    else if (species.Harvest != "dig")
                        DropInRoom(doc, home, RanchStock.Value.Plans.Single(plan => plan.Kind == home.Kind &&
                            plan.Level == home.LevelOn(doc.GameDay)), item, random);
                    progress.RanchAnimals[i] = animal;
                }
                return null;
            }
            default:
                return "Lệnh nông trại không hợp lệ.";
        }
    }

    private static void UpgradeMoves(List<PlacedObject> objects, string room, string kind, int level)
    {
        void Move(int x, int y, int toX, int toY) => MoveObject(objects, room, x, y, toX, toY);
        if (kind == "Coop" && level == 2)
        {
            Move(2, 3, 14, 8);
            Move(1, 3, 14, 7);
            Move(10, 4, 14, 4);
        }
        else if (kind == "Coop")
        {
            Move(14, 7, 21, 7);
            Move(14, 8, 21, 8);
            Move(14, 4, 20, 4);
        }
        else if (level == 2)
        {
            Move(15, 3, 18, 13);
            Move(16, 3, 19, 13);
            Move(1, 4, 20, 3);
            for (int y = 4; y < 13; y++) Move(16, y, 20, y);
        }
        else
        {
            Move(20, 3, 1, 4);
            for (int y = 6; y < 12; y++) Move(20, y, 23, y);
            Move(20, 4, 20, 13);
            Move(20, 5, 21, 13);
            Move(20, 12, 22, 13);
        }
    }
}
