using System.Globalization;
using System.Text.Json;
using DailyEvents;

/// <summary>A shop's item: price, stock left (-1 unlimited), a barter item and a recipe it teaches.</summary>
public sealed record ShopListing(int Price, int Limit = -1, string? TradeItem = null, int TradeAmount = 0,
    string? Recipe = null, bool Cooking = false);

/// <summary>An item the farmer sold to Pierre or Willy, back on their shelf from the next day (ShopLocation).</summary>
public sealed class ShopShelfItem
{
    public string Shop { get; set; } = "";
    public string ItemId { get; set; } = "";
    public int Amount { get; set; }
    public int Price { get; set; }
    /// <summary>The day it was sold: on sale from the next morning (itemsToStartSellingTomorrow).</summary>
    public int SoldDay { get; set; }
    public bool OnShelf { get; set; }
}

/// <summary>
/// The town's shops as in 1.5: SeedShop.shopStock (Pierre), Utility.getJojaStock, getSaloonStock (Gus),
/// getHospitalStock (Harvey), getAnimalShopStock (Marnie), getFishShopStock (Willy), Sewer.getShadowShopStock
/// (Krobus), GameLocation.sandyShopStock (Sandy), Desert.getDesertMerchantTradeStock, the Forest's
/// travelling cart (Utility.getTravelingMerchantStock), the Hat Mouse (Utility.getHatStock) and the
/// ice cream stand; which categories each shop buys (ShopMenu.setUpStoreForContext), the days the
/// doors stay shut (lockedDoorWarp) and the items Pierre and Willy resell (ShopLocation).
/// </summary>
public static partial class GameStateEndpoints
{
    internal const string TravelerShop = "Traveler", HatMouseShop = "HatMouse", DesertTraderShop = "DesertTrader",
        IceCreamShop = "IceCream", MarlonRecoveryShop = "MarlonRecovery";

    private static readonly string[] AllTownShops =
    [
        "Pierre", "JojaMart", "Clint", "Robin", "Marlon", "Marnie", "Willy", "Gus", "Harvey", "Sandy", "Dwarf",
        "Krobus", TravelerShop, HatMouseShop, DesertTraderShop, IceCreamShop, MarlonRecoveryShop
    ];

    internal static bool IsKnownShop(string? shop) =>
        shop != null && (AllTownShops.Contains(shop) || FestivalShops.IsFestivalShop(shop));

    /// <summary>
    /// A fixed number per farm, for rolls nobody may foresee from another account (geodes, shelf sales). The
    /// shops' daily picks use ShopWorldSeed, the same for everyone.
    /// </summary>
    private static int ShopGameSeed(StateDocument doc) =>
        (BitConverter.ToInt32(doc.UserId.ToByteArray(), 0) & 0x7fffffff) / 2;

    private static int ObjectPrice(int index) => GameObjectData.TryGet(index, out var info) ? info.Price : 0;

    // Object.salePrice: twice the Data/ObjectInformation price.
    private static int SalePriceOf(int index) => ObjectPrice(index) * 2;

    private static string ObjectId(int index) => ObjectItemIds.ForIndex(index);

    private static int DayOfWeek(FarmDate date) => date.DayOfSeason % 7; // 1 Mon .. 6 Sat, 0 Sun

    /// <summary>GameLocation.AreStoresClosedForFestival: a festival that starts before 19:00 shuts the town's doors.</summary>
    internal static bool StoresClosedForFestival(int gameDay)
    {
        var date = new FarmDate(gameDay);
        return EventCalendar.Value.On(date).Any(entry => entry.kind == "festival" && entry.id != "night_market" &&
            entry.IsDue(date) && entry.start < 1900);
    }

    /// <summary>Why the shop cannot trade today (Vietnamese), or null when it is open.</summary>
    private static string? ShopClosedReason(StateDocument doc, string shop)
    {
        var date = new FarmDate(doc.GameDay);
        bool townDoor = shop is "Pierre" or "JojaMart" or "Clint" or "Robin" or "Marlon" or "Marnie" or "Willy" or
            "Gus" or "Harvey" or MarlonRecoveryShop;
        if (townDoor && StoresClosedForFestival(doc.GameDay))
            return "Cửa khóa rồi. Có vẻ mọi người đều đi dự lễ hội.";
        switch (shop)
        {
            case "Pierre" when DayOfWeek(date) == 3 && !doc.Progress.Milestones.Seen.Contains("community_opening"):
                return "Cửa hàng của Pierre đóng cửa vào thứ Tư.";
            case "JojaMart" when doc.Progress.Milestones.Seen.Contains("community_opening"):
                return "JojaMart đã đóng cửa.";
            case TravelerShop when date.DayOfSeason % 7 % 5 != 0:
                return "Hôm nay xe hàng rong không ghé khu rừng.";
            case DesertTraderShop when date.SeasonIndex == 3 && date.DayOfSeason is >= 15 and <= 17:
                return "Người buôn sa mạc đã đi vắng. Hãy quay lại sau nhé.";
            case IceCreamShop when date.SeasonIndex != 1:
                return "Quầy kem chỉ bán vào mùa hè.";
            case HatMouseShop when doc.Progress.Achievements.Count == 0:
                return "Một căn nhà bỏ hoang. Hình như có gì đó sống bên trong...";
            case "Dwarf" when !doc.Progress.Milestones.Seen.Contains("canUnderstandDwarves"):
                return "Người lùn nói một thứ tiếng bạn không hiểu.";
            case "Krobus" when !doc.Progress.Milestones.Seen.Contains("rustyKey"):
                return "Cửa cống đã khóa.";
        }
        return null;
    }

    /// <summary>Everything the shop sells this farmer today, before stock already bought is taken off.</summary>
    private static Dictionary<string, ShopListing> ShopListings(StateDocument doc, string shop, IItemCatalog catalog)
    {
        var listings = shop switch
        {
            "Pierre" => PierreStock(doc, catalog),
            "JojaMart" => JojaStock(doc),
            "Gus" => SaloonStock(doc),
            "Harvey" => new() { [ObjectId(349)] = new(1000), [ObjectId(351)] = new(1000) },
            IceCreamShop => new() { [ObjectId(233)] = new(250) },
            "Sandy" => SandyStock(doc),
            "Krobus" => KrobusStock(doc),
            DesertTraderShop => DesertTradeStock(doc),
            HatMouseShop => HatStock(doc),
            TravelerShop => TravelingMerchantListing(doc, catalog)
                .ToDictionary(pair => pair.Key, pair => new ShopListing(pair.Value.Price, pair.Value.Limit)),
            "Marnie" => MarnieStock(doc),
            "Willy" => WillyStock(doc, catalog),
            "Dwarf" => DwarfListings(doc, catalog),
            MarlonRecoveryShop => RecoveryStock(doc, catalog),
            _ => MerchantStock(shop, doc, catalog).ToDictionary(pair => pair.Key, pair => new ShopListing(pair.Value))
        };
        if (shop is TravelerShop && !KnowsCrafting(doc, "Wedding Ring"))
            listings[RecipeId(ObjectId(801))] = new(500, 1, Recipe: "Wedding Ring");
        var result = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        foreach (var (id, listing) in listings)
        {
            string itemId = id.StartsWith("recipe_", StringComparison.Ordinal) ? id[7..] : ListedItemId(id);
            if (listing.Price < 0 || listing.Price == 0 && listing.TradeItem == null) continue;
            // Willy's rod upgrades are not catalog items: the rod in the bag is upgraded in place.
            if (listing.Recipe == null && !itemId.StartsWith("rod_", StringComparison.Ordinal) &&
                !catalog.TryGet(itemId, out _)) continue;
            if (listing.TradeItem != null && !catalog.TryGet(listing.TradeItem, out _)) continue;
            result[id] = listing;
        }
        return result;
    }

    private static string RecipeId(string itemId) => "recipe_" + itemId;

    /// <summary>Utility.getAdventureRecoveryStock: each lost stack whole, at the sell-to-store price of all of it.</summary>
    private static Dictionary<string, ShopListing> RecoveryStock(StateDocument doc, IItemCatalog catalog)
    {
        // Each lost stack is its own row, as Farmer.itemsLostLastDeath keeps the Item objects apart.
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        var lost = doc.Progress.ItemsLostLastDeath;
        for (int i = 0; i < lost.Count; i++)
            if (catalog.TryGet(lost[i].ItemId, out var item))
                stock[LostKey(i, lost[i].ItemId)] = new(Math.Max(1, LostItemPrice(doc, item, catalog)) * lost[i].Amount, lost[i].Amount);
        return stock;
    }

    /// <summary>Utility.getSellToStorePriceOfItem for one: guild gear has its own resale price.</summary>
    private static int LostItemPrice(StateDocument doc, ItemDefinition item, IItemCatalog catalog) =>
        IsGuildGear(item.Id) ? GuildResalePrice(item) : SalePrice(doc, item, catalog);

    private static string LostKey(int index, string itemId) => $"lost{index}:{itemId}";

    /// <summary>The item id behind a listing key ("recipe_", "shelf:" and lost-item keys carry a prefix).</summary>
    private static string ListedItemId(string key) =>
        key.StartsWith("shelf:", StringComparison.Ordinal) ? key[6..] :
        key.StartsWith("lost", StringComparison.Ordinal) && key.IndexOf(':') is int colon and > 4 ? key[(colon + 1)..] : key;

    private static bool KnowsCrafting(StateDocument doc, string recipe) =>
        doc.Progress.LearnedShopRecipes.Contains(recipe) || doc.Progress.CraftedRecipes.Contains(recipe);

    /// <summary>SeedShop.addStock: the item's own price, x1.5 out of season with Pierre's stocklist.</summary>
    private static void PierreAdd(Dictionary<string, ShopListing> stock, StateDocument doc, FarmDate date, int index,
        int buyPrice = -1, int season = -1)
    {
        float multiplier = 2f;
        int price = buyPrice;
        if (buyPrice == -1)
        {
            price = SalePriceOf(index);
            multiplier = 1f;
        }
        if (season >= 0 && season != date.SeasonIndex)
        {
            if (!doc.Progress.Milestones.Seen.Contains("PierreStocklist")) return;
            multiplier *= 1.5f;
        }
        int final = (int)(price * multiplier);
        string id = ObjectId(index);
        // A seed sold in two seasons keeps the cheaper price.
        if (stock.TryGetValue(id, out var existing))
        {
            if (final < existing.Price) stock[id] = existing with { Price = final };
            return;
        }
        stock[id] = new(final);
    }

    /// <summary>SeedShop.shopStock.</summary>
    private static Dictionary<string, ShopListing> PierreStock(StateDocument doc, IItemCatalog catalog)
    {
        var date = new FarmDate(doc.GameDay);
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        void Add(int index, int price = -1, int season = -1) => PierreAdd(stock, doc, date, index, price, season);
        foreach (int index in new[] { 472, 473, 474, 475, 427, 477, 429 }) Add(index, season: 0);
        if (date.Year > 1) { Add(476, season: 0); Add(273, season: 0); }
        foreach (int index in new[] { 479, 480, 481, 482, 483, 484, 453, 455, 302, 487 }) Add(index, season: 1);
        Add(431, 100, 1);
        if (date.Year > 1) Add(485, season: 1);
        foreach (int index in new[] { 490, 487, 488, 491, 492, 493, 483 }) Add(index, season: 2);
        Add(431, 100, 2);
        foreach (int index in new[] { 425, 299, 301 }) Add(index, season: 2);
        if (date.Year > 1) Add(489, season: 2);
        Add(297);
        if (!KnowsCrafting(doc, "Grass Starter")) stock[RecipeId(ObjectId(297))] = new(1000, 1, Recipe: "Grass Starter");
        foreach (int index in new[] { 245, 246, 423, 247, 419 }) Add(index);
        if (doc.GameDay >= 15) { Add(368, 50); Add(370, 50); Add(465, 50); }
        if (date.Year > 1) { Add(369, 75); Add(371, 75); Add(466, 75); }
        // The wallpaper and flooring of the day are left out: the game has no wallpaper yet.
        stock["furniture_1308"] = new(FurniturePrice(1308));
        Add(628, 1700); Add(629, 1000); Add(630, 2000); Add(631, 3000); Add(632, 3000); Add(633, 2000);
        AddShelf(stock, doc, "Pierre", catalog);
        // hasAFriendWithHeartLevel(8, datablesOnly: true).
        if (Datables.Any(name => doc.Progress.FriendshipPoints.GetValueOrDefault(name) >= 2000)) Add(458);
        return stock;
    }

    private static readonly string[] Datables =
        ["Alex", "Elliott", "Harvey", "Sam", "Sebastian", "Shane", "Abigail", "Emily", "Haley", "Leah", "Maru", "Penny"];

    /// <summary>Utility.getJojaStock: x2.5 the object's price, x2 for Joja members.</summary>
    private static Dictionary<string, ShopListing> JojaStock(StateDocument doc)
    {
        var date = new FarmDate(doc.GameDay);
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        float multiplier = doc.Progress.Milestones.Seen.Contains(JojaMemberFlag) ? 2f : 2.5f;
        void Add(int index) => stock[ObjectId(index)] = new((int)(ObjectPrice(index) * multiplier));
        if (doc.Progress.Milestones.Seen.Contains(JojaOpeningId)) stock["big_craftable_272"] = new(50000);
        stock[ObjectId(167)] = new(75);
        stock["furniture_1609"] = new(500);
        int[] seasonal = date.SeasonIndex switch
        {
            0 => [472, 473, 474, 475, 427, 429, 477],
            1 => [480, 482, 483, 484, 479, 302, 453, 455],
            2 => [487, 488, 483, 490, 299, 301, 492, 491, 493],
            _ => []
        };
        foreach (int index in seasonal) Add(index);
        if (date.SeasonIndex is 1 or 2) stock[ObjectId(431)] = new((int)(50 * multiplier));
        if (date.SeasonIndex == 2) Add(425);
        foreach (int index in new[] { 297, 245, 246, 423 }) Add(index);
        return stock;
    }

    private static readonly int[] ForbiddenDishes = [346, 196, 216, 224, 206, 395, 217];

    /// <summary>
    /// Game1.dishOfTheDay: a dish from 194..239 and a stack of 1..3 (rarely up to 13), with the night's random
    /// (Game1.cs:6605: uniqueID / 100 + DaysPlayed * 10 + 1, then one Next per day of the month). The host's
    /// StepsTaken is left out: each farmer walks their own steps and the dish is the same for everyone.
    /// </summary>
    private static (int Index, int Stack) DishOfTheDay(StateDocument doc)
    {
        var random = new Random(unchecked(WorldGameId / 100 + doc.GameDay * 10 + 1));
        for (int day = new FarmDate(doc.GameDay).DayOfSeason; day > 0; day--) random.Next();
        int index = random.Next(194, 240);
        while (ForbiddenDishes.Contains(index)) index = random.Next(194, 240);
        int stack = random.Next(1, 4 + (random.NextDouble() < 0.08 ? 10 : 0));
        return (index, stack);
    }

    private static readonly (string Name, int Index, int Price)[] SaloonRecipes =
    [
        ("Hashbrowns", 210, 50), ("Omelet", 195, 100), ("Pancakes", 211, 100), ("Bread", 216, 100),
        ("Tortilla", 229, 100), ("Pizza", 206, 150), ("Maki Roll", 228, 300), ("Cookies", 223, 300),
        ("Triple Shot Espresso", 253, 5000)
    ];

    /// <summary>Utility.getSaloonStock.</summary>
    private static Dictionary<string, ShopListing> SaloonStock(StateDocument doc)
    {
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        foreach (int index in new[] { 346, 196, 216, 224, 206, 395 }) stock[ObjectId(index)] = new(SalePriceOf(index));
        var known = KnownCookingRecipes(doc);
        foreach (var recipe in SaloonRecipes)
        {
            // Cookies wait for Evelyn's cookie event (19).
            if (known.Contains(recipe.Name) || recipe.Name == "Cookies" && !doc.Progress.Milestones.Seen.Contains("19"))
                continue;
            stock[RecipeId(ObjectId(recipe.Index))] = new(recipe.Price, 1, Recipe: recipe.Name, Cooking: true);
        }
        var dish = DishOfTheDay(doc);
        stock.TryAdd(ObjectId(dish.Index), new(SalePriceOf(dish.Index), dish.Stack));
        return stock;
    }

    /// <summary>GameLocation.sandyShopStock (1.5).</summary>
    private static Dictionary<string, ShopListing> SandyStock(StateDocument doc)
    {
        var date = new FarmDate(doc.GameDay);
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal)
        {
            [ObjectId(802)] = new(150), [ObjectId(478)] = new(SalePriceOf(478)), [ObjectId(486)] = new(SalePriceOf(486)),
            [ObjectId(494)] = new(SalePriceOf(494)), [ObjectId(196)] = new(SalePriceOf(196))
        };
        switch (date.DayOfSeason % 7)
        {
            case 0: stock[ObjectId(233)] = new(SalePriceOf(233)); break;
            case 1: stock[ObjectId(88)] = new(400, 10); break;
            case 2: stock[ObjectId(90)] = new(SalePriceOf(90)); break;
            case 3: stock[ObjectId(749)] = new(1000, 3); break;
            case 4: stock[ObjectId(466)] = new(SalePriceOf(466)); break;
            case 5: stock[ObjectId(340)] = new(SalePriceOf(340)); break;
            case 6: stock[ObjectId(371)] = new(200); break;
        }
        var random = new Random(unchecked(doc.GameDay + ShopWorldSeed));
        stock["shirt_" + (1000 + random.Next(127)).ToString(CultureInfo.InvariantCulture)] = new(1000);
        stock["furniture_2655"] = new(700);
        switch (date.DayOfSeason % 7)
        {
            case 0: stock["furniture_2720"] = new(3000); break;
            case 1: stock["furniture_2802"] = new(2000); break;
            case 2: stock["furniture_" + (2734 + random.Next(4) * 2).ToString(CultureInfo.InvariantCulture)] = new(500); break;
            case 3: stock["furniture_2584"] = new(5000); break;
            case 4: stock["furniture_2794"] = new(2500); break;
            case 5: stock["furniture_2784"] = new(2500); break;
            case 6: stock["furniture_2748"] = new(500); stock["furniture_2812"] = new(500); break;
        }
        return stock;
    }

    /// <summary>Sewer.getShadowShopStock.</summary>
    private static Dictionary<string, ShopListing> KrobusStock(StateDocument doc)
    {
        var date = new FarmDate(doc.GameDay);
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal)
        {
            [ObjectId(769)] = new(100, 10), [ObjectId(768)] = new(80, 10)
        };
        var random = new Random(unchecked(doc.GameDay + ShopWorldSeed));
        switch (date.DayOfSeason % 7)
        {
            case 0: stock[ObjectId(767)] = new(30, 10); break;
            case 1: stock[ObjectId(766)] = new(10, 50); break;
            case 2: stock[ObjectId(749)] = new(300, 1); break;
            case 3: stock[ObjectId(random.Next(698, 709))] = new(200, 5); break;
            case 4: stock[ObjectId(770)] = new(30, 10); break;
            case 5: stock[ObjectId(645)] = new(10000, 1); break;
            case 6:
                int dish = random.Next(194, 245);
                if (dish == 217) dish = 216;
                stock[ObjectId(dish)] = new(random.Next(5, 51) * 10, 5);
                break;
        }
        stock[ObjectId(305)] = new(5000);
        stock["big_craftable_34"] = new(350);
        stock["furniture_1800"] = new(20000);
        if (!doc.Progress.Milestones.Seen.Contains("CF_Sewer")) stock[ObjectId(434)] = new(20000, 1);
        if (!KnowsCrafting(doc, "Crystal Floor")) stock[RecipeId(ObjectId(333))] = new(500, 1, Recipe: "Crystal Floor");
        if (!KnowsCrafting(doc, "Wicked Statue")) stock[RecipeId("big_craftable_83")] = new(1000, 1, Recipe: "Wicked Statue");
        if (!doc.Progress.Milestones.Seen.Contains("ReturnScepter")) stock["tool_ReturnScepter"] = new(2_000_000, 1);
        return stock;
    }

    /// <summary>Desert.getDesertMerchantTradeStock: every item is paid for with other items.</summary>
    private static Dictionary<string, ShopListing> DesertTradeStock(StateDocument doc)
    {
        var date = new FarmDate(doc.GameDay);
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        void Trade(string id, int trade, int amount, int limit = -1, string? recipe = null) =>
            stock[id] = new(0, limit, ObjectId(trade), amount, recipe);
        Trade(ObjectId(275), 749, 5);
        Trade(ObjectId(261), 749, 3);
        Trade(ObjectId(253), 72, 1);
        Trade(ObjectId(226), 64, 1);
        Trade(ObjectId(288), 386, 5);
        Trade(ObjectId(287), 80, 5);
        switch (date.DayOfSeason % 7)
        {
            case 0: Trade("big_craftable_71", 70, 1); break;
            case 1: Trade(ObjectId(178), 749, 1); break; // three Hay per Omni Geode
            case 2: Trade(ObjectId(771), 390, 5); break;
            case 3: Trade(ObjectId(428), 62, 3); break;
            case 4: Trade(ObjectId(279), 74, 3, 1); break;
            case 5: Trade(ObjectId(424), 60, 1); break;
            case 6: Trade(ObjectId(495), 496, 2); Trade(ObjectId(496), 497, 2); Trade(ObjectId(497), 498, 2); Trade(ObjectId(498), 495, 2); break;
        }
        if (!KnowsCrafting(doc, "Warp Totem: Desert")) Trade(RecipeId(ObjectId(261)), 337, 10, 1, "Warp Totem: Desert");
        // The Void Ghost Pendant: Krobus at 10 hearts, a house upgrade, unmarried, none in the bag.
        if (doc.Progress.FriendshipPoints.GetValueOrDefault("Krobus") >= 2500 && HouseLevel(doc, doc.GameDay) >= 1 &&
            doc.Progress.Spouse == null && doc.Inventory.All(s => s.ItemId != ObjectId(808)))
            Trade(ObjectId(808), 769, 200, 1);
        Trade("furniture_1971", 767, 200);
        Trade("hat_72", 749, 50);
        Trade(doc.GameDay % 2 == 0 ? "hat_74" : "hat_73", 749, 333);
        Trade("furniture_2508", 797, 1);
        return stock;
    }

    /// <summary>Utility.getHatStock: a hat for every achievement and festival prize, 1000g each.</summary>
    private static Dictionary<string, ShopListing> HatStock(StateDocument doc)
    {
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal);
        bool all = true;
        foreach (var (id, hat) in AchievementHats.Value)
        {
            if (doc.Progress.Achievements.Contains(id)) stock.TryAdd("hat_" + hat, new(1000));
            else all = false;
        }
        if (doc.Progress.DailyEvents.ContainsKey("egg_festival/prize")) stock.TryAdd("hat_4", new(1000));
        if (doc.Progress.DailyEvents.ContainsKey("ice_festival/prize")) stock.TryAdd("hat_17", new(1000));
        if (doc.Progress.Achievements.Contains(17)) stock.TryAdd("hat_61", new(1000));
        if (all) stock.TryAdd("hat_64", new(1000));
        return stock;
    }

    /// <summary>Data/Achievements of 1.5 (ids up to 34): the hat each one unlocks (field 4).</summary>
    private static readonly Lazy<List<(int Id, int Hat)>> AchievementHats = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Achievements.json");
        var result = new List<(int, int)>();
        if (!File.Exists(path)) return result;
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        foreach (var (key, value) in data)
        {
            string[] fields = value.Split('^');
            if (int.TryParse(key, out int id) && id <= 34 && fields.Length > 4 && int.TryParse(fields[4], out int hat))
                result.Add((id, hat));
        }
        return result;
    });

    /// <summary>Utility.getAnimalShopStock.</summary>
    private static Dictionary<string, ShopListing> MarnieStock(StateDocument doc)
    {
        var stock = new Dictionary<string, ShopListing>(StringComparer.Ordinal)
        {
            [ObjectId(178)] = new(50), ["big_craftable_104"] = new(2000)
        };
        if (!doc.Inventory.Any(stack => stack.ItemId == "tool_MilkPail")) stock["tool_MilkPail"] = new(1000, 1);
        if (!doc.Inventory.Any(stack => stack.ItemId == "tool_Shears")) stock["tool_Shears"] = new(1000, 1);
        if (GameProgression.LevelFromExperience(doc.SkillExperience[0]) >= 10) stock["big_craftable_165"] = new(25000);
        stock["big_craftable_45"] = new(250);
        return stock;
    }

    /// <summary>Utility.getFishShopStock: bait, tackle and rods by fishing level, the pan, tanks and the bed.</summary>
    private static Dictionary<string, ShopListing> WillyStock(StateDocument doc, IItemCatalog catalog)
    {
        var stock = FishShopStock(doc).ToDictionary(pair => pair.Key, pair => new ShopListing(pair.Value), StringComparer.Ordinal);
        // ccFishTank: Willy sells the Copper Pan once the Fish Tank is restored.
        if (doc.Progress.Milestones.RewardArrived("fish", doc.GameDay)) stock["tool_Pan"] = new(2500);
        stock["furniture_2304"] = new(2000);
        stock["furniture_2322"] = new(500);
        stock["furniture_2502"] = new(25000);
        AddShelf(stock, doc, "Willy", catalog);
        return stock;
    }

    /// <summary>Utility.getDwarfShopStock, with the Weathered Floor recipe while unknown.</summary>
    private static Dictionary<string, ShopListing> DwarfListings(StateDocument doc, IItemCatalog catalog)
    {
        var stock = DwarfShopStock(catalog).ToDictionary(pair => pair.Key, pair => new ShopListing(pair.Value), StringComparer.Ordinal);
        if (!KnowsCrafting(doc, "Weathered Floor")) stock[RecipeId(ObjectId(331))] = new(500, 1, Recipe: "Weathered Floor");
        return stock;
    }

    private static int FurniturePrice(int index) =>
        FurnitureData.Value.TryGetValue(index.ToString(CultureInfo.InvariantCulture), out string? raw) &&
        raw.Split('/') is { Length: > 5 } fields && int.TryParse(fields[5], out int price) ? price : 0;

    private static readonly Lazy<Dictionary<string, string>> FurnitureData = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Furniture.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new() : new();
    });

    // ---- Stock limits -------------------------------------------------------------------------

    private static string BoughtKey(StateDocument doc, string shop, string id) => $"shop/{shop}/{doc.GameDay}/{id}";

    /// <summary>How many more the farmer may buy today (-1: no limit).</summary>
    private static int Remaining(StateDocument doc, string shop, string id, ShopListing listing)
    {
        if (listing.Limit < 0) return -1;
        if (id.StartsWith("shelf:", StringComparison.Ordinal)) return listing.Limit;
        return Math.Max(0, listing.Limit - doc.Progress.DailyEvents.GetValueOrDefault(BoughtKey(doc, shop, id)));
    }

    // ---- Selling ------------------------------------------------------------------------------

    /// <summary>ShopMenu.setUpStoreForContext: the object categories each shop takes.</summary>
    private static readonly Dictionary<string, int[]> SellCategories = new(StringComparer.Ordinal)
    {
        ["Pierre"] = [-81, -75, -79, -80, -74, -17, -18, -6, -26, -5, -14, -19, -7, -25],
        ["Marnie"] = [-18, -6, -5, -14],
        ["Clint"] = [-12, -2, -15],
        ["Willy"] = [-4, -23, -21, -22],
        ["Robin"] = [-16],
        ["Marlon"] = [-28]
    };

    private static int ObjectCategory(string itemId, IItemCatalog catalog)
    {
        int index = ObjectIndex(itemId, catalog);
        return index >= 0 && GameObjectData.TryGet(index, out var info) ? info.Category : 0;
    }

    /// <summary>What this shop pays for each of <paramref name="amount"/> of the item (0: it does not buy it).</summary>
    private static int ShopBuysFor(StateDocument doc, string shop, ItemDefinition item, IItemCatalog catalog, int amount = 1)
    {
        if (shop == "Marlon" && IsGuildGear(item.Id)) return GuildResalePrice(item);
        if (!SellCategories.TryGetValue(shop, out var categories)) return 0;
        int category = ObjectCategory(item.Id, catalog);
        return category != 0 && categories.Contains(category) ? MarketPrice(doc, item, amount, catalog) : 0;
    }

    // ---- Pierre's and Willy's shelf ------------------------------------------------------------

    private static List<ShopShelfItem> Shelf(StateDocument doc) => doc.Progress.ShopShelf ??= new();

    /// <summary>ShopMenu: an edible object sold to Pierre or Willy goes on their shelf tomorrow.</summary>
    private static bool PutOnShelf(StateDocument doc, string shop, string itemId, int amount, int price, IItemCatalog catalog)
    {
        if (shop is not ("Pierre" or "Willy")) return false;
        int index = ObjectIndex(itemId, catalog);
        if (index < 0 || !GameObjectData.TryGet(index, out var info) || info.Edibility == -300) return false;
        var waiting = Shelf(doc).Find(s => s.Shop == shop && s.ItemId == itemId && !s.OnShelf && s.SoldDay == doc.GameDay);
        if (waiting != null) waiting.Amount += amount;
        else Shelf(doc).Add(new ShopShelfItem { Shop = shop, ItemId = itemId, Amount = amount, Price = price, SoldDay = doc.GameDay });
        return true;
    }

    /// <summary>
    /// itemsFromPlayerToSell at today's sellToStorePrice (SeedShop.shopStock, getFishShopStock), never cheaper than the
    /// shop would buy it back for.
    /// </summary>
    private static void AddShelf(Dictionary<string, ShopListing> stock, StateDocument doc, string shop, IItemCatalog catalog)
    {
        foreach (var item in Shelf(doc).Where(s => s.Shop == shop && s.OnShelf && s.Amount > 0))
            stock["shelf:" + item.ItemId] = new(catalog.TryGet(item.ItemId, out var sold)
                    ? Math.Max(SalePrice(doc, sold, catalog), MarketPrice(doc, sold, 1, catalog)) : item.Price,
                item.Amount);
    }

    /// <summary>
    /// ShopLocation.DayUpdate and Game1.UpdateShopPlayerItemInventory: what was sold yesterday goes on
    /// the shelf (while it holds fewer than 11 kinds), and villagers buy each item on it: 4% by one of them
    /// by name, else 15%.
    /// </summary>
    private static void ShopShelfMorning(StateDocument doc)
    {
        var shelf = doc.Progress.ShopShelf;
        if (shelf == null || shelf.Count == 0) return;
        var random = new Random(unchecked(ShopGameSeed(doc) + doc.GameDay * 31));
        foreach (var item in shelf.Where(s => s.OnShelf))
        {
            for (int i = 0; i < item.Amount; i++)
            {
                // A child picked by getRandomTownNPC (Jas and Vincent of the 29 villagers) buys nothing.
                if (random.NextDouble() < 0.04) { if (random.Next(29) >= 2) item.Amount--; }
                else if (random.NextDouble() < 0.15) item.Amount--;
            }
        }
        shelf.RemoveAll(s => s.OnShelf && s.Amount <= 0);
        foreach (var item in shelf.Where(s => !s.OnShelf && s.SoldDay < doc.GameDay).Reverse().ToArray())
        {
            // A full shelf takes nothing, not even more of what it holds: the rest waits for another day.
            if (shelf.Count(s => s.OnShelf && s.Shop == item.Shop) >= 11) continue;
            var same = shelf.Find(s => s.OnShelf && s.Shop == item.Shop && s.ItemId == item.ItemId);
            if (same != null) { same.Amount += item.Amount; shelf.Remove(item); continue; }
            item.OnShelf = true;
        }
    }

    // ---- Buying -------------------------------------------------------------------------------

    private static ShopOfferList ShopOffers(StateDocument doc, string shop, IItemCatalog catalog,
        string? visit = null)
    {
        string? closed = FestivalShops.IsFestivalShop(shop) ? null : ShopClosedReason(doc, shop);
        if (closed != null) return new ShopOfferList([], [], closed);
        var offers = ShopListings(doc, shop, catalog)
            .Select(pair => new ShopOffer(ListedItemId(pair.Key),
                pair.Value.Price, FestivalShops.IsFestivalShop(shop) ? TravelerRemaining(doc, shop, pair.Key, catalog)
                    : Remaining(doc, shop, pair.Key, pair.Value), pair.Value.TradeItem, pair.Value.TradeAmount,
                pair.Key.StartsWith("shelf:", StringComparison.Ordinal)))
            .Where(offer => offer.Stock != 0)
            // ShopMenu.buyBackItems: what was sold since the menu opened, after the shop's own goods.
            .Concat(OpenVisit(doc, shop, visit)?.Items.Select(entry =>
                new ShopOffer(entry.ItemId, entry.Price, entry.Amount, BuyBack: true)) ?? []).ToArray();
        var buys = doc.Inventory
            .Select(stack => catalog.TryGet(stack.ItemId, out var item) ? new ShopSale(stack.ItemId, ShopBuysFor(doc, shop, item, catalog)) : null)
            .Where(sale => sale != null && sale.Price > 0).DistinctBy(sale => sale!.ItemId).ToArray();
        return new ShopOfferList(offers, buys!, null);
    }

    /// <summary>One purchase at a town shop: stock, price, barter item, recipe and the day's limit.</summary>
    private static string? BuyFromShop(StateDocument doc, BuyRequest input, IItemCatalog catalog)
    {
        string shop = input.Shop!;
        string? closed = ShopClosedReason(doc, shop);
        if (closed != null) return closed;
        if (input.Amount is < 1 or > 999 || string.IsNullOrEmpty(input.ItemId)) return "Món hàng hoặc số lượng không hợp lệ.";
        var listings = ShopListings(doc, shop, catalog);
        string key = input.FromShelf ? "shelf:" + input.ItemId : input.ItemId;
        if (shop == MarlonRecoveryShop)
            key = listings.Keys.FirstOrDefault(k => ListedItemId(k) == input.ItemId && listings[k].Limit >= input.Amount) ??
                listings.Keys.FirstOrDefault(k => ListedItemId(k) == input.ItemId) ?? key;
        if (!listings.TryGetValue(key, out var listing)) return "Cửa hàng không bán món này.";
        int remaining = Remaining(doc, shop, key, listing);
        if (remaining >= 0 && input.Amount > remaining)
            return remaining == 0 ? "Món này đã hết hàng." : $"Chỉ còn {remaining} món.";
        // Marlon's price is for the whole stack: one click brings all of it back.
        long cost = shop == MarlonRecoveryShop ? listing.Price : (long)listing.Price * input.Amount;
        if (doc.Money < cost) return "Bạn không đủ tiền.";
        // ShopMenu barter (Farmer.getItemCount / removeItemsFromInventory): any quality of the item counts.
        if (listing.TradeItem != null &&
            doc.Inventory.Where(s => RecipeIngredients.BaseId(s.ItemId) == listing.TradeItem).Sum(s => s.Amount) <
            listing.TradeAmount * input.Amount)
            return "Bạn không có đủ vật phẩm để đổi.";

        if (shop == MarlonRecoveryShop)
        {
            // Item.actionWhenPurchased: buying one lost item gives up the rest; it comes by mail tomorrow.
            doc.Spend(cost, MoneyReason.ShopPurchase);
            doc.Progress.ItemsLostLastDeath.Clear();
            doc.Progress.RecoveredItem = new RecoveredItem(input.ItemId, listing.Limit, doc.GameDay + 1);
            return null;
        }
        if (listing.Recipe != null)
        {
            if (input.Amount != 1) return "Mỗi công thức chỉ học một lần.";
            if (listing.Cooking) CookingOf(doc).LearnedRecipes.Add(listing.Recipe);
            else doc.Progress.LearnedShopRecipes.Add(listing.Recipe);
        }
        else if (input.ItemId == StardropId)
        {
            // Object.actionWhenPurchased: the Stardrop is eaten on the spot ("CF_Sewer").
            if (doc.Progress.StardropsEaten >= MaxStardropsEaten)
                return "Bạn đã ăn đủ Stardrop, năng lượng không thể tăng thêm.";
            doc.Progress.StardropsEaten++;
            doc.Progress.Milestones.Seen.Add("CF_Sewer");
        }
        else
        {
            string itemId = input.ItemId;
            if (!catalog.TryGet(itemId, out var item)) return "Món hàng không hợp lệ.";
            // Desert trader: three Hay per Omni Geode.
            int amount = shop == DesertTraderShop && itemId == ObjectId(178) ? input.Amount * 3 : input.Amount;
            if (!CanAdd(doc.Inventory, item.Id, amount, item.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
            if (listing.TradeItem != null) TakeAnyQuality(doc.Inventory, listing.TradeItem, listing.TradeAmount * input.Amount);
            Add(doc.Inventory, item.Id, amount, item.MaxStack, doc.BagSize);
            if (shop == "Krobus" && itemId == "tool_ReturnScepter") doc.Progress.Milestones.Seen.Add("ReturnScepter");
        }
        if (listing.Recipe != null && listing.TradeItem != null)
            TakeAnyQuality(doc.Inventory, listing.TradeItem, listing.TradeAmount);
        doc.Spend(cost, MoneyReason.ShopPurchase);
        if (input.FromShelf)
        {
            var shelfItem = Shelf(doc).Find(s => s.Shop == shop && s.OnShelf && s.ItemId == input.ItemId);
            if (shelfItem != null && (shelfItem.Amount -= input.Amount) <= 0) Shelf(doc).Remove(shelfItem);
            // Buying back one's own sale (at the price it sold for) undoes that sale: it must not
            // count twice toward the earnings the TV leaderboard ranks, by selling it again.
            // Today's leaderboard score loses it too (Unearn).
            Unearn(doc, cost);
        }
        else if (listing.Limit >= 0)
        {
            doc.Progress.DailyEvents.Keys.Where(k => k.StartsWith($"shop/{shop}/", StringComparison.Ordinal) &&
                !k.StartsWith($"shop/{shop}/{doc.GameDay}/", StringComparison.Ordinal)).ToList()
                .ForEach(k => doc.Progress.DailyEvents.Remove(k));
            string bought = BoughtKey(doc, shop, key);
            doc.Progress.DailyEvents[bought] = doc.Progress.DailyEvents.GetValueOrDefault(bought) + input.Amount;
        }
        return null;
    }

    /// <summary>NPC.checkAction: Pierre's Missing Stocklist (897) given to Pierre.</summary>
    private static string? GivePierreStocklist(StateDocument doc)
    {
        if (doc.Progress.Milestones.Seen.Contains("PierreStocklist")) return "Pierre đã có danh sách hàng.";
        if (!TakeItems(doc.Inventory, ObjectId(897), 1)) return "Bạn không có danh sách hàng của Pierre.";
        doc.Progress.Milestones.Seen.Add("PierreStocklist");
        return null;
    }

    private static void MapTownShops(WebApplication app)
    {
        app.MapPost("/api/game/pierre/stocklist", async (HttpRequest request, BackpackRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, GivePierreStocklist));

        // EnterSewer / Forest tile 1394: the Rusty Key opens the grate once (mail flag "OpenedSewer").
        app.MapPost("/api/game/sewer/open", async (HttpRequest request, BackpackRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!doc.Progress.Milestones.Seen.Contains("rustyKey")) return "Cửa đã khóa.";
                doc.Progress.Milestones.Seen.Add("OpenedSewer");
                return null;
            }));

        // Marlon's "MarlonRecovery" letter: the item bought back the day before.
        app.MapPost("/api/game/marlon/recovered-mail", async (HttpRequest request, BackpackRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => TakeRecoveredItem(doc, catalog)));
    }

    private static string? TakeRecoveredItem(StateDocument doc, IItemCatalog catalog)
    {
        var recovered = doc.Progress.RecoveredItem;
        if (recovered == null || doc.GameDay < recovered.ReadyDay) return "Không có thư của Marlon.";
        if (!catalog.TryGet(recovered.ItemId, out var item))
        {
            doc.Progress.RecoveredItem = null;
            return null;
        }
        if (!CanAdd(doc.Inventory, item.Id, recovered.Amount, item.MaxStack, doc.BagSize))
            return "Túi đồ đã đầy. Hãy chừa chỗ trống rồi mở thư lại.";
        Add(doc.Inventory, item.Id, recovered.Amount, item.MaxStack, doc.BagSize);
        doc.Progress.RecoveredItem = null;
        return null;
    }
}

public record ShopSale(string ItemId, int Price);
