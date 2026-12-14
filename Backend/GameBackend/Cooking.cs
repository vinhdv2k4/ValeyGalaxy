/// <summary>Farmer.cookingRecipes learned outside CookingRecipeBook's rules, and Farmer.recipesCooked.</summary>
public sealed class CookingState
{
    /// <summary>Recipes learned from The Queen of Sauce (and other one-off sources), by Data/CookingRecipes key.</summary>
    public HashSet<string> LearnedRecipes { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Farmer.recipesCooked: dish object index to times cooked.</summary>
    public Dictionary<int, int> Cooked { get; set; } = new();
    /// <summary>FarmerTeam.lastDayQueenOfSauceRerunUpdated / queenOfSauceRerunWeek.</summary>
    public int RerunDay { get; set; }
    public int RerunWeek { get; set; }
}

public sealed record CookRequest(Guid RequestId, string? RecipeName);
public sealed record CookingRequest(Guid RequestId);

/// <summary>What the kitchen shows: known recipes, dishes cooked, the fridge and today's TV episode.</summary>
public sealed record CookingStatus(string[] Known, CollectionCount[] Cooked, string? FridgeId, string? TvRecipe);

/// <summary>
/// The farmhouse kitchen (FarmHouse.performAction "kitchen" → GameLocation.ActivateKitchen →
/// CraftingPage(cooking: true)), its fridge (FarmHouse.fridge, a Chest) and The Queen of Sauce
/// (TV.getWeeklyRecipe), which teaches the recipe of the week.
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>The fridge is kept as a chest with this location, so the chest menu endpoints work on it.</summary>
    internal const string FridgeLocation = "Fridge";

    /// <summary>Data/TV/CookingChannel (1.5): the recipe shown each week, weeks 1-32 (Spring 7, year 1 is week 1).</summary>
    private static readonly string[] QueenOfSauceWeeks =
    {
        "", "Stir Fry", "Coleslaw", "Radish Salad", "Omelet", "Baked Fish", "Pancakes", "Maki Roll", "Bread",
        "Tortilla", "Trout Soup", "Glazed Yams", "Artichoke Dip", "Plum Pudding", "Chocolate Cake", "Pumpkin Pie",
        "Cranberry Candy", "Pizza", "Hashbrowns", "Complete Breakfast", "Lucky Lunch", "Carp Surprise", "Maple Bar",
        "Pink Cake", "Roasted Hazelnuts", "Fruit Salad", "Blackberry Cobbler", "Crab Cakes", "Fiddlehead Risotto",
        "Poppyseed Muffin", "Lobster Bisque", "Bruschetta", "Shrimp Cocktail"
    };

    private static void MapCooking(WebApplication app)
    {
        app.MapPost("/api/game/cook", async (HttpRequest request, CookRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => Cook(doc, input.RecipeName, catalog)));
        app.MapPost("/api/game/fridge", async (HttpRequest request, CookingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
                HouseUpgraded(doc, doc.GameDay) ? EnsureFridge(doc) == null ? "Không mở được tủ lạnh." : null
                    : "Nhà chưa có bếp."));
        app.MapPost("/api/game/cooking/queen-of-sauce", async (HttpRequest request, CookingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, WatchQueenOfSauce));
    }

    private static CookingState CookingOf(StateDocument doc) => doc.Progress.Cooking ??= new();

    private static ChestEntry? EnsureFridge(StateDocument doc)
    {
        var fridge = doc.Chests.Find(chest => chest.Location == FridgeLocation);
        if (fridge != null) return fridge;
        fridge = new ChestEntry { Id = Guid.NewGuid(), Name = "Tủ lạnh", Location = FridgeLocation };
        doc.Chests.Add(fridge);
        return fridge;
    }

    /// <summary>Farmer.cookingRecipes: Fried Egg, skill and friendship recipes, and the ones learned on TV.</summary>
    private static HashSet<string> KnownCookingRecipes(StateDocument doc)
    {
        var known = CookingRecipeBook.Known(
                skill => skill < doc.SkillExperience.Length ? GameProgression.LevelFromExperience(doc.SkillExperience[skill]) : 0,
                npc => doc.Progress.FriendshipPoints.GetValueOrDefault(npc))
            .Select(recipe => recipe.Name).ToHashSet(StringComparer.Ordinal);
        known.UnionWith(CookingOf(doc).LearnedRecipes);
        return known;
    }

    private static CookingStatus CookingStatusFor(StateDocument doc) => new(
        KnownCookingRecipes(doc).Order(StringComparer.Ordinal).ToArray(),
        CookingOf(doc).Cooked.OrderBy(pair => pair.Key)
            .Select(pair => new CollectionCount(pair.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), pair.Value))
            .ToArray(),
        doc.Chests.Find(chest => chest.Location == FridgeLocation)?.Id.ToString(),
        QueenOfSauceRecipe(doc));

    /// <summary>
    /// TV.getWeeklyRecipe: Sundays show week DaysPlayed % 224 / 7 (week 32 on day 224); Wednesdays after
    /// the first week rerun a past week the farmer has not learned yet (TV.getRerunWeek), picked once a day.
    /// </summary>
    private static string? QueenOfSauceRecipe(StateDocument doc)
    {
        int day = doc.GameDay;
        if (day < 1) return null;
        if (day % 7 == 0)
        {
            int week = day % 224 == 0 ? 32 : day % 224 / 7;
            return QueenOfSauceWeeks[week];
        }
        if (day % 7 != 3 || day <= 7) return null;
        var cooking = CookingOf(doc);
        if (cooking.RerunDay == day && cooking.RerunWeek is >= 1 and <= 32) return QueenOfSauceWeeks[cooking.RerunWeek];
        return QueenOfSauceWeeks[RerunWeek(doc, day)];
    }

    private static int RerunWeek(StateDocument doc, int day)
    {
        int maximum = Math.Clamp((day - 3) / 7, 1, 32);
        var known = KnownCookingRecipes(doc);
        var unlearned = Enumerable.Range(1, maximum).Where(week => !known.Contains(QueenOfSauceWeeks[week])).ToList();
        var random = new Random(day + QuestJournal.SeedFor(doc.UserId) / 2);
        return unlearned.Count != 0 ? unlearned[random.Next(unlearned.Count)] : Math.Max(1, 1 + random.Next(maximum));
    }

    private static string? WatchQueenOfSauce(StateDocument doc)
    {
        string? recipe = QueenOfSauceRecipe(doc);
        if (recipe == null) return "Hôm nay không có chương trình Nữ hoàng nước sốt.";
        var cooking = CookingOf(doc);
        if (doc.GameDay % 7 == 3 && cooking.RerunDay != doc.GameDay)
        {
            cooking.RerunDay = doc.GameDay;
            cooking.RerunWeek = Array.IndexOf(QueenOfSauceWeeks, recipe);
        }
        cooking.LearnedRecipes.Add(recipe);
        return null;
    }

    /// <summary>Catalog id for a recipe token: fish are "fish_N", other objects ObjectItemIds.</summary>
    private static string CookingItemId(string token, IItemCatalog catalog) =>
        catalog.TryGet("fish_" + token, out _) ? "fish_" + token : ObjectItemIds.ForIndex(token);

    /// <summary>
    /// CraftingPage.clickCraftingRecipe (cooking): needs the kitchen and a known recipe, takes the
    /// ingredients from the backpack first and then the fridge (CraftingRecipe.consumeIngredients),
    /// gives one dish and counts it in Farmer.recipesCooked (Stats.checkForCookingAchievements).
    /// </summary>
    private static string? Cook(StateDocument doc, string? recipeName, IItemCatalog catalog)
    {
        if (!HouseUpgraded(doc, doc.GameDay)) return "Nhà chưa có bếp.";
        var recipe = CookingRecipeBook.Every.FirstOrDefault(entry => entry.Name == recipeName);
        if (recipe == null || recipe.Output < 0) return "Không có công thức này.";
        if (!KnownCookingRecipes(doc).Contains(recipe.Name)) return "Bạn chưa biết công thức này.";
        string dishId = ObjectItemIds.ForIndex(recipe.Output);
        if (!catalog.TryGet(dishId, out var dish)) return "Món ăn này chưa có trong trò chơi.";

        var ingredients = new Dictionary<string, int>(StringComparer.Ordinal);
        int[] fields = recipe.IngredientFields;
        for (int i = 0; i + 1 < fields.Length; i += 2)
        {
            string token = fields[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (fields[i] == 0 || fields[i + 1] < 1) return "Công thức không hợp lệ.";
            ingredients[token] = ingredients.GetValueOrDefault(token) + fields[i + 1];
        }

        // One list for the bag and the fridge; fridge slots are shifted past the bag so the bag goes first.
        const int FridgeOffset = 10_000;
        var fridge = doc.Chests.Find(chest => chest.Location == FridgeLocation);
        var pool = doc.Inventory.Select(s => new StackEntry { Slot = s.Slot, ItemId = s.ItemId, Amount = s.Amount })
            .Concat((fridge?.Slots ?? new()).Select(s => new StackEntry
                { Slot = s.Slot + FridgeOffset, ItemId = s.ItemId, Amount = s.Amount }))
            .ToList();
        if (!RecipeIngredients.TryConsume(pool, ingredients, token => CookingItemId(token, catalog)))
            return "Không đủ nguyên liệu.";
        var bag = pool.Where(s => s.Slot < FridgeOffset).ToList();
        if (!CanAdd(bag, dishId, 1, dish.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
        Add(bag, dishId, 1, dish.MaxStack, doc.BagSize);
        doc.Inventory = bag;
        if (fridge != null)
        {
            fridge.Slots.Clear();
            fridge.Slots.AddRange(pool.Where(s => s.Slot >= FridgeOffset)
                .Select(s => new StackEntry { Slot = s.Slot - FridgeOffset, ItemId = s.ItemId, Amount = s.Amount }));
        }

        var cooking = CookingOf(doc);
        cooking.Cooked[recipe.Output] = cooking.Cooked.GetValueOrDefault(recipe.Output) + 1;
        // Stats.checkForCookingAchievements: 10 and 25 different dishes, then every recipe.
        int different = cooking.Cooked.Count;
        if (different >= 10) doc.Progress.Achievements.Add(15);
        if (different >= 25) doc.Progress.Achievements.Add(16);
        if (CookingRecipeBook.Every.Where(entry => entry.Output >= 0).All(entry => cooking.Cooked.ContainsKey(entry.Output)))
            doc.Progress.Achievements.Add(17);
        return null;
    }
}
