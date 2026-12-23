using System.Globalization;

public static partial class GameStateEndpoints
{
    private sealed record RobinRecipe(string Id, string Name, int Price);
    private static readonly RobinRecipe[] Braziers =
    [
        new("recipe_big_craftable_143", "Wooden Brazier", 250), new("recipe_big_craftable_144", "Stone Brazier", 400),
        new("recipe_big_craftable_150", "Barrel Brazier", 800), new("recipe_big_craftable_147", "Stump Brazier", 800),
        new("recipe_big_craftable_145", "Gold Brazier", 1000), new("recipe_big_craftable_148", "Carved Brazier", 2000),
        new("recipe_big_craftable_149", "Skull Brazier", 3000), new("recipe_big_craftable_151", "Marble Brazier", 5000)
    ];
    private static readonly RobinRecipe[] OtherRobinRecipes =
    [
        new("recipe_big_craftable_152", "Wood Lamp-post", 500), new("recipe_big_craftable_153", "Iron Lamp-post", 1000),
        new("recipe_object_328", "Wood Floor", 100), new("recipe_object_840", "Rustic Plank Floor", 200),
        new("recipe_object_329", "Stone Floor", 100), new("recipe_object_293", "Brick Floor", 500),
        new("recipe_object_841", "Stone Walkway Floor", 200), new("recipe_object_415", "Stepping Stone Path", 100),
        new("recipe_object_401", "Straw Floor", 200), new("recipe_object_409", "Crystal Path", 200)
    ];
    private static readonly RobinRecipe[] RobinRecipes = [.. Braziers, .. OtherRobinRecipes];
    // The exclusions used by Utility.isFurnitureOffLimitsForSale within Robin's random ranges.
    private static readonly HashSet<int> UnlistedRobinFurniture =
    [
        131, 134, 984, 985, 986, 989, 1226, 1298, 1299, 1300, 1301, 1302, 1303, 1304, 1305, 1306,
        1307, 1308, 1309, 1371, 1373, 1375, 1402, 1466, 1468, 1471, 1541, 1545, 1554, 1669, 1671, 1680,
        1687, 1692, 1733, 1760, 1761, 1762, 1763, 1764, 1796, 1798, 1800, 1802
    ];

    private static bool KnowsRobinRecipe(PlayerProgress progress, string recipe) =>
        progress.LearnedShopRecipes.Contains(recipe) || progress.CraftedRecipes.Contains(recipe);

    /// <summary>Utility.getCarpenterStock, in its order: the day's furniture comes from new Random(DaysPlayed + uniqueID / 2).</summary>
    private static Dictionary<string, int> CarpenterStock(StateDocument doc, IItemCatalog catalog)
    {
        int day = Math.Max(1, doc.GameDay);
        var date = new DailyEvents.FarmDate(day);
        var stock = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["wood"] = day > 112 ? 50 : 10, ["stone"] = day > 112 ? 100 : 20
        };
        var random = new Random(unchecked(day + ShopWorldSeed));
        AddFurniture(1614, 1616);
        switch (date.DayOfSeason % 7)
        {
            case 0: RandomFurniture(1296, 1391); RandomFurniture(416, 537); break;
            case 1: AddFurniture(0, 192, 704, 1120, 1216, 1391); break;
            case 2: AddFurniture(3, 197, 709, 1122, 1218, 1393); break;
            case 3: AddFurniture(6, 202, 714, 1124, 1220, 1395); break;
            case 4: RandomFurniture(1296, 1391); RandomFurniture(1296, 1391); break;
            case 5: RandomFurniture(1443, 1450); RandomFurniture(288, 313); break;
            case 6: RandomFurniture(1565, 1607); RandomFurniture(12, 129); break;
        }
        RandomFurniture(0, 1462);
        RandomFurniture(0, 1462);
        while (random.NextDouble() < 0.25) RandomFurniture(1673, 1815);
        int houseLevel = HouseLevel(doc, day);
        AddFurniture(1402);
        stock["big_craftable_208"] = 2000;
        if (date.SeasonIndex == 3 || date.Year >= 2) stock["big_craftable_211"] = 1000;
        if (houseLevel > 0) stock["big_craftable_216"] = 3000;
        stock["big_craftable_214"] = 2000;
        AddFurniture(1466, 1680);
        if (houseLevel > 0) AddFurniture(1468, 1226);
        stock["big_craftable_200"] = 400;
        stock["big_craftable_35"] = 250;
        stock["big_craftable_46"] = 350;
        AddFurniture(1792, 1794, 1798);
        // Event 1053978, the bed made for Robin's special order: from the morning after the order is done.
        if (doc.Progress.Milestones.MailReceived(SpecialOrders.RobinBed, day)) AddFurniture(2186);
        stock["furniture_2048"] = 500;
        if (houseLevel > 0) stock["furniture_2052"] = 2000;
        if (houseLevel > 1) stock["furniture_2076"] = 2000;

        RobinRecipe? brazier = Braziers.FirstOrDefault(recipe => !KnowsRobinRecipe(doc.Progress, recipe.Name));
        if (brazier != null) stock[brazier.Id] = brazier.Price;
        foreach (var recipe in OtherRobinRecipes)
            if (!KnowsRobinRecipe(doc.Progress, recipe.Name)) stock[recipe.Id] = recipe.Price;
        return stock;

        void AddFurniture(params int[] ids)
        {
            foreach (int id in ids)
            {
                string key = "furniture_" + id.ToString(CultureInfo.InvariantCulture);
                if (catalog.TryGet(key, out var item) && item.BuyPrice > 0) stock.TryAdd(key, item.BuyPrice);
            }
        }

        // Utility.getRandomFurniture: roll again while the piece is in the stock already, off limits or unknown.
        void RandomFurniture(int first, int end)
        {
            int id;
            do id = random.Next(first, end);
            while (stock.ContainsKey("furniture_" + id.ToString(CultureInfo.InvariantCulture)) ||
                UnlistedRobinFurniture.Contains(id) || !FurnitureIndexes.Value.Contains(id));
            AddFurniture(id);
        }
    }

    private static string? BuyRobinRecipe(StateDocument doc, BuyRequest input, IItemCatalog catalog)
    {
        if (input.Amount != 1 || input.ItemId == null) return "Chỉ mua một bản vẽ mỗi lần.";
        var recipe = RobinRecipes.SingleOrDefault(recipe => recipe.Id == input.ItemId);
        if (recipe == null || !CarpenterStock(doc, catalog).TryGetValue(input.ItemId, out int price))
            return "Bản vẽ này chưa được bán hoặc đã học.";
        if (doc.Money < price) return "Không đủ vàng.";
        doc.Spend(price, MoneyReason.ShopPurchase);
        doc.Progress.LearnedShopRecipes.Add(recipe.Name);
        return null;
    }
}
