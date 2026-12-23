using DailyEvents;

/// <summary>
/// The valley's little secrets:
/// <list type="bullet">
/// <item>Town trash cans (Town.checkAction, Buildings tile 78 "Garbage n"): one look a day per can,
/// trash and odd finds, rarely the Garbage Hat; a villager who sees it is not amused (Linus is).</item>
/// <item>The Statue of Uncertainty in the Sewer ("DogStatue", "professionForget_*"): 10,000g to forget a
/// skill's professions and choose them again that night.</item>
/// <item>The three pillars in the Calico Desert ("legendarySword" TouchAction at 37, 11): stepping there
/// holding a Prismatic Shard turns it into the Galaxy Sword, once.</item>
/// <item>Old Master Cannoli in the Secret Woods (Woods.statueAnimation): a Sweet Gem Berry for a Stardrop, once.</item>
/// <item>Random night events (Utility.pickFarmEvent): the crop fairy, the witch (a Void Egg in a Big or
/// Deluxe Coop), a meteorite, a Stone Owl and, once from year 2, a Strange Capsule.</item>
/// </list>
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string GalaxySwordFlag = "galaxySword", CannoliFlag = "CF_Statue", CapsuleFlag = "Got_Capsule",
        CapsuleBrokenFlag = "Capsule_Broken";
    private const int RespecPrice = 10_000;
    private const int TrashCanCount = 8;
    private const int CapsuleMinutes = 24000 - 600;
    /// <summary>Utility.pickFarmEvent: DaysPlayed 31.</summary>
    private const int EarthquakeDay = 31;

    // Town.tbin "Garbage" tiles in the order of the original's garbageChecked indices.
    internal static readonly (int X, int Y)[] TrashCans =
        [(13, 86), (19, 89), (56, 85), (108, 91), (97, 80), (47, 70), (52, 63), (110, 56)];
    internal static readonly (int X, int Y) GalaxyPillarTile = (37, 11);
    internal static readonly (int X, int Y)[] DogStatueTiles = [(7, 20), (8, 20)];
    // Woods.tbin: Old Master Cannoli stands at 8-9, 6-7 (checkAction at tile 8/9, 7).
    internal static readonly (int X, int Y)[] CannoliTiles = [(8, 6), (9, 6), (8, 7), (9, 7)];

    private static readonly HashSet<string> TrashChildren = new(StringComparer.Ordinal) { "Jas", "Vincent" };
    private static readonly HashSet<string> TrashTeens = new(StringComparer.Ordinal)
        { "Abigail", "Alex", "Haley", "Sam", "Sebastian", "Maru" };

    private static void MapSecrets(WebApplication app)
    {
        app.MapPost("/api/game/secrets/trash", async (HttpRequest request, TrashCanRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => CheckTrashCan(doc, db, catalog, input)));

        app.MapPost("/api/game/secrets/dog-statue", async (HttpRequest request, DogStatueRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ForgetProfessions(doc, input.Skill)));

        app.MapPost("/api/game/secrets/galaxy-sword", async (HttpRequest request, SecretItemRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => TakeGalaxySword(doc, catalog, input.Slot)));

        app.MapPost("/api/game/secrets/cannoli", async (HttpRequest request, SecretItemRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => FeedCannoli(doc, catalog, input.Slot)));
    }

    private static SecretsState Secrets(StateDocument doc) => doc.Progress.Secrets ??= new SecretsState();

    // ----- Trash cans -----

    private static string? CheckTrashCan(StateDocument doc, GameDb db, IItemCatalog catalog, TrashCanRequest input)
    {
        if (input.Can is < 0 or >= TrashCanCount) return "Thùng rác không hợp lệ.";
        var (x, y) = TrashCans[input.Can];
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Town", x, y, 3f)) return "Hãy lại gần thùng rác hơn.";
        var secrets = Secrets(doc);
        if (secrets.TrashDay != doc.GameDay)
        {
            secrets.TrashDay = doc.GameDay;
            secrets.TrashMask = 0;
        }
        if ((secrets.TrashMask & (1 << input.Can)) != 0) return "Thùng rác này đã bị lục rồi.";

        var find = RollTrashCan(doc, catalog, input.Can, secrets.TrashCansChecked + 1);
        // The find goes in the bag; without room it is not taken and the can stays unchecked.
        if (find.ItemId != null)
        {
            if (!catalog.TryGet(find.ItemId, out var item)) find = find with { ItemId = null };
            else if (!CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
            else Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
        }
        secrets.TrashMask |= 1 << input.Can;
        secrets.TrashCansChecked++;

        // Utility.isThereAFarmerOrCharacterWithinDistance(7): the villager the client saw nearby.
        string? witness = null;
        int friendship = 0;
        if (!string.IsNullOrWhiteSpace(input.Witness) && input.Witness.Length <= 32 &&
            input.Witness.All(c => char.IsLetter(c) || c is ' ' or '.'))
        {
            witness = input.Witness.Trim();
            friendship = witness == "Linus" ? 5 : -25;
            AdjustFriendship(doc, db, witness, friendship);
        }
        secrets.LastTrash = new TrashFind(doc.GameDay, input.Can, find.ItemId, find.Kind, witness,
            witness == null ? null : witness == "Linus" ? "linus" : TrashChildren.Contains(witness) ? "child" :
                TrashTeens.Contains(witness) ? "teen" : "adult");
        return null;
    }

    private sealed record TrashRoll(string? ItemId, string Kind);

    /// <summary>Town.checkAction for a Garbage tile: the find of can <paramref name="can"/> today.</summary>
    private static TrashRoll RollTrashCan(StateDocument doc, IItemCatalog catalog, int can, int checkedTotal)
    {
        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, 777 + can * 77));
        double luck = LuckOf(doc);
        bool crit = checkedTotal > 20 && random.NextDouble() < 0.01;
        bool hat = checkedTotal > 20 && random.NextDouble() < 0.002;
        if (hat) return new TrashRoll("hat_66", "hat");
        if (!crit && random.NextDouble() >= 0.2 + luck) return new TrashRoll(null, "empty");
        int index = random.Next(10) switch
        {
            0 => 168,
            1 => 167,
            2 => 170,
            3 => 171,
            4 => 172,
            5 => 216,
            6 => SeasonalItems.RandomItemFromSeason(QuestContextFor(doc, catalog), x(can) * 653 + y(can) * 777),
            7 => 403,
            8 => 309 + random.Next(3),
            _ => 153
        };
        if (can == 3 && random.NextDouble() < 0.2 + luck) index = random.NextDouble() < 0.05 ? 749 : 535;
        if (can == 4 && random.NextDouble() < 0.2 + luck) index = 378 + random.Next(3) * 2;
        if (can == 5 && random.NextDouble() < 0.2 + luck)
        {
            int dish = DishOfTheDay(doc).Index;
            index = dish != 217 ? dish : 216;
        }
        if (can == 6 && random.NextDouble() < 0.2 + luck) index = 223;
        // The Joja can: Joja Cola until the center opens, then corn and tickets once the movie theater stands there.
        if (can == 7 && random.NextDouble() < 0.2)
        {
            var milestones = doc.Progress.Milestones;
            if (!milestones.Seen.Contains("community_opening")) index = 167;
            if (milestones.MailReceived(MovieTheaterFlag, doc.GameDay) && !milestones.MailReceived(JojaTheaterFlag, doc.GameDay))
                index = random.NextDouble() >= 0.25 ? 270 : 809;
        }
        return new TrashRoll(ResolveObjectId(catalog, index), crit ? "crit" : "item");

        static int x(int c) => TrashCans[c].X;
        static int y(int c) => TrashCans[c].Y;
    }

    /// <summary>The bag id of a Data/ObjectInformation index ("object_N" or its named id).</summary>
    private static string? ResolveObjectId(IItemCatalog catalog, int index)
    {
        foreach (string id in new[] { ObjectItemIds.ForIndex(index), "object_" + index })
            if (catalog.TryGet(id, out var item)) return item.Id;
        return null;
    }

    // ----- The Statue of Uncertainty -----

    /// <summary>GameLocation.canRespec: level 5 reached and neither its 5 nor its 10 waits in newLevels.</summary>
    private static bool CanRespec(StateDocument doc, int skill) =>
        GameProgression.LevelFromExperience(doc.SkillExperience[skill]) >= 5 &&
        !doc.Progress.NewLevels.Contains(new(skill, 5)) && !doc.Progress.NewLevels.Contains(new(skill, 10));

    private static string? ForgetProfessions(StateDocument doc, int skill)
    {
        if (skill is < 0 or > 4) return "Kỹ năng không hợp lệ.";
        if (!DogStatueTiles.Any(tile => WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Sewer", tile.X, tile.Y, 3f)))
            return "Hãy lại gần bức tượng hơn.";
        if (GameProgression.LevelFromExperience(doc.SkillExperience[skill]) < 5)
            return "Bạn chưa có nghề nào của kỹ năng này.";
        // professionForget_*: already forgotten tonight (newLevels still holds its levels).
        if (!CanRespec(doc, skill)) return "Bạn đã quên nghề của kỹ năng này rồi. Hãy chọn lại khi đi ngủ.";
        if (doc.Money < RespecPrice) return "Bạn không đủ tiền.";
        doc.Spend(RespecPrice, MoneyReason.Service);
        doc.Progress.Professions.RemoveWhere(id => id / 6 == skill);
        // professionForget_*: the night asks for level 5 (and 10) again.
        int level = GameProgression.LevelFromExperience(doc.SkillExperience[skill]);
        doc.Progress.NewLevels.Add(new(skill, 5));
        if (level >= 10) doc.Progress.NewLevels.Add(new(skill, 10));
        return null;
    }

    // ----- The Galaxy Sword -----

    private static string? TakeGalaxySword(StateDocument doc, IItemCatalog catalog, int slot)
    {
        var seen = doc.Progress.Milestones.Seen;
        if (seen.Contains(GalaxySwordFlag)) return "Không có gì xảy ra.";
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Desert", GalaxyPillarTile.X, GalaxyPillarTile.Y, 1.5f))
            return "Hãy đứng giữa ba cột đá.";
        string shard = ResolveObjectId(catalog, 74) ?? "object_74";
        var stack = doc.Inventory.Find(s => s.Slot == slot && s.ItemId == shard && s.Amount > 0);
        if (stack == null) return "Hãy cầm một viên Prismatic Shard trên tay.";
        if (!catalog.TryGet("weapon_4", out var sword)) return "Galaxy Sword chưa được cấu hình.";
        stack.Amount--;
        if (stack.Amount == 0) doc.Inventory.Remove(stack);
        if (!CanAdd(doc.Inventory, sword.Id, 1, sword.MaxStack, doc.BagSize))
        {
            Add(doc.Inventory, shard, 1, 999, doc.BagSize);
            return "Túi đồ đã đầy.";
        }
        Add(doc.Inventory, sword.Id, 1, sword.MaxStack, doc.BagSize);
        seen.Add(GalaxySwordFlag);
        return null;
    }

    // ----- Old Master Cannoli -----

    private static string? FeedCannoli(StateDocument doc, IItemCatalog catalog, int slot)
    {
        var seen = doc.Progress.Milestones.Seen;
        if (seen.Contains(CannoliFlag)) return "Bức tượng đã nhận quà rồi.";
        if (!CannoliTiles.Any(tile => WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Woods", tile.X, tile.Y, 3f)))
            return "Hãy lại gần bức tượng hơn.";
        string berry = ResolveObjectId(catalog, 417) ?? "object_417";
        var stack = doc.Inventory.Find(s => s.Slot == slot && s.ItemId.Split('@')[0] == berry && s.Amount > 0);
        if (stack == null) return "Hãy cầm một quả Sweet Gem Berry trên tay.";
        if (!catalog.TryGet(StardropId, out var stardrop)) return "Stardrop chưa được cấu hình.";
        stack.Amount--;
        if (stack.Amount == 0) doc.Inventory.Remove(stack);
        if (!CanAdd(doc.Inventory, stardrop.Id, 1, stardrop.MaxStack, doc.BagSize))
        {
            Add(doc.Inventory, stack.ItemId, 1, 999, doc.BagSize);
            return "Túi đồ đã đầy.";
        }
        Add(doc.Inventory, stardrop.Id, 1, stardrop.MaxStack, doc.BagSize);
        seen.Add(CannoliFlag);
        return null;
    }

    // ----- Random night events -----

    /// <summary>
    /// Utility.pickFarmEvent's random part, for the night that ends on the morning of <paramref name="day"/>:
    /// 1% the fairy (not in winter), 1% the witch, 1% a meteorite, 0.5% an owl, 0.8% the capsule (year 2+, once).
    /// An event that finds nothing to do (no crops, no big coop, no room) does not happen.
    /// </summary>
    private static bool RandomFarmEvent(StateDocument doc, List<FarmCropState> crops, int day, GameDb? db = null, bool rain = false)
    {
        var random = new Random(HashCode.Combine(doc.UserId, day, 6132));
        var date = new FarmDate(day);
        string? kind = null;
        if (random.NextDouble() < 0.01 && date.Season != "winter") kind = "fairy";
        else if (random.NextDouble() < 0.01) kind = "witch";
        else if (random.NextDouble() < 0.01) kind = "meteorite";
        else if (random.NextDouble() < 0.005) kind = "owl";
        else if (random.NextDouble() < 0.008 && date.Year > 1 && !doc.Progress.Milestones.Seen.Contains(CapsuleFlag))
            kind = "capsule";
        return kind != null && TryFarmEvent(doc, crops, day, kind, random, db, rain);
    }

    /// <summary>Runs one night event (also used by the admin panel); false when it finds nothing to do.</summary>
    private static bool TryFarmEvent(StateDocument doc, List<FarmCropState> crops, int day, string kind, Random random, GameDb? db = null, bool rain = false)
    {
        var secrets = Secrets(doc);
        switch (kind)
        {
            case "fairy":
                if (FairyVisit(doc, crops, day, won: false, rain) == 0) return false;
                secrets.LastFarmEvent = new FarmEventRecord(day, kind, doc.Progress.LastFairyVisit!.TileX,
                    doc.Progress.LastFairyVisit.TileY);
                return true;
            case "witch":
            {
                // WitchEvent.setUp: a Big or Deluxe Coop that is not full (80% each, the last one wins).
                RanchBuilding? target = null;
                foreach (var home in doc.Progress.RanchHomes)
                {
                    int level = home.LevelOn(day);
                    if (home.Kind != "Coop" || level < 2) continue;
                    int animals = doc.Progress.RanchAnimals.Count(animal => animal.Home == home.Id);
                    int objects = doc.Progress.RanchProducts.Count(product => product.Location == home.Id.ToString());
                    if (animals < level * 4 && objects < 50 && random.NextDouble() < 0.8) target = home;
                }
                if (target == null) return false;
                var plan = RanchStock.Value.Plans.Single(plan => plan.Kind == target.Kind && plan.Level == target.LevelOn(day));
                int before = doc.Progress.RanchProducts.Count;
                DropInRoom(doc, target, plan, "object_305", random);
                if (doc.Progress.RanchProducts.Count == before) return false;
                secrets.LastFarmEvent = new FarmEventRecord(day, kind, target.X, target.Y);
                return true;
            }
            case "meteorite":
            {
                // SoundInTheNightEvent(1): one try for a 2x2 spot, x 5..width-20, y 5..height-4, open but for terrain features
                // (tilled soil and its crop, grass), which it destroys.
                var (width, height, _) = FarmDebrisTiles.Value;
                if (width < 30 || height < 10) return false;
                int x = random.Next(5, width - 20), y = random.Next(5, height - 4);
                var soil = doc.Progress.FarmSoil;
                var debris = doc.Progress.FarmDebris;
                var burnt = new List<(int Key, FarmSoilTile Soil)>();
                var grass = debris.Where(item => item.Kind == "grass" && item.X - x is 0 or 1 && item.Y - y is 0 or 1).ToList();
                for (int dx = 0; dx <= 1; dx++)
                for (int dy = 0; dy <= 1; dy++)
                {
                    var stored = StoredCropTile("Farm", x + dx, y + dy);
                    if (soil.Remove(FarmTileKey(stored.X, stored.Y), out var tile)) burnt.Add((FarmTileKey(stored.X, stored.Y), tile));
                }
                debris.RemoveAll(grass.Contains);
                bool clear = true;
                for (int dx = 0; dx <= 1 && clear; dx++)
                for (int dy = 0; dy <= 1 && clear; dy++)
                    clear = FarmTileFree(null, doc, x + dx, y + dy);
                if (!clear)
                {
                    foreach (var (key, tile) in burnt) soil[key] = tile;
                    debris.AddRange(grass);
                    return false;
                }
                var keys = burnt.Select(tile => tile.Key).ToHashSet();
                foreach (var crop in crops.Where(crop => keys.Contains(FarmTileKey(crop.TileX, crop.TileY))).ToArray())
                    db?.FarmCropStates.Remove(crop);
                debris.Add(new FarmDebrisState { X = x, Y = y, Kind = "meteorite", Index = 622 });
                secrets.LastFarmEvent = new FarmEventRecord(day, kind, x, y);
                return true;
            }
            case "owl" or "capsule":
            {
                // SoundInTheNightEvent(3 / 0): 50 tries for a clear placeable tile.
                var (width, height, _) = FarmDebrisTiles.Value;
                if (width < 10 || height < 10) return false;
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    int x = random.Next(5, width - 4), y = random.Next(5, height - 4);
                    if (!FarmTileFree(null, doc, x, y)) continue;
                    bool owl = kind == "owl";
                    doc.Progress.PlacedObjects.Add(new PlacedObject(Guid.NewGuid(), owl ? "big_craftable_95" : "big_craftable_96",
                        "Farm", x, y, ReadyAt: owl ? 0 : MachineRules.ReadyAt(day, MachineRules.DayStart, CapsuleMinutes)));
                    if (!owl) doc.Progress.Milestones.Seen.Add(CapsuleFlag);
                    secrets.LastFarmEvent = new FarmEventRecord(day, kind, x, y);
                    return true;
                }
                return false;
            }
        }
        return false;
    }

    /// <summary>Object.minutesElapsed for the Strange Capsule: once its time is up it breaks open, empty.</summary>
    private static void CapsuleMorning(StateDocument doc)
    {
        long now = GameMinute(doc, MachineRules.DayStart);
        var objects = doc.Progress.PlacedObjects;
        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i].ItemId != "big_craftable_96" || objects[i].ReadyAt <= 0 || objects[i].ReadyAt > now) continue;
            objects[i] = objects[i] with { ItemId = "big_craftable_98", ReadyAt = 0 };
            doc.Progress.Milestones.Seen.Add(CapsuleBrokenFlag);
        }
    }

    /// <summary>The meteorite (ResourceClump 622): gold pickaxe or better; 6 iridium ore, 6 stone, 2 geodes.</summary>
    private static string? BreakMeteorite(StateDocument doc, IItemCatalog? catalog, FarmDebrisState debris)
    {
        if (ToolTier(doc, "pickaxe", "Pickaxe") < 3) return "Cuốc chim của bạn chưa đủ mạnh để đập thiên thạch. Cần Cuốc chim Vàng trở lên.";
        doc.Progress.FarmDebris.Remove(debris);
        string iridium = catalog != null ? ResolveObjectId(catalog, 386) ?? "object_386" : "object_386";
        string geode = catalog != null ? ResolveObjectId(catalog, 535) ?? "object_535" : "object_535";
        Drop(doc, "Farm", debris.X, debris.Y, iridium, 6);
        Drop(doc, "Farm", debris.X, debris.Y, "stone", 6);
        Drop(doc, "Farm", debris.X, debris.Y, geode, 2);
        return null;
    }
}

/// <summary>Trash cans, night events and the farmer's last secret find (Secrets.cs). Null on old saves.</summary>
public sealed class SecretsState
{
    /// <summary>Game1.stats "trashCansChecked".</summary>
    public int TrashCansChecked { get; set; }
    /// <summary>Town.garbageChecked for <see cref="TrashDay"/>: one bit per can.</summary>
    public int TrashDay { get; set; }
    public int TrashMask { get; set; }
    public TrashFind? LastTrash { get; set; }
    /// <summary>What the Trash Bear has been given: "trashBear1" to "trashBear3", then "trashBearDone" (4).</summary>
    public int TrashBear { get; set; }
    /// <summary>The last random night event, played before waking on its morning.</summary>
    public FarmEventRecord? LastFarmEvent { get; set; }
}

/// <summary>What a trash can held: the item (null: nothing), "item"/"crit"/"hat"/"empty", and who saw it.</summary>
public sealed record TrashFind(int Day, int Can, string? ItemId, string Kind, string? Witness, string? WitnessAge);

/// <summary>A random night event: "fairy", "witch", "meteorite", "owl", "capsule" or "earthquake", and the tile it happened at.</summary>
public sealed record FarmEventRecord(int Day, string Kind, int TileX, int TileY);

public sealed record TrashCanRequest(Guid RequestId, int Can, string? Witness);
public sealed record DogStatueRequest(Guid RequestId, int Skill);
public sealed record SecretItemRequest(Guid RequestId, int Slot);
