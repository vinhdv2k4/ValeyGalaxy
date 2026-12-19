/// <summary>
/// The Night Market's boats that are not in Data/Shops: the magic shop boat
/// (BeachNightMarket.geMagicShopStock) and the travelling merchant
/// (Utility.generateLocalTravelingMerchantStock). The decoration boat is "Festival:night_market".
/// </summary>
public static partial class GameStateEndpoints
{
    private static Dictionary<string, int> NightMarketStock(StateDocument doc, string booth, IItemCatalog catalog) =>
        booth switch
        {
            "magic" => MagicBoatStock(doc, catalog),
            "traveler" => TravelingMerchantStock(doc, catalog),
            _ => new Dictionary<string, int>()
        };

    /// <summary>Object.salePrice of an object: twice its Data/ObjectInformation price.</summary>
    private static int TwicePrice(int index) => GameObjectData.TryGet(index, out var info) ? info.Price * 2 : 0;

    /// <summary>BeachNightMarket.geMagicShopStock for the market's first, second or third night.</summary>
    private static Dictionary<string, int> MagicBoatStock(StateDocument doc, IItemCatalog catalog)
    {
        var date = new DailyEvents.FarmDate(doc.GameDay);
        int night = date.DayOfSeason - 14;
        var stock = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string id, int price)
        {
            if (price > 0 && catalog.TryGet(id, out var item)) stock.TryAdd(item.Id, price);
        }
        void Objects(params int[] indexes)
        {
            foreach (int index in indexes) Add(ObjectItemIds.ForIndex(index), TwicePrice(index));
        }
        switch (night)
        {
            case 1:
                Add("big_craftable_47", 200);
                Add("big_craftable_52", 500);
                Add("hat_39", 5000);
                Objects(472, 473, 474, 475, 427, 477, 429);
                if (date.Year > 1) Objects(476);
                break;
            case 2:
                Add("big_craftable_33", 200);
                Add("big_craftable_53", 500);
                Add("hat_39", 2500);
                Objects(479, 480, 481, 482, 483, 484, 453, 455, 302, 487);
                Add(ObjectItemIds.ForIndex(431), 200);
                if (date.Year > 1) Objects(485);
                break;
            case 3:
                Add("big_craftable_46", 200);
                Add("big_craftable_54", 500);
                Add("hat_39", 10000);
                Objects(487, 488, 490, 491, 492, 493, 483, 425, 299, 301);
                Add(ObjectItemIds.ForIndex(431), 200);
                if (date.Year > 1) Objects(489);
                break;
            default:
                return stock;
        }
        Add("furniture_1796", 15000);
        // 20 artifacts donated: the Totem Pole; 40 pieces in all: the Lantern Poles... (139 / 140).
        var museum = CountMuseum(doc.Progress);
        if (museum.Artifacts >= 20) Add("big_craftable_139", 5000);
        if (museum.Total >= 40) Add("big_craftable_140", 5000);
        return stock;
    }

    // Utility.isObjectOffLimitsForSale.
    private static readonly HashSet<int> OffLimitsForSale =
    [
        69, 73, 79, 91, 158, 159, 160, 161, 162, 163, 261, 277, 279, 289, 292, 305, 308, 326, 341, 413, 417,
        437, 439, 447, 454, 460, 645, 680, 681, 682, 688, 689, 690, 774, 775, 797, 798, 799, 800, 801, 802,
        803, 807, 812
    ];

    /// <summary>
    /// Utility.generateLocalTravelingMerchantStock: ten random objects with a category and a price
    /// (no minerals, artifacts or quest items), each at max(100..1000, price * 3..5) with a stock of
    /// 1 (5 one time in ten); one random furniture piece below index 1613 at 250..2500g; a Rare Seed
    /// in spring and summer, otherwise a 40% chance of the big craftable 136; and a 25% chance of a
    /// Coffee Bean. Seeded by the world and the day, so everyone finds the same goods.
    /// Utility.addToStock refuses any index already on the cart, furniture and big craftables included.
    /// </summary>
    private static Dictionary<string, (int Price, int Limit)> TravelingMerchantListing(StateDocument doc, IItemCatalog catalog)
    {
        var stock = new Dictionary<string, (int Price, int Limit)>(StringComparer.Ordinal);
        var picked = new HashSet<int>();
        var random = new Random(unchecked(WorldGameId + doc.GameDay)); // uniqueIDForThisGame + DaysPlayed
        bool Sellable(int index) => !OffLimitsForSale.Contains(index) && GameObjectData.TryGet(index, out var info) &&
            info.Category < 0 && info.Category != -13 && info.Price > 0 &&
            info.Type is not ("Quest" or "Minerals" or "Arch") && !info.Type.Contains("Arch", StringComparison.Ordinal) &&
            catalog.TryGet(ObjectItemIds.ForIndex(index), out _);
        for (int count = 0; count < 10; count++)
        {
            int index = random.Next(2, 790);
            for (int tries = 0; tries < 790 * 4; tries++)
            {
                index = (index + 1) % 790;
                if (!Sellable(index)) continue;
                GameObjectData.TryGet(index, out var info);
                int price = Math.Max(random.Next(1, 11) * 100, info!.Price * random.Next(3, 6));
                int limit = random.NextDouble() < 0.1 ? 5 : 1;
                if (!picked.Add(index)) continue; // Utility.addToStock refuses a repeat: roll again
                if (catalog.TryGet(ObjectItemIds.ForIndex(index), out var item)) stock.TryAdd(item.Id, (price, limit));
                break;
            }
        }
        // Utility.getRandomFurniture(r, null, upperIndexBound: 1613), skipping isFurnitureOffLimitsForSale.
        var furniture = FurnitureIndexes.Value;
        if (furniture.Count > 0)
        {
            int piece;
            do piece = random.Next(0, 1613);
            while (OffLimitsFurniture(piece) || !furniture.Contains(piece));
            int price = random.Next(1, 11) * 250;
            if (picked.Add(piece) && catalog.TryGet("furniture_" + piece, out var item)) stock.TryAdd(item.Id, (price, 1));
        }
        int season = new DailyEvents.FarmDate(doc.GameDay).SeasonIndex;
        if (season < 2)
        {
            int limit = random.NextDouble() < 0.1 ? 5 : 1;
            if (picked.Add(347) && catalog.TryGet(ObjectItemIds.ForIndex(347), out var rareSeed)) stock.TryAdd(rareSeed.Id, (1000, limit));
        }
        else if (random.NextDouble() < 0.4 && picked.Add(136) && catalog.TryGet("big_craftable_136", out var barrel))
            stock.TryAdd(barrel.Id, (4000, 1));
        if (random.NextDouble() < 0.25 && picked.Add(433) && catalog.TryGet(ObjectItemIds.ForIndex(433), out var coffeeBean))
            stock.TryAdd(coffeeBean.Id, (2500, 1));
        return stock;
    }

    private static string TravelerBoughtKey(StateDocument doc, string itemId) =>
        $"night_market/traveler/{doc.GameDay}/{itemId}";

    /// <summary>What is left at the stall for this farmer tonight: price by item.</summary>
    private static Dictionary<string, int> TravelingMerchantStock(StateDocument doc, IItemCatalog catalog)
    {
        var stock = TravelingMerchantListing(doc, catalog)
            .Where(pair => doc.Progress.DailyEvents.GetValueOrDefault(TravelerBoughtKey(doc, pair.Key)) < pair.Value.Limit)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Price);
        // Utility.getTravelingMerchantStock: the Wedding Ring recipe is on the night market's boat too.
        if (!KnowsCrafting(doc, "Wedding Ring")) stock[RecipeId(ObjectId(801))] = 500;
        return stock;
    }

    /// <summary>How many more of an item the travelling merchant sells tonight (-1: not a limited stall).</summary>
    private static int TravelerRemaining(StateDocument doc, string shop, string itemId, IItemCatalog catalog)
    {
        // The star token shop and booth recipes hold one of each; what is bought is no longer listed.
        if (shop == FairShop || DataShops.RecipeName(itemId) != null) return 1;
        if (shop != FestivalShops.Prefix + "night_market.traveler") return -1;
        return TravelingMerchantListing(doc, catalog).TryGetValue(itemId, out var listing)
            ? listing.Limit - doc.Progress.DailyEvents.GetValueOrDefault(TravelerBoughtKey(doc, itemId)) : 0;
    }

    private static void RecordTravelerPurchase(StateDocument doc, string shop, string itemId, int amount)
    {
        if (shop != FestivalShops.Prefix + "night_market.traveler") return;
        string key = TravelerBoughtKey(doc, itemId);
        doc.Progress.DailyEvents[key] = doc.Progress.DailyEvents.GetValueOrDefault(key) + amount;
    }

    private static readonly Lazy<HashSet<int>> FurnitureIndexes = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Furniture.json");
        if (!File.Exists(path)) return [];
        var data = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
        return data == null ? [] : data.Keys.Select(key => int.TryParse(key, out int index) ? index : -1)
            .Where(index => index >= 0).ToHashSet();
    });

    // Utility.isFurnitureOffLimitsForSale, the part below 1613.
    private static bool OffLimitsFurniture(int index) =>
        index is 131 or 134 or 984 or 985 or 986 or 989 or 1226 or (>= 1298 and <= 1309) or 1371 or 1373 or 1375 or
            1402 or 1466 or 1468 or 1471 or 1541 or 1545 or 1554;

    /// <summary>Farmers whose submarine is at the bottom of the sea, by game day (Submarine.submerged).</summary>
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, int> SubmarineDives = new();

    /// <summary>Submarine.getFish; the Curiosity Lure (856) raises the rare ones.</summary>
    internal static string SubmarineCatch(bool curiosityLure)
    {
        double Roll() => Random.Shared.NextDouble();
        if (Roll() < 0.1 + (curiosityLure ? 0.1 : 0.0)) return "fish_800";
        if (Roll() < 0.18 + (curiosityLure ? 0.05 : 0.0)) return "fish_799";
        if (Roll() < 0.28) return "fish_798";
        if (Roll() < 0.1) return "fish_154";
        if (Roll() < 0.08 + (curiosityLure ? 0.1 : 0.0)) return "fish_155";
        if (Roll() < 0.05) return "fish_149";
        return Roll() < 0.01 + (curiosityLure ? 0.02 : 0.0) ? ObjectItemIds.ForIndex(797) : ObjectItemIds.ForIndex(152);
    }
}
